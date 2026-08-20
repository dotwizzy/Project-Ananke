# probe.ps1 - Lenovo hardware survey for Project Ananke (Legion Edition).
#
# Read-only. It calls no Set_* method and writes nothing to the firmware.
# Its whole job is to answer the questions the hardware layer cannot guess:
# which opcodes this machine actually answers, and with what.
#
# The Lenovo WMI classes under root\WMI report zero instances to a normal
# user - exactly like hpqBIntM does on the OMEN - so this must run elevated.
#
#   Right-click PowerShell -> Run as administrator, then:
#     powershell -ExecutionPolicy Bypass -File tools\probe.ps1
#
# Output: docs\probe-report.txt next to a machine-readable docs\probe.json.

$ErrorActionPreference = 'SilentlyContinue'
$ProgressPreference    = 'SilentlyContinue'

$elevated = ([Security.Principal.WindowsPrincipal] `
             [Security.Principal.WindowsIdentity]::GetCurrent()
            ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $elevated) {
    Write-Host ''
    Write-Host '  This must run elevated.' -ForegroundColor Yellow
    Write-Host '  Without administrator rights the Lenovo WMI classes report'
    Write-Host '  zero instances and every reading below would be empty.'
    Write-Host ''
    exit 1
}

$root   = Split-Path $PSScriptRoot -Parent
$docs   = Join-Path $root 'docs'
$report = Join-Path $docs 'probe-report.txt'
$json   = Join-Path $docs 'probe.json'
New-Item -ItemType Directory -Force $docs | Out-Null

$lines = New-Object System.Collections.ArrayList
$data  = [ordered]@{}

function Say([string]$t = '') { [void]$lines.Add($t); Write-Host $t }
function Head([string]$t) {
    Say ''
    Say ('== ' + $t + ' ' + ('=' * [Math]::Max(0, 62 - $t.Length)))
}

# Arrays are the whole point of some of these calls: a fan curve that prints
# itself as "System.UInt32[]" has told us nothing. Bytes stay hex, everything
# else stays decimal, and nothing is truncated - a curve is short and the one
# value we cut would be the one we needed.
function Flatten($v) {
    if ($null -eq $v) { return '<null>' }
    if ($v -is [byte[]]) {
        return '[' + $v.Length + 'B] ' + (($v | ForEach-Object { '{0:X2}' -f $_ }) -join ' ')
    }
    if ($v -is [System.Array]) {
        return '[' + $v.Length + '] ' + (($v | ForEach-Object { "$_" }) -join ', ')
    }
    return $v
}

# One instance per class, fetched once. Every Lenovo method below is an
# instance method: invoking it on the class alone answers "invalid method
# parameter", which reads like a wrong opcode but is only a missing target.
$cache = @{}
function Inst([string]$class) {
    if (-not $cache.ContainsKey($class)) {
        $cache[$class] = Get-CimInstance -Namespace root\WMI -ClassName $class -ErrorAction SilentlyContinue |
                         Select-Object -First 1
    }
    return $cache[$class]
}

# Calls one method and reports the whole output object, not a single field:
# on an unknown model the interesting part is often the property we did not
# think to ask for.
function Try-Call {
    param(
        [string]$Class,
        [string]$Method,
        [hashtable]$Arguments = @{},
        [string]$Label
    )
    if (-not $Label) { $Label = $Method }

    $inst = Inst $Class
    if (-not $inst) {
        Say ('  {0,-42} no instance' -f $Label)
        return $null
    }
    try {
        $r = Invoke-CimMethod -InputObject $inst -MethodName $Method -Arguments $Arguments -ErrorAction Stop
        $props = $r.PSObject.Properties |
                 Where-Object { $_.Name -notlike 'PS*' -and $_.Name -ne 'Cim*' } |
                 Where-Object { $_.Name -notin @('CimClass','CimInstanceProperties','CimSystemProperties') }
        $flat = ($props | ForEach-Object {
            $v = $_.Value
            '{0}={1}' -f $_.Name, (Flatten $v)
        }) -join '  '
        Say ('  {0,-42} {1}' -f $Label, $flat)
        return $r
    }
    catch {
        Say ('  {0,-42} ERR: {1}' -f $Label, $_.Exception.Message.Trim())
        return $null
    }
}

function Try-Read {
    param([string]$Class, [string]$Filter, [string[]]$Properties)
    $q = "SELECT * FROM $Class"
    if ($Filter) { $q += " WHERE $Filter" }
    try {
        $rows = Get-CimInstance -Namespace root\WMI -Query $q -ErrorAction Stop
        if (-not $rows) { Say ('  ' + $Class + ': no rows'); return @() }
        foreach ($row in $rows) {
            $props = $row.PSObject.Properties |
                     Where-Object { $_.Name -notlike 'PS*' -and $_.Name -notin @('CimClass','CimInstanceProperties','CimSystemProperties') }
            if ($Properties) { $props = $props | Where-Object { $Properties -contains $_.Name } }
            $flat = ($props | ForEach-Object {
                $v = $_.Value
                '{0}={1}' -f $_.Name, (Flatten $v)
            }) -join '  '
            Say ('  ' + $flat)
        }
        return $rows
    }
    catch {
        Say ('  ' + $Class + ' ERR: ' + $_.Exception.Message.Trim())
        return @()
    }
}

Say ''
Say '  Project Ananke - Legion hardware survey'
Say ('  ' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'))

# --------------------------------------------------------------- machine
Head 'Machine'
$cs   = Get-CimInstance Win32_ComputerSystem
$bios = Get-CimInstance Win32_BIOS
$cpu  = Get-CimInstance Win32_Processor | Select-Object -First 1
Say ('  vendor        ' + $cs.Manufacturer)
Say ('  machine type  ' + $cs.Model)
Say ('  family        ' + $cs.SystemFamily)
Say ('  sku           ' + $cs.SystemSKUNumber)
Say ('  bios          ' + $bios.SMBIOSBIOSVersion + '   ' + $bios.ReleaseDate)
Say ('  cpu           ' + $cpu.Name)
$data.machine = [ordered]@{
    vendor = $cs.Manufacturer; machineType = $cs.Model; family = $cs.SystemFamily
    sku = $cs.SystemSKUNumber; bios = $bios.SMBIOSBIOSVersion; cpu = $cpu.Name
}

# ------------------------------------------------- interface version gates
# These four numbers decide which shape every other call takes. LLT picks its
# GodMode and sensors implementation from them, and so will we.
Head 'Interface versions'
$gzVersion   = Try-Call 'LENOVO_GAMEZONE_DATA' 'GetVersion'                     -Label 'GAMEZONE GetVersion'
$hwVersion   = Try-Call 'LENOVO_GAMEZONE_DATA' 'GetHardwareInfoSupportVersion'  -Label 'HardwareInfoSupportVersion'
$smartFanSup = Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportSmartFan'              -Label 'IsSupportSmartFan (smartFanVersion)'
$lzVersion   = Try-Call 'LENOVO_OTHER_METHOD'  'Get_Support_LegionZone_Version' -Label 'LegionZone version'
$thermalSup  = Try-Call 'LENOVO_OTHER_METHOD'  'GetSupportThermalMode'          -Label 'GetSupportThermalMode'

# --------------------------------------------------------------- power mode
Head 'Power / thermal mode'
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetSmartFanMode'     -Label 'GetSmartFanMode (current profile)' | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetThermalMode'      -Label 'GetThermalMode'                    | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetSmartFanSetting'  -Label 'GetSmartFanSetting'                | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetPowerChargeMode'  -Label 'GetPowerChargeMode'                | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetBIOSOCMode'       -Label 'GetBIOSOCMode'                     | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsBIOSSupportOC'     -Label 'IsBIOSSupportOC'                   | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsACFitForOC'        -Label 'IsACFitForOC'                      | Out-Null

# --------------------------------------------------------------- capability
# CAPABILITY_DATA_00 is the plain list of what the firmware admits to; _01
# carries the ranges that a custom profile is allowed to move within, and it
# is the difference between a real TDP slider and a guess.
Head 'CAPABILITY_DATA_00 - supported feature IDs'
$cap00 = Try-Read 'LENOVO_CAPABILITY_DATA_00'

Head 'CAPABILITY_DATA_01 - ranges (id / default / min / max / step)'
$cap01 = Try-Read 'LENOVO_CAPABILITY_DATA_01'

Head 'CAPABILITY_DATA_02'
$cap02 = Try-Read 'LENOVO_CAPABILITY_DATA_02'

# ------------------------------------------------------- live feature values
# GetFeatureValue is the modern read path: temperatures, fan speeds and the
# current power limits all come through the same door, keyed by CapabilityID.
Head 'GetFeatureValue - live readings'
$featureIds = [ordered]@{
    'IGPUMode'                  = 0x00010000
    'SupportedPowerModes'       = 0x00070000
    'OverDrive'                 = 0x001A0000
    'CPUShortTermPowerLimit'    = 0x0101FF00
    'CPULongTermPowerLimit'     = 0x0102FF00
    'CPUPeakPowerLimit'         = 0x0103FF00
    'CPUTemperatureLimit'       = 0x0104FF00
    'APUsPPTPowerLimit'         = 0x0105FF00
    'CPUCrossLoadingPowerLimit' = 0x0106FF00
    'GPUPowerBoost(PPAB)'       = 0x0201FF00
    'GPUConfigurableTGP(cTGP)'  = 0x0202FF00
    'GPUTemperatureLimit'       = 0x0203FF00
    'GPUToCPUDynamicBoost'      = 0x020BFF00
    'GPUStatus'                 = 0x02070000
    'FanFullSpeed'              = 0x04020000
    'CpuCurrentFanSpeed'        = 0x04030001
    'GpuCurrentFanSpeed'        = 0x04030002
    'PchCurrentFanSpeed'        = 0x04030004
    'PchCurrentTemperature'     = 0x05010000
    'CpuCurrentTemperature'     = 0x05040000
    'GpuCurrentTemperature'     = 0x05050000
}
$featureValues = [ordered]@{}
foreach ($name in $featureIds.Keys) {
    $id = $featureIds[$name]
    $r  = Try-Call 'LENOVO_OTHER_METHOD' 'GetFeatureValue' @{ IDs = [int]$id } ('{0} (0x{1:X8})' -f $name, $id)
    if ($r) { $featureValues[$name] = $r.Value }
}
$data.featureValues = $featureValues

# --------------------------------------------------------------- temperature
# Two independent paths to the same numbers. If one of them lies - and on the
# OMEN the documented fan query returned zero forever - the other is the one
# the hardware layer should use.
Head 'Temperatures and fans - direct GAMEZONE path'
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetCPUTemp'         -Label 'GetCPUTemp'         | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetGPUTemp'         -Label 'GetGPUTemp'         | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetCpuFrequency'    -Label 'GetCpuFrequency'    | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetFanCoolingStatus' -Label 'GetFanCoolingStatus' | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportFanCooling' -Label 'IsSupportFanCooling' | Out-Null

Head 'Temperatures and fans - FAN_METHOD path'
foreach ($s in 1, 2, 3, 4, 5) {
    Try-Call 'LENOVO_FAN_METHOD' 'Fan_GetCurrentSensorTemperature' @{ SensorID = [int]$s } ("sensor $s temperature") | Out-Null
}
foreach ($f in 1, 2, 3, 4) {
    Try-Call 'LENOVO_FAN_METHOD' 'Fan_GetCurrentFanSpeed' @{ FanID = [int]$f } ("fan $f speed") | Out-Null
}
Try-Call 'LENOVO_FAN_METHOD' 'Fan_Get_FullSpeed' -Label 'Fan_Get_FullSpeed' | Out-Null

Head 'FAN_TABLE_DATA - sensor/fan pairs and their ceilings'
$fanTableData = Try-Read 'LENOVO_FAN_TABLE_DATA'

Head 'FAN_MAX_SPEED_DATA'
Try-Read 'LENOVO_FAN_MAX_SPEED_DATA' | Out-Null

# The shape of this blob decides the whole custom-curve feature: how many
# points, how many fans, and in what order they are packed.
Head 'Fan_Get_Table - the current curves, raw'
# The three pairs come straight out of FAN_TABLE_DATA above: sensor 1 drives
# fan 1, sensor 5 drives fan 2, sensor 4 drives fan 1 as a second constraint.
foreach ($pair in @(@(1, 1), @(5, 2), @(4, 1))) {
    Try-Call 'LENOVO_FAN_METHOD' 'Fan_Get_Table' `
        @{ FanID = [int]$pair[1]; SensorID = [int]$pair[0] } `
        ("Fan_Get_Table(sensor {0}, fan {1})" -f $pair[0], $pair[1]) | Out-Null
}

# What the four bits of SupportedPowerModes actually mean. Quiet, Balanced and
# Performance are the three the hardware key cycles; the fourth is the custom
# mode, and its presence is what makes a TDP slider possible at all.
Head 'Supported power modes, decoded'
$modes = $featureValues['SupportedPowerModes']
if ($modes) {
    Say ('  raw value  {0}  (0x{0:X})' -f [int]$modes)
    $names = @{ 0 = 'Quiet'; 1 = 'Balanced'; 2 = 'Performance'; 3 = 'Custom/GodMode' }
    for ($b = 0; $b -lt 20; $b++) {
        if (([int]$modes -band (1 -shl $b)) -ne 0) {
            $n = $names[$b]; if (-not $n) { $n = 'unnamed' }
            Say ('    bit {0,-2}  {1}' -f $b, $n)
        }
    }
}

# --------------------------------------------------------------- lighting
# Four-zone RGB, one-level white, or per-key Spectrum: three different
# controllers, and the answer is not derivable from the model name alone.
Head 'Lighting'
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportLightingFeature' @{ Lighting_ID = [int]0 } 'IsSupportLightingFeature(0)' | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportLightingFeature' @{ Lighting_ID = [int]1 } 'IsSupportLightingFeature(1)' | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetKeyboardLight'  -Label 'GetKeyboardLight'  | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetKeyboardfeaturelist' -Label 'GetKeyboardfeaturelist' | Out-Null
Say ''
Say '  LIGHTING_DATA rows:'
Try-Read 'LENOVO_LIGHTING_DATA' | Out-Null
Say ''
foreach ($id in 0, 1, 2, 3, 4) {
    Try-Call 'LENOVO_LIGHTING_METHOD' 'Get_Lighting_Current_Status' @{ Lighting_ID = [int]$id } ("Get_Lighting_Current_Status($id)") | Out-Null
}

# The RGB keyboards answer on HID, not WMI: vendor 0x048D, product masked
# 0xC100 / 0xC600 / 0xC900 depending on generation. Which one is present tells
# us four-zone from per-key without touching the device.
Say ''
Say '  HID keyboards under vendor 048D:'
$hid = Get-PnpDevice -Class HIDClass -ErrorAction SilentlyContinue |
       Where-Object { $_.InstanceId -match 'VID_048D' }
if ($hid) { foreach ($h in $hid) { Say ('    ' + $h.Status + '  ' + $h.InstanceId) } }
else      { Say '    none found - keyboard backlight is likely white-only' }
$data.hidKeyboards = @($hid | ForEach-Object { $_.InstanceId })

# --------------------------------------------------------------- graphics
Head 'Graphics'
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportIGPUMode'   -Label 'IsSupportIGPUMode'   | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetIGPUModeStatus'   -Label 'GetIGPUModeStatus'   | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetDGPUHWId'         -Label 'GetDGPUHWId'         | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportGpuOC'      -Label 'IsSupportGpuOC'      | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportGSync'      -Label 'IsSupportGSync'      | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetGSyncStatus'      -Label 'GetGSyncStatus'      | Out-Null
Try-Call 'LENOVO_OTHER_METHOD'  'Get_DGPU_Device_DIDVID' -Label 'Get_DGPU_Device_DIDVID' | Out-Null
Say ''
Say '  DISCRETE_DATA:'
Try-Read 'LENOVO_DISCRETE_DATA' | Out-Null

# --------------------------------------------------------------- keys, panel
# On the OMEN the Windows-key lock could only be watched. Here there is a
# documented setter, which would turn a read-only switch into a real one.
Head 'Keys'
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportDisableWinKey' -Label 'IsSupportDisableWinKey' | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetWinKeyStatus'        -Label 'GetWinKeyStatus'        | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'IsSupportDisableTP'     -Label 'IsSupportDisableTP'     | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetTPStatus'            -Label 'GetTPStatus'            | Out-Null
Try-Call 'LENOVO_GAMEZONE_DATA' 'GetMacrokeyCount'       -Label 'GetMacrokeyCount'       | Out-Null

Head 'Panel'
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Support_Status'  -Label 'Panel_Get_Support_Status'  | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Status'          -Label 'Panel_Get_Status'          | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Display_Mode'    -Label 'Panel_Get_Display_Mode'    | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Low_Latency_Mode' -Label 'Panel_Get_Low_Latency_Mode' | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_MPRT'            -Label 'Panel_Get_MPRT'            | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Gamut_Switch'    -Label 'Panel_Get_Gamut_Switch'    | Out-Null
Try-Call 'LENOVO_PANEL_METHOD' 'Panel_Get_Game_Aid_FPS'    -Label 'Panel_Get_Game_Aid_FPS'    | Out-Null
Say ''
Try-Read 'LENOVO_INTERNAL_PANEL_REFRESH_RATE_DATA' | Out-Null

# --------------------------------------------------------------- battery
Head 'Battery'
Try-Read 'Lenovo_BatteryInformation' | Out-Null

# --------------------------------------------------------------- overclocking
Head 'Overclocking data'
Try-Read 'LENOVO_CPU_OVERCLOCKING_DATA' | Out-Null
Try-Read 'LENOVO_GPU_OVERCLOCKING_DATA' | Out-Null
Try-Read 'LENOVO_MEMORY_OC_DATA'        | Out-Null

# --------------------------------------------------------------- environment
Head 'Environment'
foreach ($svc in 'LenovoVantageService', 'LenovoLegionZone', 'ImControllerService', 'LenovoFnAndFunctionKeys') {
    $s = Get-Service -Name $svc -ErrorAction SilentlyContinue
    if ($s) { Say ('  {0,-30} {1}' -f $svc, $s.Status) } else { Say ('  {0,-30} not installed' -f $svc) }
}
$nvml = Join-Path $env:WINDIR 'System32\nvml.dll'
Say ('  {0,-30} {1}' -f 'nvml.dll', $(if (Test-Path $nvml) { 'present' } else { 'missing' }))

Say ''
Say '  Survey complete.'
Say ''

Set-Content -Path $report -Value ($lines -join "`r`n") -Encoding utf8

$data.report = $report
$data | ConvertTo-Json -Depth 6 | Set-Content -Path $json -Encoding utf8

Write-Host ('  written: ' + $report) -ForegroundColor Green
Write-Host ('  written: ' + $json)   -ForegroundColor Green

# lighting.ps1 - builds and runs the keyboard lighting tool, elevated.
#
#   .\tools\lighting.ps1                     report only, changes nothing
#   .\tools\lighting.ps1 -Profile 2          select Spectrum profile 2
#   .\tools\lighting.ps1 -Sweep              step through all six, then restore
#   .\tools\lighting.ps1 -Brightness 2       BIOS backlight: 0 off, 1 dim, 2 bright

param([int]$Profile = 0, [switch]$Sweep, [int]$Brightness = -1, [switch]$Debug2, [switch]$Profiles,
      [int]$Effect = -1, [int]$Into = 0, [int]$Speed = 2, [int]$Direction = 4, [string]$Colour = '')

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe  = Join-Path $root 'dist\lighting.exe'

New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
& $csc @('/nologo', '/target:exe', '/optimize+', "/out:$exe",
         '/reference:System.dll', '/reference:System.Management.dll',
         '/reference:System.Core.dll',
         (Join-Path $root 'src\Hardware.cs'),
         (Join-Path $root 'src\SpectrumKeyboard.cs'),
         (Join-Path $root 'tools\lighting.cs'))
if ($LASTEXITCODE -ne 0) { Write-Host 'BUILD FAILED' -ForegroundColor Red; exit 1 }

$arguments = @()
if ($Effect -ge 0 -and $Into -gt 0) {
    $arguments += 'effect'; $arguments += "$Into"; $arguments += "$Effect"
    $arguments += "$Speed"; $arguments += "$Direction"
    if ($Colour) { $arguments += $Colour }
}
elseif ($Debug2) { $arguments += 'debug' }
elseif ($Profiles) { $arguments += 'profiles' }
elseif ($Sweep) { $arguments += 'sweep' }
elseif ($Brightness -ge 0) { $arguments += 'brightness'; $arguments += "$Brightness" }
elseif ($Profile -gt 0) { $arguments += "$Profile" }
& $exe $arguments

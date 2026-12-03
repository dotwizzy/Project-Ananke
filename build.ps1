# build.ps1 - compiles Project Ananke and prepares the folder to install.
#
# No SDK required: it uses the C# compiler Windows already has inside it
# (.NET Framework 4.0). That is why the project has nothing to download and
# why the finished executable fits in about 150 KB.
#
# Output: dist\Ananke\ - executable, resources and installer, ready to copy
# wherever it is wanted. The program looks for its resources next to itself.
#
# If Ananke is running this has to be launched elevated: the process runs with
# high privileges and otherwise the executable cannot be overwritten.

param([switch]$Run, [switch]$SelfTest)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist\Ananke'
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) { Write-Host "Compiler missing: $csc" -ForegroundColor Red; exit 1 }

# Closing the process is not enough: Windows releases the executable's file a
# moment later and csc would fail with "in use by another process". Wait until
# the file is genuinely writable.
$exe = Join-Path $dist 'Ananke.exe'
Get-Process Ananke -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue
for ($i = 0; $i -lt 20; $i++) {
    if (-not (Get-Process Ananke -EA SilentlyContinue)) {
        if (-not (Test-Path $exe)) { break }
        try { $f = [IO.File]::Open($exe, 'Open', 'Write'); $f.Close(); break } catch { }
    }
    Start-Sleep -Milliseconds 400
}

# The folder is rebuilt from scratch every time: without that, files from an
# earlier version stayed inside and were even embedded into the installer.
if (Test-Path $dist) { try { Remove-Item $dist -Recurse -Force } catch { } }
New-Item -ItemType Directory -Force (Join-Path $dist 'resources\icons') | Out-Null

# The order of the sources does not matter to csc, but keeping it stable makes
# the error messages readable.
$sources = 'Version', 'Resources', 'Startup', 'Hardware', 'Radeon', 'PowerMeter', 'SystemTools', 'FnKeys', 'Automation', 'ThermalGuard', 'SystemTheme', 'Theme',
           'Controls', 'Pixel', 'HudOverlay', 'FanCurveEditor', 'SpectrumKeyboard', 'LightingLibrary', 'EffectGrid', 'RadeonPage', 'ColorTools', 'SoundTools', 'ColorSoundPage', 'AboutWindow',
           'Tray', 'MainWindow', 'Program' |
           ForEach-Object { Join-Path $root "src\$_.cs" }

# The arguments are built as an array: written inline, PowerShell does not
# join the result of (Join-Path ...) to the word /win32icon: and csc ended up
# with an empty option and no sources.
$icon = Join-Path $root 'resources\ananke.ico'
$arguments = @('/nologo', '/target:winexe', '/optimize+', "/out:$exe", "/win32icon:$icon",
               '/reference:System.dll', '/reference:System.Drawing.dll',
               '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll',
               '/reference:System.Core.dll', '/reference:System.ServiceProcess.dll',
               '/reference:System.IO.Compression.dll') + $sources
& $csc $arguments
if ($LASTEXITCODE -ne 0) { Write-Host 'BUILD FAILED' -ForegroundColor Red; exit 1 }

# The hardware self test: same layer, no window. It prints every reading in
# one place, which is where a wrong one is obvious and in the window it is
# invisible.
if ($SelfTest) {
    $test = Join-Path $root 'dist\selftest.exe'
    & $csc @('/nologo', '/target:exe', '/optimize+', "/out:$test",
             '/reference:System.dll', '/reference:System.Management.dll',
             '/reference:System.Core.dll',
             (Join-Path $root 'src\Hardware.cs'), (Join-Path $root 'tools\selftest.cs'))
    if ($LASTEXITCODE -ne 0) { Write-Host 'SELF TEST BUILD FAILED' -ForegroundColor Red; exit 1 }
    Write-Host "  self test: $test"
}

# Only the resources the code actually loads.
foreach ($f in 'ananke.ico', 'logo.png', 'gpu-amd.png', 'gpu-nvidia.png') {
    Copy-Item (Join-Path $root "resources\$f") (Join-Path $dist 'resources') -Force
}
foreach ($f in 'performance.png', 'keyboard.png', 'gpu.png') {
    Copy-Item (Join-Path $root "resources\icons\$f") (Join-Path $dist 'resources\icons') -Force
}
Copy-Item (Join-Path $root 'README.md') $dist -Force -EA SilentlyContinue

# --------------------------------------------------------------- installer
# Setup.exe carries the whole contents of dist\Ananke inside it as embedded
# resources: whoever receives it has one file and cannot hand over half of it.
# The resource name is the relative path, so the unpacker knows where each
# thing goes without a list written somewhere else.
$resources = @()
foreach ($f in Get-ChildItem $dist -Recurse -File) {
    $relative = $f.FullName.Substring($dist.Length + 1).Replace('\', '/')
    $resources += "/resource:$($f.FullName),payload/$relative"
}

# The header logo stands apart, outside the payload: it belongs to the
# installer, not to the installed program.
$resources += "/resource:$(Join-Path $root 'resources\logo.png'),logo.png"
$setup = Join-Path $root 'dist\Ananke-Setup.exe'
$setupArguments = @('/nologo', '/target:winexe', '/optimize+', "/out:$setup",
                    "/win32icon:$icon", "/win32manifest:$(Join-Path $root 'installer\setup.manifest')",
                    '/reference:System.dll', '/reference:System.Drawing.dll',
                    '/reference:System.Windows.Forms.dll', '/reference:System.Core.dll') +
                  $resources +
                  @((Join-Path $root 'src\Version.cs'), (Join-Path $root 'src\Theme.cs'), (Join-Path $root 'src\SystemTheme.cs'),
                    (Join-Path $root 'src\Controls.cs'), (Join-Path $root 'src\Pixel.cs'), (Join-Path $root 'installer\Work.cs'),
                    (Join-Path $root 'installer\Setup.cs'))
& $csc $setupArguments
if ($LASTEXITCODE -ne 0) { Write-Host 'INSTALLER BUILD FAILED' -ForegroundColor Red; exit 1 }

$version = (Get-Item $exe).VersionInfo.FileVersion
$kb = (Get-ChildItem $dist -Recurse -File | Measure-Object Length -Sum).Sum / 1KB
Write-Host ''
Write-Host ("  Project Ananke {0} ready in {1}" -f $version, $dist) -ForegroundColor Green
Write-Host ("  {0:N0} KB the folder" -f $kb)
Write-Host ("  {0:N0} KB the installer: {1}" -f ((Get-Item $setup).Length / 1KB), $setup)

if ($Run) {
    # Started directly rather than through the task: if autostart is off the
    # task is disabled and `schtasks /run` would fail. This script already
    # runs elevated, so the child inherits the privileges.
    Start-Process -FilePath $exe -ArgumentList '/tray' -WorkingDirectory $dist
    Start-Sleep -Seconds 5
    $p = Get-Process Ananke -EA SilentlyContinue
    if ($p) { Write-Host ("  running, PID {0}, {1:N0} MB" -f $p.Id, ($p.WorkingSet64 / 1MB)) }
    else    { Write-Host '  it did NOT start' -ForegroundColor Yellow }
}

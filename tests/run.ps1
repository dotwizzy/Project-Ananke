# Fast tests for code that does not need a Legion or elevated privileges.

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path $env:TEMP 'ananke-tests.exe'

if (-not (Test-Path $csc)) { throw "Compiler missing: $csc" }

& $csc @('/nologo', '/target:exe', '/warn:4', "/out:$output",
         '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.ServiceProcess.dll',
         '/reference:System.Management.dll', '/reference:System.Drawing.dll',
         '/reference:System.Windows.Forms.dll',
         (Join-Path $root 'src\Theme.cs'),
         (Join-Path $root 'src\Pixel.cs'),
         (Join-Path $root 'src\Hardware.cs'),
         (Join-Path $root 'src\Radeon.cs'),
         (Join-Path $root 'src\SpectrumKeyboard.cs'),
         (Join-Path $root 'src\LightingLibrary.cs'),
         (Join-Path $root 'src\ThermalGuard.cs'),
         (Join-Path $root 'src\PowerMeter.cs'),
         (Join-Path $root 'src\SystemTools.cs'),
         (Join-Path $root 'src\FnKeys.cs'),
         (Join-Path $root 'src\Automation.cs'),
         (Join-Path $root 'tests\Tests.cs'))
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }

& $output
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

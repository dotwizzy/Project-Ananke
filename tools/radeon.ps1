# radeon.ps1 - builds and runs the Radeon settings tool.
#
# Without switches it only reads. -Write changes every supported setting,
# reads it back and restores it; -Display adds the settings that change the
# display mode, which blank the screen for a moment. Read tools\radeon.cs
# before writing: every step is listed there, in order.
#
# No elevation needed: ADLX answers a normal user.

param([switch]$Write, [switch]$Display)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe  = Join-Path $root 'dist\radeon.exe'

New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
& $csc @('/nologo', '/target:exe', '/optimize+', "/out:$exe",
         '/reference:System.dll', '/reference:System.Core.dll',
         (Join-Path $root 'src\Radeon.cs'), (Join-Path $root 'tools\radeon.cs'))
if ($LASTEXITCODE -ne 0) { Write-Host 'BUILD FAILED' -ForegroundColor Red; exit 1 }

$arguments = @()
if ($Write) { $arguments += '--write' }
if ($Display) { $arguments += '--display' }
& $exe $arguments

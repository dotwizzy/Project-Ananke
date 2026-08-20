# verify.ps1 - builds and runs the write verification, elevated.
#
# It changes real settings and puts them back. Read tools\verify.cs before
# running it: every step is listed there, in order.

param([switch]$NoFans)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe  = Join-Path $root 'dist\verify.exe'

New-Item -ItemType Directory -Force (Join-Path $root 'dist') | Out-Null
& $csc @('/nologo', '/target:exe', '/optimize+', "/out:$exe",
         '/reference:System.dll', '/reference:System.Management.dll',
         '/reference:System.Core.dll',
         (Join-Path $root 'src\Hardware.cs'), (Join-Path $root 'tools\verify.cs'))
if ($LASTEXITCODE -ne 0) { Write-Host 'BUILD FAILED' -ForegroundColor Red; exit 1 }

$arguments = @()
if ($NoFans) { $arguments += '--no-fans' }
& $exe $arguments

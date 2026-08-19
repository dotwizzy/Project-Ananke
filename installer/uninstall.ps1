# uninstall.ps1 - removes Project Ananke from this machine.
#
# It does not delete the folder: you throw that away yourself, so a reinstall
# needs no download. It removes the scheduled task, closes the process and,
# if you say so, takes the preferences with it.

$ErrorActionPreference = 'Continue'
$task = 'ProjectAnanke'

Get-Process Ananke -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue
Unregister-ScheduledTask -TaskName $task -Confirm:$false -EA SilentlyContinue

Write-Host ''
Write-Host '  Task removed, process closed.' -ForegroundColor Green

$data = Join-Path $env:LOCALAPPDATA 'ananke'
if (Test-Path $data) {
    Write-Host ''
    Write-Host "  Preferences live in $data"
    $r = Read-Host '  Remove them too? (y/N)'
    if ($r -eq 'y' -or $r -eq 'Y') {
        Remove-Item $data -Recurse -Force -EA SilentlyContinue
        Write-Host '  Preferences removed.' -ForegroundColor Green
    }
}

# Hardware settings are NOT touched: performance profile, keyboard colours and
# graphics mode live in the BIOS, not in this folder. Resetting them would be
# a surprise, not a cleanup.
Write-Host ''
Write-Host '  Profile and keyboard colours stay as they are: they live in the BIOS.'
Write-Host '  You can delete this folder whenever you like.'
Write-Host ''
Write-Host '  Press any key to close.'
$null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown')

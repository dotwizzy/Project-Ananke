# install.ps1 - registers Project Ananke on this machine.
#
# Don't run this directly: use INSTALL.cmd, which asks for elevation once.
# Administrator rights are needed to create the scheduled task with highest
# privileges: the HP BIOS WMI interface (hpqBIntM) is not even visible to a
# normal user, so every read would come back empty.
#
# The task is how the app gets those privileges WITHOUT a UAC prompt on every
# start - the same route the OEM software takes.

$ErrorActionPreference = 'Stop'

$folder = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe    = Join-Path $folder 'Ananke.exe'
$task   = 'ProjectAnanke'

if (-not (Test-Path $exe)) { Write-Host "Missing $exe" -ForegroundColor Red; exit 1 }

# The installer runs as administrator, but the task must run as the user who
# logs in: that's the desktop session where the window has to appear, and
# those are the settings (theme, accent colour) the app reads.
$user = "$env:USERDOMAIN\$env:USERNAME"

Get-Process Ananke -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue
Unregister-ScheduledTask -TaskName $task -Confirm:$false -EA SilentlyContinue

# /vassoio ("to tray"): at logon it starts with no window. Hotkeys and the
# quick panel stay alive, and it costs about 20 MB while idle.
$action  = New-ScheduledTaskAction -Execute $exe -Argument '/vassoio' -WorkingDirectory $folder
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $user
$who     = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive -RunLevel Highest
# No time limit and no stopping on battery: this is a resident tool, not a job
# that finishes. With the defaults Windows would kill it after three days and
# would not even start it while unplugged.
$options = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
                                        -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew `
                                        -StartWhenAvailable

Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Principal $who `
                       -Settings $options -Description 'Project Ananke - native control for HP OMEN laptops' | Out-Null

schtasks /run /tn $task | Out-Null
Start-Sleep -Seconds 4
$p = Get-Process Ananke -EA SilentlyContinue

Write-Host ''
Write-Host '  Project Ananke installed' -ForegroundColor Green
Write-Host "  folder:  $folder"
if ($p) { Write-Host ("  running, PID {0}, {1:N0} MB" -f $p.Id, ($p.WorkingSet64 / 1MB)) }
else    { Write-Host '  it did NOT start: check the Event Viewer' -ForegroundColor Yellow }
Write-Host ''
Write-Host '  Performance key (Fn+F1):  quick panel; press again to cycle profiles'
Write-Host '  OMEN key (Fn+F2):         full window, press again to hide it'
Write-Host '  Fallback shortcuts:       Ctrl+Alt+F1 and Ctrl+Alt+F2'
Write-Host ''
Write-Host '  Autostart can be turned off any time from the tray menu.'
Write-Host ''
Write-Host '  Press any key to close.'
$null = $Host.UI.RawUI.ReadKey('NoEcho,IncludeKeyDown')

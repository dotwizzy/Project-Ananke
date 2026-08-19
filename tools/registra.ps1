$exe='C:\ProgettoWin11Clawdio\Ananke\src\Ananke.exe'
$t='ProjectAnanke'
Unregister-ScheduledTask -TaskName $t -Confirm:$false -EA SilentlyContinue
$a=New-ScheduledTaskAction -Execute $exe -Argument '/vassoio' -WorkingDirectory (Split-Path $exe)
$pr=New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Highest
$s=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $t -Action $a -Principal $pr -Settings $s -Description 'Project Ananke, elevato senza UAC' | Out-Null
schtasks /run /tn $t | Out-Null
Start-Sleep -Seconds 5
Get-Process Ananke -EA SilentlyContinue | Select-Object Id,@{n='MB';e={[math]::Round($_.WorkingSet64/1MB)}} | Format-Table -AutoSize

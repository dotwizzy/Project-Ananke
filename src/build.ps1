# Chiude, ricompila e riavvia Project Ananke.
# Elevato: il processo gira con privilegi alti e da utente normale non si
# riesce a chiuderlo, quindi nemmeno a sovrascrivere l eseguibile.
$ErrorActionPreference = 'Continue'
$d   = 'C:\ProgettoWin11Clawdio\Ananke\src'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

# Chiudere il processo non basta: Windows rilascia il file dell eseguibile
# con qualche istante di ritardo e csc falliva con "file utilizzato da un
# altro processo". Si aspetta finche il file e davvero scrivibile.
Get-Process Ananke -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue
for ($i = 0; $i -lt 20; $i++) {
    if (-not (Get-Process Ananke -EA SilentlyContinue)) {
        try { $f = [IO.File]::Open("$d\Ananke.exe", 'Open', 'Write'); $f.Close(); break } catch { }
    }
    Start-Sleep -Milliseconds 400
}

& $csc /nologo /target:winexe /optimize+ /out:"$d\Ananke.exe" `
      /win32icon:'C:\ProgettoWin11Clawdio\Ananke\src\resources\ananke.ico' `
      /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
      /reference:System.Management.dll /reference:System.Core.dll `
      "$d\Avvio.cs" "$d\Versione.cs" "$d\Risorse.cs" "$d\Hardware.cs" "$d\TemaSistema.cs" "$d\Tema.cs" "$d\Anello.cs" "$d\Vassoio.cs" "$d\Finestra.cs" "$d\Programma.cs"
if ($LASTEXITCODE -ne 0) { Write-Host "COMPILAZIONE FALLITA"; exit 1 }
Write-Host ("OK  {0:N0} KB" -f ((Get-Item "$d\Ananke.exe").Length / 1KB))

# Avvio diretto, non tramite il task: se l'utente ha spento l'avvio automatico
# il task risulta disabilitato e `schtasks /run` fallisce senza spiegazioni
# ("NON PARTITO" anche con la compilazione riuscita). Questo script gira gia
# elevato, quindi il processo figlio eredita i privilegi che servono.
Start-Process -FilePath "$d\Ananke.exe" -ArgumentList '/vassoio' -WorkingDirectory $d
Start-Sleep -Seconds 5
$p = Get-Process Ananke -EA SilentlyContinue
if ($p) { Write-Host ("VIVO  PID {0}  {1:N0} MB" -f $p.Id, ($p.WorkingSet64/1MB)) } else { Write-Host "NON PARTITO" }




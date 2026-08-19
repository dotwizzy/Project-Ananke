# build.ps1 - compila Project Ananke e prepara la cartella da installare.
#
# Non serve nessun SDK: si usa il compilatore C# che Windows ha gia dentro
# (.NET Framework 4.0). Percio il progetto non ha dipendenze da scaricare e
# l'eseguibile finito sta in 150 KB.
#
# Uscita: dist\Ananke\ - eseguibile, risorse e installer, pronta da copiare
# dove si vuole. L'app cerca le risorse accanto a se stessa.
#
# Se Ananke e in esecuzione va lanciato elevato: il processo gira con
# privilegi alti e altrimenti non si riesce a sovrascrivere l'eseguibile.

param([switch]$Avvia)

$ErrorActionPreference = 'Stop'
$radice = $PSScriptRoot
$dist   = Join-Path $radice 'dist\Ananke'
$csc    = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) { Write-Host "Manca il compilatore: $csc" -ForegroundColor Red; exit 1 }

# Chiudere il processo non basta: Windows rilascia il file dell'eseguibile con
# qualche istante di ritardo e csc fallirebbe con "file utilizzato da un altro
# processo". Si aspetta finche il file e davvero scrivibile.
$exe = Join-Path $dist 'Ananke.exe'
Get-Process Ananke -EA SilentlyContinue | Stop-Process -Force -EA SilentlyContinue
for ($i = 0; $i -lt 20; $i++) {
    if (-not (Get-Process Ananke -EA SilentlyContinue)) {
        if (-not (Test-Path $exe)) { break }
        try { $f = [IO.File]::Open($exe, 'Open', 'Write'); $f.Close(); break } catch { }
    }
    Start-Sleep -Milliseconds 400
}

New-Item -ItemType Directory -Force (Join-Path $dist 'resources\icons') | Out-Null

# L'ordine dei sorgenti non conta per csc, ma tenerlo stabile rende leggibili
# i messaggi di errore.
$sorgenti = 'Versione', 'Risorse', 'Avvio', 'Hardware', 'TemaSistema', 'Tema',
            'Anello', 'Vassoio', 'Finestra', 'Programma' |
            ForEach-Object { Join-Path $radice "src\$_.cs" }

# Gli argomenti si costruiscono come array: scritti in riga, PowerShell non
# attacca il risultato di (Join-Path ...) alla parola /win32icon: e csc si
# ritrovava l'opzione vuota e nessun sorgente.
$icona = Join-Path $radice 'resources\ananke.ico'
$argomenti = @('/nologo', '/target:winexe', '/optimize+', "/out:$exe", "/win32icon:$icona",
               '/reference:System.dll', '/reference:System.Drawing.dll',
               '/reference:System.Windows.Forms.dll', '/reference:System.Management.dll',
               '/reference:System.Core.dll') + $sorgenti
& $csc $argomenti
if ($LASTEXITCODE -ne 0) { Write-Host 'COMPILAZIONE FALLITA' -ForegroundColor Red; exit 1 }

# Solo le risorse che il codice carica davvero.
foreach ($f in 'ananke.ico', 'omenlogo.png', 'gpu-amd.png', 'gpu-nvidia.png') {
    Copy-Item (Join-Path $radice "resources\$f") (Join-Path $dist 'resources') -Force
}
foreach ($f in 'performance.png', 'keyboard.png', 'gpu.png') {
    Copy-Item (Join-Path $radice "resources\icons\$f") (Join-Path $dist 'resources\icons') -Force
}
Copy-Item (Join-Path $radice 'installer\*') $dist -Force
Copy-Item (Join-Path $radice 'README.md') $dist -Force -EA SilentlyContinue

$v = (Get-Item $exe).VersionInfo.FileVersion
$kb = (Get-ChildItem $dist -Recurse -File | Measure-Object Length -Sum).Sum / 1KB
Write-Host ''
Write-Host ("  Project Ananke {0} pronto in {1}" -f $v, $dist) -ForegroundColor Green
Write-Host ("  {0:N0} KB in tutto" -f $kb)

if ($Avvia) {
    # Avvio diretto e non tramite il task: se l'utente ha spento l'avvio
    # automatico il task risulta disabilitato e `schtasks /run` fallirebbe.
    # Questo script gira gia elevato, quindi il figlio eredita i privilegi.
    Start-Process -FilePath $exe -ArgumentList '/vassoio' -WorkingDirectory $dist
    Start-Sleep -Seconds 5
    $p = Get-Process Ananke -EA SilentlyContinue
    if ($p) { Write-Host ("  in esecuzione, PID {0}, {1:N0} MB" -f $p.Id, ($p.WorkingSet64 / 1MB)) }
    else    { Write-Host '  NON e partito' -ForegroundColor Yellow }
}

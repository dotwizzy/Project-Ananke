# scatto.ps1 - fotografa la finestra di Project Ananke.
#
# Perche esiste: l app gira elevata, e da un processo normale Windows (UIPI)
# vieta sia di portarla davanti sia di mandarle tasti, quindi non c e modo di
# cambiare pagina per guardarla. Questo script lo lancia il worker elevato.
#
# La pagina si sceglie con Ctrl+1/2/3, che l app gestisce da se: cliccare le
# icone a coordinate indovinate sarebbe fragile a ogni cambio di scala.
param([ValidateRange(0, 5)][int]$Pagina = 0)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Vetro {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Riq r);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr dopo, int x, int y, int cx, int cy, uint flag);
  public struct Riq { public int L, T, R, B; }
}
"@

# Senza questa riga il processo e DPI-unaware: le coordinate tornano in pixel
# logici e la cattura prende solo il quadrante in alto a sinistra.
[void][Vetro]::SetProcessDPIAware()

# Le pagine 3 e 4 non fotografano la finestra ma TUTTO lo schermo, dopo aver
# premuto davvero la scorciatoia: servono a verificare che il tasto globale
# sia registrato e che la notifica compaia. L'input sintetico deve partire da
# un processo elevato come l'app, o UIPI lo scarta.
if ($Pagina -eq 3 -or $Pagina -eq 4) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Tasti {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flag, IntPtr extra);
}
"@
    $vk = if ($Pagina -eq 3) { 0x71 } else { 0x70 }        # F2 = GUI intera, F1 = pannellino/ciclo
    $colpi = if ($Pagina -eq 4) { 2 } else { 1 }            # due colpi: apre e poi cicla
    for ($n = 1; $n -le $colpi; $n++) {
    [Tasti]::keybd_event(0x11, 0, 0, [IntPtr]::Zero)       # Ctrl giu
    [Tasti]::keybd_event(0x12, 0, 0, [IntPtr]::Zero)       # Alt giu
    [Tasti]::keybd_event($vk, 0, 0, [IntPtr]::Zero)
    [Tasti]::keybd_event($vk, 0, 2, [IntPtr]::Zero)
    [Tasti]::keybd_event(0x12, 0, 2, [IntPtr]::Zero)
    [Tasti]::keybd_event(0x11, 0, 2, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 1200
    }
    Start-Sleep -Milliseconds 1500
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $fuori = Join-Path $env:LOCALAPPDATA "omenctl\scatto-$Pagina.png"
    $bmp.Save($fuori, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    $p = Get-Process Ananke -EA SilentlyContinue
    Write-Output ("$fuori  {0}x{1}  RAM {2:N0} MB" -f $b.Width, $b.Height, ($p.WorkingSet64 / 1MB))
    exit 0
}

$p = Get-Process Ananke -EA SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'Ananke non e in esecuzione'; exit 1 }
# Adesso l app parte nascosta nel vassoio: se non c e finestra la si fa aprire
# con la sua stessa scorciatoia, che e l unico modo dall esterno.
# Non basta che ci sia UNA finestra: quando l'app e nel vassoio,
# MainWindowHandle finisce per puntare a una finestra di servizio (un
# tooltip), e si fotografava quella. Si pretende il titolo giusto.
if ($p.MainWindowHandle -eq [IntPtr]::Zero -or $p.MainWindowTitle -ne 'Project Ananke') {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Tasti2 {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flag, IntPtr extra);
}
"@
    [Tasti2]::keybd_event(0x11, 0, 0, [IntPtr]::Zero)
    [Tasti2]::keybd_event(0x12, 0, 0, [IntPtr]::Zero)
    [Tasti2]::keybd_event(0x71, 0, 0, [IntPtr]::Zero)
    [Tasti2]::keybd_event(0x71, 0, 2, [IntPtr]::Zero)
    [Tasti2]::keybd_event(0x12, 0, 2, [IntPtr]::Zero)
    [Tasti2]::keybd_event(0x11, 0, 2, [IntPtr]::Zero)
    Start-Sleep -Milliseconds 2500
    $p = Get-Process Ananke -EA SilentlyContinue | Where-Object { $_.MainWindowTitle -eq 'Project Ananke' } | Select-Object -First 1
    if (-not $p) { Write-Output 'la finestra non si e aperta'; exit 1 }
}
$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { Write-Output 'finestra non trovata'; exit 1 }

# Pagina 5: la finestra al minimo consentito, per controllare che a quella
# misura non venga tagliato niente. Si chiede una dimensione assurda: ci
# pensa MinimumSize a fermarla dove deve.
if ($Pagina -eq 5) {
    [void][Vetro]::ShowWindow($h, 9)      # SW_RESTORE: dal massimizzato non si ridimensiona
    Start-Sleep -Milliseconds 400
    [void][Vetro]::SetWindowPos($h, [IntPtr]::Zero, 60, 60, 200, 200, 0x0004)
    Start-Sleep -Milliseconds 2500
}
if ($Pagina -ne 5) { [void][Vetro]::ShowWindow($h, 3) }   # SW_MAXIMIZE: con SW_RESTORE la finestra usciva dal massimizzato
[void][Vetro]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 700
# Non SendKeys: quello va alla finestra con il fuoco, e un task pianificato
# non riesce a portare davanti la nostra. PostMessage consegna il tasto
# direttamente alla coda della finestra, fuoco o non fuoco.
# Per la prova al minimo si torna comunque alla prima pagina: serve anche a
# forzare un ridisegno dopo il ridimensionamento.
$tasto = if ($Pagina -eq 5) { [IntPtr]0x31 } else { [IntPtr](0x31 + $Pagina) }
[void][Vetro]::PostMessage($h, 0x100, $tasto, [IntPtr]0)   # WM_KEYDOWN
[void][Vetro]::PostMessage($h, 0x101, $tasto, [IntPtr]0)   # WM_KEYUP
Start-Sleep -Milliseconds 6000            # la prima lettura di fondo puo metterci: la CLI Ryzen arriva a 5 s

$r = New-Object Vetro+Riq
[void][Vetro]::GetWindowRect($h, [ref]$r)
$w = $r.R - $r.L; $a = $r.B - $r.T
if ($w -le 0 -or $a -le 0) { Write-Output 'rettangolo non valido'; exit 1 }

$bmp = New-Object System.Drawing.Bitmap $w, $a
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
$fuori = Join-Path $env:LOCALAPPDATA "omenctl\scatto-$Pagina.png"
$bmp.Save($fuori, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output "$fuori  ${w}x${a}"

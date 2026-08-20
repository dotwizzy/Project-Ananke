# screenshot.ps1 - photographs the Project Ananke window.
#
# Why it exists: the program runs elevated, and from a normal process Windows
# (UIPI) forbids both bringing it to the front and sending it keys, so there
# would be no way to change page in order to look at it. This script is
# launched elevated too.
#
# The page is chosen with 1/2/3/4, which the program handles itself: clicking
# the sidebar icons at guessed coordinates would break at every scale.

param([ValidateRange(0, 6)][int]$Page = 0)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Glass {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flag, IntPtr extra);
  public struct Rect { public int L, T, R, B; }
}
"@

# Without this line the process is DPI-unaware: the coordinates come back in
# logical pixels and the capture takes only the top left quadrant.
[void][Glass]::SetProcessDPIAware()

$out = Join-Path $env:LOCALAPPDATA 'ananke'
New-Item -ItemType Directory -Force $out | Out-Null

function Shortcut([byte]$vk, [int]$times) {
    for ($n = 1; $n -le $times; $n++) {
        [Glass]::keybd_event(0x11, 0, 0, [IntPtr]::Zero)   # Ctrl down
        [Glass]::keybd_event(0x12, 0, 0, [IntPtr]::Zero)   # Alt down
        [Glass]::keybd_event($vk, 0, 0, [IntPtr]::Zero)
        [Glass]::keybd_event($vk, 0, 2, [IntPtr]::Zero)
        [Glass]::keybd_event(0x12, 0, 2, [IntPtr]::Zero)
        [Glass]::keybd_event(0x11, 0, 2, [IntPtr]::Zero)
        Start-Sleep -Milliseconds 1200
    }
}

# Pages 5 and 6 do not photograph the window but the WHOLE screen, after
# genuinely pressing the shortcut: they check that the global hotkey is
# registered and that the quick panel appears. Synthetic input has to come
# from a process as elevated as the program, or UIPI discards it.
if ($Page -eq 5 -or $Page -eq 6) {
    $vk = if ($Page -eq 5) { 0x71 } else { 0x70 }   # F2 = whole window, F1 = quick panel / cycle
    Shortcut $vk $(if ($Page -eq 6) { 2 } else { 1 })
    Start-Sleep -Milliseconds 1500
    $b = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Left, $b.Top, 0, 0, $bmp.Size)
    $file = Join-Path $out "shot-$Page.png"
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    $p = Get-Process Ananke -EA SilentlyContinue
    Write-Output ("$file  {0}x{1}  RAM {2:N0} MB" -f $b.Width, $b.Height, ($p.WorkingSet64 / 1MB))
    exit 0
}

$p = Get-Process Ananke -EA SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'Ananke is not running'; exit 1 }

# The program starts hidden in the tray: with no window it is opened with its
# own shortcut, which is the only way from outside.
# One window is not enough to go on: while the program sits in the tray,
# MainWindowHandle ends up pointing at a service window (a tooltip), and that
# was what got photographed. The right title is demanded.
if ($p.MainWindowHandle -eq [IntPtr]::Zero -or $p.MainWindowTitle -ne 'Project Ananke') {
    Shortcut 0x71 1
    Start-Sleep -Milliseconds 2000
    $p = Get-Process Ananke -EA SilentlyContinue |
         Where-Object { $_.MainWindowTitle -eq 'Project Ananke' } | Select-Object -First 1
    if (-not $p) { Write-Output 'the window did not open'; exit 1 }
}
$h = $p.MainWindowHandle
if ($h -eq [IntPtr]::Zero) { Write-Output 'window not found'; exit 1 }

# Page 4 (the fifth slot) is the window at its smallest allowed size, to check
# that nothing is clipped there. An absurd size is asked for: MinimumSize
# stops it where it should.
if ($Page -eq 4) {
    [void][Glass]::ShowWindow($h, 9)      # SW_RESTORE: a maximised window cannot be resized
    Start-Sleep -Milliseconds 400
    [void][Glass]::SetWindowPos($h, [IntPtr]::Zero, 60, 60, 200, 200, 0x0004)
    Start-Sleep -Milliseconds 2000
}
else { [void][Glass]::ShowWindow($h, 3) } # SW_MAXIMIZE

[void][Glass]::SetForegroundWindow($h)
Start-Sleep -Milliseconds 700
# Not SendKeys: that goes to whichever window has focus, and a scheduled task
# cannot bring ours forward. PostMessage delivers the key straight to the
# window's queue, focus or no focus.
$key = if ($Page -eq 4) { [IntPtr]0x31 } else { [IntPtr](0x31 + $Page) }
[void][Glass]::PostMessage($h, 0x100, $key, [IntPtr]0)   # WM_KEYDOWN
[void][Glass]::PostMessage($h, 0x101, $key, [IntPtr]0)   # WM_KEYUP
Start-Sleep -Milliseconds 3000

$r = New-Object Glass+Rect
[void][Glass]::GetWindowRect($h, [ref]$r)
$w = $r.R - $r.L; $height = $r.B - $r.T
if ($w -le 0 -or $height -le 0) { Write-Output 'invalid rectangle'; exit 1 }

$bmp = New-Object System.Drawing.Bitmap $w, $height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
$file = Join-Path $out "shot-$Page.png"
$bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
$g.Dispose(); $bmp.Dispose()
Write-Output "$file  ${w}x${height}  RAM $([math]::Round($p.WorkingSet64/1MB)) MB"

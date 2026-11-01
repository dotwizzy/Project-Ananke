$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    'src\Version.cs', 'src\Resources.cs', 'src\Startup.cs', 'src\Hardware.cs', 'src\Radeon.cs',
    'src\PowerMeter.cs', 'src\SystemTools.cs', 'src\FnKeys.cs', 'src\Automation.cs',
    'src\ThermalGuard.cs', 'src\SystemTheme.cs', 'src\Theme.cs', 'src\Controls.cs',
    'src\Pixel.cs', 'src\HudOverlay.cs', 'src\FanCurveEditor.cs', 'src\SpectrumKeyboard.cs',
    'src\LightingLibrary.cs', 'src\EffectGrid.cs', 'src\RadeonPage.cs', 'src\AboutWindow.cs', 'src\Tray.cs', 'src\MainWindow.cs',
    'tools\preview.cs'
)
$output = Join-Path $env:TEMP 'ananke-preview.exe'
& $csc /nologo /target:exe /out:$output /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll /reference:System.Core.dll /reference:System.ServiceProcess.dll $sources
if ($LASTEXITCODE -eq 0) {
    & $output /all-snapshots
    Write-Host "All Snapshots generated: $(Test-Path dist\test_page0.png)"
}

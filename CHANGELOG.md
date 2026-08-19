# Changelog

## 1.0.0 — 19 August 2026

First working release.

**Control**
- Performance profiles (Quiet / Balanced / Performance) through the HP BIOS
  WMI interface
- Fan modes: automatic, performance, maximum
- Four-zone keyboard RGB, read back from the BIOS rather than remembered in a
  file, applied per zone or to all zones
- Backlight on/off
- Hybrid / discrete graphics switching
- Windows-key lock state, followed through BIOS events

**Readings**
- CPU and GPU load, temperature and clock, memory, storage, battery
- Both fan speeds in RPM

**Interface**
- Native window that follows the Windows theme, light or dark, and the accent
  colour, live
- Quick panel on the laptop's performance key; the OMEN key opens and hides
  the full window
- Tray icon with profile switching and an autostart toggle
- Scales with DPI and never clips its content

**Footprint**
- One 153 KB executable, about 20 MB of RAM while idle
- No service, no kernel driver, no runtime to install
- Nothing is polled while the window is closed

# Changelog

## 2.1.0 — 27 September 2026

- The full decorative palette now follows the Windows 11 accent colour, with
  contrast-safe tonal variants and semantic warning colours kept distinct.
- The keyboard page now presents a clear slot-to-effect workflow and renders
  a key-by-key preview, including colours and direction, before writing.
- The About window now matches the refreshed cards and copies a privacy-safe
  diagnostic summary without the machine serial number.
- The quick panel is now a complete live flyout: five clearly separated
  performance modes plus CPU, GPU, fan and battery readings at a glance.
- Clear WMI sensor readout: distinguishes unreadable sensors (--) from fans
  stopped by thermal management (0 RPM).
- High-DPI and tray layout refinements prevent label clipping on scaled displays.
- The installer now enforces its 30-second subprocess timeout without first
  blocking indefinitely while reading PowerShell output.
- The four main pages now share a denser card layout: live metrics replace the
  oversized rings, cooling gives the curve priority, keyboard writes require
  an explicit destination, and graphics separates display output from rendering.
- The thermal watchdog keeps running while the window is hidden, using a
  lightweight temperature-only poll instead of the full dashboard refresh.
- Installer and startup-task failures are now reported instead of being
  presented as successful operations.
- Turning off autostart removes only the logon trigger, so the Start menu
  shortcut can still launch the elevated task.
- Hardware-independent tests cover fan-curve safety, profile conversion,
  lighting file round trips and watchdog timing.
- Lighting profile names and colour values may contain `#` without being
  truncated as comments.
- The installer carries the same file version as the application.

## 2.0.0 — 20 August 2026 — Legion edition

The same program, carried from HP OMEN to Lenovo Legion. `src\Hardware.cs` was
rewritten against the Lenovo BIOS WMI interface under `root\WMI`; everything
else is the OMEN edition with the pages it now has room for.

**New because the firmware allows it**
- **Custom fan curves.** Ten fan levels per temperature step, for each of the
  three sensor-and-fan pairs, through `Fan_Set_Table`. Steps and rpm are read
  from the firmware, the curve cannot fall as the chip heats up, and levels
  below the safe floor `1 1 1 1 1 1 1 1 3 5` are refused. On the OMEN this
  needed a kernel driver and was refused outright.
- **A fourth profile, Custom**, alongside Quiet, Balanced and Performance.
- **Power budget in watts** — CPU sustained, GPU cTGP, GPU dynamic boost —
  read per profile from `LENOVO_CAPABILITY_DATA_01` instead of the OMEN's
  on/off indicator.
- **The Windows key lock is writable**, so it is a real switch rather than an
  indicator. Touchpad lock alongside it.
- **Graphics mode is read back** from the firmware rather than inferred, with
  the adapter driving the display kept as a second opinion.

**Changed**
- Fan speeds are real rpm; the OMEN reported hundreds and multiplied by 100.
- CPU temperature comes from the firmware, not from an external Ryzen Master
  process on a 2.5 second cache.
- No state is remembered on disk any more. The OMEN edition kept the profile
  and the key lock in files because neither could be read back; both can here.
- The keyboard page is backlight brightness only. This chassis has a per-key
  Spectrum keyboard on HID, not four BIOS-addressable zones, so the colour
  grid is not wired up rather than half wired.
- Everything is in English, source included.

**Keyboard lighting**
- The six hardware profiles, over HID, read and switched from the interface -
  the same ones Fn+Space cycles, so the key and the program never disagree.
- What each profile contains is read out of the device: effect, speed,
  direction, colours, and how many of the 24 zones it covers.
- Effects can be written, so any of the six can be anything. A library of
  ready-made ones ships with the program, grouped by kind.
- Export and import: all six slots to a plain text file and back, because
  Lenovo's own software has no way to get a profile out of itself.
- Brightness drives the keyboard's ten-step scale. The BIOS one has three
  levels, reads back whatever you set, and the hardware ignores it - which is
  why that switch appeared to do nothing.

**Fixed**
- The sidebar was clipped during a resize. Nothing is docked any more: the
  strip and the content are placed by one arithmetic in one place, and a
  layout pass asked for while one is running is remembered instead of dropped.
- The logo top left was still HP OMEN's.

**Tools**
- `tools\probe.ps1` — a read-only survey of what a Legion answers, producing
  a report to attach to an issue.
- `build.ps1 -SelfTest` — the hardware layer with no window, printing every
  reading in one place.

**Footprint**
- One 168 KB executable. Still no service, no kernel driver, no runtime.

## 1.0.0 — 19 August 2026 — OMEN edition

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

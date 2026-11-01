# Changelog

## Unreleased

- **Colour & sound**, a new page between Display & battery and Radeon (keys
  1 to 9 now reach every page):
  - **Colour**: Lenovo's factory calibration of this very panel, downloaded
    once from Lenovo by model and serial number. Seven modes (sRGB, Display
    P3, DCI-P3, Adobe RGB, Rec. 709, Vivid, Off), each with its measured
    error; Windows applies them on the GPU.
  - **HDR**: HDR and Auto HDR switches, the panel's own luminance, Windows'
    HDR Calibration app and a reset for the profile it leaves.
  - **Sound**: a ten-band equaliser for the speakers with Speakers, Bass and
    Voice presets and automatic headroom. Equalizer APO is the engine: Ananke
    installs it, opens its device list and writes its filters, tied to the
    speakers. A switch for Windows lowering other sounds by 80% during calls.
- **Radeon, back to Custom**: choosing Custom after HYPR-RX or HYPR-RX Eco
  puts the switches back as they were before the bundle went on, as
  Adrenalin does. Before, Custom changed nothing, so it could not be chosen
  again once a bundle was on. With nothing remembered, it switches the
  bundle off.
- **Keyboard effects, one of each**: the 37 ready-made variants ("Rainbow
  wave, fast", "Rainbow wave, slow"...) are now the 13 effects the keyboard
  has. Each has **Speed, Direction and Colours** selectors below the list,
  greyed when the effect does not use them. The colours are 13 presets plus
  random. Every tile has a small keyboard that plays the effect twice under
  the pointer and then stops, even with the pointer still on it. A changed
  setting plays it again. 143 combinations were written to the keyboard and
  read back unchanged.
- Effect names: "Off" no longer reads "effect 255", and effect 12 is "Type
  lighting" everywhere (the name table called it "Audio equaliser").
- Fixes from a review of the whole program:
  - The quick panel no longer opens over a full-screen game when quiet is
    on, and a profile change from the firmware or an automation rule shows
    it without taking the focus, which could minimise the game.
  - Importing keyboard lighting writes each profile into the slot it came
    from: a slot that could not be read at export time no longer shifts
    the following ones down by one.
  - App rules added in Notepad are no longer erased by the next switch on
    the System page, and automation picks them up as soon as the file is
    saved.
  - When a game with its own profile closes, the profile from before it
    comes back, even when the power rules are set to "Leave it".
  - Full speed on battery says the Custom profile needs the charger,
    instead of claiming it is on while the fans ignore it.
  - Cycling profiles from the tile or the quick panel skips the ones the
    machine refuses right now, so it no longer gets stuck on battery.
  - CPU load no longer jumps between 0 and 100% when the window and the
    overlay read it together.
  - Writing an effect to a slot that holds several effects keeps every
    key lit, not only the first effect's.
  - The System page no longer re-reads disk health on every switch, and
    the tray menu opens without waiting for the Task Scheduler.
- **Rounder, more readable buttons**: the segmented selectors are separate
  pills with a tick on the chosen one, the choice chips are filled pills
  instead of thin outlines, the keys of the keyboard map are rounder with
  larger legends.
- **Quiet in full screen** (System page, on by default): no popups - Caps
  Lock, Num Lock, Fn keys, messages - while a game or video is full screen.
  Windows' own full-screen state decides, plus borderless windows covering
  the monitor; a maximised window does not count, even with the taskbar
  hidden.
- **Radeon page**: every global setting of AMD Software (Adrenalin), and
  **none of it needs Adrenalin installed** - only the AMD driver, whose own
  libraries do the work: ADLX (`amdadlx64.dll`, the one Adrenalin uses) and,
  for what ADLX hands to Adrenalin, ADL (`atiadlxx.dll`). Per-game profiles
  are left out on purpose. Three views:
  - **Games**: the **HYPR-RX** and **HYPR-RX Eco** profiles, Fluid Motion
    Frames, Super Resolution, Anti-Lag, Chill with its lowest and highest
    frame rate, Boost and its lowest resolution, Image Sharpening and its
    strength, a frame rate target, vertical sync, shader cache reset. A note
    says the plain truth: in hybrid mode games run on the RTX and ignore
    these.
  - **Screen**: Vari-Bright and its five levels, colour temperature,
    saturation, contrast, brightness and hue with a reset, Virtual Super
    Resolution, GPU scaling and its mode, Video Super Resolution. FreeSync
    and integer scaling are shown and greyed: the driver does not offer them
    for this panel. Only the built-in panel is ever written to: with the lid
    closed this view greys out rather than act on an external monitor.
  - **Advanced**: the image quality overrides older games read -
    anti-aliasing mode, method and level, morphological AA, anisotropic
    filtering and its level, texture filtering quality, tessellation mode
    and highest level, surface format optimization, OpenGL triple buffering.
- **What the Radeon is doing right now** under the page title, refreshed
  every second while the page is on screen: temperature, load, clock and
  dedicated memory. Not its power: on this APU the driver's "GPU power"
  follows the CPU package (13 to 23 W under a CPU-only load, the Radeon at
  2%), which the Performance page already shows.
- Every change is **read back from the driver**, and when the driver moves
  another setting with it the message says so: Boost or Anti-Lag turn Chill
  off, Super Resolution turns GPU scaling on. Chill, Boost, Image Sharpening
  and the frame rate target refuse their number while switched off, so those
  sliders wait for their switch.
- **Without Adrenalin**, found by uninstalling it: through ADLX, Super
  Resolution and Fluid Motion Frames stop working (ADLX passes them to
  Adrenalin). Ananke switches both through ADL's driver functions instead,
  which answer without it and land in the same driver values Adrenalin's
  switches do. Texture filtering quality, surface format optimization and
  OpenGL triple buffering, which no library offers, are written where the
  driver keeps them, in its registry key. The one thing that stays with
  Adrenalin is Super Resolution's sharpness: without it that slider is
  greyed.
- The page reads the driver again every time it comes on screen, the window
  brought back from the tray included, so a change made in Adrenalin shows.
  The library is let go when the window goes to the tray and opened again
  with the page, in about 40 ms; if it refuses to open (right after a driver
  update, say) it is asked again a few seconds later rather than never. It
  is loaded from System32 only.
- `tools\radeon.ps1`: reads every Radeon setting; `-Write` changes each one,
  reads it back, lists what else moved and restores the whole state - 77
  checks passing on this machine without Adrenalin, run as administrator;
  `-Display` adds the settings that change the display mode.

## 3.2.0 — 17 October 2026

- **Fn keys by Ananke** (Keyboard page). Lenovo answers Fn+F4, Fn+F9 and
  Fn+F10 with a service of its own, LenovoFnAndFunctionKeys: without Vantage
  it opened the browser on Vantage's download page at every Fn+F9, and its
  on-screen pictures cannot be turned off. The switch turns that service off
  and Ananke answers the keys; turned off again, the service comes back.
  The keys are read from the energy driver with Lenovo Legion Toolkit's
  control codes.
- **Microphone on Fn+F4**, every active microphone at once through the
  Windows audio endpoint. The quick panel comes up for two and a half
  seconds with the microphone tile, without taking the focus from a game or
  a call. A mute from anywhere else (a call's own button) shows the same way.
- **Two more tiles** on the quick panel: microphone and touchpad.
- **Fn+F11 opens Windows' display menu** (the one Win+P opens), as the
  two screens on the key say. The laptop reports it as event 72, which is in
  no public table; Lenovo's service used to answer it.
- **Airplane mode on Fn+F8**, switched for real through Windows' radio
  manager and read back; where that does not answer, the settings page
  opens.
- **New popups** for every switch: the icon in a circle (accent when on),
  the name and the state, a slim bar for levels such as the keyboard light.
  Touchpad, Caps Lock, Num Lock, camera, keyboard light, airplane mode,
  refresh rate, overdrive and the Windows key all use them; plain messages
  carry Ananke's mark.
- **Windows 11 motion**: popups and the quick panel rise into place with a
  fade and leave quicker the other way. Off when Windows' animation effects
  are off.
- **Ananke's mark on the quick panel** in place of the profile name, which
  was cut at that width (the profile tile still says it). Drawn in the
  theme's colours rather than pasted as a picture.
- The quick panel was 22 units shorter than its last row and cut the
  bottom of the Open Ananke button.

## 3.1.2 — 28 September 2026 (not released on its own)

- **Fn+F9 opens Ananke**, and closes it. It is the key Lenovo Vantage owned;
  with Vantage not installed nothing answered it. The laptop reports it as
  LENOVO_UTILITY_EVENT 1 - seen arriving on the 83M0.
- **Fn+R switches the refresh rate** between the panel's lowest and highest,
  and **Fn lock** says when it goes on or off: two more keys that only
  Vantage answered. The key numbers are Lenovo Legion Toolkit's table.
- **No more Ctrl+Alt shortcuts.** Ctrl+Alt+F1, F2 and F3 are gone: the
  laptop's own keys do their work (Fn+Q for the profile and the tray panel,
  Fn+F9 for the window), and the in-game overlay is switched from the tray
  menu or the System page.
- **Sharper text.** Everything was drawn with GDI+, which smooths only in
  grey levels: next to the rest of Windows the letters looked thin and
  grainy. Text now goes through GDI with the system's ClearType.
- **Values show up straight away.** Opened from the tray, the window stood
  at dashes for up to two seconds: the first call to the Windows counters
  costs half a second, the load and the watts need two readings, and a
  reading asked for while another was out was dropped. The counters are
  now warmed at startup, a second reading follows 0.6 s after opening, and
  a request that arrives mid-reading is kept.
- **The overdrive tile follows the switch.** It was read from the old
  feature value, which does not track the GameZone switch 3.1.1 writes.
- **Fn+R no longer flickers.** One press reaches the program as three
  events a tenth of a second apart, and each one switched the rate: the
  screen went high, low, high, low. Events of the same key within 0.8 s of
  each other, by the firmware's own timestamp, now count as one press.
- The last messages still in Italian are in English.

## 3.1.1 — 28 September 2026

- **Overdrive works.** 3.0.1 switched it through feature 0x001A0000, which
  reads back but is not a switch: on the Legion, run elevated, every change
  came back refused. It now uses the GameZone methods the firmware lists for
  it (IsSupportOD, GetODStatus, SetODStatus), reading the result back.
- **Both SSDs show.** The 83M0 carries two identical SK hynix drives; 3.1.0
  took the pair for one drive listed twice and hid the second. Each drive now
  shows its model, drive letters with volume names, free space and disk
  number.
- **The RTX is left asleep.** One NVML reading wakes it for about a second,
  so reading every second kept it on for good (P0, about 13 W with nothing
  using it). Windows' record of the device power state is read first, which
  does not wake it, and NVML is asked only when the GPU is already on - in
  the window, the tray panel, the overlay and the Apps page. Measured with
  the window open: D3 for 11 seconds out of 12.
- **Conservation and rapid charge**, through Lenovo's energy driver with the
  requests Lenovo Legion Toolkit uses. The read was checked on the 83M0
  (it decodes to the mode Vantage has on record); every write is read back,
  and the choice is stored where Vantage keeps it so a restart does not undo
  it.
- **About and notifications** in the new style; the About window fits the
  screen at 200 % scaling and opens centred.

## 3.1.0 — 27 September 2026

### A new interface

- **Design I**, after the Pixel settings: a navigation column with a coloured
  circle per page, one rounded pane per page, Quick Settings tiles, grouped
  lists, connected button groups, filter chips, thick expressive sliders and
  the pill brightness bar. Windows 11's own Segoe UI Variable throughout.
- **Dynamic colour from Windows.** The whole palette is a tonal scheme built
  from the Windows accent (CIELAB tones, with an "on" colour for every
  surface text sits on), in light and in dark, and it changes live with the
  accent or the mode. The title bar takes the window's colours on Windows 11.
  High contrast uses the system's own colours. Tests check WCAG contrast for
  six accents, yellow and grey included, in both modes.
- **The tray panel** is Quick Settings too: state at the top, six tiles
  (profile, full speed, dust cleaning, refresh rate, overdrive, Windows key),
  the keyboard brightness bar and the way into the full window. It names
  Fn+Q, the machine's own profile key, beside Ctrl+Alt+F1.
- **English throughout**, numbers included.

### New, each checked on the 83M0 with a read-only probe first

- **Real power draw**: the CPU package through the Windows energy meters
  (RAPL, in picowatt-hours: 55 W under a sixteen-thread load in Balanced), the
  discrete GPU through NVML, the machine on battery through its discharge
  rate. NVML's occasional 1000-2700 W readings are discarded.
- **Battery health**: design and full-charge capacity, wear, cycle count,
  charge and discharge rate.
- **Screen brightness** on the Display page.
- **Windows power mode** (efficiency, balanced, performance), optionally
  following the Lenovo profile.
- **Keep awake**, for presentations and long downloads.
- **Automation**: a profile and a refresh rate for battery and for mains,
  applied when the charger goes in or out, and a profile per game while it
  runs (`automation.txt`, one `app=name:profile` line each). Rules act on
  changes only, so a profile chosen by hand is respected until something
  happens.
- **Disk health** from the Windows storage classes.
- **Starts with Windows**: the Run entries with the same switch Task Manager
  uses, reversible.
- **Apps keeping the RTX awake** in hybrid mode, with a polite close.

### Fixed

- NVML's power reading failed for the life of the process (error 999) when
  its first call came from the reading thread; it is now opened on the
  window's thread.
- One disk listed twice by the storage stack now shows once.

## 3.0.1 — 27 September 2026

Corrects 3.0.0, several of whose entries below described things the code did
not do.

- **Battery care removed.** Conservation mode and rapid charge wrote to two
  firmware identifiers (`0x03010001`, `0x03010002`) that no probe of this
  machine has ever seen. The battery card now reports charge and power source
  only, and says why it goes no further.
- **Custom limits are safe to apply.** The performance page reads its ranges
  and choices from the firmware's capability table and loads the values the
  custom profile holds, instead of fixed numbers that overwrote them. Values
  outside the table are refused before they are written; applying from
  another profile asks to switch to Custom first. The undervolt, PBO and GPU
  clock sliders, which were never written anywhere, are gone.
- **The cleaning cycle follows the full-speed rule.** It asks to move to
  Custom, where full speed actually spins the fans, and when it ends it
  restores the previous profile and full-speed state. Leaving the program
  mid-cycle stops it.
- **The HUD opens.** Its hotkey was registered only once its window existed,
  which was only ever going to happen through the hotkey. It is now
  `Ctrl + Alt + F3`, since a global `Shift + F2` took the combination away
  from every other program; it no longer steals the focus from a full-screen
  game, reads the hardware off the drawing thread and scales with the DPI.
  It never showed FPS.
- **No invented readings.** The dashboard showed 68 °C, 62 °C, 1800 rpm and
  80 % when a sensor did not answer; it now shows `--`. The watts it shows are
  labelled as the profile's limit, not a measured draw.
- **Dashboard graphics mode.** Its switch sent "iGPU only" while labelled
  hybrid/dedicated; the card now shows the mode and opens the graphics page.
- **Widget pins removed.** They were never saved.
- **Refresh rate** switches between the lowest and highest rate Windows lists
  for the panel rather than a hard-coded 60 and 165 Hz.
- **Overdrive** uses only the probed identifier and reports whether the value
  read back.
- **Keyboard page.** The map previews the chosen effect again, the arrow keys
  are drawn the right way round, legends shrink instead of being cut, the
  brightness slider uses the firmware's ten levels, and the effect-speed
  slider, which moved nothing, is gone.
- **Fan curve presets** carry their real names; "Aggressive" loaded the
  Cooler curve and the real one was unreachable.
- **Layout.** The dashboard cards and the fan curve follow the Windows theme,
  the sidebar icons stay visible in the light theme, the minimum window size
  keeps text readable, and the rpm label stays inside the curve.
- **Tests.** The dust-cycle and pin tests, which checked a hard-coded list
  and a live timer, are replaced by tests of the cycle with a fake clock and
  switch, of the capability range checks and of the refresh-rate choice:
  54 in all.

## 3.0.0 — 27 September 2026 — Ultimate Control Center (Bento Edition)

- **Bento Fusion Home Dashboard:** Modular, responsive Bento grid combining telemetry, power modes, cooling, display, battery care, and keyboard quick controls into a unified Windows 11 Fluent aesthetic.
- **Customizable & Pinnable Widgets:** Each Bento card features interactive pinning (`📌`) with persistent layout configuration across restarts.
- **Dust Cleaning Cycle (30s):** One-click hardware dust purge running fans at maximum speed with live countdown and auto-disarm.
- **Dynamic Refresh Rate Switching:** Instant switching between 60 Hz and 165 Hz natively via Win32 without reboot.
- **Display Overdrive (OD):** Direct firmware toggle for screen pixel response overdrive (`0x001A0000`).
- **Battery Care Suite:** Native Conservation Mode (80% charge ceiling to protect battery lifespan) and Rapid Charge support.
- **In-Game HUD Overlay (`Shift + F2`):** Ultra-lightweight, semi-transparent topmost OSD monitoring FPS, temperatures, power budgets, clocks, and fan speeds in real-time during gaming.
- **AMD Ryzen 7 260 Telemetry:** Native query of Precision Boost Overdrive (PBO) boost limits and Curve Optimizer registers.
- **5-Page Navigation:** Streamlined sidebar with Dashboard, Performance, Cooling Tuning, Keyboard RGB Studio, and Display & Battery pages.
- **Hardware-independent test suite:** Expanded to 35 automated tests covering refresh rates, dust cycle countdown, and widget persistence.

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

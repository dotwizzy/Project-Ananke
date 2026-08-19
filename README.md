# Project Ananke

> *Organon theion pros to panton kratein*

A native Windows control panel for HP OMEN laptops, written to replace OMEN
Gaming Hub. It does the things that actually matter — performance profiles,
fans, sensors, per-zone keyboard RGB, graphics mode — and it costs about
**20 MB of RAM while idle** instead of 354 MB.

One executable, roughly 150 KB. No installer bundle, no runtime to download,
no background service, no kernel driver.

Developed and tested on an HP OMEN 15-gb0xxx (Ryzen 9 8940HX, RTX 5060,
Windows 11 25H2).

---

## Install

Run **Ananke-Setup.exe**. One UAC prompt, one screen, done.

It installs into `C:\Program Files\Project Ananke`, adds a Start menu entry
and registers itself under *Settings > Installed apps*, so it uninstalls like
any other program. The setup is a single file: the program travels inside it
as an embedded resource, so there is no half a package to hand over. The
folder you unpacked it from is disposable.

It also registers a scheduled task that starts Ananke at logon with high
privileges and no window. Elevation is not a luxury: the HP BIOS WMI
interface (`hpqBIntM`) **is not even visible to a normal user** — it reports
zero instances — so every read would come back empty. The task is how you get
those rights without a UAC prompt on every start, and it is the same route
the OEM software takes.

Autostart is a choice, both at install time and afterwards from the tray menu.
The task is registered either way, because the Start menu shortcut goes
through it: that is what launches the app already elevated.

There is no MSI and no third-party installer toolkit. For a 150 KB program
the packaging would have outweighed the payload.

## Using it

| Key | What it does |
|---|---|
| **Performance key** (Fn+F1) | Opens the quick panel; press again to cycle Quiet → Balanced → Performance |
| **OMEN key** (Fn+F2) | Opens the full window; press again to hide it |
| Ctrl+Alt+F1 / Ctrl+Alt+F2 | The same two things, as a fallback |
| Ctrl+1 / Ctrl+2 / Ctrl+3 | Switch page while the window is open |
| Double-click the tray icon | Opens the window |

Closing the window sends it back to the tray rather than quitting, so the
hotkeys and the quick panel stay alive. Quit from the tray menu.

**Performance** — CPU and GPU load and temperature, memory, storage, battery,
both fan speeds. Performance profile, fan mode, Windows-key lock state, cTGP
and PPAB status.

**Keyboard** — the four RGB zones, read back from the BIOS rather than
remembered in a file. Apply a colour to one zone or to all of them, and turn
the backlight on and off.

**Graphics** — hybrid or discrete mode (needs a restart) and the discrete
GPU's readings.

## How it works, and what it cannot do

- **Everything goes through the HP BIOS WMI interface**, the same one the OEM
  software uses. No EC poking, no kernel driver, nothing installed on the
  system beyond one executable.
- **No custom fan curves.** Writing a curve means talking to the embedded
  controller directly, which on Windows needs a kernel-mode driver. The three
  fan modes go through the BIOS instead, which is a supported path.
- **The graphics mode cannot be read back** — the Linux driver says so too.
  It is inferred from which adapter is currently driving the display.
- **The Windows-key lock cannot be written**, only observed. There is no WMI
  command for it: the embedded controller toggles it on Fn+F10 and the system
  only receives a notification. The app follows those notifications and
  remembers the state.
- **CPU temperature** comes from the AMD Ryzen Master SDK command-line tool,
  the only source for it on this machine. Without it that one reading stays
  empty; everything else works.
- **While the window is closed nothing is polled**, and the working set is
  returned to the system. That is where the ~20 MB figure comes from.

## Building

```powershell
.\build.ps1
```

No SDK required. It compiles with the C# compiler that ships inside Windows
(`.NET Framework 4.0`, `csc.exe`), which is why the project has no
dependencies to download. Output lands in `dist\Ananke\` (the program) and `dist\Ananke-Setup.exe` (the installer, with the program embedded in it).

```
src\          C# sources
resources\    icons and logos
installer\    the setup program (also built by build.ps1)
tools\        development helpers (screenshots, task registration)
```

## Credits and sources

This project would not exist without the people who reverse-engineered HP's
WMI interface and wrote it down in public. Everything below was consulted
directly while building it.

**The Linux kernel `hp-wmi` driver** — `drivers/platform/x86/hp/hp-wmi.c` —
is where the command families, the opcodes and the request/response layout
come from. Copyright (C) 2008 Red Hat (Matthew Garrett, `mjg@redhat.com`),
Copyright (C) 2010, 2011 Anssi Hannula, with portions based on
`wistron_btns.c` by Miloslav Trmac, Bernhard Rosenkraenzer and Dmitry
Torokhov, plus everyone who has contributed OMEN and Victus support since.
That file is also where it is documented that the graphics-mode setting
cannot be read back, and it is the source of the Windows-key-lock keymap
entries that first showed the lock is event-driven rather than readable.
<https://git.kernel.org/pub/scm/linux/kernel/git/torvalds/linux.git/tree/drivers/platform/x86/hp/hp-wmi.c>

**`omenctl-omen15`** by dotwizzy — the Linux CLI this project was originally
modelled on, and the immediate source of the OMEN opcode set used here.
<https://github.com/dotwizzy/omenctl-omen15>

**OmenCore** — the open-source OMEN control application. Studying its
behaviour is what revealed that the fan-RPM query used by other models
returns nothing on this one, and how the four-zone keyboard table is laid
out. Its startup log is also where the limits of CPU undervolting on AMD
hardware became clear.

**PawnIO** — the signed kernel driver OmenCore uses for embedded-controller
access. Ananke deliberately does not use it, but its existence is what made
the trade-off explicit: EC access needs a driver, BIOS calls do not.

**NVIDIA Management Library (NVML)** — discrete GPU temperature, load and
clock, read through `nvml.dll`, which ships with the NVIDIA driver.

**AMD Ryzen Master SDK** — CPU package temperature, via its command-line
tool. Note that `GetCurrentTemperature` is deprecated but still present in
the output of `--api GetPMTableData`.

**Windows performance counters** (`GPU Engine`) — total GPU utilisation
across both adapters, because in hybrid mode the integrated Radeon draws the
desktop and NVML alone would report zero almost all the time.

Several details in this project were found experimentally rather than read
anywhere: the fan-speed opcode that actually answers on this model, the fact
that the colour table takes four zones and not eight, and the event codes the
OMEN and performance keys emit. Where that happened, the reasoning is written
down in the comments next to the code, so the next person does not have to
rediscover it.

## Licence

Not decided yet. Ask before redistributing.

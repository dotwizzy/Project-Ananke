<div align="center">

<img src="docs/logo.png" width="128" alt="Project Ananke">

# Project Ananke

**_Organon theion pros to panton kratein_**

A native control panel for HP OMEN laptops, written to replace OMEN Gaming Hub.

<img src="https://img.shields.io/badge/Windows-11-0078D4?style=flat-square" alt="Windows 11">
<img src="https://img.shields.io/badge/executable-153%20KB-A855F7?style=flat-square" alt="153 KB">
<img src="https://img.shields.io/badge/idle%20RAM-~20%20MB-EC4899?style=flat-square" alt="20 MB idle">
<img src="https://img.shields.io/badge/dependencies-none-4ADE80?style=flat-square" alt="no dependencies">

</div>

---

It does the things that actually matter — performance profiles, fans, sensors,
per-zone keyboard RGB, graphics mode — and it costs about **20 MB of RAM while
idle** instead of 354 MB.

One executable, 153 KB. No installer bundle to keep around, no runtime to
download, no background service, no kernel driver. It compiles with the C#
compiler that is already inside Windows.

> Developed and tested on an **HP OMEN 15-gb0xxx** (Ryzen 9 8940HX, RTX 5060,
> Windows 11 25H2). Other OMEN models expose different BIOS opcodes — read
> [Will it work on my laptop?](#will-it-work-on-my-laptop) before installing.

## Install

Download **`Ananke-Setup.exe`** and run it. One UAC prompt, one screen, done.

<div align="center"><img src="docs/setup.png" width="520" alt="The setup window"></div>

It installs into `C:\Program Files\Project Ananke`, adds a Start menu entry and
registers under **Settings → Installed apps**, so it uninstalls like any other
program. The setup is a single file — the program travels inside it as an
embedded resource, so there is no half a package to hand over, and the folder
you downloaded it into is disposable.

Autostart is a choice, both at install time and afterwards from the tray menu.

## Using it

| Key | What it does |
|---|---|
| **Performance key** (Fn+F1) | Opens the quick panel; press again to cycle Quiet → Balanced → Performance |
| **OMEN key** (Fn+F2) | Opens the full window; press again to hide it |
| `Ctrl`+`Alt`+`F1` / `F2` | The same two things, as a fallback |
| `Ctrl`+`1` `2` `3` | Switch page while the window is open |
| Double-click the tray icon | Opens the window |

Closing the window sends it back to the tray rather than quitting, so the keys
and the quick panel stay alive. Quit from the tray menu.

### The quick panel

<div align="center"><img src="docs/quick-panel.png" width="420" alt="Quick panel"></div>

Your laptop's performance key raises the panel over whatever you are doing;
each further press moves to the next profile, and it disappears on its own.
The whole point is not having to open a window to change one setting.

### Performance

<div align="center"><img src="docs/performance.png" width="820" alt="Performance page"></div>

CPU and GPU load, temperature and clock, memory, storage, battery, and both
fan speeds. Performance profile and fan mode, the Windows-key lock state, and
whether cTGP and PPAB are boosting the discrete GPU.

### Keyboard

<div align="center"><img src="docs/keyboard.png" width="820" alt="Keyboard page"></div>

The four RGB zones, **read back from the BIOS** rather than remembered in a
file — what you see is what the keyboard actually has, even after a reboot or
a change made by something else. Apply a colour to one zone or to all of them.

### Graphics

<div align="center"><img src="docs/graphics.png" width="820" alt="Graphics page"></div>

Hybrid or discrete mode, with the vendor of the adapter currently driving the
display, and the discrete GPU's readings.

## How it works, and what it will not do

Everything goes through the **HP BIOS WMI interface** (`hpqBIntM`), the same one
the OEM software uses. No embedded-controller poking, no kernel driver, nothing
installed on the system beyond one executable.

That interface is invisible to a normal user — it reports zero instances — so
the app has to run elevated. It gets there through a scheduled task registered
at install time, which is how you get high privileges without a UAC prompt on
every start, and it is the same route the OEM software takes.

**What it deliberately cannot do:**

- **No custom fan curves.** Writing a curve means talking to the embedded
  controller directly, which on Windows needs a kernel-mode driver. The three
  fan modes go through the BIOS instead, which is a supported path. A driver
  is a line this project does not cross.
- **No CPU undervolting.** The MSR module the OEM tooling relies on implements
  Intel only; on this AMD hardware there is nothing to drive.
- **The graphics mode cannot be read back** — the Linux driver says so too. It
  is inferred from which adapter is currently driving the display.
- **The Windows-key lock cannot be written**, only observed. There is no WMI
  command for it: the embedded controller toggles it on Fn+F10 and the system
  only receives a notification. The app follows those notifications and
  remembers the state, and its switch is deliberately read-only rather than a
  control that pretends to work.

**What it does that the OEM software does not:**

- Follows the Windows theme, light or dark, and your accent colour, live
- Scales properly with DPI and never clips its own content
- Polls nothing at all while the window is closed, and hands its working set
  back to the system — that is where the 20 MB figure comes from
- Starts in the tray in about a second, with no splash screen and no account

## Will it work on my laptop?

Honest answer: **maybe**, and you should expect to check.

The opcodes are read from the Linux `hp-wmi` driver, which supports a whole
family of OMEN and Victus machines — but individual models answer differently.
On this one the documented fan-speed query returns zero forever and a
different opcode works; the keyboard has four zones where the driver allows
for eight. Yours may differ again.

Nothing here writes anything it has not read back first, and no setting is
permanent: everything lives in the BIOS and survives uninstalling, so a bad
outcome is a value you set back, not a machine you broke.

If something reads wrong on your model, open an issue with your exact model
number — that is genuinely useful, and it is how the list of supported
machines grows.

## Building

```powershell
.\build.ps1
```

No SDK required. It compiles with the C# compiler shipped inside Windows
(`.NET Framework 4.0`, `csc.exe`), which is why the project has no
dependencies to download and why CI needs nothing but a Windows runner.

Output:

- `dist\Ananke\` — the program
- `dist\Ananke-Setup.exe` — the installer, with the program embedded in it

```
src\          C# sources: hardware layer, theme, drawn controls, window
installer\    the setup program, built by the same script
resources\    icons and logos
tools\        development helpers (screenshots)
docs\         images used by this page
```

The comments in the source are in Italian; the interface, the documentation
and the commit history are in English. Where something was found by experiment
rather than read in a document, the reasoning is written next to the code.

## Credits

This project would not exist without the people who reverse-engineered HP's
WMI interface in public and wrote it down. The full list, with what came from
where, is in **[CREDITS.md](CREDITS.md)** — the short version is the Linux
kernel `hp-wmi` driver (Matthew Garrett / Red Hat, Anssi Hannula, and everyone
who added OMEN support since), [`omenctl-omen15`](https://github.com/dotwizzy/omenctl-omen15),
OmenCore, PawnIO, NVML and the AMD Ryzen Master SDK.

## Licence

**Not decided yet.** Until it is, ask before redistributing.

Worth knowing for whoever decides: the opcodes come from reading a GPL-2.0
driver. Interface facts are not themselves copyrightable, so this is a
question of what is fair to the people above rather than a strict legal
obligation — but it deserves a deliberate answer, not a default one.

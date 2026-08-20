<div align="center">

<img src="docs/logo.png" width="128" alt="Project Ananke">

# Project Ananke — Legion edition

**_Organon theion pros to panton kratein_**

A native control panel for Lenovo Legion laptops, written to replace Lenovo
Vantage, Legion Zone and Legion Space.

<img src="https://img.shields.io/badge/Windows-11-0078D4?style=flat-square" alt="Windows 11">
<img src="https://img.shields.io/badge/executable-168%20KB-A855F7?style=flat-square" alt="168 KB">
<img src="https://img.shields.io/badge/dependencies-none-4ADE80?style=flat-square" alt="no dependencies">
<img src="https://img.shields.io/badge/service-none-EC4899?style=flat-square" alt="no service">
<img src="https://img.shields.io/badge/driver-none-38BDF8?style=flat-square" alt="no driver">

</div>

---

This is [Project Ananke](https://github.com/dotwizzy/project-ananke) carried
over from HP OMEN to Lenovo Legion. Same idea, same shape, same refusal to
install anything: one executable, no background service, no kernel driver, no
runtime to download. It compiles with the C# compiler that is already inside
Windows.

> Developed and tested on a **Lenovo Legion 5 15AHP10** (machine type 83M0,
> Ryzen 7 260 + RTX 5060 Laptop, BIOS RGCN35WW, Windows 11 26200). Other Legion
> models number their opcodes differently — read
> [Will it work on my laptop?](#will-it-work-on-my-laptop) before installing.

## What the chassis changed

The OMEN edition and this one do the same job through completely different
firmware. Three of those differences are worth stating plainly, because they
are the reason this is a port and not a rebuild.

**A custom fan curve is here.** On the OMEN it was the one feature the project
refused to ship: writing a curve meant writing to the embedded controller,
which on Windows means a kernel driver, and that was a line it would not cross.
Lenovo puts the same thing behind a BIOS call. The line stays uncrossed and the
feature arrives anyway.

**CPU and GPU undervolting is on the table.** The OMEN edition could not touch
it — the MSR module its tooling relied on implements Intel only. Here the
firmware publishes AMD Precision Boost Overdrive limits of its own. Not wired
into the interface yet; the numbers are already read by the probe.

**The Windows key lock is a real switch**, not an indicator. On the OMEN the
embedded controller owned it and there was no command to write it, so the
switch was deliberately read-only. This firmware has a setter.

Some things went the other way. `GetCPUTemp` and `GetGPUTemp` exist on
`LENOVO_GAMEZONE_DATA`, return success, and answer zero on this machine; the
working path is `GetFeatureValue`, and it is the only one used.
`LENOVO_PANEL_METHOD` advertises twenty-two panel controls and has no instance
here at all.

## The pages

**Performance** — CPU and GPU load, temperature and clock, memory, storage,
battery, both fans. The four profiles, the fan override, and the power budget
the firmware is actually running: sustained CPU watts, GPU cTGP, GPU dynamic
boost.

**Cooling** — the fan curve. Ten fan levels, one per temperature step, with a
preset row for the shapes worth having and a view selector for which sensor's
temperatures to read it against. Both the steps and the rpm each level
corresponds to come from the firmware, so no number on that graph was invented
here.

The safety rules on that page are not decoration. They come from holding this
machine under a steady load and watching where the fans settled:

| curve | settled |
|---|---|
| `1 1 1 1 1 1 1 1 3 5` — the minimum | 1250 rpm |
| `1 3 5 7 8 8 8 8 8 8` — a steep ramp | **1800 rpm** |
| `8 8 8 8 8 8 8 8 8 8` — flat at the top | **400 rpm** |

A flat table is accepted, reads back correctly, and nearly stops the fans — the
worst cooling from the loudest-looking curve. So Ananke will not write one: a
curve has to start low and climb, it can never fall as the chip heats up, and
it can never go below the floor the Lenovo tooling itself refuses to undercut.
On top of that, if the CPU holds 96 °C for five seconds while running a curve
this program wrote, the stock ramp goes back on its own and the tray says so.
Cooling should never be worse because Ananke was running.

**Keyboard** — backlight brightness, read back from the BIOS rather than
remembered in a file. Plus the Windows key and touchpad locks.

**Graphics** — hybrid, iGPU only or automatic, with the adapter currently
driving the display as a second opinion, and the discrete GPU's readings.

## What this laptop turned out to allow

Measured, not guessed. `tools\probe.ps1` produces this for any machine.

| | Quiet | Balanced | Performance | Custom may be |
|---|---|---|---|---|
| CPU sustained | 45 W | 65 W | 80 W | 40–90 W |
| CPU short term | 50 W | 85 W | 100 W | 45–100 W |
| CPU peak | 60 W | 102 W | 125 W | 55–125 W |
| CPU temperature limit | 100 °C | 100 °C | 100 °C | 85–100 °C |
| GPU cTGP | 50 W | 60 W | 100 W | 50/60/80/90/100 W |
| GPU dynamic boost | 10 W | 15 W | 15 W | 0/10/15 W |
| GPU temperature limit | 87 °C | 87 °C | 87 °C | 75–87 °C |

Fan ladder: 1800, 2000, 2100, 2300, 2500, 3000, 3300, 3500, 4000, 4600 rpm.

## Using it

| Key | What it does |
|---|---|
| `Ctrl`+`Alt`+`F1` | Opens the quick panel; press again to cycle the profile |
| `Ctrl`+`Alt`+`F2` | Opens the full window; press again to hide it |
| `Fn`+`Q` | Raises the quick panel showing the profile the firmware moved to |
| `1` `2` `3` `4` | Switch page while the window is open |
| Double-click the tray icon | Opens the window |

`Fn`+`Q` is not a key as far as Windows is concerned — the embedded controller
handles it and it sends no scancode. What it does is change the thermal mode
and raise a WMI event, which the program listens for. Every laptop event it
receives is written to `%LOCALAPPDATA%\ananke\events.log`, which is how the
rest of the special keys get identified on a model nobody has tried yet.

Closing the window sends it back to the tray rather than quitting. Quit from
the tray menu.

## How it works, and what it will not do

Everything goes through the **Lenovo BIOS WMI interface** under `root\WMI` —
`LENOVO_GAMEZONE_DATA`, `LENOVO_OTHER_METHOD`, `LENOVO_FAN_METHOD`,
`LENOVO_LIGHTING_METHOD`, `LENOVO_CAPABILITY_DATA_01` — the same one the OEM
software uses. No embedded-controller poking, no kernel driver, nothing
installed on the system beyond one executable.

That interface reports zero instances to a normal user, so the program has to
run elevated. It gets there through a scheduled task registered at install
time, which is how you get high privileges without a UAC prompt on every
start, and it is the same route the OEM software takes.

**What it deliberately does not do yet:**

- **Per-key keyboard colour.** This chassis has a Spectrum keyboard speaking
  HID (vendor `048D`, product `C195`), not the four BIOS-addressable zones the
  OMEN edition drew. That is a different conversation with a different device,
  and half of it would be worse than none. Brightness works.
- **CPU overclocking and undervolting.** The firmware publishes PBO scalar,
  boost frequency and an all-core curve optimiser, with real ranges. Reading
  them is done; writing them is not, and it will not be until the safety
  behaviour around them is as deliberate as the fan curve's.
- **Panel controls.** `LENOVO_PANEL_METHOD` has no instance on this machine.

Nothing here writes anything it has not read back first, and no setting is
permanent: everything lives in the firmware and survives uninstalling, so a
bad outcome is a value you set back, not a machine you broke.

## Will it work on my laptop?

Honest answer: **maybe**, and you should expect to check.

Run the probe first. It is read-only — it calls no `Set_*` method and writes
nothing to the firmware — and it writes down everything your machine answers:

```powershell
powershell -ExecutionPolicy Bypass -File tools\probe.ps1
```

It needs an elevated prompt, and it produces `docs\probe-report.txt` alongside
a machine-readable `docs\probe.json`. If something reads wrong, open an issue
with your exact model number and that report attached — that is genuinely
useful, and it is how the list of supported machines grows.

There is also a self test that exercises the hardware layer itself and prints
every reading in one place:

```powershell
.\build.ps1 -SelfTest
```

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
tools\        probe, self test, screenshots
resources\    icons and logos
docs\         probe reports and the images used by this page
```

## Credits

This port would not exist without two bodies of work.

[**Project Ananke**](https://github.com/dotwizzy/project-ananke) is the
original: the shape of the interface, the drawn controls, the theme, the
installer, and the idea that a control panel can be 150 KB and install nothing.
Everything outside `src\Hardware.cs` descends from it.

[**Lenovo Legion Toolkit**](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit)
is where the Lenovo firmware interface was learned: which classes exist, what
their methods are called, how the capability tables are laid out, how a fan
table is packed, and — importantly — what the safe minimum curve is. LLT is
GPL-3.0; no code was copied, but the interface knowledge came from reading it,
and that deserves saying out loud rather than in a footnote.

The full list is in **[CREDITS.md](CREDITS.md)**.

## Licence

**Not decided yet**, inherited from the original. Until it is, ask before
redistributing.

Worth knowing for whoever decides: this edition learned its interface from
reading a GPL-3.0 project, where the original learned its from a GPL-2.0
driver. Interface facts are not themselves copyrightable, so this is a question
of what is fair to the people above rather than a strict legal obligation — but
it deserves a deliberate answer, not a default one.

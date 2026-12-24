# Credits and sources

Project Ananke talks to hardware that has no public documentation. Everything
it knows about a vendor's BIOS interface was worked out by other people first,
in public, and written down where anyone could read it. This file records who,
and what came from where, as precisely as I can.

The Legion edition has two ancestries: the Lenovo firmware knowledge below,
and everything the OMEN edition already was. Both are listed, in that order,
because the second is where the program itself comes from.

---

# The Legion edition

## Project Ananke, the OMEN edition

The original, by **dotwizzy**. The interface, the drawn controls, the theme,
the DPI handling, the tray behaviour, the installer, and the idea that a
control panel can be 150 KB and install nothing at all. Everything outside
`src\Hardware.cs` descends from it, most of it line for line.

<https://github.com/dotwizzy/project-ananke>

## Lenovo Legion Toolkit

The single most important source for this port. Which classes exist under
`root\WMI`, what their methods are named, what each parameter is called, how
`LENOVO_CAPABILITY_DATA_01` encodes a per-profile limit, how the profile byte
sits in the identifier, how a fan table is packed into its 64-byte blob — all
of it was learned by reading LLT.

Two debts worth naming individually:

- The **profile numbering offset**. Quiet, Balanced and Performance are 1, 2
  and 3 on the wire while the rest of the world counts from zero, and Extreme
  and Custom are 224 and 255. Getting that wrong means asking the firmware for
  a mode that does not exist, in silence.
- The **safe minimum fan curve**, `1 1 1 1 1 1 1 1 3 5`. That is not a number
  anyone can derive; it is what the Lenovo tooling refuses to go below, and it
  is the floor this program enforces too. Without it a custom curve is a way
  to cook a laptop by accident.

LLT is GPL-3.0. No code was copied — the hardware layer here is written from
scratch against .NET Framework 4.0, which shares nothing with LLT's .NET 9 —
but the interface knowledge came from reading it, and that deserves saying out
loud rather than in a footnote.

<https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit>

## LenovoLegionLinux

The kernel-side work on the same firmware, and the place where this exact
machine type appears in a bug report before it appears anywhere else.

<https://github.com/johnfanv2/LenovoLegionLinux>

## Measured on this machine, not read anywhere

`tools\probe.ps1` exists because the sources above describe a family and this
is one member of it. What the probe established here, and what no document
would have told us:

- **`GetCPUTemp` and `GetGPUTemp` lie.** Both exist on
  `LENOVO_GAMEZONE_DATA`, both return a success code, and both answer zero on
  BIOS RGCN35WW. The working path is `GetFeatureValue` with the temperature
  capability identifiers. This is the same shape of problem as the OMEN's fan
  query, one vendor over.
- **`GetFeatureValue` does not serve the power limits.** It answers zero for
  every limit in every profile, including the custom one, while happily
  answering temperatures and fan speeds. The limits live in
  `LENOVO_CAPABILITY_DATA_01`, and that is where they are read from.
- **`LENOVO_FAN_METHOD` here has two methods, not eight.** No
  `Fan_GetCurrentFanSpeed`, no `Fan_GetCurrentSensorTemperature`,
  no `Fan_Get_FullSpeed` — only `Fan_Get_Table` and `Fan_Set_Table`.
- **`LENOVO_PANEL_METHOD` has no instance at all**, despite advertising
  twenty-two panel controls.
- **The keyboard is a Spectrum**, HID vendor `048D` product `C195`, not the
  four BIOS-addressable zones the OMEN edition drew.
- **The three sensor and fan pairs**: sensor 1 drives fan 1, sensor 5 drives
  fan 2, sensor 4 drives fan 1 again as a second constraint. The CPU curve has
  only four reachable steps — the firmware parks the other six at 127 °C.

Where that happened, the reasoning is written in the comments next to the
code, so the next person does not have to rediscover it.

---

## Lenovo's factory colour profiles

The request that fetches a machine's factory calibration,
`supportapi.lenovo.com/ColorCalibration/GetFileBySn?sn=1S<model><serial>`,
is the one X-Rite Color Assistant makes. It was written down in Lenovo Legion
Toolkit's issue 1480. The profiles are Lenovo's own, downloaded to the machine
they were measured on.

<https://github.com/BartoszCichecki/LenovoLegionToolkit/issues/1480>

## Equalizer APO

The equaliser engine, by Jonas Thedering, under GPL-2.0. Ananke does not
bundle it: it downloads the official 1.4.2 installer from SourceForge, runs
it, and writes its filters to `ananke.txt` in Equalizer APO's config folder.
How it records its devices (`HKLM\SOFTWARE\EqualizerAPO\Child APOs`) and the
`Device:` command come from its source and its configuration reference.

<https://sourceforge.net/projects/equalizerapo/>

## Microsoft's display calibration pipeline

The MHC2 tag and the `ColorProfile*` association APIs.

<https://learn.microsoft.com/en-us/windows/win32/wcs/display-calibration-mhc>

---
# Inherited from the OMEN edition

Everything below was true of the original and is kept because the program is
built out of it.

## The Linux kernel `hp-wmi` driver

`drivers/platform/x86/hp/hp-wmi.c` — the single most important source. The
command families, the opcodes, the request/response buffer layout and the
"the graphics mode cannot be read back" limitation all come from there.

Copyright header, verbatim:

```
 * HP WMI hotkeys
 *
 * Copyright (C) 2008 Red Hat <mjg@redhat.com>
 * Copyright (C) 2010, 2011 Anssi Hannula <anssi.hannula@iki.fi>
 *
 * Portions based on wistron_btns.c:
 * Copyright (C) 2005 Miloslav Trmac <mitr@volny.cz>
 * Copyright (C) 2005 Bernhard Rosenkraenzer <bero@arklinux.org>
 * Copyright (C) 2005 Dmitry Torokhov <dtor@mail.ru>
```

`MODULE_AUTHOR("Matthew Garrett <mjg59@srcf.ucam.org>");`

Plus everyone who has contributed OMEN and Victus support to that file since;
the git history is the honest list, and it is longer than any summary here.

Two specific debts worth naming:

- The **fan-speed opcode**. The driver marks `0x2D` as a Victus-S query. On
  this OMEN the documented `0x11` answers zero forever — the OEM software gives
  up on it too — while `0x2D` returns both fans in one call. Without that
  annotation there would have been nothing to try.
- The **Windows-key lock**. The driver contains no WMI command for it, only
  two keymap entries (`0x21a4` Win Lock On, `0x121a4` Win Lock Off). That
  absence is what proved the lock is event-driven and cannot be written — which
  is why this app observes it instead of pretending to control it.

<https://git.kernel.org/pub/scm/linux/kernel/git/torvalds/linux.git/tree/drivers/platform/x86/hp/hp-wmi.c>

## `omenctl-omen15`

The Linux CLI this project was originally modelled on, by **dotwizzy**. Its
command set is the direct ancestor of the one here, and its structure is why
this app separates a hardware layer from an interface layer at all.

<https://github.com/dotwizzy/omenctl-omen15>

## OmenCore

The open-source OMEN control application. Studying how it behaves — including
reading its own startup log — settled several questions that no document
answers:

- that the fan-RPM readback other models use returns nothing here
- how the four-zone keyboard colour table is laid out in practice
- that CPU undervolting is not available on this AMD hardware, because the MSR
  module it relies on implements Intel only

## PawnIO

The signed kernel driver OmenCore uses for embedded-controller access. Ananke
deliberately does **not** use it — but knowing it exists is what made the
trade-off explicit: custom fan curves need EC access, EC access needs a
kernel-mode driver, and BIOS calls need neither. That is why this app has
three fan modes and not a curve editor.

<https://github.com/namazso/PawnIO>

## Vendor libraries used at runtime

- **NVIDIA Management Library (NVML)** — discrete GPU temperature, load and
  clock, through `nvml.dll`, which ships with the NVIDIA driver.
- **AMD Ryzen Master SDK** — CPU package temperature, through its
  command-line tool. `GetCurrentTemperature` is deprecated but still appears
  in the output of `--api GetPMTableData`.
- **AMD Device Library eXtra (ADLX)** — the Radeon page, through
  `amdadlx64.dll`, which ships with the AMD driver. The vtable slots come from
  the C headers of the GPUOpen ADLX SDK
  (<https://github.com/GPUOpen-LibrariesAndSDKs/ADLX>, `SDK/Include`, identical
  in V1.4 and 2.0 for every interface used) and were checked on this machine
  by asking each returned object, through `QueryInterface`, what it was.
- **AMD Display Library (ADL)** — Fluid Motion Frames and Super Resolution
  without AMD Software, through `atiadlxx.dll`, which also ships with the
  driver. `ADL_DRIVERUPSCALE_SETTINGS` and the shape of the settings
  functions come from the ADL documentation
  (<https://gpuopen-librariesandsdks.github.io/adl/>); the frame generation
  and upscale functions themselves are not documented and were sized by
  reading, as `src\Radeon.cs` describes.
- **Windows performance counters** (`GPU Engine`) — total GPU utilisation
  across both adapters. In hybrid mode the integrated Radeon draws the
  desktop, so NVML alone would report zero almost all of the time.

## Found by experiment

Some things are in none of the sources above. They were found by photographing
every response, changing the hardware state, photographing again and watching
which bytes moved:

- that this firmware is four-zone and **not** eight — writing eight zones runs
  past the end of the colour table and the BIOS silently discards the whole
  write, returning success
- that the performance key and the OMEN key raise BIOS events (`EventID` 27
  and 29) rather than sending scancodes, which is why they cannot be bound as
  ordinary hotkeys
- that the Windows-key lock event carries no state, only the fact that it was
  toggled

Where that happened, the reasoning is written in the comments next to the
code, so the next person does not have to rediscover it.

---

If you are one of the people above and something here is wrong, or credited
too thinly, please say so — it will be corrected.

---

## Two entries above that the Legion edition overturned

The inherited list is kept verbatim rather than quietly edited, because it is
a record of how the original reasoned. Two of its conclusions do not hold on
this chassis, and pretending otherwise would make the rest less trustworthy:

- **PawnIO / "three fan modes and not a curve editor".** That trade-off was
  real on the OMEN: a curve needed embedded-controller access, and that needed
  a kernel driver. Lenovo exposes `Fan_Set_Table` through the BIOS, so the
  curve editor exists here and no driver was installed to get it.
- **AMD Ryzen Master SDK.** The OMEN edition shelled out to its CLI for CPU
  package temperature, at 2.5 seconds of cache and an external process per
  reading. This edition does not use it at all: the firmware answers the same
  question through `GetFeatureValue`, in microseconds, with nothing installed.

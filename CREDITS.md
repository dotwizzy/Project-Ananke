# Credits and sources

Project Ananke talks to hardware that has no public documentation. Everything
it knows about the HP OMEN BIOS interface was worked out by other people
first, in public, and written down where anyone could read it. This file
records who, and what came from where, as precisely as I can.

---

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

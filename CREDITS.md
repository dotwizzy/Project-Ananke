# Credits and sources

What the Linux edition of Ananke learned, and from whom. The Windows edition
keeps its own list in
[CREDITS.md on `main`](https://github.com/dotwizzy/project-ananke/blob/main/CREDITS.md).

## Knowledge of the hardware

- **[Project Ananke for Windows](https://github.com/dotwizzy/project-ananke)**,
  by dotwizzy. The design of the interface, the icons, the `.ananke` format and
  the Spectrum keyboard requests come from there.
- **[Lenovo Legion Toolkit](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit)**,
  created by Bartosz Cichecki and continued by the LenovoLegionToolkit-Team.
  GPL-3.0. The Windows edition learned the Lenovo firmware interface and the
  Spectrum HID protocol by reading it, and this edition inherits that knowledge.
  The Windows edition records that no code was copied from it.
- **[LenovoLegionLinux](https://github.com/johnfanv2/LenovoLegionLinux)**, by
  johnfanv2. Consulted for what is known about this model on Linux.
- **The Linux kernel**, and the authors of `lenovo-wmi-gamezone`,
  `lenovo-wmi-other` and `ideapad-laptop`. Ananke uses the interfaces these
  drivers offer; none of their code is included.

The documents consulted are listed in [PROVENANCE](docs/PROVENANCE.md) and
[RICERCA-FUNZIONI-BLOCCATE](docs/RICERCA-FUNZIONI-BLOCCATE.md) (in Italian).

## Used at build or run time, not included

Qt 6 and LayerShellQt, KDE's KScreen and KWin, PipeWire and WirePlumber, Easy
Effects, UPower, power-profiles-daemon, TuneD, polkit and systemd. Optional:
MangoHud, vkBasalt, Gamescope, switcheroo-control and the NVIDIA driver tools.
Each keeps its own licence.

The optional tuning follows the [CachyOS wiki](https://wiki.cachyos.org/). The
ADIOS rule is made on your computer from the one CachyOS installs.

## Read from your computer, never included

Lenovo's colour profiles and the Nahimic speaker file belong to their owners.
Ananke reads them only if they are already there. The four sound profiles named
Music, Movie, Gaming and Calls are rebuilt with Easy Effects from a few numeric
settings those files declare; they are not Nahimic's software and do not claim
to sound the same.

If you are credited wrongly or too thinly, please open an issue: it will be
corrected.

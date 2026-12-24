<div align="center">

<img src="packaging/icons/ananke-128.png" width="112" alt="Project Ananke">

# Project Ananke — Linux

**_Organon theion pros to panton kratein_**

### Your Legion, on Linux, with its controls back 🐧🐉

Profiles, fans, keyboard lights, battery, colour and HDR in one native Qt 6 app.
No telemetry, no account, no updater calling home.

<img src="docs/screenshots/overview.png" width="880" alt="The Overview page in demo mode, with simulated values">

<sub>Demo mode: every value in these pictures is simulated.</sub>

</div>

> [!IMPORTANT]
> **Unofficial community project.** Ananke is not made, endorsed or supported by
> Lenovo, and it changes hardware settings: use it at your own risk.
> Please read the [disclaimer](#%EF%B8%8F-disclaimer) first.

---

## 📖 Why it exists

In Greek myth Ananke is necessity, the force even the gods answer to. On a
laptop, necessity is simpler: you change operating system and the panel that ran
your fans, lights and battery stays behind on the other one.

This is the Linux half of
[Project Ananke](https://github.com/dotwizzy/project-ananke), rebuilt from
scratch in C++20 and Qt 6 for one machine its author uses every day. It follows
two rules:

- **Read it back.** After a change Ananke asks the system what really happened,
  and shows that. If something was refused, it says so.
- **No pretending.** What the Linux driver does not offer is shown as
  unavailable, not as a switch that does nothing.

## 💻 Will it work on mine?

| | |
|---|---|
| **Built and tested on** | Lenovo Legion 5 15AHP10, type **83M0**: Ryzen 7 260, Radeon 780M, RTX 5060 Laptop, OLED panel, BIOS RGCN36WW |
| **System** | CachyOS with KDE Plasma on Wayland. Earlier releases ran on Fedora 45 KDE |
| **Other Legions** | Not tested. Start with `--demo`, then `ananke-cli --probe`, which only reads |
| **Status** | 0.1.0, a preview. What is proven and what is not is in [STATUS](docs/STATUS.md) |

## ✨ What it does

- ⚡ **Performance**: Quiet, Balanced, Performance, Extreme and Custom, with the
  limits the firmware itself declares.
- 🌀 **Fans**: speed and temperature charts, full speed and dust cleaning.
  Custom curves are not there: the driver does not expose them.
- 🌈 **Keyboard**: the six Spectrum slots, effects, brightness, Fn Lock, and
  `.ananke` files you can export and share.
- 🖥️ **Display and battery**: refresh rate with automatic undo, brightness,
  conservation mode and rapid charge.
- 🎨 **Colour and HDR**: sRGB, panel EDID or your own ICC profile. Desktop white
  in HDR is a choice of 203, 300 or 400 nits. After HDR is turned off, Ananke
  checks that the backlight really came down.
- 🔊 **Sound**: Easy Effects presets and an equaliser of your own.
- 🔴 **Radeon, System and Apps**: launch options for games, automation by power
  source or by game, disk health, and what is keeping the RTX awake.
- 🎛️ **Tray panel and overlay** for the things you touch all day.

<div align="center">
<img src="docs/screenshots/colour.png" width="430" alt="Colour and sound page, demo mode">
<img src="docs/screenshots/keyboard.png" width="430" alt="Keyboard page, demo mode">
</div>

## 🚀 Try it

No packages are published yet, so you build it yourself. `--demo` touches no
hardware.

```bash
git clone -b linux https://github.com/dotwizzy/project-ananke ananke-linux
cd ananke-linux
```

<details open>
<summary><b>CachyOS / Arch</b></summary>

```bash
sudo pacman -S --needed base-devel cmake ninja qt6-base qt6-declarative layer-shell-qt
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=RelWithDebInfo
cmake --build build && ctest --test-dir build --output-on-failure
./build/ananke-linux --demo
```

To install it, with the services that change hardware settings:

```bash
cd packaging/arch && makepkg -si
```

The PKGBUILD builds this folder as it is and downloads no sources.

</details>

<details>
<summary><b>Fedora 45 KDE</b></summary>

```bash
sudo dnf install gcc-c++ cmake ninja-build qt6-qtbase-devel qt6-qtdeclarative-devel \
                 layer-shell-qt python3 dbus-daemon systemd systemd-rpm-macros polkit
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=RelWithDebInfo
cmake --build build && ctest --test-dir build --output-on-failure
```

As an RPM:

```bash
python3 tools/package_source.py
sudo dnf install rpm-build
rpmbuild -tb artifacts/ananke-linux-0.1.0.tar.gz
```

`scripts/postinstall.sh` can also prepare a fresh Fedora with Steam and the
NVIDIA driver. Read [POSTINSTALL](docs/POSTINSTALL.md) before using `--apply`.

</details>

Run Ananke as your normal user, never as root. Changes that need privileges go
through a small D-Bus service and a polkit prompt, as described in
[HARDWARE_SERVICE](docs/HARDWARE_SERVICE.md).

## 🏎️ Optional CachyOS tuning

Four settings from the [CachyOS wiki](https://wiki.cachyos.org/), each one
separate and off until you ask for it by name:

```bash
bash scripts/cachyos-tune.sh                        # only looks
sudo bash scripts/cachyos-tune.sh --apply adios     # one item
sudo bash scripts/cachyos-tune.sh --restore         # puts things back
```

| Item | What it does |
|---|---|
| `adios` | ADIOS I/O scheduler on the NVMe drives |
| `pci-latency` | CachyOS service against audio crackling |
| `boot-menu` | Ten snapshots in the Limine menu, with date and description |
| `snapshots` | Keeps ten Snapper snapshots. **Older ones are deleted for good**, so it asks first |

## ⚠️ Disclaimer

- Ananke is an independent, non-commercial community project. It is **not
  affiliated with, authorised, sponsored or endorsed by Lenovo** or by any other
  company named here.
- Lenovo, Legion, AMD, Radeon, Ryzen, NVIDIA, GeForce, Nahimic, X-Rite, Harman,
  Windows, Fedora, KDE and other names are trademarks of their owners. They
  appear only to say what Ananke works with.
- It changes power limits, fans, charging, lighting and display settings. A
  wrong setting or a bug can cause instability, data loss or damage, and may
  matter for your warranty. **You use it at your own risk.**
- It comes **without any warranty**, to the extent the law allows, as sections
  15 and 16 of the [licence](LICENSE) say.
- **No vendor files are included**: no firmware, drivers, Lenovo colour profiles
  or speaker tuning files. Ananke can read ones already on your computer; whether
  you may use them depends on their own licence. Please do not attach them to
  issues or pull requests.

## 🤝 Join in

Bug reports are welcome, above all from other Legions. Include your model, BIOS
version and distribution. Look through any report before posting it, and remove
serial numbers, user names and anything else that is yours alone.

By sending a change you agree to share it under the licence below. Please send
only work you have the right to share.

## 🙏 Standing on shoulders

Ananke knows this hardware because other people studied it first and wrote it
down. Above all [Lenovo Legion Toolkit](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit),
[LenovoLegionLinux](https://github.com/johnfanv2/LenovoLegionLinux) and the
authors of the Lenovo drivers in the Linux kernel. The full list is in
[CREDITS](CREDITS.md).

## ⚖️ Licence

[GNU GPL v3.0 or later](LICENSE), copyright © 2026 dotwizzy. Use it, study it,
change it, share it. If you pass it on, pass on the source and the notices too.

<div align="center">

**_Organon theion pros to panton kratein_** — a divine instrument for mastering all things

</div>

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
| **System** | Used daily on CachyOS with KDE Plasma on Wayland; earlier releases ran on Fedora 45 KDE. Other systems were tried only in containers: see [What it needs](#-what-it-needs) |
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

## 📦 What it needs

| | What | Without it |
|---|---|---|
| **Required** | A 64-bit Linux system with Qt **6.5** or newer, D-Bus and polkit. systemd is not needed | The installer stops and says so |
| For profiles and limits | Linux **6.17** or newer, with the `lenovo-wmi-gamezone` and `lenovo-wmi-other` drivers | Shown as unavailable |
| For the fans | Linux **7.0** or newer | Shown as unavailable |
| For screen, HDR and touchpad | KDE Plasma on **Wayland**, as in Kubuntu or Fedora KDE | Shown as unavailable |

The installer recognises your system or, if it does not know the name, its
package manager. It finds what is missing and asks before installing it.

| System | How Ananke is installed | Tested |
|---|---|---|
| **Ubuntu** 26.04 and relatives: Kubuntu, Mint, Pop!_OS, KDE neon | `.deb` package | Ubuntu 26.04 ¹ |
| **Fedora** 45 and relatives: Nobara | RPM package | Fedora 45 ¹ |
| **Arch** and relatives: CachyOS, EndeavourOS, Manjaro | pacman package | CachyOS on the real laptop, Arch ¹ |
| **openSUSE** Tumbleweed | File by file, with a list to undo it | In a container ¹ |
| **Void** | File by file, with a list to undo it | In a container ¹ |
| **Alpine** | File by file, with a list to undo it | In a container ¹ |
| **Gentoo** with a KDE Plasma profile | File by file, with a list to undo it | In a container ¹ |
| **Fedora Atomic**: Bazzite, Silverblue, Kinoite | Layered RPM, built in a temporary Fedora container | Not on a real system yet |
| Anything else | File by file, after you install the packages it names | No |
| Debian and systems based on it, NixOS, Guix, SteamOS | Not supported | |

<sub>¹ In a container: building, the project's tests, installing, opening the
demo and removing. That says nothing about the hardware controls, which are
tried only on CachyOS.</sub>

A relative works when its base is recent enough. Ubuntu 24.04 is not: it has
Qt 6.4.

<details>
<summary><b>The packages, system by system</b></summary>

| | To run it | To build it | Optional |
|---|---|---|---|
| **Ubuntu** | `qt6-wayland` `qt6-svg-plugins` `qml6-module-org-kde-layershell`, the `qml6-module-qtquick` family, `dbus` `systemd` `polkitd` `pkexec` `pulseaudio-utils` `wireplumber` `upower` | `build-essential` `debhelper` `cmake` `ninja-build` `qt6-base-dev` `qt6-declarative-dev` `python3` `dbus-daemon` | `libkscreen-bin` `power-profiles-daemon` `easyeffects` |
| **Fedora** | `qt6-qtdeclarative` `qt6-qtsvg` `layer-shell-qt` `polkit` `pulseaudio-utils` `wireplumber` `upower` | `rpm-build` `gcc-c++` `cmake` `ninja-build` `qt6-qtbase-devel` `qt6-qtdeclarative-devel` `python3` `dbus-daemon` `systemd` `systemd-rpm-macros` | `libkscreen` `easyeffects` |
| **Arch** | `qt6-base` `qt6-declarative` `qt6-svg` `layer-shell-qt` `polkit` `libpulse` `wireplumber` `upower` `power-profiles-daemon` `systemd` `dbus` | `base-devel` `cmake` `ninja` `python` | `kscreen` `easyeffects` `lsp-plugins-lv2` |
| **openSUSE** | `qt6-declarative-imports` `qt6-wayland` `libQt6Svg6` `layer-shell-qt6-imports` `polkit` `pulseaudio-utils` `wireplumber` `upower` | `gcc-c++` `cmake` `ninja` `qt6-base-devel` `qt6-declarative-devel` `python3` `dbus-1-daemon` | `libkscreen6-plugin` `easyeffects` |
| **Void** | `qt6-base` `qt6-declarative` `qt6-svg` `qt6-wayland` `layer-shell-qt` `dbus` `polkit` `pulseaudio-utils` `wireplumber` `upower` `power-profiles-daemon` | `base-devel` `cmake` `ninja` `qt6-base-devel` `qt6-declarative-devel` `python3` | `libkscreen` `easyeffects` |
| **Alpine** | `qt6-qtbase` `qt6-qtdeclarative` `qt6-qtsvg` `qt6-qtwayland` `layer-shell-qt` `dbus` `polkit` `pulseaudio-utils` `wireplumber` `upower` `power-profiles-daemon` | `build-base` `cmake` `samurai` `qt6-qtbase-dev` `qt6-qtdeclarative-dev` `python3` | `libkscreen` `easyeffects` |
| **Gentoo** | `dev-qt/qtbase` `dev-qt/qtdeclarative` `dev-qt/qtsvg` `kde-plasma/layer-shell-qt` `sys-apps/dbus` `sys-auth/polkit` `media-libs/libpulse` `media-video/wireplumber` `sys-power/upower` `sys-power/power-profiles-daemon` | `dev-build/cmake` `dev-build/ninja` `dev-lang/python` | `kde-plasma/libkscreen` `media-sound/easyeffects` |

The lists the installer uses are in the package files for
[Ubuntu](packaging/debian/control), [Fedora](packaging/ananke-linux.spec)
and [Arch](packaging/arch/PKGBUILD), and in
[install.sh](install.sh) for the others.

</details>

## 🚀 Install

```bash
git clone -b linux https://github.com/dotwizzy/project-ananke ananke-linux
cd ananke-linux
./install.sh --check          # only lists what is missing
./install.sh                  # asks, installs it, builds and installs Ananke
```

Run it as your normal user: it asks for administrator rights only to install,
and any answer but yes changes nothing. Add `--with-optional` to be offered the
optional programs too, and use `./install.sh --remove` to take Ananke away
again. It needs `bash`, which Alpine does not have by default.

To look around first without touching any hardware, open `ananke-linux --demo`.

<details>
<summary><b>Building it by hand</b></summary>

With the build packages above installed:

```bash
cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=RelWithDebInfo
cmake --build build && ctest --test-dir build --output-on-failure
./build/ananke-linux --demo
```

Only the package, without installing it:

- **Arch / CachyOS**: `cd packaging/arch && makepkg`
- **Fedora**: `packaging/build-rpm.sh`, which leaves it in `artifacts/`
- **Ubuntu**: `packaging/build-deb.sh`, which leaves it in `artifacts/`

On Fedora, `scripts/postinstall.sh` can also prepare a fresh system with Steam
and the NVIDIA driver. Read [POSTINSTALL](docs/POSTINSTALL.md) before using
`--apply`.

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

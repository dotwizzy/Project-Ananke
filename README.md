<div align="center">

<img src="docs/logo.png" width="120" alt="Project Ananke">

# Project Ananke — Legion edition

**_Organon theion pros to panton kratein_**

### A native control panel for Lenovo Legion laptops 🐉

One project, two native editions: **Windows 11** and **Linux**.
An independent alternative to Lenovo Vantage, Legion Zone and Legion Spectrum.

<img src="https://img.shields.io/badge/Windows-11-0078D4?style=for-the-badge&logo=windows11&logoColor=white" alt="Windows 11">
<img src="https://img.shields.io/badge/Linux-preview-FCC624?style=for-the-badge&logo=linux&logoColor=black" alt="Linux preview">
<img src="https://img.shields.io/badge/no_kernel_driver-EC4899?style=for-the-badge" alt="no kernel driver">
<img src="https://img.shields.io/badge/no_telemetry-4ADE80?style=for-the-badge" alt="no telemetry">
<img src="https://img.shields.io/badge/licence-GPL--3.0-3DA639?style=for-the-badge" alt="Licence: GPL-3.0-or-later">

<br><br>

<img src="docs/screenshots/overview.png" width="880" alt="Ananke's overview page: the Balanced profile, CPU and GPU temperatures, fan speed and quick switches">

<sub>The Windows edition. The Linux one keeps the same pages and layout.</sub>

</div>

> [!IMPORTANT]
> **Unofficial community project**, not made, endorsed or supported by Lenovo.
> It changes hardware settings: use it at your own risk, and read the
> [disclaimer](#%EF%B8%8F-disclaimer) first.

---

## 📖 What is this

In Greek myth Ananke is necessity, the force even the gods answer to. Here it
is a control panel: profiles, fans, keyboard lights, battery and display of a
Legion laptop in one small native app, whichever system you start.

The two editions share the name, the design, the `.ananke` lighting files and
one rule: **after a change, read back what really happened and show that.**
Under the hood they are separate programs, each written for its own system.

> 💻 Built and measured on a **Lenovo Legion 5 15AHP10** (machine type 83M0,
> Ryzen 7 260 + RTX 5060 Laptop). Other Legions are untested and may number
> their firmware calls differently — read
> [Will it work on mine?](#-will-it-work-on-mine) before installing.

---

## 🧭 Pick your edition

| | 🐧 Linux | 🪟 Windows |
|---|---|---|
| **Status** | 0.1.0, a preview | Released |
| **System** | Most distributions, not Debian; KDE Plasma on Wayland for the screen controls | Windows 11 |
| **Built with** | C++20 and Qt 6 | C# on the .NET Framework already in Windows |
| **Install** | [Run its installer](#-linux) | [Download it](https://github.com/dotwizzy/project-ananke/releases/latest) |
| **Code** | branch [`linux`](https://github.com/dotwizzy/project-ananke/tree/linux) | this branch, `main` |

| What you can do | 🐧 Linux | 🪟 Windows |
|---|:---:|:---:|
| Performance profiles | ✅ | ✅ |
| Custom CPU power, CPU and GPU temperature limits | ✅ | ✅ |
| Custom GPU power limits | ❌ no usable range from the driver | ✅ |
| Full fan speed and dust cleaning | ✅ timed, in Custom and on mains | ✅ |
| Custom fan curve | ❌ not exposed by the driver | ✅ |
| Spectrum keyboard: slots, effects, import and export | ✅ | ✅ |
| Windows key lock | ❌ not exposed by the driver | ✅ |
| Refresh rate and screen brightness | ✅ | ✅ |
| Conservation mode and rapid charge | ✅ | ✅ |
| Hybrid or iGPU-only graphics | ❌ not available | ✅ |
| Radeon settings | 🟡 mostly launch options for each game | ✅ AMD's global settings ¹ |
| Colour profiles, HDR and sound | ✅ | 🚧 [in the works](https://github.com/dotwizzy/project-ananke/pull/8) |

<sub>¹ Already in the code, not yet in the 3.2.0 download: build it yourself or
wait for the next release. The [changelog](CHANGELOG.md) lists everything still
unreleased.</sub>

---

## 🔎 Will it work on mine?

Honest answer: **maybe**, and you should expect to check. Only the Legion 5
15AHP10 (83M0) has been tested. Both editions have a way to look without
touching anything:

- 🐧 **Linux**: `ananke-linux --demo` shows simulated values and
  `ananke-cli --probe` only reads.
- 🪟 **Windows**: `tools\probe.ps1` only reads. See
  [Checking another Legion](#-checking-another-legion).

---

## 🐧 Linux

The Linux edition lives in the
[`linux`](https://github.com/dotwizzy/project-ananke/tree/linux) branch: a C++20
core, a Qt 6 interface and small D-Bus services that ask through polkit before
changing the hardware. It is a **preview**: what is proven and what is not is in
[STATUS.md](https://github.com/dotwizzy/project-ananke/blob/linux/docs/STATUS.md)
(in Italian).

### What it needs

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
[Ubuntu](https://github.com/dotwizzy/project-ananke/blob/linux/packaging/debian/control), [Fedora](https://github.com/dotwizzy/project-ananke/blob/linux/packaging/ananke-linux.spec)
and [Arch](https://github.com/dotwizzy/project-ananke/blob/linux/packaging/arch/PKGBUILD), and in
[install.sh](https://github.com/dotwizzy/project-ananke/blob/linux/install.sh) for the others.

</details>

### Install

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

### What it does

- ⚡ **Performance**: the five profiles and the limits the firmware declares.
- 🌀 **Fans**: speed and temperature charts, full speed and dust cleaning.
- 🌈 **Keyboard**: the six Spectrum slots, effects, brightness, Fn Lock and
  `.ananke` files.
- 🖥️ **Display and battery**: refresh rate with automatic undo, brightness,
  conservation mode and rapid charge.
- 🎨 **Colour, HDR and sound**: sRGB, panel EDID or your own ICC profile, desktop
  white in HDR, Easy Effects presets and an equaliser of your own.
- 🎛️ **Automation, tray panel and in-game overlay.**

Pictures, building by hand and the optional CachyOS tuning are in the
[Linux README](https://github.com/dotwizzy/project-ananke/blob/linux/README.md).


---

## 🪟 Windows

### What it needs

| | What | How you get it |
|---|---|---|
| **Required** | Windows 11, 64-bit, and an administrator account | |
| **Required** | .NET Framework 4 | Already part of Windows |
| For the GPU pages | The NVIDIA and AMD graphics drivers | Windows Update, Lenovo or the makers. Without one, only its readings and settings are missing. AMD Software (Adrenalin) is not needed |
| To build it | Nothing | The C# compiler is already part of Windows |

**There is nothing to download first.** The installer carries the whole program
inside itself: no runtime, no Visual C++ redistributable, no service and no
driver. It does not install graphics drivers.

### Install

Download **`Ananke-Setup.exe`** from
[Releases](https://github.com/dotwizzy/project-ananke/releases/latest) and run it. One UAC prompt, one
screen, done.

It goes into `C:\Program Files\Project Ananke`, registers under
**Settings → Installed apps**, and uninstalls like anything else. Autostart is
a choice, at install time and afterwards from the tray.

### ✨ What it does

<table>
<tr><td width="50%" valign="top">

#### ⚡ Performance
**Five profiles** — Quiet, Balanced, Performance, **Extreme**, Custom.

The **custom profile's limits**, with the ranges and choices the firmware
itself lists: CPU sustained and short boost, CPU and GPU temperature, GPU cTGP
and dynamic boost.

**Real power draw**, not just limits: the CPU package through the Windows
energy meters, the GPU through NVML, the whole machine on battery.

</td><td width="50%" valign="top">

#### 🌀 Cooling
A **real fan curve**. Ten levels, one per temperature step, with presets and a
safety floor the firmware itself will not undercut.

On the OMEN this needed a kernel driver and the project refused to ship one.
Lenovo puts it behind a BIOS call, so it is here and nothing was installed to
get it.

</td></tr>
<tr><td width="50%" valign="top">

#### 🌈 Keyboard
The keyboard's **six hardware profiles** — the ones Fn+Space cycles — read out
of the device and switchable from here.

Every **effect** the keyboard knows, each with its **speed, direction and
colours**, to write into any of the six. Each tile plays a preview under
the pointer. Plus **export and import** so a profile can be shared. 24 colour
zones.

Brightness, Windows key lock, touchpad lock.

</td><td width="50%" valign="top">

#### 🖥️ Display & battery
Hybrid, iGPU only, or automatic — read back from the firmware, not guessed.
Refresh rate, panel overdrive, brightness.

Battery **health**: capacity against design, cycle count, charge and discharge
rate. **Conservation and rapid charge.** The discrete GPU's temperature, load,
clock and power - read only while it is awake, so it is never woken to be
measured.

</td></tr>
<tr><td width="50%" valign="top">

#### 🧰 System & apps
The **Windows power mode**, optionally following the Lenovo profile.
**Keep awake**. Disk health.

**Automation**: a profile and a refresh rate for battery and for mains, and a
profile per game while it runs. What **starts with Windows**, and which apps
are **keeping the RTX awake** in hybrid mode.

**Quiet in full screen**: no Caps Lock, Fn key or message popups over a game
or a video.

</td><td width="50%" valign="top">

#### 🎛️ Tray panel & HUD
The everyday switches above the clock, like a phone's Quick Settings: profile,
full speed, dust cleaning, refresh rate, overdrive, Windows key, keyboard
brightness.

An **in-game overlay** with temperatures, clocks, fans and limits.

</td></tr>
<tr><td colspan="2" valign="top">

#### 🔴 Radeon
Every global setting of **AMD Software (Adrenalin)**, and **Adrenalin does
not have to be installed**: the AMD driver's own libraries do the work. Its
per-game profiles are left out on purpose.

**Games**: HYPR-RX and HYPR-RX Eco (and back to Custom, the switches as they
were), Fluid Motion Frames, Super Resolution,
Anti-Lag, Chill and its limits, Boost, Image Sharpening, a frame rate target,
vertical sync, shader cache reset. **Screen**: Vari-Bright and its five
levels, colour temperature, saturation, contrast, brightness and hue, Virtual
Super Resolution, GPU scaling and its mode, Video Super Resolution.
**Advanced**: anti-aliasing, morphological AA, anisotropic filtering, texture
filtering quality, tessellation, surface format optimization and OpenGL
triple buffering for older games. Above it all, the Radeon's temperature,
load, clock and memory, live.

Every change is read back, and when the driver moves another setting with it
(Boost turns Chill off, Super Resolution turns GPU scaling on) the message
says so.

</td></tr>
</table>

The interface follows **Windows' accent colour and light or dark mode** with a
tonal palette built from the accent, and switches with it live.

### 📸 A look around

Real screenshots from the Legion 5 15AHP10, with live readings and the
Windows accent colour of that machine, at the 2560 × 1555 the app draws on
its 2560 × 1600 panel.

<table>
<tr>
<td width="50%" valign="top">
<img src="docs/screenshots/performance.png" alt="Performance page: five profiles, CPU and GPU limits">
<b>Performance</b>: the five profiles, and the custom profile's CPU and GPU
limits within the ranges the firmware lists.
</td>
<td width="50%" valign="top">
<img src="docs/screenshots/fans.png" alt="Fans page: a ten-point fan curve">
<b>Fans</b>: a real ten-point curve for the CPU, GPU and board, full speed
and dust cleaning.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/screenshots/keyboard.png" alt="Keyboard page: effect tiles with speed, direction and colour selectors">
<b>Keyboard</b>: every effect with its speed, direction and colours, a
preview that plays under the pointer, and the six hardware slots.
</td>
<td width="50%" valign="top">
<img src="docs/screenshots/display.png" alt="Display and battery page">
<b>Display &amp; battery</b>: graphics mode, refresh rate, brightness,
battery health, conservation and rapid charge, the RTX at a glance.
</td>
</tr>
<tr>
<td colspan="2" valign="top">
<img src="docs/screenshots/radeon.png" alt="Radeon page: AMD Adrenalin settings without Adrenalin installed">
<b>Radeon</b>: HYPR-RX, Fluid Motion Frames, Super Resolution, Anti-Lag,
Chill, Boost and the rest of AMD Software's global settings, with Adrenalin
uninstalled.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/screenshots/system.png" alt="System page: power mode, automation, disks">
<b>System</b>: Windows power mode, keep awake, the in-game overlay, quiet in
full screen, automation and disk health.
</td>
<td width="50%" valign="top">
<img src="docs/screenshots/apps.png" alt="Apps page: startup apps and apps keeping the RTX awake">
<b>Apps</b>: what starts with Windows, and which programs keep the RTX awake
in hybrid mode.
</td>
</tr>
</table>

### 🔥 What this laptop turned out to allow

Measured, not guessed. `tools\probe.ps1` produces this for any machine.

| | 🤫 Quiet | ⚖️ Balanced | 🚀 Performance | 🎛️ Custom may be |
|---|---|---|---|---|
| CPU sustained | 45 W | 65 W | 80 W | **40–90 W** |
| CPU short term | 50 W | 85 W | 100 W | **45–100 W** |
| CPU peak | 60 W | 102 W | 125 W | **55–125 W** |
| GPU cTGP | 50 W | 60 W | 100 W | **50/60/80/90/100 W** |
| GPU dynamic boost | 10 W | 15 W | 15 W | **0/10/15 W** |

Fan ladder: `1800 2000 2100 2300 2500 3000 3300 3500 4000 4600` rpm.
Profile ceilings: Quiet 3300 · Balanced 3500 · Performance 4000 · **Extreme 4600**.

### 🧊 Safety — the part that matters

The fan curve rules here are not decoration. They come from holding this
machine under a steady load and watching where the fans settled:

| curve | settled |
|---|---|
| `1 1 1 1 1 1 1 1 3 5` — the minimum | 1250 rpm |
| `1 3 5 7 8 8 8 8 8 8` — a steep ramp | ✅ **1800 rpm** |
| `8 8 8 8 8 8 8 8 8 8` — flat at the top | ⚠️ **400 rpm** |

A flat table is accepted, reads back correctly, and **nearly stops the fans** —
the worst cooling from the loudest-looking curve. So Ananke will not write one:

- 🛡️ a curve must start low and climb
- 🛡️ it can never fall as the chip heats up
- 🛡️ it can never go below the floor the Lenovo tooling itself refuses to undercut
- 🛡️ if the CPU holds 96 °C for five seconds, the stock ramp goes back on its
  own and the tray says so

**Cooling should never be worse because Ananke was running.**

Two more things only measuring shows: below 36 °C the fans stop completely
(that is the chassis, not a fault), and above the last step the firmware takes
over and drives them harder than the curve asks. The curve is a floor for
cooling, never a cap on safety.

### ⌨️ Using it

| Key | What it does |
|---|---|
| `Fn`+`F9` | Open the window; press again to hide it |
| `Fn`+`Q` | Next profile, and the quick panel showing it |
| `Fn`+`R` | Switch between the lowest and highest refresh rate |
| `Fn`+`F4` | Mute or unmute every microphone, shown on the quick panel (with *Fn keys by Ananke* on) |
| `Fn`+`F8` | Airplane mode on and off (with *Fn keys by Ananke* on) |
| `Fn`+`F10` | Touchpad lock, with a popup (with *Fn keys by Ananke* on) |
| `Fn`+`F11` | Windows' display menu, the one `Win`+`P` opens (with *Fn keys by Ananke* on) |
| `Fn`+`Space` | Cycles the keyboard's six lighting profiles |
| `1` to `8` | Switch page |

`Fn`+`Q` and `Fn`+`Space` are not keys as far as Windows is concerned — the
embedded controller handles them and they send no scancode. Every laptop event
Ananke receives is written to `%LOCALAPPDATA%\ananke\events.log`, which is how
the rest get identified on a model nobody has tried yet.

Closing the window sends it to the tray. Quit from the tray menu.

### 🎨 Lighting templates

A profile is a small text file. Write one by hand, send it to somebody, import
it back.

👉 **[How to write a template](docs/lighting-templates.md)** — every effect
number, speed, direction and colour mode, with worked examples.
👉 **[example.ananke](docs/example.ananke)** — a full six-slot set to start from.

There is no community swapping Lenovo Spectrum profiles, because Lenovo's own
software has no way to get one out of itself. This format exists so there can
be one.

### 🔬 How it works

Everything goes through the **Lenovo BIOS WMI interface** under `root\WMI` —
the same one the OEM software uses — plus **HID** for the keyboard. No embedded
controller poking, no kernel driver, nothing installed beyond one executable.

That interface reports zero instances to a normal user, so the program runs
elevated. It gets there through a scheduled task registered at install time,
which is how you get high privileges without a UAC prompt on every start, and
it is the route the OEM software takes too.

<details>
<summary><b>🧭 Things that had to be learned the hard way</b></summary>

- `GetCPUTemp` and `GetGPUTemp` **return zero** with a success code.
  `GetFeatureValue` is the path that works.
- `GetFeatureValue` answers zero for **every power limit**; the limits live in
  `LENOVO_CAPABILITY_DATA_01`.
- `SupportedPowerModes` bit 3 is **Extreme**, and Custom is **bit 16**. Reading
  bit 3 as "custom" hides both.
- There is **one fan table**, not three — writing it changes all three
  sensor and fan pairs.
- The six on-screen lighting presets are **not** the six WMI "state types".
  They live in the keyboard, over HID.
- The BIOS backlight level is **not** the brightness the hardware uses. The
  keyboard counts 0 to 9 and ignores the other one.
- The Spectrum keyboard **answers one request behind**, so every read is
  checked against its own question before it is believed.

All of it, with the measurements, is in
**[docs/hardware-83M0.md](docs/hardware-83M0.md)**.

</details>

#### 🚧 Not done yet

- **🗺️ Choosing which zones an effect covers.** Writing zones already works —
  Ananke reads a profile's 24-zone list and hands it back untouched. What is
  missing is knowing what those zones *are*. The keyboard gives 24 numbers and
  nothing else: nothing says that 7 is the function row or 19 the numpad, and
  offering 24 numbered checkboxes to guess at would be worse than offering
  nothing. Three steps, in order:
  1. **Map them.** Opcodes `0xC4` (zone count) and `0xC5` (layout pages) are
     not used yet. Then confirm by eye — light zone 1 alone, look, write it
     down, twenty-four times. Tedious, and the only honest way; the result is
     a reference file for this model, like the fan measurements.
  2. **More than one effect per profile.** The format already carries a list;
     Ananke writes a single effect covering all 24. "WASD red, everything else
     blue" is two effects in one profile, each with its own slice.
  3. **A keyboard to click on.** Pointless before step 1.
- **CPU undervolting.** The firmware publishes AMD Precision Boost Overdrive
  limits with real ranges, and the probe already reads them. Writing them waits
  until the safety behaviour around it is as deliberate as the fan curve's.
- **Panel controls.** `LENOVO_PANEL_METHOD` has no instance on this machine.

### 🔎 Checking another Legion

Honest answer: **maybe**, and you should expect to check. Only the 83M0 has been
tested.

Run the probe first. It is read-only — it calls no `Set_*` method and writes
nothing to the firmware:

```powershell
powershell -ExecutionPolicy Bypass -File tools\probe.ps1
```

It needs an elevated prompt and produces `docs\probe-report.txt`. If something
reads wrong, open an issue with your exact model and that report attached.

There is also a **write** verification that exercises every control and puts it
back — 19 checks, all passing on this machine:

```powershell
.\tools\verify.ps1
```

And a self test that prints every reading in one place:

```powershell
.\build.ps1 -SelfTest
```

The Radeon page has its own tool. Alone it only reads; `-Write` changes every
Radeon setting, reads it back, lists any other setting the driver moved with
it and restores everything — 77 checks, all passing here without Adrenalin
installed, run as administrator (without elevation the three settings kept
in the driver's registry are skipped). `-Display` adds the three settings
that change the display mode and blank the screen for a moment:

```powershell
.\tools\radeon.ps1 -Write
```

### 🔨 Building

```powershell
.\build.ps1
```

Hardware-independent checks can run on any Windows machine:

```powershell
.\tests\run.ps1
```

No SDK required. It compiles with the C# compiler shipped inside Windows
(.NET Framework 4.0, `csc.exe`), which is why the project has nothing to
download and why CI needs nothing but a Windows runner.

```
src\          hardware layer, keyboard, theme, drawn controls, windows
installer\    the setup program, built by the same script
tools\        probe, verify, radeon, lighting, self test, screenshots
docs\         measurements, lighting templates
```

Output: `dist\Ananke\` and `dist\Ananke-Setup.exe`.

---

## ⚠️ Disclaimer

- Ananke is an independent, non-commercial community project. It is **not
  affiliated with, authorised, sponsored or endorsed by Lenovo** or by any other
  company named here.
- Lenovo, Legion, Vantage, AMD, Radeon, Ryzen, NVIDIA, GeForce, Windows, HP,
  OMEN and other names are trademarks of their owners. They appear only to say
  what Ananke works with or where it comes from.
- It changes power limits, fans, charging, lighting and display settings. A
  wrong setting or a bug can cause instability, data loss or damage, and may
  matter for your warranty. **You use it at your own risk.**
- It comes **without any warranty**, to the extent the law allows, as sections
  15 and 16 of the [licence](LICENSE) say.
- Before posting a report, look through it and remove serial numbers, user names
  and anything else that is yours alone. Please do not attach vendor files.

---

## 🙏 Credits

This program exists because other people did hard work in public and wrote it
down. The full list, with what came from where, is in
**[CREDITS.md](CREDITS.md)**. The short version:

| | |
|---|---|
| 🌀 [**Project Ananke**](https://github.com/dotwizzy/project-ananke) | by **dotwizzy** — the original, for HP OMEN. The interface, the drawn controls, the theme, the installer, and the idea that a control panel can be 150 KB and install nothing. Everything outside the hardware layer descends from it. |
| 🐉 [**Lenovo Legion Toolkit**](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit) | by **Bartosz Cichecki** and the **LLT Team** — where the Lenovo firmware interface was learned. Which classes exist, what their methods are called, how the capability tables are laid out, how a fan table is packed, the Spectrum HID protocol, and the safe minimum fan curve. GPL-3.0. |
| 🐧 [**OmenCtl**](https://github.com/dotwizzy/OmenCtl) / [**omenctl-omen15**](https://github.com/dotwizzy/omenctl-omen15) | the Linux ancestors, and the reason this program separates a hardware layer from an interface layer at all. |
| 🐧 [**LenovoLegionLinux**](https://github.com/johnfanv2/LenovoLegionLinux) | by **johnfanv2** — the kernel-side work on the same firmware. |
| 🧩 [**hp-wmi**](https://git.kernel.org/pub/scm/linux/kernel/git/torvalds/linux.git/tree/drivers/platform/x86/hp/hp-wmi.c) | **Matthew Garrett**, **Anssi Hannula**, Red Hat and everyone who added OMEN support — where the original edition learned its interface. |
| 🔌 **OmenCore**, [**PawnIO**](https://github.com/namazso/PawnIO) | for making the driver trade-off explicit, which is why neither edition ships one. |
| 🎮 **NVML**, **Windows performance counters** | the readings that are not the firmware's. |

No code was copied from LLT — the hardware layer here is written from scratch
against .NET Framework 4.0, which shares nothing with LLT's .NET 9 — but the
interface knowledge came from reading it, and that deserves saying out loud
rather than in a footnote.

---

## ⚖️ Licence

**[GNU General Public License v3.0 or later](LICENSE)** (`GPL-3.0-or-later`).
Copyright © 2026 dotwizzy.

You can use, study, change and share Ananke. If you distribute it, or a
program built from it, you give its source to the people who receive it under
the same licence, and you keep the notices and the credits.

Why this one: this edition learned its interface from Lenovo Legion Toolkit,
which is GPL-3.0, and the original learned its from the GPL-2.0 `hp-wmi`
driver. Interface facts are not copyrightable, so nothing forced the choice —
but the people in the credits above shared their work on the condition that it
stays open, and Ananke does the same. It also means nobody can take this
program, close it and sell it as their own.

The vendor libraries Ananke calls at runtime (NVML, ADLX, ADL, Ryzen Master)
ship with their drivers and keep their own licences; none of them is included
here.

<div align="center">

---

**_Organon theion pros to panton kratein_** — a divine instrument for mastering all things

</div>

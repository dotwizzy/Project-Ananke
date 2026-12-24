Name:           ananke-linux
Version:        0.1.0
Release:        43%{?dist}
Summary:        Control panel for the Lenovo Legion 5 15AHP10 (83M0)
License:        GPL-3.0-or-later
Source0:        %{name}-%{version}.tar.gz
BuildRequires:  gcc-c++
BuildRequires:  cmake
BuildRequires:  ninja-build
BuildRequires:  qt6-qtbase-devel
BuildRequires:  qt6-qtdeclarative-devel
BuildRequires:  layer-shell-qt
BuildRequires:  python3
BuildRequires:  dbus-daemon
BuildRequires:  systemd
BuildRequires:  systemd-rpm-macros
BuildRequires:  polkit
Requires:       qt6-qtdeclarative
Requires:       qt6-qtsvg
Requires:       layer-shell-qt
Recommends:     libkscreen
Requires:       polkit
Requires:       pulseaudio-utils
Requires:       wireplumber
Recommends:     easyeffects
Requires:       upower
Requires(posttrans): systemd
Requires(preun): systemd
ExclusiveArch:  x86_64

%description
Hardware diagnostics and a Qt Quick interface for the Legion 83M0.
An on-demand D-Bus service exposes Standard, Conservation and Rapid charge
with per-request administrator authorization.

%prep
%autosetup

%build
%cmake -DANANKE_BUILD_GUI=ON -DBUILD_TESTING=ON -DANANKE_BUILD_HARDWARE_SERVICE=ON
%cmake_build

%check
ctest --test-dir %{_vpath_builddir} --output-on-failure

%install
%cmake_install

%posttrans
%systemd_posttrans_with_restart ananke-hardware.service ananke-spectrum.service

%preun
%systemd_preun ananke-hardware.service ananke-spectrum.service

%files
%doc README.md CREDITS.md PLAN.md docs/POSTINSTALL.md docs/STATUS.md docs/PROVENANCE.md docs/HARDWARE_SERVICE.md
%license LICENSE NOTICE.md
%{_bindir}/ananke-cli
%{_bindir}/ananke-linux
%{_datadir}/applications/io.github.dotwizzy.AnankeLinux.desktop
%{_datadir}/icons/hicolor/*/apps/io.github.dotwizzy.AnankeLinux.png

%{_libexecdir}/ananke-hardware-service
%{_libexecdir}/ananke-display-preview
%{_libexecdir}/ananke-spectrum-service
%{_prefix}/lib/systemd/system/ananke-spectrum.service
%{_datadir}/dbus-1/system-services/io.github.dotwizzy.AnankeLinux.Spectrum.service
%{_prefix}/lib/systemd/system/ananke-hardware.service
%{_datadir}/dbus-1/system-services/io.github.dotwizzy.AnankeLinux.Hardware.service
%{_datadir}/dbus-1/system.d/io.github.dotwizzy.AnankeLinux.Hardware.conf
%{_datadir}/polkit-1/actions/io.github.dotwizzy.ananke-linux.policy

%changelog
* Thu Dec 24 2026 Ananke Linux maintainers - 0.1.0-43
- Require qt6-qtsvg, which draws the icons.
- Check the backlight after HDR is turned off and offer the desktop white
  level used in HDR.
- Ship CREDITS and the GPL-3.0-or-later licence.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-39
- Release the graphics context, scene caches and free heap when the window
  goes back to the tray, instead of keeping the largest size reached.
- Start the services under a UTF-8 locale, silencing Qt's warning on every
  activation.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-38
- Let the hardware and Spectrum services exit after two idle minutes; the
  bus starts them again on the next call.
- Remove the unused Windows profile codes, limit, fan curve and thermal
  guard helpers from the core.
- Build without warnings under -Wextra -Wshadow -Wconversion.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-37
- Create each page only while it is on screen and none while the window is
  in the tray, keeping the Fans chart tab and the Radeon section.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-36
- Show the RTX temperature and power from nvidia-smi on the Overview, quick
  panel, overlay and fan chart, only when reading cannot keep it awake.
- Read brightness and input only on the pages that show them, and the fan
  override countdown only while one runs.
- Follow power profile changes through PropertiesChanged instead of a
  3-second poll, and announce only real changes.
- Refuse a sustained CPU limit above the boost limit before authorization.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-35
- Add Easy Effects autoload rules for HDMI and Bluetooth outputs as Ananke
  sees them, so they get the preset without the Lenovo speaker filter.
- Give vkBasalt launch options Ananke's own per-effect config files.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-34
- Turn the Radeon page into documented per-game launch options (gamescope,
  Mesa, MangoHud, vkBasalt) and mark Adrenalin features without a Linux
  equivalent instead of showing inactive switches.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-33
- Keep the Lenovo speaker tuning on the built-in speakers only: Easy Effects
  autoload rules give headphones the same preset without the filter, and
  other outputs have it taken off while Ananke runs.
- Queue concurrent Spectrum requests instead of rejecting them.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-32
- Build the Nahimic profiles only from values Lenovo's files declare: drop
  the estimated treble boost and the derived compressor makeup gain.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-31
- Replace the speaker correction switch with a Lenovo speaker tuning choice:
  Off, factory filter only, or the filter with Nahimic's Music, Movie,
  Gaming or Calls profile rebuilt from Lenovo's declared values.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-30
- Run Lenovo's speaker correction at factory level, as on Windows, behind
  the -1 dBFS limiter, and upgrade the presets release 29 wrote.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-29
- Offer Lenovo's factory colour profiles, an HDR colour profile choice and
  Lenovo's factory speaker correction with safe gain staging.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-28
- Add an editable ten-band custom equaliser preset with automatic headroom.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-27
- Show NVMe drive health, RTX telemetry that never holds the GPU awake,
  KDE quiet-in-full-screen, a Mesa shader cache reset and HDR calibration.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-26
- Offer refresh rates as choices and draw the equaliser preset curves.
- Read the panel's HDR luminance from its EDID.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-25
- Port the Windows switch, slider, wavy fan bar, battery gauge and grouped rows.
- Theme drop-down lists and mark selected choices as in the Windows release.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-24
- Plot fan RPM and temperature history and display measured power and firmware limits.
- Use the Wayland overlay layer for the in-game telemetry window.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-23
- Recover Spectrum state after logind resume and discard pre-sleep requests.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-22
- Control Fn Lock on the Legion 83M0 using the Lenovo driver.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-18
- Add Lenovo Extreme and Custom profiles and editable firmware limits.
- Add timed maximum fan and dust cleaning cycles with automatic release.
- Add HDR switching on the internal KDE output.
- Use PipeWire for output controls and open Easy Effects for equalization.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-17
- Add per-game power rules and preserve manual profile changes on exit.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-16
- Add an opt-in refresh-rate rule for battery and mains on KDE Wayland.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-15
- Add opt-in power source profile rules and connect supported Performance profiles.
- Show GPU firmware limits and Fedora disk usage.
- Pause dashboard polling while the application is hidden.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-14
- Add microphone mute and touchpad lock to Keyboard and the quick panel.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-13
- Add the Windows Ananke icon and Plasma system tray integration.
- Add an animated quick panel, a telemetry overlay and opt-in autostart.
- Add Keep awake and connect the Overview profile and refresh tiles.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-12
- Write Spectrum effects and import or export the Windows lighting format.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-11
- Add Spectrum slot selection and brightness with hardware readback.
- Match the Windows keyboard layout and animated effect previews.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-10
- Accept short Spectrum status replies returned by Linux hidraw.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-9
- Show the active Spectrum keyboard slot and brightness.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-8
- Control internal screen brightness through KDE with readback.
- Open the System page from the Overview profile tile.

* Sun Nov 15 2026 Ananke Linux maintainers - 0.1.0-7
- Select desktop power profiles through the system Power Profiles API.

* Wed Nov 11 2026 Ananke Linux maintainers - 0.1.0-6
- Preview the internal panel refresh rate with timed rollback.

* Wed Nov 11 2026 Ananke Linux maintainers - 0.1.0-5
- Show the active internal panel mode and refresh rates on KDE Wayland.

* Wed Nov 11 2026 Ananke Linux maintainers - 0.1.0-4
- Add Rapid charge with a verified transition through Standard.
- Restart the active hardware service after an RPM upgrade.

* Wed Nov 11 2026 Ananke Linux maintainers - 0.1.0-3
- Connect charge conservation to the GUI with polkit and readback.

* Wed Nov 11 2026 Ananke Linux maintainers - 0.1.0-2
- Add a polkit-authorized D-Bus command for charge mode.

* Tue Nov 10 2026 Ananke Linux maintainers - 0.1.0-1
- Initial private diagnostic preview; no hardware writes.

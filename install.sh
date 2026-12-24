#!/usr/bin/env bash
# Ananke Linux installer. It recognises the system or its package manager,
# shows what is missing, asks, then builds this folder and installs it:
#   Ubuntu, Fedora, Arch and relatives   as a normal package
#   Fedora Atomic (Bazzite, Silverblue)  as a layered package
#   openSUSE, Void, Alpine, Gentoo, ...  file by file, with a list to undo it
set -Eeuo pipefail
export LC_ALL=C.UTF-8
tree=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)
MODE=install YES=0 OPTIONAL=0 SOURCE=0
MANIFEST=/usr/share/ananke-linux/installed-files
usage() {
    cat <<'USAGE'
Ananke Linux installer
  ./install.sh                  show what is needed, ask, build and install
  ./install.sh --check          only show what is needed; changes nothing
  ./install.sh --remove         remove Ananke; your settings stay
  ./install.sh --with-optional  also offer the optional programs
  ./install.sh --from-source    install file by file even where a package exists
  ./install.sh --yes            do not ask (for scripts)

Run it as your normal user: it asks for administrator rights only to install.
USAGE
}
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
say() { printf '%s\n' "$*"; }
while (($#)); do
    case "$1" in
        --check) MODE=check ;;
        --remove) MODE=remove ;;
        --yes|-y) YES=1 ;;
        --with-optional) OPTIONAL=1 ;;
        --from-source) SOURCE=1 ;;
        --help|-h) usage; exit 0 ;;
        *) die "Unknown argument: $1" ;;
    esac
    shift
done
[[ $EUID != 0 ]] || die 'Run it as your normal user, not as root'
[[ $(uname -m) == x86_64 ]] || die 'Only x86_64 is supported'

# ------------------------------------------------------- which system is this
# os-release is read as text, never sourced.
os_value() { [[ ! -r /etc/os-release ]] || sed -n "s/^$1=//p" /etc/os-release | tr -d "\"'"; }
found() { command -v "$1" >/dev/null 2>&1; }
name=$(os_value PRETTY_NAME); name=${name:-this system}
ids=" $(os_value ID) $(os_value ID_LIKE) "
like() { local id; for id in "$@"; do [[ $ids != *" $id "* ]] || return 0; done; return 1; }
debian_no="$name is based on Debian, which Ananke does not support. Ubuntu and its relatives are"
if [[ -e /run/ostree-booted ]]; then
    found rpm-ostree && like fedora || die "$name has a read-only system this installer does not know"
    family=atomic
elif like nixos guix; then die "$name builds its system from its own configuration: this installer cannot be used there"
elif like steamos; then die "$name has a read-only system that updates replace: this installer cannot be used there"
elif like ubuntu; then family=ubuntu
elif like debian; then die "$debian_no"
elif like arch; then family=arch
elif like fedora; then family=fedora
elif like suse opensuse; then family=suse
elif like void; then family=void
elif like alpine; then family=alpine
elif like gentoo; then family=gentoo
# An unknown name: go by the package manager.
elif found pacman; then family=arch
elif found dnf; then family=fedora
elif found zypper; then family=suse
elif found xbps-install; then family=void
elif found apk; then family=alpine
elif found emerge; then family=gentoo
elif found apt-get; then die "$debian_no"
else family=other; fi

if [[ $family == other || $family == suse || $family == void || $family == alpine || $family == gentoo ]]; then SOURCE=1; fi
[[ $family != atomic ]] || SOURCE=0
if ((SOURCE)) && found findmnt && [[ ",$(findmnt -n -o OPTIONS -T /usr)," == *,ro,* ]]; then
    die "$name has a read-only system, which this installer does not support"
fi
as_root() {
    if found sudo; then sudo "$@"; elif found doas; then doas "$@"
    else die 'sudo or doas is needed to install'; fi
}

# ---------------------------------------------------------- what Ananke needs
# Where there is a package, its own files are the one list of what is needed.
pkgbuild_array() { bash -c 'source "$1"; eval "printf \"%s\n\" \"\${$2[@]}\""' _ "$tree/packaging/arch/PKGBUILD" "$1"; }
spec_field() { sed -nE "s/^$1:[[:space:]]*([^ ]+).*/\1/p" "$tree/packaging/ananke-linux.spec"; }
control_field() { # names only: no versions, build profiles or substitutions
    awk -v field="$1:" '/^[A-Za-z-]+:/ { on = ($1 == field); sub(/^[^:]*:/, "") } on' "$tree/packaging/debian/control" |
        tr ',' '\n' | sed -E 's/[(<|].*//; s/[[:space:]]//g' | grep -vE '^$|^\$|^debhelper-compat$'
}
offered() { return 0; }
confirm=()
case "$family" in
    arch)
        build=(base-devel $(pkgbuild_array makedepends)); run=($(pkgbuild_array depends))
        optional=(kscreen easyeffects lsp-plugins-lv2)
        have() { [[ -z $(pacman -T "$1") ]] || pacman -Qg "$1" >/dev/null 2>&1; }
        ((YES == 0)) || confirm=(--noconfirm)
        get() { as_root pacman -S --needed "${confirm[@]}" "$@"; } ;;
    fedora)
        build=(rpm-build $(spec_field BuildRequires)); run=($(spec_field Requires))
        optional=($(spec_field Recommends))
        have() { rpm -q --whatprovides "$1" >/dev/null 2>&1; }
        offered() { [[ -n $(dnf -q repoquery --whatprovides "$1" 2>/dev/null) ]]; }
        ((YES == 0)) || confirm=(-y)
        get() { as_root dnf install "${confirm[@]}" "$@"; } ;;
    atomic)
        # Built in a throwaway container; rpm-ostree brings what it needs to run.
        build=(podman); run=(); optional=()
        have() { found "$1"; }
        get() { die 'podman is needed to build Ananke here'; }
        ((YES == 0)) || confirm=(-y) ;;
    ubuntu)
        build=(build-essential debhelper $(control_field Build-Depends)); run=($(control_field Depends))
        optional=($(control_field Recommends) easyeffects)
        have() {
            [[ $(dpkg-query -W -f '${db:Status-Status}' "$1" 2>/dev/null) == installed ]] ||
                { [[ $1 == power-profiles-daemon ]] && have tuned-ppd; }   # they replace each other
        }
        offered() { [[ $(apt-cache policy "$1" 2>/dev/null) == *'Candidate: '[!\(]* ]]; }
        ((YES == 0)) || confirm=(-y)
        get() { as_root apt-get install "${confirm[@]}" "$@"; } ;;
    suse)
        build=(gcc-c++ cmake ninja qt6-base-devel qt6-declarative-devel python3 dbus-1-daemon)
        run=(qt6-declarative-imports qt6-wayland libQt6Svg6 layer-shell-qt6-imports polkit
             pulseaudio-utils wireplumber upower)
        optional=(libkscreen6-plugin easyeffects)
        have() { rpm -q --whatprovides "$1" >/dev/null 2>&1; }
        ((YES == 0)) || confirm=(--non-interactive)
        get() { as_root zypper "${confirm[@]}" install "$@"; } ;;
    void)
        build=(base-devel cmake ninja qt6-base-devel qt6-declarative-devel python3)
        run=(qt6-base qt6-declarative qt6-svg qt6-wayland layer-shell-qt dbus polkit
             pulseaudio-utils wireplumber upower power-profiles-daemon)
        optional=(libkscreen easyeffects)
        have() { xbps-query "$1" >/dev/null 2>&1; }
        ((YES == 0)) || confirm=(-y)
        get() { as_root xbps-install -S "${confirm[@]}" "$@"; } ;;
    alpine)
        build=(build-base cmake samurai qt6-qtbase-dev qt6-qtdeclarative-dev python3)
        run=(qt6-qtbase qt6-qtdeclarative qt6-qtsvg qt6-qtwayland layer-shell-qt dbus polkit
             pulseaudio-utils wireplumber upower power-profiles-daemon)
        optional=(libkscreen easyeffects)
        have() { apk info -e "$1" >/dev/null 2>&1; }
        confirm=(-i); ((YES == 0)) || confirm=()
        get() { as_root apk add "${confirm[@]}" "$@"; } ;;
    gentoo)
        build=(dev-build/cmake dev-build/ninja dev-lang/python)
        run=(dev-qt/qtbase dev-qt/qtdeclarative dev-qt/qtsvg kde-plasma/layer-shell-qt
             sys-apps/dbus sys-auth/polkit media-libs/libpulse media-video/wireplumber sys-power/upower
             sys-power/power-profiles-daemon)
        optional=(kde-plasma/libkscreen media-sound/easyeffects)
        have() { compgen -G "/var/db/pkg/$1-[0-9]*" >/dev/null; }
        confirm=(--ask); ((YES == 0)) || confirm=()
        get() { as_root emerge --noreplace "${confirm[@]}" "$@"; } ;;
    other)
        build=(c++ cmake); run=(); optional=()
        have() { found "$1"; }
        get() { die "Install these with your package manager first: $*"; } ;;
esac
missing() { local p; for p in "$@"; do have "$p" || printf '%s\n' "$p"; done | sort -u; }

ask() { # question; anything but yes means no
    ((YES == 0)) || return 0
    [[ -t 0 ]] || die 'No terminal to ask on; use --yes to go on without questions'
    local answer; read -r -p "$1 [y/N] " answer || answer=
    [[ $answer == [yY] || $answer == [yY][eE][sS] ]]
}
reload_services() { # tell D-Bus, and systemd where there is one
    if [[ -d /run/systemd/system ]]; then
        as_root systemctl daemon-reload || true
        as_root systemctl reload dbus.service 2>/dev/null || true
        # Only a service left running by the previous version needs a restart.
        [[ ${1:-} == stop ]] || as_root systemctl try-restart ananke-hardware.service ananke-spectrum.service || true
    elif [[ -S /run/dbus/system_bus_socket ]] && found dbus-send; then
        as_root dbus-send --system --type=method_call --dest=org.freedesktop.DBus / \
            org.freedesktop.DBus.ReloadConfig || true
    fi
}
listed_files() { # only Ananke's own paths, whatever the list says
    [[ ! -r $MANIFEST ]] || grep -E '^/usr/[A-Za-z0-9._/-]*[Aa]nanke[A-Za-z0-9._/-]*$' "$MANIFEST" | grep -vF '/../' || true
}

# ------------------------------------------------------------------- removing
if [[ $MODE == remove ]]; then
    ask 'Remove Ananke? Your settings stay.' || { say 'Nothing was changed.'; exit 0; }
    if [[ -r $MANIFEST ]]; then
        [[ ! -d /run/systemd/system ]] || as_root systemctl stop ananke-hardware.service ananke-spectrum.service || true
        mapfile -t files < <(listed_files)
        ((${#files[@]} == 0)) || as_root rm -f -- "${files[@]}"
        as_root rmdir -- /usr/lib/ananke-linux /usr/share/ananke-linux 2>/dev/null || true
        reload_services stop
    else
        case "$family" in
            arch) as_root pacman -R "${confirm[@]}" ananke-linux ;;
            fedora) as_root dnf remove "${confirm[@]}" ananke-linux ;;
            atomic) as_root rpm-ostree uninstall ananke-linux; say 'Restart the computer to finish.' ;;
            ubuntu) as_root apt-get remove "${confirm[@]}" ananke-linux ;;
            *) die 'Ananke is not installed' ;;
        esac
    fi
    say 'Ananke was removed.'
    exit 0
fi

# -------------------------------------------------------------------- report
show() { # title packages...
    local title=$1; shift
    if (($#)); then say "$title"; printf '   %s\n' "$@"; else say "$title none missing"; fi
}
mapfile -t need_build < <(missing "${build[@]}")
mapfile -t need_run < <(missing "${run[@]}")
mapfile -t need_optional < <(missing "${optional[@]}")

say "Ananke Linux on $name"
say
if [[ $family == other ]]; then
    say 'This package manager is not one Ananke knows, so please check that you have:'
    say '   Qt 6.5 or newer with its development files: base, declarative, svg, wayland'
    say '   the LayerShellQt module of KDE Plasma 6'
    say '   D-Bus, polkit, WirePlumber, pactl and UPower'
fi
show 'Needed to run:' "${need_run[@]}"
show 'Needed to build:' "${need_build[@]}"
show 'Optional (display controls on KDE, sound presets):' "${need_optional[@]}"
say
model=$(cat /sys/class/dmi/id/product_name 2>/dev/null || true)
[[ $model == 83M0 ]] || say "NOTE: this computer is \"${model:-unknown}\". Ananke is tested only on the Legion 5 15AHP10 (83M0)."
modinfo lenovo-wmi-gamezone >/dev/null 2>&1 ||
    say "NOTE: kernel $(uname -r) has no lenovo-wmi-gamezone driver. Profiles and limits need Linux 6.17 or newer, fan controls 7.0."
[[ ${XDG_CURRENT_DESKTOP:-} == *KDE* && ${XDG_SESSION_TYPE:-} == wayland ]] ||
    say 'NOTE: this is not KDE Plasma on Wayland: screen, HDR and touchpad controls will be unavailable.'
[[ $family != atomic ]] ||
    say 'NOTE: Ananke is built in a temporary Fedora container, which is downloaded, and starts after a restart. This path has not been tried on a real system yet.'
[[ $MODE == install ]] || exit 0

# ----------------------------------------------------------------- installing
found sudo || found doas || die 'sudo or doas is needed to install'
ask 'Install what is missing, then build and install Ananke?' || { say 'Nothing was changed.'; exit 0; }
[[ $family != ubuntu ]] || { say 'Updating the package list...'; as_root apt-get update -qq; }
unavailable=()
for p in "${need_run[@]}" "${need_build[@]}"; do offered "$p" || unavailable+=("$p"); done
((${#unavailable[@]} == 0)) || die "This release does not offer: ${unavailable[*]}. It is probably too old for Ananke."
if ((${#need_run[@]} + ${#need_build[@]})); then get "${need_run[@]}" "${need_build[@]}"; fi
if ((OPTIONAL && ${#need_optional[@]})) && ask 'Install the optional programs too?'; then get "${need_optional[@]}"; fi

work=$(mktemp -d)
trap 'rm -rf -- "$work"' EXIT
log=$work/build.log
mkdir -p "$work/out"
say 'Building and testing: this takes a few minutes...'
build_files() {
    local generator=()
    ! found ninja || generator=(-G Ninja)
    cmake -S "$tree" -B "$work/build" "${generator[@]}" -DCMAKE_BUILD_TYPE=RelWithDebInfo \
        -DCMAKE_INSTALL_PREFIX=/usr -DCMAKE_INSTALL_LIBEXECDIR=lib/ananke-linux \
        -DANANKE_BUILD_GUI=ON -DANANKE_BUILD_HARDWARE_SERVICE=ON -DBUILD_TESTING=ON &&
    cmake --build "$work/build" --parallel &&
    ctest --test-dir "$work/build" --output-on-failure &&
    DESTDIR=$work/stage cmake --install "$work/build" --strip || return 1
    # The demo must open: a missing QML module only shows up when it starts.
    # It gets its own folders, so it cannot meet an Ananke already running.
    local home=$work/home status=0
    mkdir -p "$home/tmp"; chmod 700 "$home"
    env -u DBUS_SESSION_BUS_ADDRESS -u WAYLAND_DISPLAY -u DISPLAY HOME="$home" TMPDIR="$home/tmp" \
        XDG_RUNTIME_DIR="$home" XDG_CONFIG_HOME="$home/c" XDG_CACHE_HOME="$home/k" XDG_DATA_HOME="$home/d" \
        QT_QPA_PLATFORM=offscreen QT_QUICK_BACKEND=software \
        timeout 6 "$work/build/ananke-linux" --demo || status=$?
    ((status == 124 || status == 143)) || { echo "The interface did not open (status $status): a Qt module is probably missing."; return 1; }
}
build_package() {
    if ((SOURCE)); then build_files; return; fi
    case "$family" in
        arch) (cd "$tree/packaging/arch" && BUILDDIR=$work PKGDEST=$work/out SRCDEST=$work makepkg -f) ;;
        fedora) bash "$tree/packaging/build-rpm.sh" "$work/out" ;;
        atomic)
            local release; release=$(os_value VERSION_ID)
            podman run --rm --security-opt label=disable -v "$tree:/src:ro" -v "$work/out:/out" \
                "registry.fedoraproject.org/fedora:${release%%.*}" bash -c \
                'dnf -y install rpm-build "$@" && bash /src/packaging/build-rpm.sh /out' _ $(spec_field BuildRequires) ;;
        ubuntu) bash "$tree/packaging/build-deb.sh" "$work/out" ;;
    esac
}
if ! build_package > "$log" 2>&1; then
    tail -n 40 "$log" >&2
    cp -- "$log" "$tree/ananke-build.log" 2>/dev/null || true
    die 'The build failed and Ananke was not installed. Full log: ananke-build.log'
fi

install_files() {
    local file mode old=() new=()
    mapfile -t old < <(listed_files)
    mapfile -t new < <(cd "$work/stage" && find usr -type f | sort | sed 's|^|/|')
    ((${#new[@]})) || die 'The build produced no files'
    # Never replace a file somebody else put there.
    for file in "${new[@]}"; do
        [[ ! -e $file && ! -L $file ]] || printf '%s\n' "${old[@]}" | grep -Fx -- "$file" >/dev/null ||
            die "$file already exists and is not from this installer. If Ananke is installed as a package, remove that first."
    done
    printf '%s\n' "${new[@]}" "$MANIFEST" > "$work/manifest"
    # The list goes first, so that even a half-done install can be removed.
    as_root mkdir -p -- "${MANIFEST%/*}"
    as_root install -m 644 -- "$work/manifest" "$MANIFEST"
    for file in "${new[@]}"; do
        mode=644; [[ ! -x $work/stage$file ]] || mode=755
        as_root mkdir -p -- "${file%/*}"
        as_root install -m "$mode" -- "$work/stage$file" "$file"
    done
    for file in "${old[@]}"; do
        grep -Fx -- "$file" "$work/manifest" >/dev/null || as_root rm -f -- "$file"
    done
    ! found restorecon || as_root restorecon -F "${new[@]}" 2>/dev/null || true
    reload_services
}
if ((SOURCE)); then
    install_files
else
    mapfile -t packages < <(find "$work/out" -type f \( -name 'ananke-linux-[0-9]*.pkg.tar.*' -o -name 'ananke-linux-[0-9]*.x86_64.rpm' -o -name 'ananke-linux_*.deb' \))
    ((${#packages[@]} == 1)) || die 'The build did not produce exactly one package'
    package=${packages[0]}
    case "$family" in
        arch) as_root pacman -U "${confirm[@]}" "$package" ;;
        # The same version built again must replace the installed one.
        fedora) if have ananke-linux && [[ $(rpm -q ananke-linux) == "$(rpm -qp "$package")" ]]; then
                    as_root dnf reinstall "${confirm[@]}" "$package"
                else as_root dnf install "${confirm[@]}" "$package"; fi ;;
        atomic) replace=(); ! rpm -q ananke-linux >/dev/null 2>&1 || replace=(--uninstall ananke-linux)
                as_root rpm-ostree install "${confirm[@]}" "${replace[@]}" "$package" ;;
        ubuntu) chmod 755 "$work" "$work/out"
                as_root apt-get install --reinstall "${confirm[@]}" "$package" ;;
    esac
fi
say
if [[ $family == atomic ]]; then say 'Ananke is ready: restart the computer, then open it from the menu.'
else say 'Ananke is installed: open it from the menu, or run ananke-linux.'
     say 'If it was already open, quit it from the tray icon and start it again.'; fi

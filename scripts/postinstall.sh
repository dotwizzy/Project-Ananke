#!/usr/bin/env bash
# Fedora 45 KDE / Lenovo 83M0. No disk, firmware, or Windows operations.
set -Eeuo pipefail
export LC_ALL=C
MODE=check
MODE_SET=0
STAGE=base
ROOT=/
APP_RPM=
FAILED=0
usage() {
    cat <<'EOF'
Ananke Linux - Fedora 45 KDE post-install
  bash scripts/postinstall.sh --check [--stage base|gaming|nvidia|all]
  sudo bash scripts/postinstall.sh --apply --stage base|gaming|nvidia|all
  sudo bash scripts/postinstall.sh --apply --stage base --ananke-rpm /path/package.rpm

Default: read-only check, base stage. No automatic reboot or partitioning.
base: Fedora updates, firmware packages and diagnostic tools.
gaming: RPM Fusion repositories, Steam and 32-bit graphics libraries.
nvidia: RPM Fusion NVIDIA driver, build modules and verify open-module license.
all: base + gaming + nvidia. DNF asks before every transaction.
--ananke-rpm: install a locally built RPM; no downloads of Ananke releases.
--root PATH: offline fixture inspection; permitted ONLY with --check.
Exit: 0 checks passed, 2 prerequisites missing, 1 operation failed.
EOF
}
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
info() { printf '[INFO] %s\n' "$*"; }
missing() { printf '[TODO] %s\n' "$*"; FAILED=1; }
need_value() { [[ $# -ge 2 && -n $2 && $2 != --* ]] || die "Missing value for $1"; }
while (($#)); do
    case "$1" in
        --check|--apply)
            ((MODE_SET == 0)) || die 'Specify one mode only'
            MODE=${1#--}; MODE_SET=1; shift ;;
        --stage) need_value "$@"; STAGE=$2; shift 2 ;;
        --root) need_value "$@"; ROOT=$2; shift 2 ;;
        --ananke-rpm) need_value "$@"; APP_RPM=$2; shift 2 ;;
        --help|-h) usage; exit 0 ;;
        *) die "Unknown argument: $1" ;;
    esac
done
case "$STAGE" in base|gaming|nvidia|all) ;; *) die 'Invalid stage' ;; esac
[[ -d $ROOT ]] || die 'Root directory does not exist'
ROOT=$(cd -- "$ROOT" && pwd -P)
[[ $MODE != apply || $ROOT == / ]] || die 'Offline roots are read-only; apply refused'
file() { printf '%s/%s' "${ROOT%/}" "$1"; }
read_value() { local p; p=$(file "$1"); [[ -r $p ]] && tr -d '\r\n' < "$p" || true; }
# Parse values as data: never source os-release or other supplied files.
os_value() {
    local line value
    while IFS= read -r line || [[ -n $line ]]; do
        if [[ $line == "$1="* ]]; then
            value=${line#*=}; value=${value%$'\r'}
            value=${value#\"}; value=${value%\"}
            value=${value#\'}; value=${value%\'}
            printf '%s' "$value"; return
        fi
    done < "$(file etc/os-release)"
}
[[ -r $(file etc/os-release) ]] || die 'Not a Fedora installation: /etc/os-release missing'
[[ $(os_value ID) == fedora && $(os_value VERSION_ID) == 45 ]] || die 'Only Fedora 45 is supported'
[[ ! -e $(file run/ostree-booted) ]] || die 'Atomic/rpm-ostree systems are outside this installer'
vendor=$(read_value sys/class/dmi/id/sys_vendor)
model=$(read_value sys/class/dmi/id/product_name)
bios=$(read_value sys/class/dmi/id/bios_version)
[[ $vendor == LENOVO && $model == 83M0 ]] || die "Unsupported hardware: $vendor $model (expected LENOVO 83M0)"
info "Fedora 45 / $vendor $model / BIOS $bios / stage $STAGE / $MODE"
info 'No firmware tuning, partitioning, Windows changes or automatic reboot.'
if [[ ! -r $(file usr/share/wayland-sessions/plasma.desktop) ]]; then
    missing 'KDE Plasma Wayland session not found; install Fedora KDE Desktop first.'
fi
if [[ $ROOT != / ]]; then
    info 'Offline inspection: packages, kernel, Secure Boot and hardware health NOT verified.'
    exit 2
fi
[[ $(uname -m) == x86_64 ]] || die 'Only x86_64 is supported'
for cmd in dnf rpm systemctl flock; do command -v "$cmd" >/dev/null || die "Missing command: $cmd"; done
if [[ -n $APP_RPM ]]; then
    [[ -f $APP_RPM && $APP_RPM == /* && $APP_RPM == *.rpm ]] || die 'Ananke RPM must be an existing absolute path'
    [[ $(rpm -qp --qf '%{NAME}' "$APP_RPM") == ananke-linux ]] || die 'The RPM is not ananke-linux'
fi
if [[ $MODE == apply ]]; then
    [[ $EUID == 0 ]] || die 'Run --apply with sudo'
    ((FAILED == 0)) || die 'Resolve preflight requirements before applying changes'
    [[ -t 0 ]] || die '--apply needs an interactive terminal for package transaction review'
fi
has_stage() { [[ $STAGE == "$1" || $STAGE == all ]]; }
installed() { rpm -q "$1" >/dev/null 2>&1; }
BASE=(linux-firmware fwupd pciutils usbutils lm_sensors smartmontools mokutil
      tuned tuned-ppd vulkan-tools mesa-demos)
GAMING=(steam steam-devices mesa-dri-drivers.i686 mesa-vulkan-drivers.i686
        vulkan-loader.i686 mangohud)
NVIDIA=(akmod-nvidia xorg-x11-drv-nvidia-cuda xorg-x11-drv-nvidia-libs.i686)
check_packages() { local p; for p in "$@"; do installed "$p" || missing "Package not installed: $p"; done; }
# Restrict package sources to Fedora stable + installed RPM Fusion stable repos.
dnf_stable() {
    local args=(--disable-repo='*' --enable-repo=fedora --enable-repo=updates)
    if installed rpmfusion-free-release; then
        args+=(--enable-repo=rpmfusion-free --enable-repo=rpmfusion-free-updates)
    fi
    if installed rpmfusion-nonfree-release; then
        args+=(--enable-repo=rpmfusion-nonfree --enable-repo=rpmfusion-nonfree-updates)
    fi
    command dnf "${args[@]}" "$@"
}
check_power_conflicts() {
    local service
    for service in tlp.service auto-cpufreq.service power-profiles-daemon.service; do
        if systemctl is-active --quiet "$service"; then
            missing "Conflicting active power manager: $service; resolve before using tuned."
        fi
    done
}
check_power_conflicts
if has_stage nvidia; then
    # Refuse to use this model-specific path on other GPU configurations.
    found_gpu=0
    for p in /sys/bus/pci/devices/*; do
        [[ -r $p/vendor && -r $p/device ]] || continue
        if [[ $(< "$p/vendor") == 0x10de && $(< "$p/device") == 0x2d19 ]]; then found_gpu=1; gpu_path=$p; fi
    done
    ((found_gpu == 1)) || die 'RTX 5060 Laptop PCI 10de:2d19 not found'
    [[ ! -e /usr/bin/nvidia-uninstall ]] || die 'Existing NVIDIA .run installation: resolve separately'
    for p in akmod-nvidia-open akmod-nvidia-580xx akmod-nvidia-470xx; do
        installed "$p" && missing "Alternative driver package found: $p; reconcile manually first."
    done
    sb=unknown
    if [[ ! -d /sys/firmware/efi ]]; then
        missing 'System was not booted in UEFI mode'
    elif command -v mokutil >/dev/null; then
        sb=$(mokutil --sb-state 2>/dev/null || true)
    fi
    case "$sb" in
        *'SecureBoot enabled'*)
            if [[ -r /etc/pki/akmods/certs/public_key.der ]] &&
               mokutil --test-key /etc/pki/akmods/certs/public_key.der >/dev/null 2>&1; then
                info 'Secure Boot: existing akmods certificate is enrolled.'
            else missing 'Secure Boot: enroll the akmods certificate before the NVIDIA stage (see docs/POSTINSTALL.md).'; fi ;;
        *'SecureBoot disabled'*) info 'Secure Boot disabled; its state will not be changed.' ;;
        *) missing 'Secure Boot state unknown; install mokutil in the base stage and check again.' ;;
    esac
fi
if [[ $MODE == check ]]; then
    has_stage base && check_packages "${BASE[@]}"
    if has_stage gaming || has_stage nvidia; then
        check_packages rpmfusion-free-release rpmfusion-nonfree-release
    fi
    has_stage gaming && check_packages "${GAMING[@]}"
    if has_stage nvidia; then
        check_packages "${NVIDIA[@]}"
        driver_path=$(readlink -f "$gpu_path/driver" 2>/dev/null || true)
        [[ ${driver_path##*/} == nvidia && -d /sys/module/nvidia ]] || missing 'RTX 5060 is not using the nvidia driver; reboot after installation, then inspect if still unresolved.'
        if command -v modinfo >/dev/null; then
            license=$(modinfo -F license nvidia 2>/dev/null || true)
            [[ $license == *MIT* && $license == *GPL* ]] || missing 'Open NVIDIA module not found for the running kernel'
        else missing 'modinfo is unavailable'; fi
    fi
    [[ -z $APP_RPM ]] || info "Local Ananke RPM requested: $APP_RPM (not installed in --check)"
    ((FAILED == 0)) || exit 2
    info 'Installed prerequisites passed; physical tests remain necessary.'
    exit 0
fi
((FAILED == 0)) || die 'Resolve the reported requirements before --apply'
trap 'printf "ERROR: installation stopped at line %s. Completed package transactions remain installed; inspect dnf history. No automatic reboot.\n" "$LINENO" >&2' ERR
exec 9>/run/ananke-postinstall.lock
flock -n 9 || die 'Another post-installation run is active'
if has_stage base; then
    dnf_stable upgrade --refresh
    dnf_stable install "${BASE[@]}"
    systemctl enable --now tuned.service tuned-ppd.service
fi
if has_stage gaming || has_stage nvidia; then
    releases=()
    installed rpmfusion-free-release || releases+=(https://mirrors.rpmfusion.org/free/fedora/rpmfusion-free-release-45.noarch.rpm)
    installed rpmfusion-nonfree-release || releases+=(https://mirrors.rpmfusion.org/nonfree/fedora/rpmfusion-nonfree-release-45.noarch.rpm)
    # No --nogpgcheck, -y, testing repositories or implicit removal of packages.
    ((${#releases[@]} == 0)) || dnf_stable install "${releases[@]}"
fi
has_stage gaming && dnf_stable install "${GAMING[@]}"
if has_stage nvidia; then
    # RPM Fusion akmod-nvidia selects kernel-open on supported devices.
    # Validate the resulting license; do not assume the package name proves it.
    dnf_stable install "${NVIDIA[@]}" kernel-devel-matched
    command -v grubby >/dev/null || die 'grubby unavailable: cannot verify the default boot kernel'
    default_image=$(grubby --default-kernel)
    [[ $default_image == /boot/vmlinuz-* ]] || die 'Cannot identify the default Fedora boot kernel'
    default_kernel=${default_image#/boot/vmlinuz-}
    [[ -f /usr/src/kernels/$default_kernel/Makefile ]] || die "Default boot kernel $default_kernel has no matching headers; do not reboot into an unverified NVIDIA setup"
    kernels=()
    for p in /usr/src/kernels/*; do
        [[ -f $p/Makefile && -d /usr/lib/modules/${p##*/} ]] && kernels+=("${p##*/}")
    done
    ((${#kernels[@]} > 0)) || die 'No installed kernel with matching development headers'
    for kernel in "${kernels[@]}"; do
        akmods --kernels "$kernel" --akmod nvidia
        license=$(modinfo -k "$kernel" -F license nvidia)
        [[ $license == *MIT* && $license == *GPL* ]] || die "Kernel $kernel: NVIDIA open module was not built"
        if [[ $sb == *'SecureBoot enabled'* ]]; then
            [[ -n $(modinfo -k "$kernel" -F signer nvidia) ]] || die "Kernel $kernel: module is unsigned"
        fi
        info "NVIDIA module verified for kernel $kernel (license: $license)"
    done
    [[ -n $(modinfo -k "$default_kernel" -F version nvidia) ]] || die 'NVIDIA module missing for the default boot kernel'
    info "Default boot kernel verified: $default_kernel"
fi
if [[ -n $APP_RPM ]]; then
    dnf_stable install "$APP_RPM"
fi
info 'Selected stages completed. Check DNF history and reboot manually when ready.'
info 'Run --check again after reboot; this does not certify suspend, input or gaming.'

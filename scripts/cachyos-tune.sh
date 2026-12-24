#!/usr/bin/env bash
# CachyOS / Lenovo 83M0: optional tuning from the CachyOS wiki, one item at a
# time and reversible. No packages, firmware, partitions or automatic reboot.
set -Eeuo pipefail
export LC_ALL=C
MODE=check
MODE_SET=0
ROOT=/
ITEMS=()
ALL=(adios pci-latency boot-menu snapshots)
MARK='# Written by Ananke cachyos-tune.sh; NVMe drives use adios'
usage() {
    cat <<'USAGE'
Ananke Linux - optional CachyOS tuning
  bash scripts/cachyos-tune.sh [--check] [ITEM...]
  sudo bash scripts/cachyos-tune.sh --apply ITEM...
  sudo bash scripts/cachyos-tune.sh --restore [ITEM...]

Default: read-only check of every item. --apply needs the items by name.
adios        ADIOS I/O scheduler on the NVMe drives (udev rule)
pci-latency  CachyOS PCI latency service, against audio crackling
boot-menu    Limine: 10 snapshots at most, listed with date and description
snapshots    Snapper: keep 10 snapshots. Older ones are DELETED FOR GOOD by
             the next cleanup; asks for confirmation, --restore cannot
             bring them back.
--restore puts back what --apply changed, unless it was changed again since.
--root PATH: offline fixture inspection; permitted ONLY with --check.
Exit: 0 everything asked is in place, 2 something is not, 1 operation failed.
USAGE
}
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
info() { printf '[INFO] %s\n' "$*"; }
ok() { printf '[ OK ] %s\n' "$*"; }
FAILED=0
todo() { printf '[TODO] %s\n' "$*"; FAILED=1; }
while (($#)); do
    case "$1" in
        --check|--apply|--restore)
            ((MODE_SET == 0)) || die 'Specify one mode only'
            MODE=${1#--}; MODE_SET=1; shift ;;
        --root) [[ $# -ge 2 && -n $2 && $2 != --* ]] || die 'Missing value for --root'; ROOT=$2; shift 2 ;;
        --help|-h) usage; exit 0 ;;
        adios|pci-latency|boot-menu|snapshots) ITEMS+=("$1"); shift ;;
        *) die "Unknown argument: $1" ;;
    esac
done
[[ $MODE != apply || ${#ITEMS[@]} -gt 0 ]] || die 'Name the items to apply (see --help)'
((${#ITEMS[@]} > 0)) || ITEMS=("${ALL[@]}")
[[ -d $ROOT ]] || die 'Root directory does not exist'
ROOT=$(cd -- "$ROOT" && pwd -P)
[[ $MODE == check || $ROOT == / ]] || die 'Offline roots are read-only; change refused'
file() { printf '%s/%s' "${ROOT%/}" "$1"; }
read_value() { local p; p=$(file "$1"); [[ -r $p ]] && tr -d '\r\n' < "$p" || true; }

RULE=$(file etc/udev/rules.d/60-ioschedulers.rules)
RULE_SOURCE=$(file usr/lib/udev/rules.d/60-ioschedulers.rules)
LIMINE=$(file etc/limine-snapper-sync.conf)
SNAPPER=$(file etc/snapper/configs/root)
STATE=/var/lib/ananke-cachyos-tune

# Configuration files are read as text, never sourced.
setting() { # file key: the value without quotes, nothing when it is not set
    [[ -r $1 ]] || return 0
    sed -nE "s/^[[:space:]]*$2=\"?([^\"#]*)\"?.*/\1/p" "$1" | tail -n 1 | sed 's/[[:space:]]*$//'
}
[[ -r $(file etc/os-release) ]] || die '/etc/os-release missing'
[[ $(setting "$(file etc/os-release)" ID) == cachyos ]] || die 'Only CachyOS is supported'
vendor=$(read_value sys/class/dmi/id/sys_vendor)
model=$(read_value sys/class/dmi/id/product_name)
[[ $vendor == LENOVO && $model == 83M0 ]] || die "Unsupported hardware: $vendor $model (expected LENOVO 83M0)"

schedulers() { # one line per NVMe drive
    local p
    for p in "$(file sys/block)"/nvme*/queue/scheduler; do
        [[ -r $p ]] && printf '%s\n' "$(< "$p")"
    done
    return 0
}
adios_active() {
    local lines; lines=$(schedulers)
    [[ -n $lines ]] && ! grep -qv '\[adios\]' <<< "$lines"
}
boot_menu_set() { [[ $(setting "$LIMINE" MAX_SNAPSHOT_ENTRIES) == 10 && $(setting "$LIMINE" SNAPSHOT_FORMAT_CHOICE) == 8 ]]; }
# /etc/snapper is normally readable by root only.
snapper_value() {
    if [[ $ROOT != / ]]; then setting "$SNAPPER" "$1"
    else snapper --csvout -c root get-config 2>/dev/null | sed -n "s/^$1,//p"; fi
}
snapshots_set() { [[ $(snapper_value NUMBER_LIMIT) == 10 && $(snapper_value NUMBER_LIMIT_IMPORTANT) == 10 ]]; }

check_item() {
    case "$1" in
        adios) if adios_active; then ok 'adios: every NVMe drive uses it'; else todo 'adios: not in use on every NVMe drive'; fi ;;
        pci-latency)
            if [[ $ROOT != / ]]; then info 'pci-latency: service state NOT verified offline'; FAILED=1
            elif systemctl is-enabled --quiet pci-latency.service 2>/dev/null; then ok 'pci-latency: enabled'
            else todo 'pci-latency: not enabled'; fi ;;
        boot-menu)
            if [[ ! -r $LIMINE ]]; then todo 'boot-menu: limine-snapper-sync is not set up'
            elif boot_menu_set; then ok 'boot-menu: 10 snapshots with date and description'
            else todo 'boot-menu: still at other values'; fi ;;
        snapshots)
            if [[ -z $(snapper_value NUMBER_LIMIT) ]]; then todo 'snapshots: Snapper limits not readable (root is needed)'
            elif snapshots_set; then ok 'snapshots: at most 10 kept'
            else todo "snapshots: limits are $(snapper_value NUMBER_LIMIT) and $(snapper_value NUMBER_LIMIT_IMPORTANT)"; fi ;;
    esac
}
if [[ $MODE == check ]]; then
    for item in "${ITEMS[@]}"; do check_item "$item"; done
    ((FAILED == 0)) || exit 2
    exit 0
fi

[[ $EUID == 0 ]] || die "Run --$MODE with sudo"
for cmd in systemctl udevadm flock; do command -v "$cmd" >/dev/null || die "Missing command: $cmd"; done
install -d -m 755 "$STATE"
exec 9> "$STATE/lock"
flock -n 9 || die 'Another run is active'
trap 'printf "ERROR: stopped at line %s. Run --check to see what is in place, --restore to undo.\n" "$LINENO" >&2' ERR

set_line() { # file key value: replaces the first line of the key, or adds one
    local tmp; tmp=$(mktemp "$1.XXXXXX")
    awk -v key="$2" -v value="$3" '
        !done && $0 ~ "^[[:space:]]*#?[[:space:]]*" key "=" { print key "=" value; done = 1; next }
        { print }
        END { if (!done) print key "=" value }' "$1" > "$tmp"
    chmod --reference="$1" "$tmp"; chown --reference="$1" "$tmp"
    mv -f "$tmp" "$1"
}
reload_rules() {
    udevadm control --reload-rules
    udevadm trigger --subsystem-match=block --action=change
    udevadm settle
}

apply_adios() {
    if adios_active; then ok 'adios: already in use, nothing written'; return; fi
    [[ -n $(schedulers) ]] || die 'adios: no NVMe drive found'
    ! schedulers | grep -qvw adios || die 'adios: this kernel does not offer it for every NVMe drive'
    [[ -r $RULE_SOURCE ]] || die 'adios: the CachyOS I/O scheduler rule is missing'
    [[ ! -e $RULE ]] || grep -qxF "$MARK" "$RULE" || die "adios: $RULE was not written by Ananke; left alone"
    local tmp; tmp=$(mktemp "$STATE/rule.XXXXXX")
    { printf '%s\n' "$MARK"
      sed -E '/KERNEL=="nvme/,/ATTR\{queue\/scheduler\}=/ s/(ATTR\{queue\/scheduler\}=)"[^"]*"/\1"adios"/' "$RULE_SOURCE"; } > "$tmp"
    if ! grep -q 'ATTR{queue/scheduler}="adios"' "$tmp"; then
        rm -f "$tmp"; die 'adios: the CachyOS rule has changed shape; nothing written'
    fi
    install -m 644 "$tmp" "$RULE"; rm -f "$tmp"
    reload_rules
    adios_active || { rm -f "$RULE"; reload_rules; die 'adios: the drives did not switch; rule removed'; }
    ok 'adios: in use on every NVMe drive'
}
restore_adios() {
    if [[ -e $RULE ]] && grep -qxF "$MARK" "$RULE"; then
        rm -f "$RULE"; reload_rules; ok 'adios: CachyOS default rule is back'
    else info 'adios: no rule written by Ananke'; fi
}

apply_pci-latency() {
    if systemctl is-enabled --quiet pci-latency.service; then ok 'pci-latency: already enabled'; return; fi
    systemctl enable --now pci-latency.service
    : > "$STATE/pci-latency"
    ok 'pci-latency: enabled'
}
restore_pci-latency() {
    if [[ -e $STATE/pci-latency ]]; then
        systemctl disable pci-latency.service; rm -f "$STATE/pci-latency"
        ok 'pci-latency: disabled; the old latencies return at the next boot'
    else info 'pci-latency: not enabled by Ananke'; fi
}

# The values found before the first change, "unset" when there was none.
remember() { [[ -e $STATE/$1 ]] || printf '%s\n%s\n' "${2:-unset}" "${3:-unset}" > "$STATE/$1"; }

apply_boot-menu() {
    [[ -r $LIMINE ]] || die 'boot-menu: limine-snapper-sync is not set up'
    if boot_menu_set; then ok 'boot-menu: already set'; return; fi
    remember boot-menu "$(setting "$LIMINE" MAX_SNAPSHOT_ENTRIES)" "$(setting "$LIMINE" SNAPSHOT_FORMAT_CHOICE)"
    set_line "$LIMINE" MAX_SNAPSHOT_ENTRIES 10
    set_line "$LIMINE" SNAPSHOT_FORMAT_CHOICE 8
    systemctl try-restart limine-snapper-sync.service
    ok 'boot-menu: 10 snapshots with date and description'
}
restore_boot-menu() {
    local entries format key value
    [[ -e $STATE/boot-menu ]] || { info 'boot-menu: not changed by Ananke'; return; }
    if ! boot_menu_set; then info 'boot-menu: changed again since; left alone'; rm -f "$STATE/boot-menu"; return; fi
    { read -r entries; read -r format; } < "$STATE/boot-menu"
    for key in MAX_SNAPSHOT_ENTRIES SNAPSHOT_FORMAT_CHOICE; do
        [[ $key == MAX_SNAPSHOT_ENTRIES ]] && value=$entries || value=$format
        if [[ $value == unset ]]; then sed -i -E "s/^[[:space:]]*($key=)/#\1/" "$LIMINE"
        else set_line "$LIMINE" "$key" "$value"; fi
    done
    systemctl try-restart limine-snapper-sync.service
    rm -f "$STATE/boot-menu"
    ok 'boot-menu: previous values are back'
}

apply_snapshots() {
    command -v snapper >/dev/null || die 'snapshots: Snapper is not installed'
    [[ -n $(snapper_value NUMBER_LIMIT) ]] || die 'snapshots: no Snapper configuration named root'
    if snapshots_set; then ok 'snapshots: already at 10'; return; fi
    snapper -c root list
    printf '\nWith this limit the next cleanup DELETES the older snapshots FOR GOOD.\n'
    local answer=
    read -r -p 'Type YES to go on: ' answer || true
    [[ $answer == YES ]] || { info 'snapshots: skipped, limits unchanged'; FAILED=1; return; }
    remember snapshots "$(snapper_value NUMBER_LIMIT)" "$(snapper_value NUMBER_LIMIT_IMPORTANT)"
    snapper -c root set-config NUMBER_LIMIT=10 NUMBER_LIMIT_IMPORTANT=10
    ok 'snapshots: at most 10 kept'
}
restore_snapshots() {
    local limit important
    [[ -e $STATE/snapshots ]] || { info 'snapshots: not changed by Ananke'; return; }
    if snapshots_set; then
        { read -r limit; read -r important; } < "$STATE/snapshots"
        [[ $limit != unset && $important != unset ]] || die 'snapshots: the previous limits are unknown'
        snapper -c root set-config "NUMBER_LIMIT=$limit" "NUMBER_LIMIT_IMPORTANT=$important"
        ok 'snapshots: previous limits are back; deleted snapshots are not'
    else info 'snapshots: changed again since; left alone'; fi
    rm -f "$STATE/snapshots"
}

for item in "${ITEMS[@]}"; do "${MODE}_$item"; done
((FAILED == 0)) || exit 2

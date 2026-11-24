#!/usr/bin/env python3
"""Local, unprivileged Linux inventory. Standard library only; no hardware writes.

Only report creation writes to disk. No network, installation, firmware commands,
NVML, raw HID/EC access, serial numbers, MAC addresses or network enumeration.
"""
import argparse
from datetime import datetime, timezone
import os
from pathlib import Path
import platform
import re
import shutil
import subprocess
import sys

MAX_BYTES = 16384
# Fedora names first, then the Arch / CachyOS ones; each manager is asked only
# for its own names, so a missing one is a real absence, not a naming miss.
PACKAGES = (
    "kernel-core", "linux-firmware", "mt7xxx-firmware", "plasma-workspace",
    "kwin", "mesa-dri-drivers", "mesa-vulkan-drivers", "bluez", "pipewire",
    "wireplumber", "tuned", "tuned-ppd", "power-profiles-daemon", "tlp",
    "akmods", "akmod-nvidia", "xorg-x11-drv-nvidia", "steam", "steam-devices",
)
PACMAN_PACKAGES = (
    "linux-cachyos", "linux-firmware", "plasma-workspace", "kwin", "mesa",
    "vulkan-radeon", "bluez", "pipewire", "wireplumber", "power-profiles-daemon",
    "tuned", "tlp", "nvidia-utils", "steam", "ananke-linux",
)


def clean(text):
    """Strip terminal controls; retain whitespace needed to read command output."""
    text = re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", str(text))
    return "".join(c for c in text if c in "\n\t" or ord(c) >= 32).replace("\x7f", "")


class Inventory:
    def __init__(self, root=Path("/"), offline=False):
        self.root = Path(root)
        self.offline = offline
        self.lines = []

    def read(self, relative, truncate=False):
        try:
            with (self.root / relative).open("rb") as stream:
                data = stream.read(MAX_BYTES + 1)
            if len(data) > MAX_BYTES and not truncate:
                return "[omesso: file oltre il limite]"
            return clean(data[:MAX_BYTES].decode("utf-8", errors="replace").strip())
        except (OSError, ValueError):
            return None

    def entries(self, relative):
        try:
            return sorted((self.root / relative).iterdir())
        except OSError:
            return []

    def section(self, name):
        self.lines.extend(["", f"=== {name} ==="])

    def fields(self, base, names):
        for name in names:
            value = self.read(f"{base}/{name}")
            if value is not None:
                self.lines.append(f"{base}/{name}: {value}")

    def driver(self, relative):
        link = self.root / relative / "driver"
        try:
            # Record only the driver name, never the complete resolved path.
            if link.is_symlink():
                self.lines.append(f"{relative}/driver: {Path(os.readlink(link)).name}")
        except OSError:
            pass

    def command(self, args):
        if self.offline:
            return  # Offline fixtures must never interrogate the host.
        self.lines.append("$ " + " ".join(args))
        executable = shutil.which(args[0])
        if not executable:
            self.lines.append("[comando non disponibile; nessun pacchetto installato]")
            return
        env = os.environ.copy()
        env.update(LC_ALL="C", LANG="C", SYSTEMD_PAGER="", SYSTEMD_COLORS="0")
        try:
            result = subprocess.run([executable, *args[1:]], stdin=subprocess.DEVNULL,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                    timeout=12, env=env, text=True, errors="replace")
            self.lines.append(clean(result.stdout[:65536]).rstrip())
            if len(result.stdout) > 65536:
                self.lines.append("[output troncato]")
            self.lines.append(f"[exit {result.returncode}]")
        except subprocess.TimeoutExpired:
            self.lines.append("[timeout: comando interrotto dopo 12 secondi]")
        except OSError as exc:
            self.lines.append(f"[comando non eseguibile: {type(exc).__name__}]")

    def collect(self):
        self.lines = [
            "ANANKE LINUX — DIAGNOSTICA 1",
            "UTC: " + datetime.now(timezone.utc).isoformat(timespec="seconds"),
            "Modalita: " + ("OFFLINE FIXTURE — nessun comando host" if self.offline else "LINUX — sola lettura"),
            "Il report non certifica supporto hardware o stabilita. Dati mancanti non provano un guasto.",
            "Nessuna installazione, modifica firmware, montaggio dischi o trasmissione di dati.",
        ]
        self.section("Sistema e sessione")
        os_release = self.read("etc/os-release") or ""
        self.os_ids = set()
        for line in os_release.splitlines():
            key, _, value = line.partition("=")
            if key in {"ID", "ID_LIKE"}:
                self.os_ids.update(value.strip().strip('"').split())
        for line in os_release.splitlines():
            if line.partition("=")[0] in {"ID", "VERSION_ID", "PRETTY_NAME", "VARIANT_ID"}:
                self.lines.append(line)
        self.fields("proc/sys/kernel", ["osrelease"])
        if not self.offline:
            self.lines.append("Architecture: " + platform.machine())
            for key in ("XDG_SESSION_TYPE", "XDG_CURRENT_DESKTOP"):
                self.lines.append(key + ": " + clean(os.environ.get(key, "[non disponibile]")))
        for marker in ("run/ostree-booted", "run/initramfs/live", "run/initramfs/livedev"):
            self.lines.append(f"{marker}: {'presente' if (self.root / marker).exists() else 'assente'}")
        self.section("Modello e BIOS (senza seriali)")
        self.fields("sys/class/dmi/id", ["sys_vendor", "product_name", "product_version", "bios_version", "bios_date"])
        self.section("CPU")
        cpu = self.read("proc/cpuinfo", truncate=True) or ""
        unique = set()
        for line in cpu.splitlines():
            key, sep, value = line.partition(":")
            if sep and key.strip() in {"vendor_id", "model name", "cpu family", "model", "stepping", "microcode"}:
                entry = key.strip() + ": " + value.strip()
                if entry not in unique:
                    unique.add(entry)
                    self.lines.append(entry)
        self.section("PCI e driver")
        self.command(["lspci", "-nnk"])
        for path in self.entries("sys/bus/pci/devices"):
            base = "sys/bus/pci/devices/" + path.name
            self.fields(base, ["vendor", "device", "class", "power/runtime_status"])
            self.driver(base)
        self.section("USB (nessun descrittore seriale)")
        self.command(["lsusb"])
        for path in self.entries("sys/bus/usb/devices"):
            base = "sys/bus/usb/devices/" + path.name
            self.fields(base, ["idVendor", "idProduct", "bDeviceClass"])
            self.driver(base)
        self.section("Driver Lenovo WMI e profili")
        for path in self.entries("sys/bus/wmi/devices"):
            self.lines.append("WMI GUID: " + path.name)
            self.driver("sys/bus/wmi/devices/" + path.name)
        for path in self.entries("sys/class/platform-profile"):
            self.fields("sys/class/platform-profile/" + path.name, ["name", "choices", "profile"])
        self.fields("sys/firmware/acpi", ["platform_profile", "platform_profile_choices"])
        self.section("Sensori esposti dal kernel")
        for path in self.entries("sys/class/hwmon"):
            base = "sys/class/hwmon/" + path.name
            name = self.read(base + "/name") or "unknown"
            self.lines.append(base + "/name: " + name)
            vendor = self.read(base + "/device/vendor")
            runtime = self.read(base + "/device/power/runtime_status")
            if "nvidia" in name.lower() or vendor == "0x10de":
                if runtime != "active":
                    self.lines.append("[sensori NVIDIA saltati: GPU sospesa o stato non disponibile]")
                    continue
            names = [p.name for p in self.entries(base)
                     if re.fullmatch(r"(?:temp|fan)[0-9]+_(?:input|label|crit|max)", p.name)]
            self.fields(base, names)
        self.section("Alimentazione e batteria")
        for path in self.entries("sys/class/power_supply"):
            self.fields("sys/class/power_supply/" + path.name,
                        ["type", "online", "status", "capacity", "energy_now", "energy_full",
                         "energy_full_design", "charge_now", "charge_full", "charge_full_design",
                         "power_now", "current_now", "voltage_now", "cycle_count",
                         "charge_control_start_threshold", "charge_control_end_threshold", "charge_type"])
        self.section("Attributi firmware pubblicati")
        # Enumerate names/types only. Generic BIOS attributes can contain asset
        # tags or other user data; do not dump arbitrary current_value fields.
        for handler in self.entries("sys/class/firmware-attributes"):
            base = "sys/class/firmware-attributes/" + handler.name + "/attributes"
            for attribute in self.entries(base):
                self.lines.append("Attributo: " + base + "/" + attribute.name)
                self.fields(base + "/" + attribute.name,
                            ["type", "min_value", "max_value", "scalar_increment"])
        self.section("Schermo e retroilluminazione")
        for path in self.entries("sys/class/drm"):
            if re.fullmatch(r"card[0-9]+-.+", path.name):
                self.fields("sys/class/drm/" + path.name, ["status", "enabled", "modes"])
        for path in self.entries("sys/class/backlight"):
            self.fields("sys/class/backlight/" + path.name, ["type", "brightness", "actual_brightness", "max_brightness"])
        self.section("Audio")
        self.fields("proc/asound", ["pcm"])
        self.section("Sospensione e memoria")
        self.fields("sys/power", ["state", "mem_sleep", "disk"])
        memory = self.read("proc/meminfo") or ""
        self.lines.extend(line for line in memory.splitlines()
                          if line.partition(":")[0] in {"MemTotal", "SwapTotal"})
        self.section("Dischi: niente seriali, UUID o contenuti")
        self.command(["lsblk", "--output", "NAME,SIZE,TYPE,FSTYPE,MODEL,TRAN"])
        self.section("Moduli caricati")
        self.command(["lsmod"])
        self.section("Secure Boot e modulo NVIDIA")
        self.command(["mokutil", "--sb-state"])
        for field in ("version", "license", "signer"):
            self.command(["modinfo", "-F", field, "nvidia"])
        self.section("Versioni pacchetti")
        if "arch" in getattr(self, "os_ids", set()):
            self.command(["pacman", "-Q", *PACMAN_PACKAGES])
        else:
            self.command(["rpm", "-q", *PACKAGES])
        self.section("Servizi (stato, senza log)")
        for service in ("tuned", "tuned-ppd", "power-profiles-daemon", "tlp", "auto-cpufreq",
                        "bluetooth", "NetworkManager"):
            self.command(["systemctl", "is-active", service + ".service"])
        self.section("Fine")
        self.lines.append("Valori sysfs grezzi: temperature generalmente in milligradi Celsius; unita da interpretare per interfaccia.")
        self.lines.append("Nessun benchmark, prova sospensione o controllo Steam Input e stato eseguito.")
        return "\n".join(self.lines) + "\n"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, default=Path("."), help="Cartella esistente dove salvare il report (default: cartella corrente)")
    parser.add_argument("--root", type=Path, help="Solo fixture offline: disabilita tutti i comandi host")
    args = parser.parse_args(argv)
    if args.root is None and platform.system() != "Linux":
        parser.error("La diagnosi reale richiede Linux. Nessuna raccolta su Windows.")
    if args.root is not None and not args.root.is_dir():
        parser.error("La cartella fixture non esiste")
    if not args.output.is_dir():
        parser.error("La cartella output non esiste: scegli una cartella della chiavetta montata da Dolphin")
    print("Ananke: raccolta in sola lettura. Non usare sudo. Attendi il percorso del report.")
    report = Inventory(args.root if args.root is not None else Path("/"), args.root is not None).collect()
    stamp = datetime.now(timezone.utc).strftime("%Y%m%d-%H%M%S-%f")
    destination = args.output / f"ananke-diagnostic-{stamp}.txt"
    try:
        # Exclusive creation: never overwrite an existing report or follow its symlink.
        with destination.open("x", encoding="utf-8", newline="\n") as stream:
            stream.write(report)
    except OSError as exc:
        print(f"Impossibile salvare il report: {exc}", file=sys.stderr)
        return 1
    print(f"Report salvato: {destination.resolve()}")
    print("Prima di riavviare controlla il file nella chiavetta e usa la rimozione sicura.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

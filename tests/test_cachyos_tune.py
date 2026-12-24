"""CachyOS tuning script tests. Changes run only inside a bubblewrap sandbox
holding a made-up /etc, /sys and /var/lib, with stand-ins for systemctl,
udevadm and snapper; without bubblewrap those tests are skipped."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[1]
SCRIPT = PROJECT / "scripts/cachyos-tune.sh"
BASH = os.environ.get("ANANKE_BASH", "bash")
RULE = """# NVMe SSD
ACTION=="add|change", KERNEL=="sd[a-z]*", ATTR{queue/rotational}=="0", \\
    ATTR{queue/scheduler}="mq-deadline"
ACTION=="add|change", KERNEL=="nvme[0-9]*", ATTR{queue/rotational}=="0", \\
    ATTR{queue/scheduler}="none"
"""
LIMINE = "# menu\n#MAX_SNAPSHOT_ENTRIES=8\nSNAPSHOT_FORMAT_CHOICE=5\nOTHER=\"kept\"\n"
STUBS = {
    "systemctl": """echo "systemctl $*" >> /var/lib/log
case "$1" in
 is-enabled) [ -e /var/lib/pci-on ];;
 enable) touch /var/lib/pci-on;;
 disable) rm -f /var/lib/pci-on;;
esac""",
    "udevadm": """[ "$1" = trigger ] || exit 0
[ -e /var/lib/stubborn ] && exit 0
if grep -q '"adios"' /etc/udev/rules.d/60-ioschedulers.rules 2>/dev/null; then v='none [adios]'; else v='[none] adios'; fi
for f in /sys/block/nvme*/queue/scheduler; do echo "$v" > "$f"; done""",
    "snapper": """f=/var/lib/limits
case "$*" in
 *get-config) cat $f;;
 *list) echo snapshots;;
 *set-config*) shift 3; for kv in "$@"; do sed -i "s/^${kv%%=*},.*/${kv%%=*},${kv#*=}/" $f; done;;
esac""",
}

def digest_tree(root):
    return {str(p.relative_to(root)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in root.rglob("*") if p.is_file()}

def sandbox_works():
    if not shutil.which("bwrap"):
        return False
    return subprocess.run(["bwrap", "--ro-bind", "/", "/", "--unshare-user", "--uid", "0", "--gid", "0", "true"],
                          capture_output=True).returncode == 0

class Fixture(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="ananke-tests-")
        self.root = Path(self.temp.name) / "fixture"
        for path, text in {
            "etc/os-release": "ID=cachyos\n",
            "etc/udev/rules.d/.keep": "",
            "etc/limine-snapper-sync.conf": LIMINE,
            "etc/snapper/configs/root": 'NUMBER_LIMIT="50"\nNUMBER_LIMIT_IMPORTANT="15"\n',
            "usr/lib/udev/rules.d/60-ioschedulers.rules": RULE,
            "sys/class/dmi/id/sys_vendor": "LENOVO\n",
            "sys/class/dmi/id/product_name": "83M0\n",
            "sys/block/nvme0n1/queue/scheduler": "[none] adios\n",
            "sys/block/nvme1n1/queue/scheduler": "[none] adios\n",
            "var/lib/limits": "NUMBER_LIMIT,50\nNUMBER_LIMIT_IMPORTANT,15\n",
        }.items():
            target = self.root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(text)
        self.stubs = Path(self.temp.name) / "bin"
        self.stubs.mkdir()
        for name, body in STUBS.items():
            (self.stubs / name).write_text("#!/usr/bin/env bash\n" + body + "\n")
            (self.stubs / name).chmod(0o755)

    def tearDown(self):
        self.temp.cleanup()

    def text(self, path):
        return (self.root / path).read_text()

class CheckTests(Fixture):
    def run_script(self, *args):
        return subprocess.run([BASH, str(SCRIPT), *args], text=True, capture_output=True, timeout=20)

    def test_shell_syntax(self):
        self.assertEqual(subprocess.run([BASH, "-n", str(SCRIPT)]).returncode, 0)

    def test_check_reports_and_changes_nothing(self):
        before = digest_tree(self.root)
        p = self.run_script("--root", str(self.root))
        self.assertEqual(p.returncode, 2, p.stdout + p.stderr)
        self.assertEqual(p.stdout.count("[TODO]"), 3, p.stdout)
        self.assertIn("limits are 50 and 15", p.stdout)
        self.assertEqual(before, digest_tree(self.root))

    def test_one_drive_without_adios_is_not_enough(self):
        (self.root / "sys/block/nvme0n1/queue/scheduler").write_text("none [adios]\n")
        self.assertEqual(self.run_script("--root", str(self.root), "adios").returncode, 2)
        (self.root / "sys/block/nvme1n1/queue/scheduler").write_text("none [adios]\n")
        self.assertEqual(self.run_script("--root", str(self.root), "adios").returncode, 0)

    def test_changes_refuse_offline_root(self):
        for mode in ("--apply", "--restore"):
            p = self.run_script(mode, "adios", "--root", str(self.root))
            self.assertEqual(p.returncode, 1)
            self.assertIn("change refused", p.stderr)

    def test_wrong_system_or_model(self):
        (self.root / "etc/os-release").write_text("ID=arch\nX=$(touch " + str(self.root / "ran") + ")\n")
        self.assertIn("Only CachyOS", self.run_script("--root", str(self.root)).stderr)
        self.assertFalse((self.root / "ran").exists())
        (self.root / "etc/os-release").write_text("ID=cachyos\n")
        (self.root / "sys/class/dmi/id/product_name").write_text("OTHER\n")
        self.assertIn("Unsupported hardware", self.run_script("--root", str(self.root)).stderr)

    def test_arguments(self):
        self.assertIn("Name the items", self.run_script("--apply").stderr)
        self.assertEqual(self.run_script("--check", "--apply", "adios").returncode, 1)
        self.assertEqual(self.run_script("everything").returncode, 1)
        self.assertEqual(self.run_script("--root").returncode, 1)

@unittest.skipUnless(sandbox_works(), "bubblewrap with user namespaces is not available")
class ChangeTests(Fixture):
    def run_script(self, *args, answer=""):
        binds = []
        for path in ("etc", "sys", "var/lib"):
            binds += ["--bind", str(self.root / path), "/" + path]
        rules = "usr/lib/udev/rules.d"
        return subprocess.run(
            ["bwrap", "--ro-bind", "/", "/", "--dev", "/dev", *binds, "--ro-bind", str(self.root / rules), "/" + rules,
             "--unshare-user", "--uid", "0", "--gid", "0", "--unshare-net", "--die-with-parent",
             "--setenv", "PATH", f"{self.stubs}:/usr/bin:/bin", BASH, str(SCRIPT), *args],
            text=True, capture_output=True, timeout=20, input=answer)

    def passes(self, *args, answer="", code=0):
        p = self.run_script(*args, answer=answer)
        self.assertEqual(p.returncode, code, p.stdout + p.stderr)
        return p.stdout

    def test_everything_applies_twice_and_goes_back(self):
        items = ("adios", "pci-latency", "boot-menu", "snapshots")
        self.passes("--apply", *items, answer="YES\n")
        rule = self.text("etc/udev/rules.d/60-ioschedulers.rules")
        self.assertIn('ATTR{queue/scheduler}="adios"', rule)
        self.assertIn('ATTR{queue/scheduler}="mq-deadline"', rule)
        limine = self.text("etc/limine-snapper-sync.conf")
        self.assertIn("\nMAX_SNAPSHOT_ENTRIES=10\nSNAPSHOT_FORMAT_CHOICE=8\nOTHER=\"kept\"\n", limine)
        self.assertEqual(self.text("var/lib/limits"), "NUMBER_LIMIT,10\nNUMBER_LIMIT_IMPORTANT,10\n")
        self.passes()
        after = digest_tree(self.root / "etc")
        self.assertEqual(self.passes("--apply", *items).count("already"), 4)
        self.assertEqual(after, digest_tree(self.root / "etc"))
        self.passes("--restore")
        self.assertFalse((self.root / "etc/udev/rules.d/60-ioschedulers.rules").exists())
        self.assertFalse((self.root / "var/lib/pci-on").exists())
        restored = self.text("etc/limine-snapper-sync.conf")
        self.assertIn("SNAPSHOT_FORMAT_CHOICE=5\n", restored)
        self.assertIn("#MAX_SNAPSHOT_ENTRIES=", restored)
        self.assertEqual(self.text("var/lib/limits"), "NUMBER_LIMIT,50\nNUMBER_LIMIT_IMPORTANT,15\n")
        self.assertIn("not changed by Ananke", self.passes("--restore"))

    def test_only_the_named_item_changes(self):
        self.passes("--apply", "boot-menu")
        self.assertFalse((self.root / "etc/udev/rules.d/60-ioschedulers.rules").exists())
        self.assertFalse((self.root / "var/lib/pci-on").exists())
        self.assertIn("NUMBER_LIMIT,50", self.text("var/lib/limits"))

    def test_snapshots_need_a_typed_yes(self):
        for answer in ("", "y\n", "no\n"):
            self.assertIn("skipped", self.passes("--apply", "snapshots", answer=answer, code=2))
        self.assertIn("NUMBER_LIMIT,50", self.text("var/lib/limits"))

    def test_foreign_rule_is_left_alone(self):
        rule = self.root / "etc/udev/rules.d/60-ioschedulers.rules"
        rule.write_text("# mine\n")
        self.passes("--apply", "adios", code=1)
        self.passes("--restore", "adios")
        self.assertEqual(rule.read_text(), "# mine\n")

    def test_rule_is_removed_when_drives_do_not_switch(self):
        (self.root / "var/lib/stubborn").touch()
        self.passes("--apply", "adios", code=1)
        self.assertFalse((self.root / "etc/udev/rules.d/60-ioschedulers.rules").exists())

    def test_kernel_without_adios(self):
        (self.root / "sys/block/nvme1n1/queue/scheduler").write_text("[none] kyber\n")
        self.assertIn("does not offer", self.run_script("--apply", "adios").stderr)

    def test_restore_respects_later_edits(self):
        self.passes("--apply", "boot-menu")
        conf = self.root / "etc/limine-snapper-sync.conf"
        conf.write_text(conf.read_text().replace("ENTRIES=10", "ENTRIES=20"))
        self.assertIn("changed again", self.passes("--restore", "boot-menu"))
        self.assertIn("MAX_SNAPSHOT_ENTRIES=20", conf.read_text())

    def test_service_enabled_by_someone_else_stays(self):
        (self.root / "var/lib/pci-on").touch()
        self.passes("--apply", "pci-latency")
        self.passes("--restore", "pci-latency")
        self.assertTrue((self.root / "var/lib/pci-on").exists())

if __name__ == "__main__":
    unittest.main()

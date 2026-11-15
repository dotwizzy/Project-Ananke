"""Collector verification using synthetic sysfs, never real hardware."""
import hashlib
import importlib.util
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest.mock import patch

PROJECT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location("diagnose", PROJECT / "scripts/ananke-diagnose.py")
diagnose = importlib.util.module_from_spec(spec)
spec.loader.exec_module(diagnose)


def digests(root):
    return {str(p.relative_to(root)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in root.rglob("*") if p.is_file()}


class DiagnosticsTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.base = Path(self.temp.name)
        self.root = self.base / "fixture"
        shutil.copytree(PROJECT / "tests/fixtures/sysroot", self.root)

    def tearDown(self):
        self.temp.cleanup()

    def report(self):
        with patch.object(diagnose.subprocess, "run", side_effect=AssertionError("Host command forbidden")):
            return diagnose.Inventory(self.root, offline=True).collect()

    def test_fixture_read_only_and_no_host_commands(self):
        before = digests(self.root)
        report = self.report()
        self.assertIn("OFFLINE FIXTURE", report)
        self.assertIn("83M0", report)
        self.assertIn("RGCN36WW", report)
        self.assertIn("42500", report)
        self.assertEqual(before, digests(self.root))

    def test_suspended_nvidia_sensor_is_not_opened(self):
        inventory = diagnose.Inventory(self.root, offline=True)
        original = inventory.read
        def guarded_read(path, **kwargs):
            if path.endswith("hwmon9/temp1_input"):
                self.fail("Sleeping GPU sensor was read")
            return original(path, **kwargs)
        with patch.object(inventory, "read", side_effect=guarded_read):
            report = inventory.collect()
        self.assertIn("sensori NVIDIA saltati", report)

    def test_sensitive_fields_excluded(self):
        for name in ("product_serial", "product_uuid", "board_serial"):
            (self.root / "sys/class/dmi/id" / name).write_text("SECRET_IDENTIFIER")
        (self.root / "sys/class/power_supply/BAT1/serial_number").write_text("SECRET_BATTERY")
        (self.root / "etc/hostname").write_text("SECRET_HOSTNAME")
        self.assertNotIn("SECRET", self.report())

    def test_empty_root_is_valid_incomplete_inventory(self):
        empty = self.base / "empty"
        empty.mkdir()
        report = diagnose.Inventory(empty, offline=True).collect()
        self.assertIn("Fine", report)
        self.assertNotIn("83M0", report)

    def test_data_not_executed(self):
        (self.root / "etc/os-release").write_text('ID=fedora\nVERSION_ID=45\nSURPRISE=$(touch PWNED)\n')
        self.assertNotIn("SURPRISE", self.report())
        self.assertFalse((self.base / "PWNED").exists())

    def test_repeated_reports_do_not_overwrite(self):
        args = ["--root", str(self.root), "--output", str(self.base)]
        before = digests(self.root)
        self.assertEqual(diagnose.main(args), 0)
        self.assertEqual(diagnose.main(args), 0)
        self.assertEqual(len(list(self.base.glob("ananke-diagnostic-*.txt"))), 2)
        self.assertEqual(before, digests(self.root))

    def test_real_probe_rejected_on_windows(self):
        with patch.object(diagnose.platform, "system", return_value="Windows"):
            with self.assertRaises(SystemExit) as error:
                diagnose.main(["--output", str(self.base)])
        self.assertEqual(error.exception.code, 2)
        self.assertEqual(list(self.base.glob("ananke-diagnostic-*.txt")), [])

    def test_missing_command_is_recorded(self):
        inventory = diagnose.Inventory(self.root)
        with patch.object(diagnose.shutil, "which", return_value=None):
            inventory.command(["lspci", "-nnk"])
        self.assertIn("comando non disponibile", "\n".join(inventory.lines))

    def test_timeout_is_recorded_and_no_shell_used(self):
        inventory = diagnose.Inventory(self.root)
        with patch.object(diagnose.shutil, "which", return_value="/usr/bin/rpm"), patch.object(
                diagnose.subprocess, "run", side_effect=subprocess.TimeoutExpired("rpm", 12)) as run:
            inventory.command(["rpm", "-q", "kernel-core"])
        self.assertIn("timeout", "\n".join(inventory.lines))
        self.assertNotIn("shell", run.call_args.kwargs)

    def test_terminal_escapes_removed(self):
        self.assertEqual(diagnose.clean("\x1b[31mred\x1b[0m\x00\x07"), "red")

    def test_large_cpuinfo_keeps_first_cpu_description(self):
        cpuinfo = self.root / "proc/cpuinfo"
        cpuinfo.write_text("model name : Synthetic CPU\n" * 2000)
        report = self.report()
        self.assertEqual(report.count("model name: Synthetic CPU"), 1)

    def test_firmware_asset_value_is_not_collected(self):
        attribute = self.root / "sys/class/firmware-attributes/test/attributes/AssetTag"
        attribute.mkdir(parents=True)
        (attribute / "current_value").write_text("SECRET_ASSET")
        (attribute / "type").write_text("string")
        report = self.report()
        self.assertIn("AssetTag", report)
        self.assertNotIn("SECRET_ASSET", report)


if __name__ == "__main__":
    unittest.main()

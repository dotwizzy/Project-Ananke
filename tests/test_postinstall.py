"""Read-only installer guard tests. Never invokes a package transaction."""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[1]
BASH = os.environ.get("ANANKE_BASH", "bash")

def digest_tree(root):
    return {str(p.relative_to(root)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in root.rglob("*") if p.is_file()}

class PostinstallTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="ananke-tests-")
        self.root = Path(self.temp.name) / "fixture"
        shutil.copytree(PROJECT / "tests/fixtures/sysroot", self.root)

    def tearDown(self):
        self.temp.cleanup()

    def run_script(self, *args):
        return subprocess.run([BASH, str(PROJECT / "scripts/postinstall.sh"), *args],
                              text=True, capture_output=True, timeout=20)

    def test_shell_syntax(self):
        p = subprocess.run([BASH, "-n", str(PROJECT / "scripts/postinstall.sh")], capture_output=True)
        self.assertEqual(p.returncode, 0, p.stderr)

    def test_offline_check_never_claims_live_success(self):
        before = digest_tree(self.root)
        p = self.run_script("--check", "--root", str(self.root))
        self.assertEqual(p.returncode, 2, p.stdout + p.stderr)
        self.assertIn("NOT verified", p.stdout)
        self.assertEqual(before, digest_tree(self.root))

    def test_apply_refuses_offline_root_before_any_action(self):
        before = digest_tree(self.root)
        p = self.run_script("--apply", "--root", str(self.root), "--stage", "all")
        self.assertEqual(p.returncode, 1)
        self.assertIn("apply refused", p.stderr)
        self.assertEqual(before, digest_tree(self.root))

    def test_wrong_fedora(self):
        (self.root / "etc/os-release").write_text("ID=fedora\nVERSION_ID=44\n")
        p = self.run_script("--check", "--root", str(self.root))
        self.assertEqual(p.returncode, 1)
        self.assertIn("Only Fedora 45", p.stderr)

    def test_other_model(self):
        (self.root / "sys/class/dmi/id/product_name").write_text("OTHER")
        self.assertEqual(self.run_script("--check", "--root", str(self.root)).returncode, 1)

    def test_atomic(self):
        (self.root / "run").mkdir()
        (self.root / "run/ostree-booted").touch()
        self.assertEqual(self.run_script("--check", "--root", str(self.root)).returncode, 1)

    def test_os_release_is_not_executed(self):
        marker = self.root / "executed"
        (self.root / "etc/os-release").write_text(
            f'ID=fedora\nVERSION_ID=45\nSURPRISE=$(touch "{marker.as_posix()}")\n')
        p = self.run_script("--check", "--root", str(self.root))
        self.assertEqual(p.returncode, 2, p.stderr)
        self.assertFalse(marker.exists())

    def test_modes_cannot_be_combined(self):
        self.assertEqual(self.run_script("--check", "--apply").returncode, 1)

    def test_unknown_stage(self):
        self.assertEqual(self.run_script("--check", "--stage", "unsafe").returncode, 1)

    def test_missing_argument(self):
        self.assertEqual(self.run_script("--root").returncode, 1)

if __name__ == "__main__":
    unittest.main()

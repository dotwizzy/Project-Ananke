"""Installer tests. Only --check runs, which changes nothing; other systems
are played by a made-up os-release and stand-in package tools inside
bubblewrap, and are skipped without it."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

PROJECT = Path(__file__).resolve().parents[1]
SCRIPT = PROJECT / "install.sh"
SYSTEMS = {
    "ubuntu": 'ID=ubuntu\nID_LIKE=debian\nPRETTY_NAME="Ubuntu"\n',
    "mint": 'ID=linuxmint\nID_LIKE="ubuntu debian"\nPRETTY_NAME="Linux Mint"\n',
    "fedora": 'ID=fedora\nPRETTY_NAME="Fedora"\n',
    "endeavouros": 'ID=endeavouros\nID_LIKE=arch\nPRETTY_NAME="EndeavourOS"\n',
    "debian": 'ID=debian\nPRETTY_NAME="Debian"\n',
    "opensuse": 'ID=opensuse-tumbleweed\nID_LIKE="opensuse suse"\nPRETTY_NAME="openSUSE"\n',
    "mx": 'ID=mx\nID_LIKE=debian\nPRETTY_NAME="MX Linux"\n',
    "void": 'ID="void"\nPRETTY_NAME="Void Linux"\n',
    "alpine": 'ID=alpine\nPRETTY_NAME="Alpine Linux"\n',
    "gentoo": 'ID=gentoo\nPRETTY_NAME="Gentoo Linux"\n',
    "nixos": 'ID=nixos\nPRETTY_NAME="NixOS"\n',
    "unheard-of": 'ID=unheard-of\nPRETTY_NAME="Unheard Of"\n',
    "steamos": 'ID=steamos\nID_LIKE=arch\nPRETTY_NAME="SteamOS"\n',
    "bazzite": 'ID=bazzite\nID_LIKE="fedora"\nPRETTY_NAME="Bazzite"\n',
}


def sandbox_works():
    return shutil.which("bwrap") and subprocess.run(
        ["bwrap", "--ro-bind", "/", "/", "--dev", "/dev", "true"],
        capture_output=True).returncode == 0


class Arguments(unittest.TestCase):
    def test_unknown_argument_is_refused(self):
        run = subprocess.run(["bash", SCRIPT, "--force"], capture_output=True, text=True)
        self.assertEqual(run.returncode, 1)
        self.assertIn("Unknown argument", run.stderr)


@unittest.skipIf(os.geteuid() == 0, "the installer refuses root")
@unittest.skipUnless(sandbox_works(), "bubblewrap is not available")
class Systems(unittest.TestCase):
    def check(self, system, ostree=False, read_only=False):
        with tempfile.TemporaryDirectory() as work:
            work = Path(work)
            (work / "os-release").write_text(SYSTEMS[system])
            tools = work / "bin"
            tools.mkdir()
            # Nothing is installed on the made-up system, and sudo is recorded.
            for name in ("rpm", "dpkg-query", "xbps-query", "apk"):
                (tools / name).write_text("#!/bin/sh\nexit 1\n")
            (tools / "pacman").write_text('#!/bin/sh\n[ "$1" = -T ] && echo "$2"\nexit 1\n')
            (tools / "findmnt").write_text(f"#!/bin/sh\necho {'ro' if read_only else 'rw'},relatime\n")
            (tools / "rpm-ostree").write_text("#!/bin/sh\nexit 1\n")
            (tools / "sudo").write_text("#!/bin/sh\necho SUDO-USED\n")
            for tool in tools.iterdir():
                tool.chmod(0o755)
            command = ["bwrap", "--ro-bind", "/", "/", "--dev", "/dev", "--proc", "/proc",
                       "--ro-bind", work, "/mnt", "--tmpfs", "/run",
                       "--ro-bind", work / "os-release", os.path.realpath("/etc/os-release"),
                       "--setenv", "PATH", "/mnt/bin:" + os.environ["PATH"]]
            if ostree:
                command += ["--ro-bind", work / "os-release", "/run/ostree-booted"]
            return subprocess.run(command + ["bash", SCRIPT, "--check"],
                                  capture_output=True, text=True)

    def test_supported_systems_list_their_own_packages(self):
        for system, package in (("ubuntu", "qml6-module-qtquick"), ("mint", "qt6-base-dev"),
                                ("fedora", "qt6-qtdeclarative"), ("endeavouros", "qt6-declarative"),
                                ("opensuse", "layer-shell-qt6-imports"), ("void", "qt6-declarative-devel"),
                                ("alpine", "qt6-qtdeclarative"), ("gentoo", "dev-qt/qtdeclarative")):
            with self.subTest(system):
                run = self.check(system)
                self.assertEqual(run.returncode, 0, run.stderr)
                self.assertIn(f"   {package}\n", run.stdout)
                self.assertNotIn("SUDO-USED", run.stdout + run.stderr)
                for line in run.stdout.splitlines():
                    if line.startswith("   "):
                        self.assertRegex(line, r"^   [a-z][A-Za-z0-9+./-]+$")

    def test_unknown_name_goes_by_the_package_manager(self):
        run = self.check("unheard-of")
        self.assertEqual(run.returncode, 0, run.stderr)
        self.assertIn("   qt6-declarative\n", run.stdout)

    def test_refused_systems(self):
        for system, reason in (("debian", "based on Debian"), ("mx", "based on Debian"),
                               ("steamos", "read-only system"), ("nixos", "own configuration")):
            with self.subTest(system):
                run = self.check(system)
                self.assertEqual(run.returncode, 1)
                self.assertIn(reason, run.stderr)

    def test_read_only_system_is_refused(self):
        run = self.check("opensuse", read_only=True)
        self.assertEqual(run.returncode, 1)
        self.assertIn("read-only system", run.stderr)

    def test_atomic_fedora_builds_in_a_container(self):
        run = self.check("bazzite", ostree=True)
        self.assertEqual(run.returncode, 0, run.stderr)
        self.assertIn("temporary Fedora container", run.stdout)


if __name__ == "__main__":
    unittest.main()

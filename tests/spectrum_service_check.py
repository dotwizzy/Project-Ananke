"""Check the Spectrum D-Bus surface and authorization without HID access."""
import os
import subprocess
import sys
import time

busctl, service = sys.argv[1:]
address = os.environ["DBUS_SESSION_BUS_ADDRESS"]
name = "io.github.dotwizzy.AnankeLinux.Spectrum"
path = "/io/github/dotwizzy/AnankeLinux/Spectrum"
interface = "io.github.dotwizzy.AnankeLinux.Spectrum1"


def call(*args):
    return subprocess.run(
        [busctl, f"--address={address}", "--timeout=3s", *args],
        capture_output=True, text=True, timeout=5, check=False,
    )


# A short quiet period: the service must leave by itself once the checks end.
environment = {**os.environ, "DBUS_SYSTEM_BUS_ADDRESS": address, "ANANKE_IDLE_EXIT_MS": "2000"}
with subprocess.Popen([service], env=environment) as daemon:
    try:
        for _ in range(40):
            result = call("introspect", name, path, interface)
            if result.returncode == 0:
                break
            assert daemon.poll() is None, "Spectrum service exited"
            time.sleep(0.05)
        assert result.returncode == 0, result.stderr
        methods = [line.split()[:4] for line in result.stdout.splitlines() if " method " in line]
        assert methods == [
            [".ApplyProfiles", "method", "s", "a{sv}"],
            [".ReadProfiles", "method", "-", "a{sv}"],
            [".ReadState", "method", "-", "a{sv}"],
            [".SetBrightness", "method", "ii", "a{sv}"],
            [".SetSlot", "method", "ii", "a{sv}"],
        ], result.stdout
        invalid = call("call", name, path, interface, "SetSlot", "ii", "1", "7")
        assert invalid.returncode and "Slot must be" in invalid.stderr, invalid
        # This private bus has no polkit authority. Rejection precedes HID access.
        for method in ("SetSlot", "SetBrightness"):
            denied = call("call", name, path, interface, method, "ii", "1", "2")
            assert denied.returncode and "active local session" in denied.stderr, denied
        denied = call("call", name, path, interface, "ApplyProfiles", "s", "version = 1")
        assert denied.returncode and "active local session" in denied.stderr, denied

        # Idle: the name is released and the process ends cleanly; the bus
        # would start it again on the next call.
        daemon.wait(timeout=10)
        assert daemon.returncode == 0, daemon.returncode
        gone = call("status", name)
        assert gone.returncode, "the name is still owned after the idle exit"
    finally:
        if daemon.poll() is None:
            daemon.terminate()
        daemon.wait(timeout=5)

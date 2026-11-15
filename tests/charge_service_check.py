"""Exercise the real D-Bus entry point with no authority on a private bus."""
import os
import subprocess
import sys
import time

busctl, service = sys.argv[1:]
address = os.environ["DBUS_SESSION_BUS_ADDRESS"]
name = "io.github.dotwizzy.AnankeLinux.Hardware"
path = "/io/github/dotwizzy/AnankeLinux/Hardware"
interface = "io.github.dotwizzy.AnankeLinux.Hardware1"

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
            assert daemon.poll() is None, "Service exited"
            time.sleep(0.05)
        assert result.returncode == 0 and "SetChargeMode" in result.stdout, result.stderr

        bad = call("call", name, path, interface, "SetChargeMode", "uu", "0", "3")
        assert bad.returncode and "Expected charge modes" in bad.stderr, bad

        # The private bus has no polkit authority. A valid request must fail
        # authorization even if it merely asks to keep the current mode.
        denied = call("call", name, path, interface, "SetChargeMode", "uu", "0", "0")
        assert denied.returncode and "authorization was denied or unavailable" in denied.stderr, denied
        denied = call("call", name, path, interface, "SetPerformanceProfile", "ss", "balanced", "custom")
        assert denied.returncode and "authorization was denied or unavailable" in denied.stderr, denied
        denied = call("call", name, path, interface, "SetPerformanceLimits", "a{sv}a{sv}",
                      "1", "ppt_pl1_spl", "i", "65", "1", "ppt_pl1_spl", "i", "64")
        assert denied.returncode and "authorization was denied or unavailable" in denied.stderr, denied
        bad = call("call", name, path, interface, "SetFanMode", "i", "60")
        assert bad.returncode and "Fan mode must be" in bad.stderr, bad
        denied = call("call", name, path, interface, "SetFanMode", "i", "30")
        assert denied.returncode and "authorization was denied or unavailable" in denied.stderr, denied
        bad = call("call", name, path, interface, "SetFnLock", "bb", "false", "false")
        assert bad.returncode and "Choose a different Fn Lock state" in bad.stderr, bad
        denied = call("call", name, path, interface, "SetFnLock", "bb", "false", "true")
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

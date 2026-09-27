using System;
using System.Drawing;
using System.IO;

static class Tests
{
    static int failures;

    static void Main()
    {
        FanCurves();
        Profiles();
        LightingFiles();
        ThermalWatchdog();
        ThemePalette();
        DisplayAndRefresh();
        DustCleanCycle();
        BentoPersistence();

        Console.WriteLine();
        Console.WriteLine(failures == 0 ? "All tests passed." : failures + " test(s) failed.");
        Environment.ExitCode = failures == 0 ? 0 : 1;
    }

    static void FanCurves()
    {
        Check("default fan curve is safe", FanCurveShape.IsSafeCurve(FanCurveShape.Default));
        Check("flat fan curve is refused", !FanCurveShape.IsSafeCurve(
            new ushort[] { 8, 8, 8, 8, 8, 8, 8, 8, 8, 8 }));
        Check("falling fan curve is refused", !FanCurveShape.IsSafeCurve(
            new ushort[] { 1, 2, 3, 4, 5, 6, 5, 8, 9, 10 }));
        Check("curve below safety floor is refused", !FanCurveShape.IsSafeCurve(
            new ushort[] { 1, 1, 1, 1, 1, 1, 1, 1, 2, 5 }));
        Check("curve above hardware ladder is refused", !FanCurveShape.IsSafeCurve(
            new ushort[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 500 }));
    }

    static void Profiles()
    {
        for (int i = 0; i < Firmware.WIRE_PROFILES.Length; i++)
            Check("profile round trip " + i,
                  Firmware.ProfileFromWire(Firmware.WireFor(i)) == i);
        Check("invalid UI profile is refused", Firmware.WireFor(-1) == -1);
        Check("unknown wire profile is refused", Firmware.ProfileFromWire(42) == -1);
    }

    static void LightingFiles()
    {
        string path = Path.Combine(Path.GetTempPath(), "ananke-test-" + Guid.NewGuid() + ".ananke");
        try
        {
            LightingProfile original = new LightingProfile(
                "Tests", "Purple #1", SpectrumKeyboard.EFFECT_COLOUR_WAVE, 3,
                SpectrumKeyboard.DIR_RIGHT_TO_LEFT, SpectrumKeyboard.COLOUR_LIST,
                new int[] { 0xA855F7, 0x112233 });
            LightingLibrary.Save(path, new LightingProfile[] { original });
            LightingProfile[] loaded = LightingLibrary.Load(path);
            Check("lighting profile count", loaded.Length == 1);
            Check("lighting values survive a file round trip", loaded.Length == 1
                && loaded[0].Name == original.Name
                && loaded[0].Effect == original.Effect
                && loaded[0].Speed == original.Speed
                && loaded[0].Direction == original.Direction
                && loaded[0].ColourMode == original.ColourMode
                && Same(loaded[0].Colours, original.Colours));
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }
    }

    static void ThermalWatchdog()
    {
        ThermalGuard guard = new ThermalGuard(96, 8, Firmware.WIRE_CUSTOM, 5);
        for (int i = 0; i < 4; i++)
            Check("watchdog waits for sample " + (i + 1), !guard.Observe(96, Firmware.WIRE_CUSTOM));
        Check("watchdog fires on fifth hot sample", guard.Observe(96, Firmware.WIRE_CUSTOM));
        Check("watchdog fires only once while hot", !guard.Observe(99, Firmware.WIRE_CUSTOM));
        Check("watchdog rearms after cooling", !guard.Observe(87, Firmware.WIRE_CUSTOM));
        for (int i = 0; i < 4; i++) guard.Observe(97, Firmware.WIRE_CUSTOM);
        Check("watchdog fires again after cooling", guard.Observe(97, Firmware.WIRE_CUSTOM));
        guard.Retry();
        Check("failed reset is retried next sample", guard.Observe(97, Firmware.WIRE_CUSTOM));
        Check("stock profile clears watchdog state", !guard.Observe(97, Firmware.WIRE_BALANCED));
    }

    static void ThemePalette()
    {
        Color accent = Color.FromArgb(255, 102, 0);
        Theme.Apply(false, accent);
        Check("Windows accent becomes the primary colour", Theme.Purple.ToArgb() == accent.ToArgb());
        Check("accent palette provides distinct tonal variants",
              Theme.AccentSoft.ToArgb() != Theme.Purple.ToArgb()
              && Theme.AccentStrong.ToArgb() != Theme.Purple.ToArgb());
        Check("selection surface is derived from the accent",
              Theme.Selected.ToArgb() != Color.FromArgb(64, 46, 106).ToArgb());
    }

    static void DisplayAndRefresh()
    {
        int[] rates = DisplaySettings.SupportedRefreshRates();
        Check("supported refresh rates detected", rates != null && rates.Length > 0);
        if (rates != null && rates.Length > 0)
        {
            Check("rates contains 60Hz", Array.IndexOf(rates, 60) >= 0);
            Check("rates are positive", rates[0] > 0);
        }
    }

    static void DustCleanCycle()
    {
        Check("dust clean is initially stopped", !Firmware.IsDustCleaning && Firmware.DustCleanRemaining == 0);
        Firmware.StartDustCleaning(10);
        Check("dust clean active after start", Firmware.IsDustCleaning);
        Check("dust clean countdown remaining > 0", Firmware.DustCleanRemaining > 0 && Firmware.DustCleanRemaining <= 10);
        Firmware.StopDustCleaning();
        Check("dust clean stopped after stop", !Firmware.IsDustCleaning && Firmware.DustCleanRemaining == 0);
    }

    static void BentoPersistence()
    {
        var pinned = BentoLayoutConfig.LoadPinned();
        Check("default bento pinned widgets loaded", pinned.Count >= 6);
        Check("hero telemetry widget is pinned by default", pinned.Contains("hero_telemetry"));
        Check("power modes widget is pinned by default", pinned.Contains("power_modes"));
    }

    static bool Same(int[] a, int[] b)
    {
        if (a == null || b == null) return a == b;
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static void Check(string name, bool passed)
    {
        Console.WriteLine("  [{0}] {1}", passed ? "ok" : "FAIL", name);
        if (!passed) failures++;
    }
}

// LightingLibrary keeps exports under Settings in the application. Tests use
// their own temporary file and only need the type to satisfy the compiler.
static class Settings
{
    public static string Folder() { return Path.GetTempPath(); }
}

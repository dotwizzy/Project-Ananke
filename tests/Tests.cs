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
        CustomLimits();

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

        int[] panel = { 60, 120, 165 };
        Check("high rate is the highest listed", DisplaySettings.Choice(panel, true) == 165);
        Check("low rate is the lowest listed", DisplaySettings.Choice(panel, false) == 60);
        Check("one rate offers no switch", DisplaySettings.Choice(new int[] { 60 }, true) == 0);
        Check("no rates offers no switch", DisplaySettings.Choice(null, false) == 0);
    }

    // The cycle with a fake clock and a fake fan switch: nothing here
    // touches the hardware, even when the tests run elevated on the Legion.
    static void DustCleanCycle()
    {
        DateTime now = new DateTime(2026, 1, 1, 12, 0, 0);
        System.Collections.Generic.List<bool> switched = new System.Collections.Generic.List<bool>();
        DustCycle cycle = new DustCycle(delegate(bool on) { switched.Add(on); }, delegate { return now; });
        int restored = 0;

        Check("dust cycle starts stopped", !cycle.Running && cycle.Remaining == 0);
        Check("dust cycle starts", cycle.Start(30, delegate { restored++; }));
        Check("dust cycle turns full speed on", switched.Count == 1 && switched[0]);
        Check("dust cycle counts the whole time", cycle.Running && cycle.Remaining == 30);
        now = now.AddSeconds(10.2);
        Check("dust cycle counts down", cycle.Remaining == 20);
        Check("second start is refused", !cycle.Start(30, delegate { restored += 100; }));
        cycle.Stop();
        Check("stop restores exactly once", restored == 1);
        Check("dust cycle stopped after stop", !cycle.Running && cycle.Remaining == 0);
        cycle.Stop();
        Check("a second stop restores nothing", restored == 1);
        Check("restore is left to the caller", switched.Count == 1);

        cycle.Start(5, null);
        now = now.AddSeconds(6);
        Check("dust cycle ends with the clock", !cycle.Running);
        cycle.Stop();
    }

    static Capabilities.Limit Range(int min, int max, int step)
    {
        Capabilities.Limit l = new Capabilities.Limit();
        l.Min = min; l.Max = max; l.Step = step; l.Adjustable = max > min && step > 0;
        return l;
    }

    // The same checks the firmware writes go through, with the ranges from
    // docs/hardware-83M0.md.
    static void CustomLimits()
    {
        Capabilities.Limit cpuTemp = Range(85, 100, 1);
        Check("cpu temperature inside range accepted", Capabilities.Accepts(cpuTemp, 95));
        Check("cpu temperature below range refused", !Capabilities.Accepts(cpuTemp, 80));
        Check("cpu temperature above range refused", !Capabilities.Accepts(cpuTemp, 101));
        Check("out of range value moved to the edge", Capabilities.Nearest(cpuTemp, 80) == 85);

        Capabilities.Limit stepped = Range(40, 90, 5);
        Check("value off the step refused", !Capabilities.Accepts(stepped, 62));
        Check("value on the step accepted", Capabilities.Accepts(stepped, 65));
        Check("value moved onto the step", Capabilities.Nearest(stepped, 62) == 60);

        Capabilities.Limit ctgp = new Capabilities.Limit();
        ctgp.Choices = new int[] { 50, 60, 80, 90, 100 };
        ctgp.Adjustable = true;
        Check("listed gpu budget accepted", Capabilities.Accepts(ctgp, 80));
        Check("unlisted gpu budget refused", !Capabilities.Accepts(ctgp, 70));
        Check("gpu budget moved to nearest choice", Capabilities.Nearest(ctgp, 84) == 80);

        Check("fixed setting refused", !Capabilities.Accepts(new Capabilities.Limit(), 0));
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

using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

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
        RadeonReadings();
        DustCleanCycle();
        CustomLimits();
        Meters();
        SystemToolsLogic();
        AutomationLogic();
        ChargeAndDevices();
        SpecialKeys();
        TextDrawing();
        FnKeysLogic();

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

            // A slot that did not answer is a gap in the file; the blocks
            // after it must still say which slot they are.
            LightingProfile gap = new LightingProfile();
            gap.Effect = LightingLibrary.UNREADABLE;
            LightingProfile third = new LightingProfile();
            third.Name = "Third"; third.Effect = SpectrumKeyboard.EFFECT_ALWAYS_ON;
            LightingLibrary.Save(path, new LightingProfile[] { original, gap, third });
            loaded = LightingLibrary.Load(path);
            Check("lighting slots survive a gap", loaded.Length == 2 && loaded[0].Slot == 1 && loaded[1].Slot == 3);
        }
        finally
        {
            try { File.Delete(path); } catch { }
        }

        // The effect list: one entry per effect, and settings only where the
        // effect takes them.
        bool once = true, defaults = true;
        for (int i = 0; i < LightingLibrary.Kinds.Length; i++)
        {
            EffectKind k = LightingLibrary.Kinds[i];
            for (int j = 0; j < i; j++) if (LightingLibrary.Kinds[j].Effect == k.Effect) once = false;
            if (k.Preset >= LightingLibrary.Presets.Length) defaults = false;
            if (k.Directions != null && Array.IndexOf(k.Directions, k.Direction) < 0) defaults = false;
        }
        Check("every effect is listed once", once);
        Check("every effect starts on settings it takes", defaults);

        EffectKind rainbow = LightingLibrary.Kinds[0], always = null;
        foreach (EffectKind k in LightingLibrary.Kinds)
            if (k.Effect == SpectrumKeyboard.EFFECT_ALWAYS_ON) always = k;
        LightingProfile r = LightingLibrary.Make(rainbow, 9, SpectrumKeyboard.DIR_BOTTOM_TO_TOP, 3);
        Check("a rainbow takes no colour list", r.ColourMode == SpectrumKeyboard.COLOUR_NONE && r.Colours == null);
        Check("speed stays within the keyboard's three", r.Speed == 3);
        Check("a direction the effect offers is kept", r.Direction == SpectrumKeyboard.DIR_BOTTOM_TO_TOP);
        LightingProfile a = LightingLibrary.Make(always, 3, SpectrumKeyboard.DIR_BOTTOM_TO_TOP, 0);
        Check("a static colour has no speed or direction", a.Speed == 0 && a.Direction == always.Direction);
        Check("the random preset asks the keyboard for random colours",
              a.ColourMode == SpectrumKeyboard.COLOUR_RANDOM && a.Colours == null);
        LightingProfile b = LightingLibrary.Make(always, 2, 0, 99);
        Check("an unknown preset falls back to the effect's own",
              b.ColourMode == SpectrumKeyboard.COLOUR_LIST && Same(b.Colours, LightingLibrary.Presets[always.Preset].Colours));
        Check("Off has a name", SpectrumKeyboard.EffectName(SpectrumKeyboard.EFFECT_OFF) == "Off");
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

    static double HueGap(Color a, Color b)
    {
        double d = Math.Abs(Tonal.Hue(a) - Tonal.Hue(b)) % 360;
        return d > 180 ? 360 - d : d;
    }

    // Every accent Windows might hand over, in both modes: the text roles
    // must stay readable (WCAG AA 4.5:1, body text 7:1) and the scheme must
    // keep the accent's hue.
    static void ThemePalette()
    {
        Color[] seeds =
        {
            Color.FromArgb(255, 102, 0),   // orange
            Color.FromArgb(0, 120, 212),   // Windows default blue
            Color.FromArgb(16, 124, 16),   // green
            Color.FromArgb(0, 32, 96),     // very dark navy
            Color.FromArgb(255, 230, 0),   // yellow, the hard one on white
            Color.FromArgb(128, 128, 128)  // grey, no hue at all
        };
        string[] names = { "orange", "blue", "green", "navy", "yellow", "grey" };
        for (int i = 0; i < seeds.Length; i++)
        {
            foreach (bool light in new bool[] { false, true })
            {
                Theme.Apply(light, seeds[i]);
                string tag = names[i] + (light ? " light" : " dark");
                bool readable =
                    Tonal.Contrast(Theme.Text, Theme.Background) >= 7
                    && Tonal.Contrast(Theme.Text, Theme.Card) >= 7
                    && Tonal.Contrast(Theme.Faint, Theme.Background) >= 4.5
                    && Tonal.Contrast(Theme.Faint, Theme.Card) >= 4.5
                    && Tonal.Contrast(Theme.OnPrimary, Theme.Purple) >= 4.5
                    && Tonal.Contrast(Theme.OnPrimaryContainer, Theme.PrimaryContainer) >= 4.5
                    && Tonal.Contrast(Theme.Text, Theme.Selected) >= 4.5
                    && Tonal.Contrast(Theme.OnTertiaryContainer, Theme.TertiaryContainer) >= 4.5
                    && Tonal.Contrast(Theme.Purple, Theme.Background) >= 3;
                Check("theme " + tag + " is readable", readable);
                if (i != 5)
                    Check("theme " + tag + " keeps the accent hue",
                          HueGap(Theme.Purple, seeds[i]) < 15 && HueGap(Theme.Selected, seeds[i]) < 25);
            }
        }
        Theme.Apply(false, Color.FromArgb(255, 102, 0));
        Check("dark surfaces stay dark", Tonal.Contrast(Theme.Background, Color.Black) < 1.3);
        Theme.Apply(true, Color.FromArgb(255, 102, 0));
        Check("light surfaces stay light", Tonal.Contrast(Theme.Background, Color.White) < 1.1);
        Check("tones are ordered", Tonal.Contrast(Tonal.Tone(30, 40, 10), Color.Black)
                                   < Tonal.Contrast(Tonal.Tone(30, 40, 50), Color.Black));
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

    // Reads only. Without an AMD driver Read answers null and that is the
    // whole test; with one, every value the driver says it supports has to
    // sit inside the range it published, or the page would draw a slider
    // with its handle off the end. Writes are tools\radeon.ps1's job.
    static void RadeonReadings()
    {
        RadeonState s = null;
        bool threw = false;
        try { s = Radeon.Read(); } catch { threw = true; }
        Check("radeon read does not throw", !threw);
        if (s == null) return;
        bool inside = true;
        foreach (System.Reflection.FieldInfo f in typeof(RadeonState).GetFields())
        {
            RadeonSetting r = f.GetValue(s) as RadeonSetting;
            if (r == null || !r.Supported || r.Max <= r.Min) continue;
            // Vari-Bright's level is -1 when no level reads as current: an
            // answer, not a value out of range. The next checks cover it.
            if (r == s.VariBright && r.Value == -1) continue;
            if (r.Value < r.Min || r.Value > r.Max) { inside = false; Console.WriteLine("    " + f.Name + " " + r.Value + " outside " + r.Min + ".." + r.Max); }
        }
        Check("radeon values sit inside their ranges", inside);
        Check("radeon chill limits are ordered", !s.Chill.Supported || s.Chill.Value <= s.Chill.Upper);
        Check("radeon vari-bright level is known when on", !s.VariBright.On || s.VariBright.Value >= 0);
        // The listed levels are the driver's own numbers, or 0 for "none".
        Check("radeon anti-aliasing level is listed", !s.AaLevel.Supported || s.AaLevel.Value == 0
              || Array.IndexOf(Radeon.AA_LEVELS, s.AaLevel.Value) >= 0);
        Check("radeon anisotropic level is listed when on", !s.Anisotropic.On
              || Array.IndexOf(Radeon.AF_LEVELS, s.Anisotropic.Value) >= 0);
        Check("radeon tessellation level is listed", !s.TessLevel.Supported
              || Array.IndexOf(Radeon.TESS_LEVELS, s.TessLevel.Value) >= 0);
        RadeonMetrics m = Radeon.Metrics();
        Check("radeon readings are plausible", m == null
              || ((m.Load < 0 || m.Load <= 100) && (m.Temperature < 0 || m.Temperature < 125)
                  && (m.MemoryUsed < 0 || m.MemoryTotal < 0 || m.MemoryUsed <= m.MemoryTotal)));
        Radeon.Close();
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

    static void Meters()
    {
        // 55 W for 4 s is 220 J, 220 / 3.6e-9 pWh.
        long e = (long)(220 / 3.6e-9);
        Check("energy counter becomes watts", Math.Abs(PowerMeter.WattsFromEnergy(1000, 1000 + e, 4) - 55) < 0.01);
        Check("counter going backwards is no reading", PowerMeter.WattsFromEnergy(5000, 4000, 1) < 0);
        Check("interval too short is no reading", PowerMeter.WattsFromEnergy(0, 100, 0.05) < 0);

        PowerMeter.BatteryInfo b = new PowerMeter.BatteryInfo();
        b.DesignMWh = 80000; b.FullMWh = 84570;
        Check("new battery shows no wear", b.WearPercent == 0 && Math.Abs(b.HealthPercent - 105.7) < 0.1);
        b.FullMWh = 68000;
        Check("worn battery shows its wear", Math.Abs(b.WearPercent - 15) < 0.01);
        b.DesignMWh = 0;
        Check("unknown design capacity is no reading", b.WearPercent < 0);
    }

    static void SystemToolsLogic()
    {
        Check("startup entry without flag is enabled", StartupApps.IsEnabled(null));
        Check("startup flag 02 is enabled", StartupApps.IsEnabled(new byte[] { 2, 0, 0, 0 }));
        Check("startup flag 03 is disabled", !StartupApps.IsEnabled(new byte[] { 3, 0, 0, 0 }));
        Check("startup flag 06 is enabled", StartupApps.IsEnabled(new byte[] { 6, 0, 0, 0 }));
        byte[] off = StartupApps.Flag(false, new DateTime(2026, 9, 27, 12, 0, 0, DateTimeKind.Utc));
        Check("disable flag is what Task Manager writes", off.Length == 12 && off[0] == 3
              && BitConverter.ToInt64(off, 4) == new DateTime(2026, 9, 27, 12, 0, 0, DateTimeKind.Utc).ToFileTimeUtc());
        Check("enable flag round-trips", StartupApps.IsEnabled(StartupApps.Flag(true, DateTime.Now)));

        Check("power mode guids map back", PowerMode.IndexOf(PowerMode.BestEfficiency) == 0
              && PowerMode.IndexOf(PowerMode.Balanced) == 1 && PowerMode.IndexOf(PowerMode.BestPerformance) == 2);
        Check("quiet profile wants efficiency", PowerMode.ForProfile(0) == 0);
        Check("custom profile wants performance", PowerMode.ForProfile(4) == 2);
        int mode = PowerMode.Get();
        Check("power mode reads as a known mode or nothing", mode >= -1 && mode <= 2);
        int br = Brightness.Get();
        Check("brightness reads as a percentage or nothing", br >= -1 && br <= 100);
    }

    static void AutomationLogic()
    {
        AutomationRules r = new AutomationRules();
        Check("disabled rules decide nothing", r.Decide(false, null).Profile == -1);

        r.Enabled = true;
        r.ProfileOnMains = 1; r.ProfileOnBattery = 0;
        r.RefreshOnMains = 1; r.RefreshOnBattery = 0;
        r.Apps.Add(new System.Collections.Generic.KeyValuePair<string, int>("Cyberpunk2077.exe", 2));

        AutomationRules.Target mains = r.Decide(true, new string[] { "explorer", "code" });
        AutomationRules.Target battery = r.Decide(false, new string[] { "explorer" });
        Check("mains rule applies", mains.Profile == 1 && mains.RefreshHigh == 1);
        Check("a power rule is not an app's", !mains.ForApp && !battery.ForApp);
        Check("an app rule says it is one", r.Decide(true, new string[] { "Cyberpunk2077" }).ForApp);
        Check("battery rule applies", battery.Profile == 0 && battery.RefreshHigh == 0);

        AutomationRules.Target game = r.Decide(false, new string[] { "explorer", "CYBERPUNK2077" });
        Check("running app beats the power source", game.Profile == 2 && game.Reason.Contains("Cyberpunk"));
        Check("refresh still follows the power source", game.RefreshHigh == 0);
        Check("same situation decides the same", r.Decide(true, new string[] { "code" }).SameAs(mains));

        AutomationRules back = AutomationRules.Parse(r.Serialise());
        Check("rules survive the file", back.Enabled && back.ProfileOnMains == 1 && back.ProfileOnBattery == 0
              && back.RefreshOnBattery == 0 && back.Apps.Count == 1 && back.Apps[0].Value == 2);
        AutomationRules junk = AutomationRules.Parse("enabled=1\nprofile.mains=9\napp=broken\nnonsense\napp=game.exe:7\n");
        Check("bad lines are ignored", junk.Enabled && junk.ProfileOnMains == -1 && junk.Apps.Count == 0);
    }

    static void ChargeAndDevices()
    {
        // 0x10860A00 is what the 83M0's energy driver answered, in Normal.
        Check("driver answer of this machine reads as normal", BatteryCharge.Decode(0x10860A00) == BatteryCharge.NORMAL);
        Check("conservation bit reads as conservation", BatteryCharge.Decode(0x00000020) == BatteryCharge.CONSERVATION);
        Check("charging with rapid bit reads as rapid", BatteryCharge.Decode(0x00000204) == BatteryCharge.RAPID);
        Check("no known bit reads as unknown", BatteryCharge.Decode(0) == BatteryCharge.UNKNOWN);
        Check("conservation from normal is one request", Same(BatteryCharge.Codes(BatteryCharge.NORMAL, BatteryCharge.CONSERVATION), new int[] { 3 }));
        Check("conservation from rapid leaves rapid first", Same(BatteryCharge.Codes(BatteryCharge.RAPID, BatteryCharge.CONSERVATION), new int[] { 8, 3 }));
        Check("rapid from conservation leaves conservation first", Same(BatteryCharge.Codes(BatteryCharge.CONSERVATION, BatteryCharge.RAPID), new int[] { 5, 7 }));
        Check("normal from conservation turns it off", Same(BatteryCharge.Codes(BatteryCharge.CONSERVATION, BatteryCharge.NORMAL), new int[] { 5 }));
        int charge = BatteryCharge.Get();
        Check("energy driver reads as a known mode or nothing", charge >= -1 && charge <= 2);

        DiskHealth.Disk disk = new DiskHealth.Disk();
        disk.Name = "SKHynix_HFS001TEM4X182N";
        Check("disk model is written the way people write it", disk.Model == "SK hynix HFS001TEM4X182N");
        System.Collections.Generic.List<DiskHealth.Disk> disks = DiskHealth.Read();
        bool distinct = true;
        for (int i = 0; i < disks.Count; i++)
            for (int j = i + 1; j < disks.Count; j++)
                if (disks[i].Id == disks[j].Id) distinct = false;
        Check("every disk is listed once, identical models included", distinct);

        int state = DiscreteGpu.PowerState();
        Check("discrete GPU power state is D0 to D3 or unknown", state >= -1 && state <= 3);
    }

    static bool Same(uint[] a, int[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != (uint)b[i]) return false;
        return true;
    }

    static void SpecialKeys()
    {
        // The line the listener wrote on the 83M0 when Fn+F9 was pressed.
        string seen = "Active=True InstanceName=ACPI\\PNP0C14\\LSK20_0 PressTypeDataVal=1 SECURITY_DESCRIPTOR= TIME_CREATED=134350624162549538 ";
        Check("Fn+F9 event reads as Fn+F9", LaptopKeys.FromEvent(seen) == LaptopKeys.FN_F9);
        Check("Fn+R event reads as Fn+R", LaptopKeys.FromEvent("PressTypeDataVal=16 ") == LaptopKeys.FN_R);
        Check("Fn+F11 event reads as the display switch", LaptopKeys.FromEvent("PressTypeDataVal=72 ") == LaptopKeys.SWITCH_DISPLAY);
        Check("event without a key reads as nothing", LaptopKeys.FromEvent("Active=True") == -1);
        Check("empty event reads as nothing", LaptopKeys.FromEvent(null) == -1);
        Check("event time is read", LaptopKeys.CreatedAt(seen) == 134350624162549538L);
        Check("event without a time reads as -1", LaptopKeys.CreatedAt("PressTypeDataVal=16") == -1);

        // One Fn+R press as the events.log of 17 October recorded it: three
        // events within 0.13 s, then the next press 7.5 s later.
        KeyDebounce d = new KeyDebounce();
        Check("first event of a press is taken", d.Accept(16, 134367395257355825L));
        Check("second event of the same press is dropped", !d.Accept(16, 134367395258358175L));
        Check("third event of the same press is dropped", !d.Accept(16, 134367395258565952L));
        Check("the next press is taken", d.Accept(16, 134367395332268734L));
        Check("another key right after is taken", d.Accept(1, 134367395332300000L));
    }

    static void FnKeysLogic()
    {
        Check("no microphone reads as unknown", Microphone.Combine(new bool[0]) == Microphone.UNKNOWN);
        Check("one live microphone keeps the machine live",
              Microphone.Combine(new bool[] { true, false }) == Microphone.LIVE);
        Check("all muted reads as muted", Microphone.Combine(new bool[] { true, true }) == Microphone.MUTED);

        // Lenovo Legion Toolkit's DriverKey bits.
        Check("Fn+F4 bit", DriverKeys.Has(256, DriverKeys.FN_F4) && !DriverKeys.Has(256, DriverKeys.FN_F10));
        Check("two keys in one reading", DriverKeys.Has(256 | 32, DriverKeys.FN_F10) && DriverKeys.Has(256 | 32, DriverKeys.FN_F4));

        Check("disabled service means Ananke has the keys", LenovoHotkeys.IsReplaced(LenovoHotkeys.DISABLED));
        Check("automatic service means Lenovo has them", !LenovoHotkeys.IsReplaced(LenovoHotkeys.AUTOMATIC));
        Check("missing service is not replaced", !LenovoHotkeys.IsReplaced(-1));

        Check("Fn+Space levels are backlight", LaptopKeys.IsBacklight(24) && LaptopKeys.IsBacklight(38) && !LaptopKeys.IsBacklight(32));
        Check("slots 32-37 are lighting slots", LaptopKeys.IsLightingSlot(32) && LaptopKeys.IsLightingSlot(37) && !LaptopKeys.IsLightingSlot(38));

        // The radio manager answers "radios on"; airplane mode is the reverse.
        Check("radios on means airplane off", Airplane.FromRadios(0, 1) == Airplane.OFF);
        Check("radios off means airplane on", Airplane.FromRadios(0, 0) == Airplane.ON);
        Check("a failed call is unknown", Airplane.FromRadios(unchecked((int)0x80004005), 1) == Airplane.UNKNOWN);

        // The flyout curves start at rest, end at rest and never overshoot.
        Check("ease out runs 0 to 1", Motion.EaseOut(0) == 0 && Motion.EaseOut(1) == 1 && Motion.EaseOut(2) == 1);
        Check("ease out is past half at a quarter", Motion.EaseOut(0.25) > 0.7);
        Check("ease in is slow at first", Motion.EaseIn(0.25) < 0.05 && Motion.EaseIn(1) == 1);
    }

    static void TextDrawing()
    {
        // The StringFormats the controls use, translated for GDI.
        TextFormatFlags left = PixelUi.Flags(PixelUi.Left(true));
        Check("left label: one line, centred vertically, ellipsis",
              (left & TextFormatFlags.SingleLine) != 0 && (left & TextFormatFlags.VerticalCenter) != 0
              && (left & TextFormatFlags.EndEllipsis) != 0 && (left & TextFormatFlags.Right) == 0);
        TextFormatFlags right = PixelUi.Flags(PixelUi.Right(false));
        Check("right value: right-aligned, at the top", (right & TextFormatFlags.Right) != 0
              && (right & TextFormatFlags.VerticalCenter) == 0);
        TextFormatFlags centre = PixelUi.Flags(PixelUi.Center());
        Check("button caption: centred both ways", (centre & TextFormatFlags.HorizontalCenter) != 0
              && (centre & TextFormatFlags.VerticalCenter) != 0);
        Check("wrapping paragraph breaks words", (PixelUi.Flags(new StringFormat()) & TextFormatFlags.WordBreak) != 0);
        Check("'&' is printed, not taken as a shortcut", (PixelUi.Flags(null) & TextFormatFlags.NoPrefix) != 0);

        // A dimmed ink laid on its ground, as GDI needs it.
        Color mixed = PixelUi.Mix(Color.FromArgb(255, 255, 255), Color.FromArgb(0, 0, 0), 210);
        Check("dimmed white on black is light grey", mixed.R == 210 && mixed.G == 210 && mixed.B == 210 && mixed.A == 255);
        Check("full alpha keeps the ink", PixelUi.Mix(Color.Red, Color.Blue, 255).ToArgb() == Color.Red.ToArgb());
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
// FnKeys.cs writes its failures to the program's log.
static class Program
{
    public static void Record(Exception e) { }
}

static class Settings
{
    public static string Folder() { return Path.GetTempPath(); }
}

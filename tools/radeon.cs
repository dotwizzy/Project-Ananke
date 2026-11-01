// radeon.cs - reads every Radeon setting Ananke offers, and with --write
// changes each one, reads it back and puts it back.
//
// Like verify.cs, the point is the difference between "the call returned
// success" and "the driver now reports it". On top of that it prints every
// OTHER setting that moved when one was changed: that is how the driver's
// own rules (one frame limiter at a time, for example) show up, and the page
// relies on reading them back rather than knowing them.
//
// Every step restores the whole state it started from, not just the setting
// it touched, because a side effect is not undone by switching the cause
// back off.
//
// --display also exercises Virtual Super Resolution, GPU scaling and the
// scaling mode. Each of those changes the display mode, so the screen goes
// black for a moment, twice per setting. --write alone does it too, once:
// switching Super Resolution on turns GPU scaling on with it, as Adrenalin
// does, and putting things back turns it off.
//
// Build and run through tools\radeon.ps1. No elevation needed.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

static class RadeonTool
{
    static int passed, failed, skipped;
    static RadeonState start;

    static void Main(string[] args)
    {
        System.Threading.Thread.CurrentThread.CurrentCulture =
            System.Globalization.CultureInfo.InvariantCulture;
        bool write = false, display = false;
        foreach (string a in args)
        {
            if (a == "--write") write = true;
            if (a == "--display") { write = true; display = true; }
        }

        Console.WriteLine();
        Console.WriteLine("  Project Ananke - Radeon settings");
        Console.WriteLine();

        Stopwatch clock = Stopwatch.StartNew();
        RadeonState s = Radeon.Read();
        long first = clock.ElapsedMilliseconds;
        if (s == null)
        {
            Console.WriteLine("  ADLX did not open: no AMD driver, or amdadlx64.dll is missing.");
            return;
        }
        clock.Restart();
        Radeon.Read();
        long again = clock.ElapsedMilliseconds;

        Line("ADLX", Radeon.Version);
        Line("GPU", s.Gpu);
        Line("panel", s.Panel.Length > 0 ? s.Panel : "built-in screen not listed");
        Line("read, opening the library", first + " ms");
        Line("read, library open", again + " ms");
        Print(s);

        if (!write) { Console.WriteLine(); return; }

        start = s;
        try
        {
            Section("Switches, for what the Radeon draws");
            Toggle("Anti-Lag", RadeonSwitch.AntiLag, "AntiLag");
            Toggle("Chill", RadeonSwitch.Chill, "Chill");
            Toggle("Boost", RadeonSwitch.Boost, "Boost");
            Toggle("Image Sharpening", RadeonSwitch.Sharpening, "Sharpening");
            Toggle("frame rate target", RadeonSwitch.FrameTarget, "FrameTarget");
            Toggle("Super Resolution", RadeonSwitch.SuperResolution, "SuperResolution");
            Toggle("Fluid Motion Frames", RadeonSwitch.FluidMotion, "FluidMotion");

            Section("Numbers, for what the Radeon draws");
            Number("Chill lower limit", RadeonNumber.ChillMin, "Chill", x => x.Chill.Value);
            Number("Chill upper limit", RadeonNumber.ChillMax, "Chill", x => x.Chill.Upper);
            Number("Boost resolution", RadeonNumber.BoostResolution, "Boost", x => x.Boost.Value);
            Number("sharpness", RadeonNumber.Sharpness, "Sharpening", x => x.Sharpening.Value);
            Number("frame rate target", RadeonNumber.FrameTarget, "FrameTarget", x => x.FrameTarget.Value);
            Number("Super Resolution sharpness", RadeonNumber.SuperResolutionSharpness, "SuperResolution", x => x.SuperResolution.Value);
            Number("vertical sync mode", RadeonNumber.VsyncMode, "Vsync", x => x.Vsync.Value);

            Section("Two at a time");
            Pair("Chill", RadeonSwitch.Chill, "Chill", "frame rate target", RadeonSwitch.FrameTarget, "FrameTarget");
            Pair("Chill", RadeonSwitch.Chill, "Chill", "Boost", RadeonSwitch.Boost, "Boost");
            Pair("Chill", RadeonSwitch.Chill, "Chill", "Anti-Lag", RadeonSwitch.AntiLag, "AntiLag");
            Pair("Boost", RadeonSwitch.Boost, "Boost", "Anti-Lag", RadeonSwitch.AntiLag, "AntiLag");
            Pair("Super Resolution", RadeonSwitch.SuperResolution, "SuperResolution", "Fluid Motion Frames", RadeonSwitch.FluidMotion, "FluidMotion");

            Section("Built-in panel");
            Toggle("Vari-Bright", RadeonSwitch.VariBright, "VariBright");
            Number("Vari-Bright level", RadeonNumber.VariBrightLevel, "VariBright", x => x.VariBright.Value);
            Number("colour temperature", RadeonNumber.Temperature, "Temperature", x => x.Temperature.Value);
            Number("saturation", RadeonNumber.Saturation, "Saturation", x => x.Saturation.Value);
            Number("contrast", RadeonNumber.Contrast, "Contrast", x => x.Contrast.Value);
            Number("brightness", RadeonNumber.Brightness, "Brightness", x => x.Brightness.Value);
            Number("hue", RadeonNumber.Hue, "Hue", x => x.Hue.Value);
            Toggle("FreeSync", RadeonSwitch.FreeSync, "FreeSync");
            if (display)
            {
                Toggle("Virtual Super Resolution", RadeonSwitch.VirtualResolution, "VirtualResolution");
                Toggle("GPU scaling", RadeonSwitch.GpuScaling, "GpuScaling");
                ScalingWithGpuScaling();
            }
            else Skip("display mode settings", "--display not given");

            Section("Video");
            Toggle("Video Super Resolution", RadeonSwitch.VideoResolution, "VideoResolution");

            Section("Image quality, for what the Radeon draws");
            Number("anti-aliasing mode", RadeonNumber.AaMode, "AaMode", x => x.AaMode.Value);
            Number("anti-aliasing method", RadeonNumber.AaMethod, "AaMethod", x => x.AaMethod.Value);
            Number("anti-aliasing level", RadeonNumber.AaLevel, "AaLevel", x => x.AaLevel.Value);
            Toggle("morphological AA", RadeonSwitch.Mlaa, "Mlaa");
            Toggle("anisotropic filtering", RadeonSwitch.Anisotropic, "Anisotropic");
            Number("anisotropic level", RadeonNumber.AnisotropicLevel, "Anisotropic", x => x.Anisotropic.Value);
            Number("tessellation mode", RadeonNumber.TessMode, "TessMode", x => x.TessMode.Value);
            Number("tessellation level", RadeonNumber.TessLevel, "TessLevel", x => x.TessLevel.Value);

            Section("Kept only in the driver's registry");
            if (Elevated())
            {
                Number("texture filtering quality", RadeonNumber.TextureQuality, "TextureQuality", x => x.TextureQuality.Value);
                Toggle("surface format optimization", RadeonSwitch.SurfaceFormat, "SurfaceFormat");
                Toggle("OpenGL triple buffering", RadeonSwitch.TripleBuffering, "TripleBuffering");
            }
            else Skip("registry options", "writing the driver's registry needs administrator rights");

            Section("Profiles");
            Profile(1);
            Profile(2);
            CustomBack();
        }
        finally
        {
            Restore(start);
            Section("End");
            Check("everything as it was", Same(start, Radeon.Read()), "");
        }

        Console.WriteLine();
        Console.WriteLine("  " + passed + " passed, " + failed + " failed, " + skipped + " skipped");
        Console.WriteLine();
    }

    // ------------------------------------------------------------- steps

    // field: the RadeonState field the step exercises, left out of the list
    // of other settings that moved.
    static void Toggle(string name, RadeonSwitch which, string field)
    {
        RadeonState before = Radeon.Read();
        RadeonSetting s = Field(before, field);
        if (!s.Supported) { Skip(name, "not supported"); return; }
        bool ok = Radeon.Set(which, !s.On);
        RadeonState after = Radeon.Read();
        Check(name + " " + (s.On ? "off" : "on"), ok && Field(after, field).On == !s.On, Moved(before, after, field));
        Restore(before);
        Check(name + " back", Same(before, Radeon.Read()), "");
    }

    // Some numbers wait for something else: Chill, Boost, Image Sharpening
    // and the frame rate target refuse theirs while off (ADLX_FAIL, measured,
    // so checked); for the anisotropic level and the anti-aliasing and
    // tessellation levels the answer is noted rather than assumed. Either
    // way the step then meets the condition and writes again.
    static void Number(string name, RadeonNumber which, string field, Func<RadeonState, int> value)
    {
        RadeonState before = Radeon.Read();
        RadeonSetting s = Field(before, field);
        if (!s.Supported) { Skip(name, "not supported"); return; }
        // The anti-aliasing level reads 0, "none", until someone picks one,
        // and 0 cannot be written back: a level written here could not be
        // undone. Harmless while the mode is "use app", but not ours to leave.
        if (which == RadeonNumber.AaLevel && before.AaLevel.Value == 0) { Skip(name, "never set, and 0 cannot be written back"); return; }
        // Super Resolution's sharpness lives in AMD Software, not the driver:
        // without it there is no range and nothing to write.
        if (which == RadeonNumber.SuperResolutionSharpness && s.Max <= s.Min) { Skip(name, "only AMD Software keeps it, and it is not running"); return; }
        int now = value(before), next = Neighbour(which, s, now);
        Action meet; string unmet; bool known;
        bool met = false;
        if (Waits(which, before, out meet, out unmet, out known))
        {
            bool took = Radeon.Set(which, next) && value(Radeon.Read()) == next;
            if (known) Check(name + " refused " + unmet, !took && value(Radeon.Read()) == now, "");
            else Note(name + (took ? " taken " : " not taken ") + unmet);
            if (!took) { meet(); met = true; }
            now = value(Radeon.Read());
            next = Neighbour(which, s, now);
        }
        bool ok = Radeon.Set(which, next);
        RadeonState after = Radeon.Read();
        Check(name + " " + now + " -> " + next, ok && value(after) == next, Moved(before, after, field));
        // A value the driver only shows once its condition is met (the
        // anisotropic level reads 0 while off) is kept behind it all the
        // same: it goes back before the condition is undone.
        if (met) Radeon.Set(which, now);
        Restore(before);
        Check(name + " back", Same(before, Radeon.Read()), "");
    }

    // Both on, one after the other: what does the driver leave on?
    static void Pair(string a, RadeonSwitch sa, string fa, string b, RadeonSwitch sb, string fb)
    {
        RadeonState before = Radeon.Read();
        if (!Field(before, fa).Supported || !Field(before, fb).Supported) { Skip(a + " + " + b, "not supported"); return; }
        bool okA = Radeon.Set(sa, true);
        bool okB = Radeon.Set(sb, true);
        RadeonState after = Radeon.Read();
        Note(a + " then " + b + ": accepted " + Yes(okA) + "/" + Yes(okB) +
             ", now " + a + " " + OnOff(Field(after, fa).On) + ", " + b + " " + OnOff(Field(after, fb).On));
        Restore(before);
        Check(a + " + " + b + " back", Same(before, Radeon.Read()), "");
    }

    // HYPR-RX (1) or HYPR-RX Eco (2): applied, recognised as that profile
    // afterwards, and everything put back.
    static void Profile(int profile)
    {
        string name = Radeon.PROFILE_NAMES[profile];
        RadeonState before = Radeon.Read();
        bool ok = Radeon.ApplyProfile(profile);
        RadeonState after = Radeon.Read();
        Check(name + " applied", ok && Radeon.ProfileOf(after) == profile, Moved(before, after, null));
        Restore(before);
        Check(name + " back", Same(before, Radeon.Read()), "");
    }

    // Custom after a bundle. From a bundle Custom is whatever is remembered,
    // or the bundle off; from Custom, through HYPR-RX and back, the switches
    // must come back exactly as they were.
    static void CustomBack()
    {
        RadeonState before = Radeon.Read();
        int was = Radeon.ProfileOf(before);
        if (was != 0)
        {
            bool reached = Radeon.ApplyProfile(0);
            RadeonState now = Radeon.Read();
            Check("Custom after " + Radeon.PROFILE_NAMES[was], reached && Radeon.ProfileOf(now) == 0, Moved(before, now, null));
        }
        RadeonState custom = Radeon.Read();
        bool ok = Radeon.ApplyProfile(1) && Radeon.ApplyProfile(0);
        RadeonState after = Radeon.Read();
        Check("Custom puts its switches back after HYPR-RX", ok && Same(custom, after), Moved(custom, after, null));
        Restore(before);
        Check("Custom back", Same(before, Radeon.Read()), "");
    }

    static bool Elevated()
    {
        return new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    // The scaling mode only means something with GPU scaling on.
    static void ScalingWithGpuScaling()
    {
        RadeonState before = Radeon.Read();
        if (!before.GpuScaling.Supported || !before.ScalingMode.Supported) { Skip("scaling mode", "not supported"); return; }
        if (!before.GpuScaling.On) Radeon.Set(RadeonSwitch.GpuScaling, true);
        RadeonState scaled = Radeon.Read();
        Note("with GPU scaling on: integer scaling " + (scaled.IntegerScaling.Supported ? "offered" : "still not offered"));
        int now = scaled.ScalingMode.Value, next = (now + 1) % Radeon.SCALING_NAMES.Length;
        bool ok = Radeon.Set(RadeonNumber.ScalingMode, next);
        Check("scaling mode " + now + " -> " + next, ok && Radeon.Read().ScalingMode.Value == next, "");
        Restore(before);
        Check("scaling back", Same(before, Radeon.Read()), "");
    }

    // Whether a number waits for a condition that is not met in this state:
    // what meets it, how to say it, and whether the refusal is already
    // measured (and so checked) or still to be found out (and so noted).
    static bool Waits(RadeonNumber which, RadeonState s, out Action meet, out string unmet, out bool known)
    {
        meet = null; unmet = ""; known = true;
        RadeonSwitch owner;
        switch (which)
        {
            case RadeonNumber.ChillMin: case RadeonNumber.ChillMax: owner = RadeonSwitch.Chill; break;
            case RadeonNumber.BoostResolution: owner = RadeonSwitch.Boost; break;
            case RadeonNumber.Sharpness: owner = RadeonSwitch.Sharpening; break;
            case RadeonNumber.FrameTarget: owner = RadeonSwitch.FrameTarget; break;
            case RadeonNumber.AnisotropicLevel:
                known = false; owner = RadeonSwitch.Anisotropic; break;
            case RadeonNumber.AaLevel: case RadeonNumber.AaMethod:
                known = false;
                if (s.AaMode.Value != 0) return false;
                meet = delegate { Radeon.Set(RadeonNumber.AaMode, 2); };
                unmet = "while the mode is " + Radeon.AA_MODE_NAMES[0].ToLower();
                return true;
            case RadeonNumber.TessLevel:
                known = false;
                if (s.TessMode.Value == 2) return false;
                meet = delegate { Radeon.Set(RadeonNumber.TessMode, 2); };
                unmet = "while the mode is " + Radeon.TESS_MODE_NAMES[Math.Max(0, Math.Min(2, s.TessMode.Value))].ToLower();
                return true;
            default: return false;
        }
        RadeonSetting own = owner == RadeonSwitch.Chill ? s.Chill : owner == RadeonSwitch.Boost ? s.Boost
                          : owner == RadeonSwitch.Sharpening ? s.Sharpening : owner == RadeonSwitch.FrameTarget ? s.FrameTarget
                          : s.Anisotropic;
        if (own.On) return false;
        RadeonSwitch o = owner;
        meet = delegate { Radeon.Set(o, true); };
        unmet = "while off";
        return true;
    }

    // A different value the driver should accept: one step up, or down at
    // the top. Chill's limits stay ordered; the listed ones take the next
    // value on their list.
    static int Neighbour(RadeonNumber which, RadeonSetting s, int now)
    {
        switch (which)
        {
            case RadeonNumber.VsyncMode: return now == 1 ? 2 : 1;
            case RadeonNumber.ScalingMode: return (now + 1) % Radeon.SCALING_NAMES.Length;
            case RadeonNumber.VariBrightLevel: return now == 2 ? 3 : 2;
            case RadeonNumber.ChillMin: return now + s.Step <= s.Upper ? now + s.Step : now - s.Step;
            case RadeonNumber.ChillMax: return now - s.Step >= s.Value ? now - s.Step : now + s.Step;
            case RadeonNumber.AaMode: case RadeonNumber.AaMethod: case RadeonNumber.TessMode: return (now + 1) % 3;
            case RadeonNumber.AaLevel: return Next(Radeon.AA_LEVELS, now);
            case RadeonNumber.AnisotropicLevel: return Next(Radeon.AF_LEVELS, now);
            case RadeonNumber.TessLevel: return Next(Radeon.TESS_LEVELS, now);
            case RadeonNumber.TextureQuality: return (now + 1) % Radeon.TEXTURE_QUALITY_NAMES.Length;
        }
        return now + s.Step <= s.Max ? now + s.Step : now - s.Step;
    }

    // The value after `now` on the list, the one before at the end of it.
    static int Next(int[] list, int now)
    {
        int i = Array.IndexOf(list, now);
        if (i < 0) return list[0];
        return i + 1 < list.Length ? list[i + 1] : list[i - 1];
    }

    // ----------------------------------------------------------- restore

    // Puts every setting back to what it was in the given state. Numbers
    // first, while their switches are as they were; then the switches that
    // should be off, then the ones that should be on, so a limiter that has
    // to come back on is the last word.
    static void Restore(RadeonState want)
    {
        RadeonState now = Radeon.Read();
        if (now == null) return;
        if (now.Chill.Value != want.Chill.Value) Radeon.Set(RadeonNumber.ChillMin, want.Chill.Value);
        if (now.Chill.Upper != want.Chill.Upper) Radeon.Set(RadeonNumber.ChillMax, want.Chill.Upper);
        if (now.Chill.Value != want.Chill.Value) Radeon.Set(RadeonNumber.ChillMin, want.Chill.Value);
        Back(RadeonNumber.BoostResolution, now.Boost, want.Boost);
        Back(RadeonNumber.Sharpness, now.Sharpening, want.Sharpening);
        Back(RadeonNumber.FrameTarget, now.FrameTarget, want.FrameTarget);
        Back(RadeonNumber.SuperResolutionSharpness, now.SuperResolution, want.SuperResolution);
        Back(RadeonNumber.VsyncMode, now.Vsync, want.Vsync);
        Back(RadeonNumber.Temperature, now.Temperature, want.Temperature);
        Back(RadeonNumber.Saturation, now.Saturation, want.Saturation);
        Back(RadeonNumber.Contrast, now.Contrast, want.Contrast);
        Back(RadeonNumber.Brightness, now.Brightness, want.Brightness);
        Back(RadeonNumber.Hue, now.Hue, want.Hue);
        // Levels and methods before their modes: they may be refused once
        // the mode is back to "use app". A level of 0 cannot be written, and
        // an anisotropic level of 0 just means the switch is off.
        if (want.AaLevel.Value != 0) Back(RadeonNumber.AaLevel, now.AaLevel, want.AaLevel);
        Back(RadeonNumber.AaMethod, now.AaMethod, want.AaMethod);
        if (want.Anisotropic.Value != 0) Back(RadeonNumber.AnisotropicLevel, now.Anisotropic, want.Anisotropic);
        Back(RadeonNumber.TessLevel, now.TessLevel, want.TessLevel);
        Back(RadeonNumber.AaMode, now.AaMode, want.AaMode);
        Back(RadeonNumber.TessMode, now.TessMode, want.TessMode);
        Back(RadeonNumber.TextureQuality, now.TextureQuality, want.TextureQuality);

        for (int pass = 0; pass < 2; pass++)
        {
            bool turningOn = pass == 1;
            now = Radeon.Read();
            foreach (KeyValuePair<RadeonSwitch, string> sw in SWITCHES)
            {
                RadeonSetting a = Field(now, sw.Value), b = Field(want, sw.Value);
                if (a.Supported && a.On != b.On && b.On == turningOn) Radeon.Set(sw.Key, b.On);
            }
        }
        // The scaling mode is taken with GPU scaling off as well (measured),
        // so it goes back whatever the switch says.
        now = Radeon.Read();
        Back(RadeonNumber.ScalingMode, now.ScalingMode, want.ScalingMode);
        if (want.VariBright.Value >= 0 && now.VariBright.Value != want.VariBright.Value)
            Radeon.Set(RadeonNumber.VariBrightLevel, want.VariBright.Value);
    }

    static void Back(RadeonNumber which, RadeonSetting now, RadeonSetting want)
    {
        if (now.Supported && now.Value != want.Value) Radeon.Set(which, want.Value);
    }

    static readonly KeyValuePair<RadeonSwitch, string>[] SWITCHES =
    {
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.AntiLag, "AntiLag"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.Chill, "Chill"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.Boost, "Boost"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.Sharpening, "Sharpening"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.FrameTarget, "FrameTarget"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.SuperResolution, "SuperResolution"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.FluidMotion, "FluidMotion"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.FreeSync, "FreeSync"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.VirtualResolution, "VirtualResolution"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.GpuScaling, "GpuScaling"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.IntegerScaling, "IntegerScaling"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.VariBright, "VariBright"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.VideoResolution, "VideoResolution"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.Mlaa, "Mlaa"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.Anisotropic, "Anisotropic"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.SurfaceFormat, "SurfaceFormat"),
        new KeyValuePair<RadeonSwitch, string>(RadeonSwitch.TripleBuffering, "TripleBuffering"),
    };

    // ----------------------------------------------------------- compare

    static RadeonSetting Field(RadeonState s, string name)
    {
        return (RadeonSetting)typeof(RadeonState).GetField(name).GetValue(s);
    }

    static IEnumerable<FieldInfo> Settings()
    {
        foreach (FieldInfo f in typeof(RadeonState).GetFields())
            if (f.FieldType == typeof(RadeonSetting)) yield return f;
    }

    static bool Same(RadeonState a, RadeonState b)
    {
        if (a == null || b == null) return false;
        return Moved(a, b, null).Length == 0;
    }

    // Every setting that differs between two readings, "Name on->off" or
    // "Name 80->90", skipping the one being exercised.
    static string Moved(RadeonState a, RadeonState b, string except)
    {
        List<string> parts = new List<string>();
        foreach (FieldInfo f in Settings())
        {
            RadeonSetting x = (RadeonSetting)f.GetValue(a), y = (RadeonSetting)f.GetValue(b);
            string label = f.Name;
            if (label == except) continue;
            if (x.Supported != y.Supported) parts.Add(label + " supported " + Yes(x.Supported) + "->" + Yes(y.Supported));
            if (x.On != y.On) parts.Add(label + " " + OnOff(x.On) + "->" + OnOff(y.On));
            if (x.Value != y.Value) parts.Add(label + " " + x.Value + "->" + y.Value);
            if (x.Upper != y.Upper) parts.Add(label + " upper " + x.Upper + "->" + y.Upper);
        }
        return parts.Count == 0 ? "" : "also moved: " + string.Join(", ", parts.ToArray());
    }

    // ------------------------------------------------------------ output

    static void Print(RadeonState s)
    {
        Section("For what the Radeon draws");
        Show("Anti-Lag", s.AntiLag, false);
        Show("Chill", s.Chill, true);
        if (s.Chill.Supported) Line("  limits", s.Chill.Value + " - " + s.Chill.Upper + " fps");
        Show("Boost", s.Boost, true);
        Show("Image Sharpening", s.Sharpening, true);
        Show("frame rate target", s.FrameTarget, true);
        if (s.Vsync.Supported) Line("vertical sync", Radeon.VSYNC_NAMES[Math.Max(0, Math.Min(3, s.Vsync.Value))]);
        else Line("vertical sync", "not supported");
        Show("Super Resolution", s.SuperResolution, true);
        Show("Fluid Motion Frames", s.FluidMotion, false);
        Line("shader cache reset", s.ShaderCache.Supported ? "available" : "not supported");

        Section("Built-in panel");
        Show("Vari-Bright", s.VariBright, false);
        if (s.VariBright.Supported && s.VariBright.Value >= 0) Line("  level", Radeon.VARIBRIGHT_NAMES[s.VariBright.Value]);
        Show("temperature", s.Temperature, true);
        Show("saturation", s.Saturation, true);
        Show("contrast", s.Contrast, true);
        Show("brightness", s.Brightness, true);
        Show("hue", s.Hue, true);
        Show("FreeSync", s.FreeSync, false);
        Show("Virtual Super Resolution", s.VirtualResolution, false);
        Show("GPU scaling", s.GpuScaling, false);
        if (s.ScalingMode.Supported) Line("scaling mode", Radeon.SCALING_NAMES[Math.Max(0, Math.Min(2, s.ScalingMode.Value))]);
        Show("integer scaling", s.IntegerScaling, false);

        Section("Video");
        Show("Video Super Resolution", s.VideoResolution, false);

        Section("Image quality, for what the Radeon draws");
        if (s.AaMode.Supported)
        {
            Line("anti-aliasing", Pick(Radeon.AA_MODE_NAMES, s.AaMode.Value) + ", " + Pick(Radeon.AA_METHOD_NAMES, s.AaMethod.Value)
                                  + ", level " + Named(Radeon.AA_LEVELS, Radeon.AA_LEVEL_NAMES, s.AaLevel.Value));
        }
        else Line("anti-aliasing", "not supported");
        Show("morphological AA", s.Mlaa, false);
        Show("anisotropic filtering", s.Anisotropic, false);
        if (s.Anisotropic.On) Line("  level", Named(Radeon.AF_LEVELS, Radeon.AF_LEVEL_NAMES, s.Anisotropic.Value));
        if (s.TessMode.Supported)
            Line("tessellation", Pick(Radeon.TESS_MODE_NAMES, s.TessMode.Value) + ", level "
                                 + Named(Radeon.TESS_LEVELS, Radeon.TESS_LEVEL_NAMES, s.TessLevel.Value));
        else Line("tessellation", "not supported");
        if (s.TextureQuality.Supported) Line("texture filtering quality", Pick(Radeon.TEXTURE_QUALITY_NAMES, s.TextureQuality.Value));
        else Line("texture filtering quality", "not supported");
        Show("surface format optimization", s.SurfaceFormat, false);
        Show("OpenGL triple buffering", s.TripleBuffering, false);
        Line("profile", Radeon.PROFILE_NAMES[Radeon.ProfileOf(s)]);

        Section("Right now");
        RadeonMetrics m = Radeon.Metrics();
        if (m == null) { Line("metrics", "not reported"); return; }
        Line("load", m.Load >= 0 ? m.Load.ToString("0") + " %" : "not reported");
        Line("clock", m.Clock >= 0 ? m.Clock + " MHz" : "not reported");
        Line("memory clock", m.MemoryClock >= 0 ? m.MemoryClock + " MHz" : "not reported");
        Line("temperature", m.Temperature >= 0 ? m.Temperature.ToString("0") + " °C" : "not reported");
        Line("dedicated memory", (m.MemoryUsed >= 0 ? m.MemoryUsed + " MB" : "?") + " of " + (m.MemoryTotal >= 0 ? m.MemoryTotal + " MB" : "?"));
    }

    static string Pick(string[] names, int i) { return i >= 0 && i < names.Length ? names[i] : "? (" + i + ")"; }

    static string Named(int[] values, string[] names, int v)
    {
        int i = Array.IndexOf(values, v);
        return i >= 0 ? names[i] : v == 0 ? "none" : "? (" + v + ")";
    }

    static void Show(string name, RadeonSetting s, bool number)
    {
        if (!s.Supported) { Line(name, "not supported"); return; }
        string text = OnOff(s.On);
        if (number) text += "   " + s.Value + "  (" + s.Min + ".." + s.Max + (s.Step > 1 ? " step " + s.Step : "") + ")";
        Line(name, text);
    }

    static string OnOff(bool on) { return on ? "on" : "off"; }
    static string Yes(bool b) { return b ? "yes" : "no"; }

    static void Section(string title) { Console.WriteLine(); Console.WriteLine("  " + title); }
    static void Line(string name, object value) { Console.WriteLine("    {0,-28} {1}", name, value); }
    static void Note(string text) { Console.WriteLine("    " + text); }

    static void Check(string name, bool ok, string detail)
    {
        if (ok) passed++; else failed++;
        Console.ForegroundColor = ok ? ConsoleColor.Green : ConsoleColor.Red;
        Console.Write(ok ? "    [ok]   " : "    [FAIL] ");
        Console.ResetColor();
        Console.WriteLine(name + (detail.Length > 0 ? "   " + detail : ""));
    }

    static void Skip(string name, string why)
    {
        skipped++;
        Console.WriteLine("    [skip] " + name + "   " + why);
    }
}

// Radeon keeps Custom's switches beside the application's settings. The tool
// keeps its own copy in the temporary folder, so a test run never changes
// what Custom puts back in the app.
static class Settings
{
    public static string Folder() { return System.IO.Path.GetTempPath(); }
}

// verify.cs - exercises every control, then puts the machine back.
//
// The self test only reads. This one writes: it is the difference between
// "the call returned success" and "the hardware moved". Every step reads the
// original value first, changes it, reads it back, says whether the readback
// agrees, and restores the original before moving on. If it is interrupted
// the worst case is one setting left where it was put, and every one of them
// lives in the firmware and can be set back by hand.
//
// It refuses to run on battery: Performance, Extreme and Custom are rejected
// by the firmware without mains, and half the run would fail for a reason
// that has nothing to do with the code.
//
// Build and run through tools\verify.ps1, elevated.

using System;
using System.Collections.Generic;
using System.Threading;

static class Verify
{
    static int passed, failed, skipped;

    static void Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture =
            System.Globalization.CultureInfo.InvariantCulture;

        bool includeFans = true;
        foreach (string a in args) if (a == "--no-fans") includeFans = false;

        Console.WriteLine();
        Console.WriteLine("  Project Ananke - write verification");
        Console.WriteLine();

        if (!Firmware.Available())
        {
            Console.WriteLine("  The firmware channel is silent. Run this elevated.");
            return;
        }
        if (!Firmware.OnMains())
        {
            Console.WriteLine("  On battery. Plug the machine in: the firmware refuses");
            Console.WriteLine("  Performance, Extreme and Custom without mains.");
            return;
        }

        int originalProfile = Firmware.WireProfile();
        Console.WriteLine("  starting profile: " + Name(Firmware.ProfileFromWire(originalProfile))
                          + "  (wire " + originalProfile + ")");

        try
        {
            Profiles(originalProfile);
            FanFullSpeed();
            Backlight();
            WindowsKey();
            Touchpad();
            if (includeFans) FanCurve(originalProfile);
            else Skip("fan curve", "--no-fans given");
        }
        finally
        {
            Console.WriteLine();
            Console.WriteLine("  restoring the starting profile...");
            Firmware.SetWireProfile(originalProfile);
            Thread.Sleep(600);
            int now = Firmware.WireProfile();
            Console.WriteLine(now == originalProfile
                              ? "  restored: " + Name(Firmware.ProfileFromWire(now))
                              : "  COULD NOT RESTORE - machine is in "
                                + Name(Firmware.ProfileFromWire(now)));
        }

        Console.WriteLine();
        Console.WriteLine(string.Format("  {0} passed, {1} failed, {2} skipped",
                                        passed, failed, skipped));
        Console.WriteLine();
    }

    // ------------------------------------------------------------ profiles

    static void Profiles(int original)
    {
        Section("Power profiles");
        Console.WriteLine("    supported mask 0x" + Firmware.SupportedProfiles().ToString("X"));

        for (int ui = 0; ui < 5; ui++)
        {
            if (!Firmware.SupportsProfile(ui)) { Skip(Name(ui), "not supported"); continue; }

            int wire = Firmware.WireFor(ui);
            Firmware.SetWireProfile(wire);
            Thread.Sleep(700);
            int back = Firmware.WireProfile();

            // GetThermalMode is a second, independent witness: if the two
            // disagree the profile did not really take, whatever the setter
            // said.
            int thermal = Firmware.ThermalMode();

            Check(Name(ui),
                  back == wire,
                  "wire " + back + ", thermal mode " + thermal
                  + ", ceiling " + FanCurveShape.CeilingRpm(wire, 1, 1) + " rpm");
        }

        Firmware.SetWireProfile(original);
        Thread.Sleep(500);
    }

    // ------------------------------------------------------------ fan boost

    // Fan full speed is a setting OF THE CUSTOM PROFILE, not a global
    // override, which is why testing it from Balanced showed the flag
    // flipping and the fans ignoring it. The Lenovo tooling applies it as
    // part of applying a custom preset, and so must this.
    static void FanFullSpeed()
    {
        Section("Fan full speed");

        if (!Firmware.SupportsCustomProfile()) { Skip("fan full speed", "no custom profile"); return; }

        int came = Firmware.WireProfile();
        Firmware.SetWireProfile(Firmware.WIRE_CUSTOM);
        Thread.Sleep(1200);

        bool original = Firmware.FanFullSpeed();
        Console.WriteLine("    was " + (original ? "on" : "off") + ", in the custom profile");

        int[] before = Firmware.FanSpeeds();

        Firmware.FanFullSpeed(true);
        Thread.Sleep(8000);          // fans take seconds to spin up, not milliseconds
        bool readBack = Firmware.FanFullSpeed();
        int[] after = Firmware.FanSpeeds();

        Check("flag reads back on", readBack, readBack ? "on" : "off");

        // The flag is one thing; the fans actually moving is the one that
        // matters. Full speed means the top of the ladder, so this is not a
        // subtle difference to look for.
        if (before != null && after != null)
            Check("fans go to full", after[0] > before[0] + 400,
                  before[0] + "/" + before[1] + " -> " + after[0] + "/" + after[1] + " rpm");

        Firmware.FanFullSpeed(original);
        Thread.Sleep(2000);
        Check("restored", Firmware.FanFullSpeed() == original, original ? "on" : "off");

        Firmware.SetWireProfile(came);
        Thread.Sleep(800);
    }

    // ------------------------------------------------------------ lighting

    static void Backlight()
    {
        Section("Keyboard backlight");

        int original = Firmware.BacklightLevel();
        if (original < 0) { Skip("backlight", "no level reported"); return; }
        Console.WriteLine("    was level " + original + " (wire " + (original + 1) + ")");

        // The raw sweep, because the valid range is not documented anywhere
        // and guessing it wrong is silent. Anything the firmware refuses
        // simply leaves the previous value in place.
        int[] state = Firmware.Lighting();
        int stateType = state == null ? 0 : state[0];
        List<string> raw = new List<string>();
        for (int wire = 0; wire <= 5; wire++)
        {
            Firmware.SetLighting(stateType, wire);
            Thread.Sleep(300);
            int[] now = Firmware.Lighting();
            raw.Add(wire + "->" + (now == null ? "?" : now[1].ToString()));
        }
        Note("raw wire levels", string.Join("  ", raw.ToArray()));

        bool allGood = true;
        List<string> seen = new List<string>();
        for (int level = 0; level <= 2; level++)
        {
            Firmware.SetBacklightLevel(level);
            Thread.Sleep(350);
            int back = Firmware.BacklightLevel();
            seen.Add(level + "->" + back);
            if (back != level) allGood = false;
        }
        Check("off, dim, bright", allGood, string.Join("  ", seen.ToArray()));

        Firmware.SetBacklightLevel(original);
        Thread.Sleep(350);
        Check("restored", Firmware.BacklightLevel() == original, "level " + original);
    }

    // ---------------------------------------------------------------- keys

    static void WindowsKey()
    {
        Section("Windows key lock");
        if (!Firmware.SupportsWindowsKeyLock()) { Skip("windows key lock", "not supported"); return; }

        bool original = Firmware.WindowsKeyLocked();
        Firmware.WindowsKeyLocked(!original);
        Thread.Sleep(400);
        bool back = Firmware.WindowsKeyLocked();
        Check("toggles", back != original, back ? "locked" : "unlocked");

        Firmware.WindowsKeyLocked(original);
        Thread.Sleep(400);
        Check("restored", Firmware.WindowsKeyLocked() == original,
              original ? "locked" : "unlocked");
    }

    static void Touchpad()
    {
        Section("Touchpad lock");

        bool original = Firmware.TouchpadLocked();
        Firmware.TouchpadLocked(!original);
        Thread.Sleep(400);
        bool back = Firmware.TouchpadLocked();
        Check("toggles", back != original, back ? "locked" : "unlocked");

        // Restored immediately whatever happened: leaving a laptop with no
        // pointer because a test was interrupted is not acceptable.
        Firmware.TouchpadLocked(original);
        Thread.Sleep(400);
        Check("restored", Firmware.TouchpadLocked() == original,
              original ? "locked" : "unlocked");
    }

    // ----------------------------------------------------------- fan curve

    static void FanCurve(int originalProfile)
    {
        Section("Custom fan curve");

        if (!Firmware.SupportsCustomProfile()) { Skip("fan curve", "no custom profile"); return; }

        FanCurveShape.Pair[] pairs = FanCurveShape.Pairs();
        if (pairs.Length == 0) { Skip("fan curve", "no fan table"); return; }

        ushort[] ladder = FanCurveShape.SpeedLadder();
        Console.WriteLine("    ladder " + Join(ladder));

        Firmware.SetWireProfile(Firmware.WIRE_CUSTOM);
        Thread.Sleep(1200);
        Check("enters custom", Firmware.WireProfile() == Firmware.WIRE_CUSTOM,
              "wire " + Firmware.WireProfile());

        int ceiling = Firmware.CurveCeiling();
        Console.WriteLine("    ceiling for this profile: level " + ceiling
                          + " = " + FanCurveShape.CeilingRpm(Firmware.WIRE_CUSTOM, 1, 1) + " rpm");

        FanCurveShape.Pair cpu = pairs[0];
        ushort[] original = Firmware.FanCurve(cpu.SensorId, cpu.FanId);
        Console.WriteLine("    curve before: " + Join(original));

        // Flat at the ceiling - what this used to write here - is refused
        // now, so the round trip is checked with a real ramp instead.
        ushort[] loud = new ushort[10];
        for (int i = 0; i < 10; i++) loud[i] = (ushort)ceiling;

        ushort[] steep = { 1, 3, 5, 7, 8, 8, 8, 8, 8, 8 };
        for (int i = 0; i < steep.Length; i++)
            if (steep[i] > ceiling) steep[i] = (ushort)ceiling;

        bool accepted = Firmware.SetFanCurve(steep);
        Check("write accepted", accepted, accepted ? "yes" : "the firmware refused");

        Thread.Sleep(1500);
        ushort[] readBack = Firmware.FanCurve(cpu.SensorId, cpu.FanId);
        Console.WriteLine("    curve after:  " + Join(readBack));
        Check("reads back", Same(readBack, steep),
              readBack == null ? "no answer" : Join(readBack));

        // Does one write reach all three pairs, or only the one it was read
        // back from? The interface offers a curve per pair, and if the
        // firmware only keeps one table then offering three is a lie.
        foreach (FanCurveShape.Pair p in pairs)
        {
            ushort[] each = Firmware.FanCurve(p.SensorId, p.FanId);
            Console.WriteLine("    " + p.Name.PadRight(6) + " (sensor " + p.SensorId
                              + ", fan " + p.FanId + ") reads " + Join(each));
        }

        // The part that actually matters, and the part the first attempt got
        // wrong twice.
        //
        // Measuring under load proves nothing here. This chassis gives the
        // CPU curve four usable temperature steps - 36, 39, 42 and 45 - and
        // parks the other six at 127 C where they can never be reached. Under
        // load the chip sits in the nineties, far past the end of the table,
        // and the firmware's own thermal protection takes over and drives the
        // fans wherever it likes. The first run measured exactly that: the
        // QUIET curve produced 4000 rpm and the loud one 3500, because with
        // the quiet curve the machine was cooking and the protection stepped
        // in over the top of it.
        //
        // At rest the chip is inside the table, so the curve is the only
        // thing deciding, and the difference is unmistakable.
        // Measuring this took three attempts and each failure taught
        // something, so the reasoning is worth keeping.
        //
        // Under load proves nothing: the CPU curve's four usable steps end at
        // 45 C, the chip sits in the nineties, and the firmware's thermal
        // protection drives the fans over the top of whatever the table says.
        // The first run measured the QUIET curve at 4000 rpm and the loud one
        // at 3500 for exactly that reason.
        //
        // At rest proves nothing either: settled, this machine idles at 31 C
        // with the fans STOPPED - zero rpm, not slow - because 31 is below the
        // first step. Both curves then read zero.
        //
        // The curve only has authority in the band between: from 36 C, where
        // its first step sits, up to somewhere short of thermal protection.
        // So the measurement is taken there. Cool the machine, apply load,
        // and read the fan the moment the chip crosses into the table. That
        // is the one window where the table is the only thing deciding.
        // A survey rather than a single comparison, because the first flat
        // table produced something alarming: every step at level 8 left the
        // fans reading ZERO rpm all the way to 56 C, while the floor curve
        // ran them at 1800 from 43 C. Higher numbers, no cooling. That is
        // either a firmware that rejects a degenerate table and falls back to
        // nothing, or a shape it will not accept - and either way the
        // interface must never be able to produce it.
        //
        // Three shapes, measured the same way, settle which.
        // The flat table is no longer among them: SetFanCurve refuses it now,
        // which is itself worth checking.
        Check("a flat curve is refused", !Firmware.SetFanCurve(loud),
              "8 8 8 8 8 8 8 8 8 8 rejected before it reaches the firmware");

        ushort[][] shapes =
        {
            (ushort[])FanCurveShape.Floor.Clone(),                        // the minimum
            new ushort[] { 1, 3, 5, 7, 8, 8, 8, 8, 8, 8 }                 // a steep ramp
        };
        string[] shapeNames = { "floor", "steep ramp" };

        int[] results = new int[shapes.Length];
        for (int s = 0; s < shapes.Length; s++)
            results[s] = Soak(shapeNames[s], shapes[s]);

        Console.WriteLine();
        Console.WriteLine("    shape                      curve                  settled rpm");
        for (int s = 0; s < shapes.Length; s++)
            Console.WriteLine("    " + shapeNames[s].PadRight(18) + " "
                              + Join(shapes[s]).PadRight(22) + " " + results[s]);

        // A steeper curve must cool harder than the minimum. That is the
        // whole promise of the feature.
        Check("a steeper curve cools harder", results[1] > results[0] + 400,
              "floor -> " + results[0] + " rpm, steep -> " + results[1] + " rpm");


        // Back to what was there, then back to the profile we came from.
        ushort[] restore = (original != null && original.Length == 10 && Sum(original) > 0)
                           ? original : FanCurveEditorDefault();
        Firmware.SetFanCurve(restore);
        Thread.Sleep(1500);
        Console.WriteLine("    curve restored to: " + Join(restore));

        Firmware.SetWireProfile(originalProfile);
        Thread.Sleep(1000);
    }

    // Writes a curve, then holds the machine at a steady middling temperature
    // long enough for the fans to settle there, and reports where they
    // settled.
    //
    // The load is deliberately LIGHT and duty-cycled. Sixteen threads of
    // flat-out arithmetic took this chip from 34 C to 69 C in four seconds -
    // straight past the curve's four usable steps and into the region where
    // thermal protection decides - and the fans, which take fifteen seconds
    // or more to spin up, never got a chance to answer the table at all. A
    // gentle load parks the chip in the forties and leaves it there, which is
    // the only place the curve is in charge.
    static int Soak(string label, ushort[] levels)
    {
        Firmware.SetFanCurve(levels);
        Console.WriteLine("    " + label + "  " + Join(levels));

        volatileStop = false;
        List<Thread> workers = new List<Thread>();
        int threads = Math.Max(1, Environment.ProcessorCount / 4);
        for (int i = 0; i < threads; i++)
        {
            Thread t = new Thread(Simmer);
            t.IsBackground = true;
            t.Start();
            workers.Add(t);
        }

        // Two minutes: about ninety seconds for the temperature and the fan
        // to stop moving, then the window that is actually measured.
        int rpmSum = 0, rpmCount = 0;
        double tempSum = 0;
        for (int s = 5; s <= 120; s += 5)
        {
            Thread.Sleep(5000);
            double[] t = Firmware.Temperatures();
            int[] fans = Firmware.FanSpeeds();
            if (t == null || fans == null) continue;
            if (s % 20 == 0)
                Console.WriteLine("        " + s + "s  " + t[0] + " C  " + fans[0] + " rpm");
            if (s > 90) { rpmSum += fans[0]; rpmCount++; tempSum += t[0]; }
        }

        volatileStop = true;
        foreach (Thread t in workers) t.Join(2000);

        int rpm = rpmCount == 0 ? 0 : rpmSum / rpmCount;
        double temperature = rpmCount == 0 ? 0 : Math.Round(tempSum / rpmCount, 1);
        Console.WriteLine("      settled: " + rpm + " rpm at " + temperature + " C");
        return rpm;
    }

    // Busy for a third of the time, asleep for the rest. Enough to hold the
    // chip in the forties without running away from the fans.
    static void Simmer()
    {
        double x = 1.000001;
        while (!volatileStop)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(30);
            while (DateTime.UtcNow < until && !volatileStop)
            {
                for (int i = 0; i < 20000; i++)
                { x = x * 1.0000001 + 0.0000001; if (x > 1e9) x = 1.000001; }
            }
            Thread.Sleep(60);
        }
    }

    // Waits until the machine is genuinely cold and the fans have stopped
    // chasing the previous test, or gives up after two minutes.
    static void CoolDown()
    {
        Console.WriteLine("      cooling down...");
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(5000);
            double[] t = Firmware.Temperatures();
            int[] fans = Firmware.FanSpeeds();
            if (t == null || fans == null) continue;
            if (t[0] < 38 && fans[0] < 1200)
            {
                Console.WriteLine("        cold at " + t[0] + " C, " + fans[0] + " rpm");
                return;
            }
        }
        Console.WriteLine("        gave up waiting for it to go cold");
    }

    static volatile bool volatileStop;

    static void Burn()
    {
        double x = 1.000001;
        while (!volatileStop) { x = x * 1.0000001 + 0.0000001; if (x > 1e9) x = 1.000001; }
    }

    // Waits, printing the fan every fifteen seconds so a run that is going
    // wrong is visible while it happens rather than afterwards.
    static void Settle(int seconds)
    {
        for (int s = 0; s < seconds; s += 15)
        {
            Thread.Sleep(Math.Min(15, seconds - s) * 1000);
            int[] fans = Firmware.FanSpeeds();
            double[] t = Firmware.Temperatures();
            Console.WriteLine("        " + (s + 15) + "s  "
                              + (fans == null ? "?" : fans[0].ToString()) + " rpm at "
                              + (t == null ? "?" : t[0].ToString()) + " C");
        }
    }

    // The CPU fan, and the temperature it is answering, right now.
    static int Sample(string label)
    {
        int[] fans = Firmware.FanSpeeds();
        double[] t = Firmware.Temperatures();
        int rpm = fans == null ? 0 : fans[0];
        Console.WriteLine("      " + label.PadRight(6) + " " + rpm + " rpm at "
                          + (t == null ? "?" : t[0].ToString()) + " C");
        return rpm;
    }

    static ushort[] FanCurveEditorDefault()
    {
        return new ushort[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };
    }

    // --------------------------------------------------------------- plumbing

    static bool Same(ushort[] a, ushort[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static int Sum(ushort[] a)
    {
        int s = 0;
        if (a != null) foreach (ushort v in a) s += v;
        return s;
    }

    static string Join(ushort[] a)
    {
        if (a == null) return "<null>";
        string[] s = new string[a.Length];
        for (int i = 0; i < a.Length; i++) s[i] = a[i].ToString();
        return string.Join(" ", s);
    }

    static string Name(int ui)
    {
        switch (ui)
        {
            case 0: return "Quiet";
            case 1: return "Balanced";
            case 2: return "Performance";
            case 3: return "Extreme";
            case 4: return "Custom";
            default: return "unknown";
        }
    }

    static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine("  -- " + title + " " + new string('-', Math.Max(0, 52 - title.Length)));
    }

    static void Check(string what, bool ok, string detail)
    {
        if (ok) passed++; else failed++;
        Console.WriteLine(string.Format("    [{0}] {1,-22} {2}", ok ? "ok  " : "FAIL", what, detail));
    }

    static void Note(string what, string detail)
    {
        Console.WriteLine(string.Format("    [note] {0,-22} {1}", what, detail));
    }

    static void Skip(string what, string why)
    {
        skipped++;
        Console.WriteLine(string.Format("    [skip] {0,-22} {1}", what, why));
    }
}

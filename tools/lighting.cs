// lighting.cs - looks at the keyboard lighting and, carefully, moves it.
//
// This exists because of a mistake worth writing down. LENOVO_LIGHTING_DATA
// declares six "state types" for the keyboard, and it is tempting to read
// that as the six numbered presets the Lenovo on-screen display draws on
// Fn+Space. It is not them. Selecting between the WMI state types changes
// something, but not what the key changes, and the difference is obvious the
// moment you look at the keyboard.
//
// The presets live in the keyboard, which is a per-key Spectrum device on
// HID. So this tool reports both, side by side, and lets you move either -
// because the only instrument that can tell you whether an effect looks the
// way it used to is the eye in front of it.
//
//   lighting                    report, change nothing
//   lighting <n>                select Spectrum profile n, the number on the display
//   lighting sweep              step through all six, pausing, then restore
//   lighting brightness <0-2>   BIOS backlight: off, dim, bright

using System;
using System.Threading;

static class Lighting
{
    static void Main(string[] args)
    {
        Thread.CurrentThread.CurrentCulture =
            System.Globalization.CultureInfo.InvariantCulture;

        if (!Firmware.Available())
        {
            Console.WriteLine("  The firmware channel is silent. Run this elevated.");
            return;
        }

        Report();

        if (args.Length == 0) return;

        if (args[0] == "debug")
        {
            Console.WriteLine("  -- every candidate the machine offers -------------");
            foreach (string line in SpectrumKeyboard.Diagnose())
                Console.WriteLine("    " + line);
            Console.WriteLine();
            return;
        }

        if (args[0] == "profiles") { Profiles(); return; }

        // lighting effect <profile> <type> [speed] [direction] [colour]
        if (args[0] == "effect" && args.Length >= 3)
        {
            int profile = Int(args[1]);
            int type = Int(args[2]);
            int speed = args.Length > 3 ? Int(args[3]) : 2;
            int direction = args.Length > 4 ? Int(args[4]) : SpectrumKeyboard.DIR_LEFT_TO_RIGHT;
            int[] colours = null;
            int mode = SpectrumKeyboard.COLOUR_NONE;
            if (args.Length > 5)
            {
                int rgb = System.Convert.ToInt32(args[5].TrimStart('#'), 16);
                colours = new int[] { rgb };
                mode = SpectrumKeyboard.COLOUR_LIST;
            }
            else if (type == SpectrumKeyboard.EFFECT_RAINBOW_WAVE
                     || type == SpectrumKeyboard.EFFECT_SCREW_RAINBOW)
            {
                // The rainbow effects bring their own colours; asking for a
                // list as well is how you get one colour instead of all of
                // them.
                mode = SpectrumKeyboard.COLOUR_NONE;
            }

            Console.WriteLine("  writing " + SpectrumKeyboard.EffectName(type)
                              + " into profile " + profile + "...");
            bool ok = SpectrumKeyboard.SetEffect(profile, type, speed, direction, mode, colours);
            Console.WriteLine("  " + (ok ? "the keyboard took it" : "refused")
                              + "   [" + SpectrumKeyboard.LastNote + "]");
            if (ok)
            {
                SpectrumKeyboard.SetProfile(profile);
                Thread.Sleep(500);
            }
            Profiles();
            return;
        }

        if (args[0] == "sweep") { Sweep(); return; }

        if (args[0] == "brightness" && args.Length > 1)
        {
            int level = Int(args[1]);
            if (level < 0) return;
            Console.WriteLine("  setting backlight to " + level + "...");
            Firmware.SetBacklightLevel(level);
            Thread.Sleep(500);
            Report();
            return;
        }

        int wanted = Int(args[0]);
        if (wanted > 0)
        {
            Console.WriteLine("  selecting Spectrum profile " + wanted + "...");
            bool ok = SpectrumKeyboard.SetProfile(wanted);
            Console.WriteLine(ok ? "  sent" : "  the keyboard did not take it");
            Thread.Sleep(700);
            Report();
        }
    }

    static void Report()
    {
        Console.WriteLine();
        Console.WriteLine("  -- the keyboard itself, over HID ------------------");
        if (!SpectrumKeyboard.Available())
        {
            Console.WriteLine("    no Spectrum keyboard answered");
        }
        else
        {
            int profile = SpectrumKeyboard.Profile();
            Console.WriteLine("    Spectrum profile   : " + profile
                              + "   (this is the number Fn+Space shows)   [" + SpectrumKeyboard.LastNote + "]");
            int bright = SpectrumKeyboard.Brightness();
            Console.WriteLine("    Spectrum brightness: " + bright
                              + "   [" + SpectrumKeyboard.LastNote + "]");
        }

        Console.WriteLine();
        Console.WriteLine("  -- the BIOS lighting interface, over WMI ----------");
        int[] state = Firmware.Lighting();
        Console.WriteLine("    state types declared : " + Firmware.LightingPresetCount());
        if (state == null)
        {
            Console.WriteLine("    current              : no answer");
        }
        else
        {
            Console.WriteLine("    current state type   : " + state[0]);
            Console.WriteLine("    current brightness   : " + state[1] + "   (1 off, 2 dim, 3 bright)");
        }
        Console.WriteLine();
    }

    // What each of the six profiles actually contains. This is the answer to
    // "are these really the OEM presets": a profile that Lenovo shipped has
    // several effects in it, each owning its own group of keys with its own
    // colours, and that is why it looks richer than anything a four-zone
    // keyboard can do.
    static void Profiles()
    {
        if (!SpectrumKeyboard.Available())
        {
            Console.WriteLine("  No Spectrum keyboard answered.");
            return;
        }

        Console.WriteLine("  -- what is inside each hardware profile ------------");
        for (int p = 1; p <= SpectrumKeyboard.PROFILE_COUNT; p++)
        {
            Console.WriteLine();
            Console.WriteLine("    raw " + p + " : " + SpectrumKeyboard.RawEffects(p, 48));
            SpectrumKeyboard.Effect[] effects = SpectrumKeyboard.Effects(p);
            Console.WriteLine();
            Console.WriteLine("    profile " + p + "   " + effects.Length + " effect"
                              + (effects.Length == 1 ? "" : "s"));
            foreach (SpectrumKeyboard.Effect e in effects)
            {
                string colours = "";
                if (e.Colors != null)
                    foreach (int c in e.Colors) colours += string.Format("#{0:X6} ", c);

                Console.WriteLine(string.Format(
                    "      {0}. {1,-16} speed {2,-8} dir {3} cw {4} mode {5}  {6} keys  {7}",
                    e.Number, SpectrumKeyboard.EffectName(e.Type),
                    SpectrumKeyboard.SpeedName(e.Speed), e.Direction, e.ClockwiseDirection,
                    e.ColorMode, e.KeyCount, colours.Trim()));
            }
        }
        Console.WriteLine();
    }

    static void Sweep()
    {
        if (!SpectrumKeyboard.Available())
        {
            Console.WriteLine("  No Spectrum keyboard to sweep.");
            return;
        }

        int before = SpectrumKeyboard.Profile();
        Console.WriteLine();
        Console.WriteLine("  Stepping through all six profiles, four seconds each.");
        Console.WriteLine("  Watch the keyboard. Note which number is the one you had.");
        Console.WriteLine();

        for (int i = 1; i <= SpectrumKeyboard.PROFILE_COUNT; i++)
        {
            bool ok = SpectrumKeyboard.SetProfile(i);
            Thread.Sleep(800);
            Console.WriteLine("    profile " + i + "  " + (ok ? "sent" : "REFUSED")
                              + ", keyboard now reports " + SpectrumKeyboard.Profile());
            Thread.Sleep(3200);
        }

        if (before >= 1 && before <= SpectrumKeyboard.PROFILE_COUNT)
        {
            Console.WriteLine();
            Console.WriteLine("  putting back profile " + before);
            SpectrumKeyboard.SetProfile(before);
        }
        Console.WriteLine();
    }

    static int Int(string s)
    {
        int v;
        return int.TryParse(s, out v) ? v : -1;
    }
}

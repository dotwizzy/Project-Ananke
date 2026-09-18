// LightingLibrary.cs - many lighting profiles, and a way to pass them around.
//
// The keyboard holds six profiles and no more. That is a hardware limit and
// nothing here changes it. What this adds is a library above those six slots:
// a long list of ready-made effects to drop into any slot, and a plain-text
// file format so a profile can be saved, shared and put back.
//
// Why a format at all: there is no community swapping Lenovo Spectrum
// profiles, because Lenovo's own software keeps them inside itself with
// nothing to export. Every "download this profile" that exists for other
// keyboards - OpenRGB, SignalRGB - exists because somebody wrote a file
// format down. So this writes one down.
//
// It is deliberately dull: a header line, then one block per profile, keys
// and values. It can be read in a text editor, mailed, pasted into a forum
// post and typed back in by hand if it comes to that. No JSON library, no
// dependency, nothing to install - the same rule as the rest of the program.
//
// Nothing in the library is invented. Every effect number, speed, direction
// and colour mode below is one the keyboard itself declares, and any preset
// the device refuses is reported rather than swallowed.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

class LightingProfile
{
    public string Name = "";
    public string Group = "";
    public int Effect = SpectrumKeyboard.EFFECT_ALWAYS_ON;
    public int Speed = 2;
    public int Direction = SpectrumKeyboard.DIR_LEFT_TO_RIGHT;
    public int ColourMode = SpectrumKeyboard.COLOUR_NONE;
    public int[] Colours;

    public LightingProfile() { }

    public LightingProfile(string group, string name, int effect, int speed,
                           int direction, int colourMode, int[] colours)
    {
        Group = group; Name = name; Effect = effect; Speed = speed;
        Direction = direction; ColourMode = colourMode; Colours = colours;
    }

    // A one-line description for a list: what it is, and what colour it is.
    public string Summary()
    {
        string s = SpectrumKeyboard.EffectName(Effect);
        if (Speed > 0) s += " · " + SpectrumKeyboard.SpeedName(Speed);
        if (Colours != null && Colours.Length > 0)
        {
            s += " · ";
            foreach (int c in Colours) s += string.Format("#{0:X6} ", c);
        }
        else if (ColourMode == SpectrumKeyboard.COLOUR_RANDOM) s += " · random colours";
        return s.Trim();
    }
}

static class LightingLibrary
{
    // Colours worth having by name rather than by number. The first is the
    // blue Lenovo ships this machine with; the second is Ananke's own.
    public const int LEGION_BLUE = 0x158DDD;
    public const int ANANKE_PURPLE = 0xA855F7;
    const int RED = 0xFF2D2D, ORANGE = 0xFF6A00, AMBER = 0xFFC400, LIME = 0x7CFF3D;
    const int GREEN = 0x2DFF6A, CYAN = 0x22E1FF, BLUE = 0x2D6AFF, VIOLET = 0x8A2DFF;
    const int MAGENTA = 0xFF2DC4, PINK = 0xFF6FA5, WHITE = 0xFFFFFF, ICE = 0xBFEFFF;

    const int SLOW = 1, MEDIUM = 2, FAST = 3;
    const int NONE = SpectrumKeyboard.COLOUR_NONE;
    const int RANDOM = SpectrumKeyboard.COLOUR_RANDOM;
    const int LIST = SpectrumKeyboard.COLOUR_LIST;
    const int LTR = SpectrumKeyboard.DIR_LEFT_TO_RIGHT;
    const int RTL = SpectrumKeyboard.DIR_RIGHT_TO_LEFT;
    const int UP = SpectrumKeyboard.DIR_BOTTOM_TO_TOP;
    const int DOWN = SpectrumKeyboard.DIR_TOP_TO_BOTTOM;

    static LightingProfile[] builtin;

    public static LightingProfile[] Builtin()
    {
        if (builtin != null) return builtin;

        List<LightingProfile> all = new List<LightingProfile>();

        // ------------------------------------------------------- rainbows
        // The rainbow effects carry their own colours. Handing them a colour
        // list as well is how you end up with one colour instead of all of
        // them, so their mode is None on purpose.
        all.Add(New("Rainbow", "Rainbow wave, left to right",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, MEDIUM, LTR, NONE, null));
        all.Add(New("Rainbow", "Rainbow wave, right to left",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, MEDIUM, RTL, NONE, null));
        all.Add(New("Rainbow", "Rainbow wave, rising",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, MEDIUM, UP, NONE, null));
        all.Add(New("Rainbow", "Rainbow wave, falling",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, MEDIUM, DOWN, NONE, null));
        all.Add(New("Rainbow", "Rainbow wave, slow",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, SLOW, LTR, NONE, null));
        all.Add(New("Rainbow", "Rainbow wave, fast",
                    SpectrumKeyboard.EFFECT_RAINBOW_WAVE, FAST, LTR, NONE, null));
        all.Add(New("Rainbow", "Screw rainbow",
                    SpectrumKeyboard.EFFECT_SCREW_RAINBOW, MEDIUM, LTR, NONE, null));
        all.Add(New("Rainbow", "Screw rainbow, fast",
                    SpectrumKeyboard.EFFECT_SCREW_RAINBOW, FAST, LTR, NONE, null));

        // ---------------------------------------------------------- waves
        all.Add(New("Waves", "Colour wave, random", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, RANDOM, null));
        all.Add(New("Waves", "Colour wave, Legion blue", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { LEGION_BLUE }));
        all.Add(New("Waves", "Colour wave, Ananke purple", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { ANANKE_PURPLE }));
        all.Add(New("Waves", "Colour wave, sunset", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { RED, ORANGE, AMBER }));
        all.Add(New("Waves", "Colour wave, ocean", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { BLUE, CYAN, ICE }));
        all.Add(New("Waves", "Colour wave, forest", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { GREEN, LIME, CYAN }));
        all.Add(New("Waves", "Colour wave, synthwave", SpectrumKeyboard.EFFECT_COLOUR_WAVE,
                    MEDIUM, LTR, LIST, new int[] { MAGENTA, VIOLET, CYAN }));

        // --------------------------------------------------------- pulses
        all.Add(New("Breathing", "Pulse, Legion blue", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    MEDIUM, LTR, LIST, new int[] { LEGION_BLUE }));
        all.Add(New("Breathing", "Pulse, Ananke purple", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    MEDIUM, LTR, LIST, new int[] { ANANKE_PURPLE }));
        all.Add(New("Breathing", "Pulse, red", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    MEDIUM, LTR, LIST, new int[] { RED }));
        all.Add(New("Breathing", "Pulse, green", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    MEDIUM, LTR, LIST, new int[] { GREEN }));
        all.Add(New("Breathing", "Pulse, amber", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    SLOW, LTR, LIST, new int[] { AMBER }));
        all.Add(New("Breathing", "Pulse, random", SpectrumKeyboard.EFFECT_COLOUR_PULSE,
                    MEDIUM, LTR, RANDOM, null));
        all.Add(New("Breathing", "Smooth, random", SpectrumKeyboard.EFFECT_SMOOTH,
                    MEDIUM, LTR, RANDOM, null));
        all.Add(New("Breathing", "Colour change, slow", SpectrumKeyboard.EFFECT_COLOUR_CHANGE,
                    SLOW, LTR, RANDOM, null));
        all.Add(New("Breathing", "Colour change, three colours",
                    SpectrumKeyboard.EFFECT_COLOUR_CHANGE, MEDIUM, LTR, LIST,
                    new int[] { VIOLET, CYAN, PINK }));

        // --------------------------------------------------------- static
        all.Add(New("Static", "Always on, white", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { WHITE }));
        all.Add(New("Static", "Always on, Legion blue", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { LEGION_BLUE }));
        all.Add(New("Static", "Always on, Ananke purple", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { ANANKE_PURPLE }));
        all.Add(New("Static", "Always on, red", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { RED }));
        all.Add(New("Static", "Always on, amber", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { AMBER }));
        all.Add(New("Static", "Always on, green", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { GREEN }));
        all.Add(New("Static", "Always on, ice", SpectrumKeyboard.EFFECT_ALWAYS_ON,
                    0, LTR, LIST, new int[] { ICE }));

        // ------------------------------------------------------- reactive
        all.Add(New("Reactive", "Type lighting", SpectrumKeyboard.EFFECT_TYPE_LIGHTING,
                    MEDIUM, LTR, LIST, new int[] { ANANKE_PURPLE }));
        all.Add(New("Reactive", "Ripple", SpectrumKeyboard.EFFECT_RIPPLE,
                    MEDIUM, LTR, LIST, new int[] { CYAN }));
        all.Add(New("Reactive", "Rain", SpectrumKeyboard.EFFECT_RAIN,
                    MEDIUM, DOWN, LIST, new int[] { ICE }));
        all.Add(New("Reactive", "Audio bounce", SpectrumKeyboard.EFFECT_AUDIO_BOUNCE,
                    0, LTR, NONE, null));
        all.Add(New("Reactive", "Audio ripple", SpectrumKeyboard.EFFECT_AUDIO_RIPPLE,
                    0, LTR, NONE, null));

        // ------------------------------------------------------------ off
        all.Add(New("Off", "Off", SpectrumKeyboard.EFFECT_OFF, 0, LTR, NONE, null));

        builtin = all.ToArray();
        return builtin;
    }

    static LightingProfile New(string group, string name, int effect, int speed,
                               int direction, int mode, int[] colours)
    {
        return new LightingProfile(group, name, effect, speed, direction, mode, colours);
    }

    // The groups, in the order they should be shown.
    public static string[] Groups()
    {
        List<string> groups = new List<string>();
        foreach (LightingProfile p in Builtin())
            if (!groups.Contains(p.Group)) groups.Add(p.Group);
        return groups.ToArray();
    }

    public static LightingProfile[] InGroup(string group)
    {
        List<LightingProfile> some = new List<LightingProfile>();
        foreach (LightingProfile p in Builtin())
            if (p.Group == group) some.Add(p);
        return some.ToArray();
    }

    // -------------------------------------------------------------- files

    // An effect number that means "the keyboard did not answer". Not a real
    // one: the device numbers its effects 1 to 13 and 255 for off.
    public const int UNREADABLE = -1;

    public static string Folder()
    {
        string d = Path.Combine(Settings.Folder(), "lighting");
        Directory.CreateDirectory(d);
        return d;
    }

    // Applies one profile to one of the six hardware slots, and says whether
    // the keyboard actually took it. SetEffect reads the slot back before
    // answering, so a true here means the effect is in the device, not merely
    // that the write returned.
    public static bool Apply(LightingProfile profile, int slot)
    {
        if (profile == null) return false;
        // Never write a slot that could not be read. Importing a file made on
        // a machine that was not answering must change nothing.
        if (profile.Effect == UNREADABLE) return false;
        return SpectrumKeyboard.SetEffect(slot, profile.Effect, profile.Speed,
                                          profile.Direction, profile.ColourMode,
                                          profile.Colours);
    }

    // What the keyboard is holding right now, read out of the device: six
    // profiles, ready to be written to a file.
    public static LightingProfile[] ReadAll()
    {
        List<LightingProfile> profiles = new List<LightingProfile>();
        for (int slot = 1; slot <= SpectrumKeyboard.PROFILE_COUNT; slot++)
        {
            SpectrumKeyboard.Effect[] effects = SpectrumKeyboard.Effects(slot);
            LightingProfile p = new LightingProfile();
            p.Group = "Slot " + slot;
            if (effects.Length == 0)
            {
                // A slot that would not answer is marked UNREADABLE, not left
                // holding the default effect.
                //
                // It used to keep whatever LightingProfile starts life with -
                // "always on" - and that is a quiet disaster: an export of a
                // keyboard that did not answer would look like six perfectly
                // valid static profiles, and importing it somewhere else would
                // write them. A round trip test even passed on it, because
                // garbage compared equal to garbage.
                p.Effect = UNREADABLE;
                p.Name = "Slot " + slot + ", unreadable";
                profiles.Add(p);
                continue;
            }
            SpectrumKeyboard.Effect e = effects[0];
            p.Effect = e.Type;
            p.Speed = e.Speed;
            p.Direction = e.Direction;
            p.ColourMode = e.ColorMode;
            // "No colours" has ONE representation here: null. The parser hands
            // back an empty array and the file hands back null, and a round
            // trip that compares the two disagrees with itself.
            p.Colours = (e.Colors != null && e.Colors.Length > 0) ? e.Colors : null;
            p.Name = "Slot " + slot + ", " + SpectrumKeyboard.EffectName(e.Type);
            profiles.Add(p);
        }
        return profiles.ToArray();
    }

    public static string Save(string path, LightingProfile[] profiles)
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("# Project Ananke keyboard lighting");
        text.AppendLine("# Lenovo Legion Spectrum. One block per profile, in slot order.");
        text.AppendLine("# effect, speed, direction and colourmode are the keyboard's own");
        text.AppendLine("# numbers; colours are RRGGBB, separated by spaces.");
        text.AppendLine("version = 1");

        foreach (LightingProfile p in profiles)
        {
            // A slot that would not answer is written as a comment, so the
            // file records the gap without pretending to fill it.
            if (p.Effect == UNREADABLE)
            {
                text.AppendLine();
                text.AppendLine("# " + p.Name + " - not written, the keyboard did not answer");
                continue;
            }
            text.AppendLine();
            text.AppendLine("[profile]");
            text.AppendLine("name = " + p.Name);
            text.AppendLine("effect = " + p.Effect + "        # " + SpectrumKeyboard.EffectName(p.Effect));
            text.AppendLine("speed = " + p.Speed);
            text.AppendLine("direction = " + p.Direction);
            text.AppendLine("colourmode = " + p.ColourMode);
            string colours = "";
            if (p.Colours != null)
                foreach (int c in p.Colours) colours += string.Format("{0:X6} ", c);
            text.AppendLine("colours = " + colours.Trim());
        }

        File.WriteAllText(path, text.ToString());
        return path;
    }

    public static LightingProfile[] Load(string path)
    {
        List<LightingProfile> profiles = new List<LightingProfile>();
        LightingProfile current = null;

        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#")) continue;

            if (line.Equals("[profile]", StringComparison.OrdinalIgnoreCase))
            {
                current = new LightingProfile();
                profiles.Add(current);
                continue;
            }

            int equals = line.IndexOf('=');
            if (equals < 0 || current == null) continue;
            string key = line.Substring(0, equals).Trim().ToLowerInvariant();
            string value = line.Substring(equals + 1).Trim();

            // Numeric values may carry an explanatory comment (Save writes
            // the effect name this way). Names and colour lists may contain
            // a literal '#', so stripping comments from every value corrupts
            // otherwise valid profiles such as "Purple #1" and #A855F7.
            if (key == "effect" || key == "speed" || key == "direction"
                || key == "colourmode" || key == "colormode")
            {
                int hash = value.IndexOf('#');
                if (hash >= 0) value = value.Substring(0, hash).Trim();
            }

            switch (key)
            {
                case "name": current.Name = value; break;
                case "effect": current.Effect = Number(value, current.Effect); break;
                case "speed": current.Speed = Number(value, current.Speed); break;
                case "direction": current.Direction = Number(value, current.Direction); break;
                case "colourmode":
                case "colormode": current.ColourMode = Number(value, current.ColourMode); break;
                case "colours":
                case "colors": current.Colours = Colours(value); break;
            }
        }
        return profiles.ToArray();
    }

    static int Number(string s, int fallback)
    {
        int v;
        return int.TryParse(s, out v) ? v : fallback;
    }

    static int[] Colours(string s)
    {
        if (s.Length == 0) return null;
        string[] parts = s.Split(new char[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        List<int> colours = new List<int>();
        foreach (string part in parts)
        {
            int v;
            if (int.TryParse(part.TrimStart('#'), NumberStyles.HexNumber,
                             CultureInfo.InvariantCulture, out v))
                colours.Add(v);
        }
        return colours.Count == 0 ? null : colours.ToArray();
    }
}

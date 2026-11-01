// LightingLibrary.cs - many lighting profiles, and a way to pass them around.
//
// The keyboard holds six profiles and no more. That is a hardware limit and
// nothing here changes it. What this adds is a library above those six slots:
// every effect the keyboard knows, with its speed, direction and colours, to
// drop into any slot, and a plain-text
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
    public int Slot;          // 1 to 6 when read from or meant for a slot, 0 when not known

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

// One effect as the page offers it: what it is called and which settings
// it takes. Directions is null for an effect that does not travel; Preset is
// the colour preset it starts with, or -1 for one that brings its own.
class EffectKind
{
    public readonly int Effect;
    public readonly string Name;
    public readonly bool HasSpeed;
    public readonly int[] Directions;
    public readonly int Direction;
    public readonly int Preset;

    public EffectKind(int effect, string name, bool hasSpeed, int[] directions, int direction, int preset)
    {
        Effect = effect; Name = name; HasSpeed = hasSpeed;
        Directions = directions; Direction = direction; Preset = preset;
    }
}

class ColourPreset
{
    public readonly string Name;
    public readonly int[] Colours;   // null: random

    public ColourPreset(string name, params int[] colours)
    {
        Name = name;
        Colours = colours != null && colours.Length > 0 ? colours : null;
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

    // Colours worth offering, by name. A preset with no colours is the
    // keyboard's own random choice.
    public static readonly ColourPreset[] Presets =
    {
        new ColourPreset("Random", null),
        new ColourPreset("Legion blue", LEGION_BLUE),
        new ColourPreset("Ananke purple", ANANKE_PURPLE),
        new ColourPreset("Red", RED),
        new ColourPreset("Amber", AMBER),
        new ColourPreset("Green", GREEN),
        new ColourPreset("White", WHITE),
        new ColourPreset("Ice", ICE),
        new ColourPreset("Cyan", CYAN),
        new ColourPreset("Sunset", RED, ORANGE, AMBER),
        new ColourPreset("Ocean", BLUE, CYAN, ICE),
        new ColourPreset("Forest", GREEN, LIME, CYAN),
        new ColourPreset("Synthwave", MAGENTA, VIOLET, CYAN),
    };

    static readonly int[] WAVE = { RTL, LTR, UP, DOWN };

    // Every effect the keyboard knows, once, with what it takes. Speed,
    // direction and colours are chosen beside the list rather than baked into
    // a name each, so "Rainbow wave, fast" and "Rainbow wave, slow" are one
    // effect with a speed.
    //
    // The rainbow effects carry their own colours. Handing them a colour list
    // as well is how you end up with one colour instead of all of them, so
    // they take none. Screw rainbow turns rather than travels; which way is a
    // byte the keyboard has never been seen to use, so it is not offered.
    public static readonly EffectKind[] Kinds =
    {
        new EffectKind(SpectrumKeyboard.EFFECT_RAINBOW_WAVE, "Rainbow wave", true, WAVE, LTR, -1),
        new EffectKind(SpectrumKeyboard.EFFECT_SCREW_RAINBOW, "Screw rainbow", true, null, LTR, -1),
        new EffectKind(SpectrumKeyboard.EFFECT_COLOUR_WAVE, "Colour wave", true, WAVE, LTR, 12),
        new EffectKind(SpectrumKeyboard.EFFECT_COLOUR_PULSE, "Colour pulse", true, null, LTR, 1),
        new EffectKind(SpectrumKeyboard.EFFECT_COLOUR_CHANGE, "Colour change", true, null, LTR, 0),
        new EffectKind(SpectrumKeyboard.EFFECT_SMOOTH, "Smooth", true, null, LTR, 0),
        new EffectKind(SpectrumKeyboard.EFFECT_ALWAYS_ON, "Always on", false, null, LTR, 1),
        new EffectKind(SpectrumKeyboard.EFFECT_RIPPLE, "Ripple", true, null, LTR, 8),
        new EffectKind(SpectrumKeyboard.EFFECT_RAIN, "Rain", true, null, DOWN, 7),
        new EffectKind(SpectrumKeyboard.EFFECT_TYPE_LIGHTING, "Type lighting", true, null, LTR, 2),
        new EffectKind(SpectrumKeyboard.EFFECT_AUDIO_BOUNCE, "Audio bounce", false, null, LTR, -1),
        new EffectKind(SpectrumKeyboard.EFFECT_AUDIO_RIPPLE, "Audio ripple", false, null, LTR, -1),
        new EffectKind(SpectrumKeyboard.EFFECT_OFF, "Off", false, null, LTR, -1),
    };

    // The profile to write for one effect with the settings chosen for it.
    // Settings the effect does not take are left at what the keyboard
    // expects for it.
    public static LightingProfile Make(EffectKind kind, int speed, int direction, int preset)
    {
        int mode = NONE;
        int[] colours = null;
        if (kind.Preset >= 0)
        {
            ColourPreset p = Presets[preset >= 0 && preset < Presets.Length ? preset : kind.Preset];
            mode = p.Colours == null ? RANDOM : LIST;
            colours = p.Colours;
        }
        return new LightingProfile("", kind.Name, kind.Effect,
                                   kind.HasSpeed ? Math.Max(SLOW, Math.Min(FAST, speed)) : 0,
                                   kind.Directions != null && Array.IndexOf(kind.Directions, direction) >= 0 ? direction : kind.Direction,
                                   mode, colours);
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
            p.Slot = slot;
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

        for (int i = 0; i < profiles.Length; i++)
        {
            LightingProfile p = profiles[i];
            // A slot that would not answer is written as a comment, so the
            // file records the gap without pretending to fill it. Each block
            // says which slot it is, so the gap does not shift the others
            // down by one on import.
            if (p.Effect == UNREADABLE)
            {
                text.AppendLine();
                text.AppendLine("# " + p.Name + " - not written, the keyboard did not answer");
                continue;
            }
            text.AppendLine();
            text.AppendLine("[profile]");
            text.AppendLine("slot = " + (p.Slot > 0 ? p.Slot : i + 1));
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
                case "slot": current.Slot = Number(value, 0); break;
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

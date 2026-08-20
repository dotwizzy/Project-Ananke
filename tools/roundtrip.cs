// roundtrip.cs - proves export and import are not decoration.
//
// Every other control has been exercised against the hardware. These two
// touch a file rather than the firmware, which is exactly why they are the
// easiest to leave untested and the easiest to get wrong: a format that
// writes fine and reads back as something else is a bug nobody notices until
// somebody else's keyboard goes dark.
//
// So: read the six slots out of the keyboard, write them, read the file back,
// and compare field by field.

using System;
using System.IO;

static class RoundTrip
{
    static int failed;

    static void Main()
    {
        if (!SpectrumKeyboard.Available())
        {
            Console.WriteLine("  No Spectrum keyboard. Run this elevated.");
            return;
        }

        LightingProfile[] before = LightingLibrary.ReadAll();
        Console.WriteLine("  active profile: " + SpectrumKeyboard.Profile()
                          + "   [" + SpectrumKeyboard.LastNote + "]");
        string path = Path.Combine(Path.GetTempPath(), "ananke-roundtrip.ananke");
        LightingLibrary.Save(path, before);
        Console.WriteLine("  wrote " + new FileInfo(path).Length + " bytes to " + path);

        LightingProfile[] after = LightingLibrary.Load(path);
        Check("profile count", after.Length == before.Length,
              before.Length + " out, " + after.Length + " back");

        for (int i = 0; i < before.Length && i < after.Length; i++)
        {
            Check("slot " + (i + 1),
                  after[i].Effect == before[i].Effect
                  && after[i].Speed == before[i].Speed
                  && after[i].Direction == before[i].Direction
                  && after[i].ColourMode == before[i].ColourMode
                  && Same(after[i].Colours, before[i].Colours),
                  after[i].Name + "   ->   " + after[i].Summary());
        }

        // The comment-stripping is the part most likely to eat a value: the
        // effect number carries its own name after a hash in the file.
        Check("comments survive", after.Length > 0 && after[0].Effect == before[0].Effect,
              "effect " + (after.Length > 0 ? after[0].Effect.ToString() : "?"));

        Console.WriteLine();
        Console.WriteLine(failed == 0 ? "  round trip intact" : "  " + failed + " FAILED");
        Console.WriteLine();
    }

    static bool Same(int[] a, int[] b)
    {
        if (a == null && b == null) return true;
        if (a == null || b == null) return false;
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static void Check(string what, bool ok, string detail)
    {
        if (!ok) failed++;
        Console.WriteLine(string.Format("    [{0}] {1,-16} {2}", ok ? "ok  " : "FAIL", what, detail));
    }
}

// LightingLibrary asks Settings for a folder; the interface owns that class,
// so the tool carries its own rather than dragging a window framework in.
static class Settings
{
    public static string Folder()
    {
        string d = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ananke");
        System.IO.Directory.CreateDirectory(d);
        return d;
    }
}

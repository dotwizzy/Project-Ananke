// Resources.cs - where the icons and images live.
//
// Absolute paths written into the source only ever worked on the machine
// they were written on. Everything is looked up next to the executable, so
// the folder can be copied wherever it is wanted.

using System;
using System.IO;

static class Assets
{
    static readonly string Root = AppDomain.CurrentDomain.BaseDirectory;

    public static string File(params string[] parts)
    {
        string p = Path.Combine(Root, "resources");
        foreach (string s in parts) p = Path.Combine(p, s);
        return p;
    }

    // The window and tray icon. A missing file is not fatal: the program
    // stays usable with the default Windows icon.
    public static System.Drawing.Icon Icon()
    {
        try { return new System.Drawing.Icon(File("ananke.ico")); }
        catch { return null; }
    }
}

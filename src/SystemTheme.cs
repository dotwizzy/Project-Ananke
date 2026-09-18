// SystemTheme.cs - the program follows Windows instead of imposing its own
// colours.
//
// A native application does not decide on its own to be dark: it reads the
// system preference and the accent colour the user picked, and changes when
// those change. These are the same keys File Explorer and Settings read.

using System;
using Microsoft.Win32;
using System.Drawing;

static class SystemTheme
{
    public static bool Light;
    public static Color Accent = Color.FromArgb(168, 85, 247);

    public static void Reread()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                if (k != null)
                {
                    object v = k.GetValue("AppsUseLightTheme");
                    if (v != null) Light = Convert.ToInt32(v) != 0;
                }
        }
        catch { }
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                if (k != null)
                {
                    object v = k.GetValue("AccentColor");
                    if (v != null)
                    {
                        // AccentColor is ABGR, not ARGB: red and blue have to
                        // be swapped or the complementary colour comes out.
                        int abgr = Convert.ToInt32(v);
                        Accent = Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                    }
                }
        }
        catch { }
        // Windows owns both halves of the appearance: light/dark chooses the
        // surfaces and the user's accent chooses every decorative colour.
        // Safety colours remain semantic (green, amber, red), but nothing
        // decorative is permanently branded purple any more.
        Theme.Apply(Light, Accent);
    }
}

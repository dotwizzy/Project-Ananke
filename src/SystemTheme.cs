// SystemTheme.cs - the program follows Windows instead of imposing its own
// colours.
//
// A native application does not decide on its own to be dark: it reads the
// system preference and the accent colour the user picked, and changes when
// those change. These are the same keys File Explorer and Settings read.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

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
        // surfaces and the user's accent seeds the whole tonal scheme.
        // Safety colours remain semantic (green, amber, red).
        Theme.Apply(Light, Accent);

        // High contrast wins over everything: whoever turned it on needs the
        // colours they chose, not a tasteful palette.
        HighContrast = SystemInformation.HighContrast;
        if (HighContrast) Theme.ApplyHighContrast();
    }

    public static bool HighContrast;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_BORDER_COLOR = 34,
              DWMWA_CAPTION_COLOR = 35, DWMWA_TEXT_COLOR = 36;

    // The title bar in the window's own colours. Windows 11 lets a program
    // paint its caption, caption text and frame; before 22000 the three calls
    // fail quietly and only the dark/light switch applies. In high contrast
    // the system draws the frame itself.
    public static void StyleWindow(IntPtr handle)
    {
        try
        {
            int dark = Light ? 0 : 1;
            DwmSetWindowAttribute(handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            if (HighContrast) return;
            int caption = ColorRef(Theme.Background);
            int text = ColorRef(Theme.Text);
            int border = ColorRef(Theme.Edge);
            DwmSetWindowAttribute(handle, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
            DwmSetWindowAttribute(handle, DWMWA_TEXT_COLOR, ref text, sizeof(int));
            DwmSetWindowAttribute(handle, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        }
        catch { }
    }

    static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }
}

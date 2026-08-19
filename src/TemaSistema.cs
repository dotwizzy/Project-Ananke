// TemaSistema.cs - l'app segue Windows invece di imporre i propri colori.
//
// Un'applicazione nativa non decide da sola di essere scura: legge la
// preferenza di sistema e il colore d'accento scelto dall'utente, e cambia
// quando cambiano quelli. Sono le stesse chiavi che leggono Esplora file e
// le Impostazioni.

using System;
using Microsoft.Win32;
using System.Drawing;

static class TemaSistema
{
    public static bool Chiaro;
    public static Color Accento = Color.FromArgb(168, 85, 247);

    public static void Rileggi()
    {
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(
                       @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                if (k != null)
                {
                    object v = k.GetValue("AppsUseLightTheme");
                    if (v != null) Chiaro = Convert.ToInt32(v) != 0;
                }
        }
        catch { }
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                if (k != null)
                {
                    object v = k.GetValue("AccentColor");
                    if (v != null)
                    {
                        // AccentColor e ABGR, non ARGB: i canali rosso e blu
                        // vanno scambiati o si ottiene il colore complementare.
                        int abgr = Convert.ToInt32(v);
                        Accento = Color.FromArgb(abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
                    }
                }
        }
        catch { }
        Tema.Applica(Chiaro, Color.FromArgb(168, 85, 247));
    }
}

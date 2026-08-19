// Risorse.cs - dove stanno icone e immagini.
//
// Nella release l'exe non vive piu in 60_native: i percorsi assoluti scritti
// nel codice funzionavano solo sulla macchina di sviluppo. Tutto si cerca
// accanto all'eseguibile, cosi la cartella si puo copiare dove si vuole.

using System;
using System.IO;

static class Risorse
{
    static readonly string Base = AppDomain.CurrentDomain.BaseDirectory;

    public static string File(params string[] pezzi)
    {
        string p = Path.Combine(Base, "resources");
        foreach (var s in pezzi) p = Path.Combine(p, s);
        return p;
    }

    // L'icona della finestra e del vassoio. Se manca non si esce: l'app resta
    // usabile con l'icona predefinita di Windows.
    public static System.Drawing.Icon Icona()
    {
        try { return new System.Drawing.Icon(File("ananke.ico")); }
        catch { return null; }
    }
}

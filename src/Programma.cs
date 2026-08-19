// Programma.cs - avvio di Project Ananke.
//
// Una sola istanza: se e gia aperto si porta davanti quello, invece di
// aprirne un secondo. Serve l'elevazione perche senza privilegi hpqBIntM non
// e nemmeno visibile e tutti i comandi tornerebbero a vuoto: la fornisce il
// task pianificato, come per il tray.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

static class Impostazioni
{
    static string Cartella()
    {
        string d = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ananke");
        Directory.CreateDirectory(d);
        return d;
    }

    // Stesso file usato dal tray e dal worker: chiunque cambi profilo lo
    // scrive qui, cosi la finestra non mostra un valore suo scollegato.
    public static void SalvaProfilo(string nome)
    {
        try { File.WriteAllText(Path.Combine(Cartella(), "ultimo-profilo.txt"), nome); } catch { }
    }

    // Il blocco del tasto Windows non e rileggibile dall hardware: l unico
    // modo di sapere com era e ricordarselo.
    public static void SalvaBloccoWin(bool acceso)
    {
        try { File.WriteAllText(Path.Combine(Cartella(), "blocco-win.txt"), acceso ? "1" : "0"); } catch { }
    }

    public static bool LeggiBloccoWin()
    {
        try { return File.ReadAllText(Path.Combine(Cartella(), "blocco-win.txt")).Trim() == "1"; }
        catch { return false; }
    }

    public static string LeggiProfilo()
    {
        try { return File.ReadAllText(Path.Combine(Cartella(), "ultimo-profilo.txt")).Trim(); }
        catch { return "balanced"; }
    }

    public static string DescrizioneSistema()
    {
        string cpu = "CPU";
        try
        {
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                       @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                if (k != null) cpu = (k.GetValue("ProcessorNameString") ?? "CPU").ToString().Trim();
        }
        catch { }
        ulong kb = 0;
        try { GetPhysicallyInstalledSystemMemory(out kb); } catch { }
        return cpu + "        RAM " + (kb / 1048576) + " GB";
    }

    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
}

static class Programma
{
    [STAThread]
    static void Main(string[] args)
    {
        // Se qualcosa esplode, deve restare scritto da qualche parte: senza
        // questo l'app spariva senza dire niente e restava solo un "non
        // partito" da indovinare.
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        { Registra(e.ExceptionObject as Exception); };
        Application.ThreadException += delegate(object s, System.Threading.ThreadExceptionEventArgs e)
        { Registra(e.Exception); };

        bool nuovo;
        using (var m = new Mutex(true, "ProjectAnanke", out nuovo))
        {
            if (!nuovo)
            {
                foreach (var p in Process.GetProcessesByName("Ananke"))
                    if (p.MainWindowHandle != IntPtr.Zero)
                    { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
                return;
            }
            // PRIMA di qualunque finestra: senza questo Windows disegna l'app
            // a 1x e poi la ingrandisce come un'immagine al 200%, ed e per
            // questo che sembrava sgranata. Con la consapevolezza per-monitor
            // si disegna alla risoluzione vera del pannello.
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { SetProcessDPIAware(); } catch { } }
            // I numeri a schermo sono in inglese come il resto: senza questo la
            // macchina italiana scriveva "8,5 GB" con la virgola.
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // Con /vassoio parte senza finestra: al logon serve che ci siano
            // scorciatoie e notifiche, non un pannello a schermo intero.
            bool nascosto = false;
            foreach (var a in args) if (a == "/vassoio") nascosto = true;
            Application.Run(new Finestra(nascosto));
        }
    }

    static void Registra(Exception ex)
    {
        try
        {
            string d = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ananke");
            Directory.CreateDirectory(d);
            File.AppendAllText(Path.Combine(d, "errore.log"),
                DateTime.Now.ToString("o") + "  " + (ex == null ? "errore sconosciuto" : ex.ToString())
                + Environment.NewLine + Environment.NewLine);
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
}

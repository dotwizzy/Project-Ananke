// Program.cs - startup.
//
// One instance: if it is already open that one is brought forward instead of
// opening a second. Elevation is needed because without it the Lenovo WMI
// classes are not even visible and every command would come back empty - the
// scheduled task provides it, as it does for the tray.
//
// The OMEN edition kept two small files here, one remembering the profile and
// one remembering the Windows key lock, because neither could be read back
// from the hardware. On this machine both can, so the files are gone: the
// firmware is the only place state lives, and there is nothing to fall out of
// step with.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

static class Settings
{
    public static string Folder()
    {
        string d = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ananke");
        Directory.CreateDirectory(d);
        return d;
    }

    public static string SystemDescription()
    {
        string cpu = "CPU";
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                       @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                if (k != null)
                    cpu = (k.GetValue("ProcessorNameString") ?? "CPU").ToString().Trim();
        }
        catch { }
        ulong kb = 0;
        try { GetPhysicallyInstalledSystemMemory(out kb); } catch { }

        string model = "";
        try
        {
            using (System.Management.ManagementObjectSearcher s =
                       new System.Management.ManagementObjectSearcher(
                           "SELECT SystemFamily, Model FROM Win32_ComputerSystem"))
                foreach (System.Management.ManagementObject o in s.Get())
                {
                    object family = o["SystemFamily"];
                    object type = o["Model"];
                    model = (family == null ? "" : family.ToString())
                          + (type == null ? "" : "  (" + type + ")");
                    break;
                }
        }
        catch { }

        return (model.Length > 0 ? model + "\n" : "") + cpu + "        RAM " + (kb / 1048576) + " GB";
    }

    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // If something blows up it has to stay written somewhere: without
        // this the program vanished without a word and all that was left was
        // a "did not start" to be guessed at.
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        { Record(e.ExceptionObject as Exception); };
        Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
        { Record(e.Exception); };

        bool fresh;
        using (Mutex m = new Mutex(true, "ProjectAnanke", out fresh))
        {
            if (!fresh)
            {
                foreach (Process p in Process.GetProcessesByName("Ananke"))
                    if (p.MainWindowHandle != IntPtr.Zero)
                    { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
                return;
            }

            // BEFORE any window: without this Windows draws the program at 1x
            // and then blows it up like a picture at 200%, which is why it
            // looked blurry. With per-monitor awareness it draws at the
            // panel's real resolution.
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch { try { SetProcessDPIAware(); } catch { } }
            // The numbers on screen are in English like everything else:
            // without this an Italian machine wrote "8,5 GB" with a comma.
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // With /tray it starts without a window: at logon what is wanted
            // is the shortcuts and the notifications, not a full-screen panel.
            bool hidden = false;
            foreach (string a in args) if (a == "/tray" || a == "/vassoio") hidden = true;

            // Say so plainly rather than drawing a window full of dashes. The
            // firmware channel reports no instance to an unelevated process,
            // and every reading would silently be empty.
            if (!Firmware.Available())
            {
                string why = Firmware.Elevated()
                    ? "The Lenovo WMI interface did not answer on this machine.\n\n"
                      + "Project Ananke was built for a Legion 5 15AHP10. On another model the "
                      + "classes it looks for may simply not be there."
                    : "Project Ananke needs to run elevated.\n\n"
                      + "The Lenovo firmware interface reports no instance to a normal user, so "
                      + "every reading would be empty. Install it, which registers the scheduled "
                      + "task that grants the privileges, or start it as administrator.";
                MessageBox.Show(why, "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Application.Run(new MainWindow(hidden));
        }
    }

    static void Record(Exception ex)
    {
        try
        {
            File.AppendAllText(Path.Combine(Settings.Folder(), "error.log"),
                DateTime.Now.ToString("o") + "  " + (ex == null ? "unknown error" : ex.ToString())
                + Environment.NewLine + Environment.NewLine);
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
}

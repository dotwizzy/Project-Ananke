// Work.cs - what the installer actually does.
//
// Kept apart from the window on purpose: what it touches on the system reads
// in a row here, instead of having to be found among the button handlers. It
// is four things in all: a folder in Program Files, a scheduled task, a Start
// menu shortcut and an entry in "Installed apps".
//
// Nothing is written to the registry outside the uninstall key, no service
// and no driver is installed, and the user's settings stay in
// %LOCALAPPDATA%\ananke, outside all of this.

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Microsoft.Win32;

static class Work
{
    public delegate void Step(int percent, string what);

    // ------------------------------------------------------------- install
    public static void Install(string where, bool withStartup, bool withMenu, Step step)
    {
        Log("install into " + where + " on " + Environment.OSVersion + ", as " + Environment.UserDomainName + "\\" + Environment.UserName);
        step(5, "closing the running copy");
        CloseRunning();

        step(20, "copying files");
        Write(where, delegate(string path) { Directory.CreateDirectory(path); });
        Unpack(where);

        // The installer copies itself in: it is its own uninstaller, and the
        // entry in "Installed apps" has to point at something that stays.
        string self = Assembly.GetExecutingAssembly().Location;
        string copy = Path.Combine(where, "Setup.exe");
        if (!string.Equals(self, copy, StringComparison.OrdinalIgnoreCase))
            Write(copy, delegate(string path) { File.Copy(self, path, true); });

        step(55, "registering startup");
        RegisterTask(Path.Combine(where, "Ananke.exe"), where, withStartup);

        step(75, "creating shortcut");
        if (withMenu) Shortcut(where);

        step(88, "registering in Installed apps");
        UninstallEntry(where, copy);

        step(96, "starting");
        Run("schtasks.exe", "/run /tn \"" + Setup.TASK + "\"");
        step(100, "done");
    }

    // -------------------------------------------------------------- remove
    public static void Remove(Step step)
    {
        step(10, "closing");
        CloseRunning();

        step(35, "removing startup");
        RunPowerShell("$ErrorActionPreference = 'Stop'; "
            + "$t = Get-ScheduledTask -TaskName '" + Setup.TASK + "' -EA SilentlyContinue; "
            + "if ($t) { Unregister-ScheduledTask -TaskName '" + Setup.TASK
            + "' -Confirm:$false }");

        step(55, "removing shortcut");
        try { File.Delete(ShortcutPath()); } catch { }

        step(70, "removing the entry from Installed apps");
        try { Registry.LocalMachine.DeleteSubKeyTree(Setup.KEY, false); } catch { }

        step(85, "removing files");
        // The folder cannot be deleted from inside it: this executable lives
        // there and Windows holds it open while it runs. It is handed to a
        // command that waits for us to exit and then takes it away.
        string where = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        ProcessStartInfo p = new ProcessStartInfo("cmd.exe",
            "/c timeout /t 3 /nobreak >nul & rmdir /s /q \"" + where + "\"")
        { UseShellExecute = false, CreateNoWindow = true };
        try { Process.Start(p); } catch { }
        step(100, "done");
    }

    // --------------------------------------------------------------- parts
    static void CloseRunning()
    {
        foreach (Process p in Process.GetProcessesByName("Ananke"))
        { try { p.Kill(); p.WaitForExit(4000); } catch { } }
        System.Threading.Thread.Sleep(600);
    }

    // The program sits inside this executable as embedded resources, with the
    // relative path written into the name: "payload/resources/icons/gpu.png"
    // ends up as "<where>\resources\icons\gpu.png".
    static void Unpack(string where)
    {
        Assembly asm = Assembly.GetExecutingAssembly();
        foreach (string name in asm.GetManifestResourceNames())
        {
            if (!name.StartsWith("payload/")) continue;
            string relative = name.Substring("payload/".Length).Replace('/', '\\');
            string destination = Path.Combine(where, relative);
            string resource = name;
            Write(Path.GetDirectoryName(destination), delegate(string path) { Directory.CreateDirectory(path); });
            Write(destination, delegate(string path)
            {
                using (Stream s = asm.GetManifestResourceStream(resource))
                using (FileStream d = File.Create(path))
                    s.CopyTo(d);
            });
        }
    }

    // An antivirus looking at a new executable holds it for a moment, and
    // some refuse an unknown one outright with "access denied", even to an
    // administrator. Each write is tried a few times; still refused, the
    // message names the file and the usual cause instead of only Windows'
    // words, and every attempt is in the log.
    static void Write(string target, Action<string> write)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (File.Exists(target)) File.SetAttributes(target, FileAttributes.Normal);
                write(target);
                return;
            }
            catch (Exception e)
            {
                if (!(e is IOException) && !(e is UnauthorizedAccessException)) throw;
                Log("attempt " + attempt + " on " + target + ": " + e.Message);
                if (attempt >= 5)
                    throw new IOException("Windows would not let Setup write " + target + ".\n\n"
                        + "An antivirus is the usual cause (McAfee or Norton come with many laptops), or "
                        + "Windows Security's controlled folder access: allow Ananke-Setup.exe there, or pause "
                        + "the protection for a minute, and run Setup again.\n\nWindows said: " + e.Message, e);
                System.Threading.Thread.Sleep(700);
            }
        }
    }

    // %TEMP%\ananke-setup.log: what was tried, for when it did not work.
    public static string LogPath { get { return Path.Combine(Path.GetTempPath(), "ananke-setup.log"); } }

    public static void Log(string line)
    {
        try { File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine); }
        catch { }
    }

    // The scheduled task is how the program gets high privileges without a
    // UAC prompt on every launch: the Lenovo BIOS WMI classes are not even
    // visible to a normal user. It always exists, even with autostart off -
    // in that case it simply has no trigger, and it is there so the Start
    // menu shortcut can launch the program already elevated.
    static void RegisterTask(string exe, string where, bool atLogon)
    {
        string user = Environment.UserDomainName + "\\" + Environment.UserName;
        string trigger = atLogon
            ? "$i = New-ScheduledTaskTrigger -AtLogOn -User '" + Ps(user) + "'; "
            : "$i = $null; ";
        string description = Setup.NAME + " - native control for Lenovo Legion laptops";
        string command =
            "$ErrorActionPreference = 'Stop'; "
          + "$a = New-ScheduledTaskAction -Execute '" + Ps(exe) + "' -Argument '/tray' -WorkingDirectory '" + Ps(where) + "'; "
          + trigger
          + "$c = New-ScheduledTaskPrincipal -UserId '" + Ps(user) + "' -LogonType Interactive -RunLevel Highest; "
          + "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries "
          + "-ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -StartWhenAvailable; "
          + "if ($i) { Register-ScheduledTask -TaskName '" + Setup.TASK + "' -Action $a -Trigger $i -Principal $c -Settings $s "
          + "-Description '" + description + "' -Force | Out-Null } "
          + "else { Register-ScheduledTask -TaskName '" + Setup.TASK + "' -Action $a -Principal $c -Settings $s "
          + "-Description '" + description + "' -Force | Out-Null }";
        RunPowerShell(command);
    }

    static string ShortcutPath()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Setup.NAME + ".lnk");
    }

    // The shortcut points at schtasks, not at the executable: launched by
    // hand the exe would not be elevated and would not see the firmware. This
    // way a double click opens the program with the right privileges and
    // without asking anything.
    static void Shortcut(string where)
    {
        string lnk = ShortcutPath();
        string exe = Path.Combine(where, "Ananke.exe");
        string command =
            "$ErrorActionPreference = 'Stop'; "
          + "$s = (New-Object -ComObject WScript.Shell).CreateShortcut('" + Ps(lnk) + "'); "
          + "$s.TargetPath = '" + Ps(Environment.GetFolderPath(Environment.SpecialFolder.System) + "\\schtasks.exe") + "'; "
          + "$s.Arguments = '/run /tn \"" + Setup.TASK + "\"'; "
          + "$s.WorkingDirectory = '" + Ps(where) + "'; "
          + "$s.IconLocation = '" + Ps(exe) + ",0'; "
          + "$s.Description = '" + Ps(Setup.MOTTO) + "'; "
          + "$s.WindowStyle = 7; $s.Save()";
        RunPowerShell(command);
    }

    static void UninstallEntry(string where, string setup)
    {
        using (RegistryKey k = Registry.LocalMachine.CreateSubKey(Setup.KEY))
        {
            if (k == null) return;
            string version = "2.0.0";
            try { version = FileVersionInfo.GetVersionInfo(Path.Combine(where, "Ananke.exe")).FileVersion; }
            catch { }
            long size = 0;
            try
            {
                foreach (string f in Directory.GetFiles(where, "*", SearchOption.AllDirectories))
                    size += new FileInfo(f).Length;
            }
            catch { }
            k.SetValue("DisplayName", Setup.NAME);
            k.SetValue("DisplayVersion", version);
            k.SetValue("DisplayIcon", Path.Combine(where, "Ananke.exe"));
            k.SetValue("InstallLocation", where);
            k.SetValue("UninstallString", "\"" + setup + "\" /uninstall");
            k.SetValue("Publisher", Setup.NAME);
            k.SetValue("Comments", Setup.MOTTO);
            k.SetValue("EstimatedSize", (int)(size / 1024), RegistryValueKind.DWord);
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }
    }

    static string Ps(string value) { return value.Replace("'", "''"); }

    static void RunPowerShell(string command)
    {
        string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
        Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded);
    }

    static void Run(string program, string arguments)
    {
        ProcessStartInfo i = new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        using (Process p = new Process())
        {
            StringBuilder output = new StringBuilder();
            StringBuilder error = new StringBuilder();
            p.StartInfo = i;
            p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e)
            { if (e.Data != null) output.AppendLine(e.Data); };
            p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
            { if (e.Data != null) error.AppendLine(e.Data); };

            if (!p.Start()) throw new InvalidOperationException(program + " did not start.");
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            if (!p.WaitForExit(30000))
            {
                try { p.Kill(); } catch { }
                throw new TimeoutException(program + " timed out.");
            }
            // Wait once more without a timeout so the asynchronous output
            // handlers finish draining the already-closed pipes.
            p.WaitForExit();
            if (p.ExitCode != 0)
            {
                string outputText = output.ToString().Trim();
                string errorText = error.ToString().Trim();
                string detail = string.IsNullOrWhiteSpace(errorText) ? outputText : errorText;
                throw new InvalidOperationException(program + " failed"
                    + (detail.Length == 0 ? "." : ": " + detail));
            }
        }
    }
}

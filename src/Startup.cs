// Startup.cs - starting with Windows stays a choice.
//
// The program runs from a scheduled task, which is the only way to hold the
// high privileges the Lenovo WMI classes need without a UAC prompt on every
// launch. So turning autostart on and off means enabling and disabling that
// task. It goes through schtasks because there is no ScheduledTasks
// PowerShell module to call here, and because the program is already
// elevated: the command succeeds without asking the user anything.

using System;
using System.Diagnostics;
using System.Windows.Forms;

static class Startup
{
    const string TASK = "ProjectAnanke";

    static string Run(string arguments)
    {
        try
        {
            Process p = new Process();
            p.StartInfo = new ProcessStartInfo("schtasks.exe", arguments)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            p.Start();
            string output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return output;
        }
        catch { return ""; }
    }

    // Read from the XML, not from the on-screen listing: that one is
    // translated into the Windows display language ("Disabled",
    // "Disabilitato", ...) and comparing localised strings is a reliable way
    // to be wrong.
    public static bool Enabled()
    {
        string xml = Run("/query /tn \"" + TASK + "\" /xml ONE");
        if (string.IsNullOrEmpty(xml)) return false;
        if (xml.IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        // Without a logon trigger the task exists but never starts by itself.
        return xml.IndexOf("LogonTrigger", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    // Turning autostart on is not just "enable the task": the task could
    // exist WITHOUT a logon trigger - that was the case during development,
    // where it was launched by hand - and enabling it would have changed
    // nothing. So switching it on rewrites the task with the right trigger.
    public static void Enabled(bool on)
    {
        if (!on) { Run("/change /tn \"" + TASK + "\" /disable"); return; }

        string exe = Application.ExecutablePath;
        Run("/create /f /tn \"" + TASK + "\""
          + " /tr \"\\\"" + exe + "\\\" /tray\""
          + " /sc onlogon /rl highest");
        Run("/change /tn \"" + TASK + "\" /enable");
    }

    public static bool Exists()
    {
        return !string.IsNullOrEmpty(Run("/query /tn \"" + TASK + "\" /xml ONE"));
    }
}

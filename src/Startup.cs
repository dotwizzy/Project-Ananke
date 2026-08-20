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
    //
    // Rewritten through PowerShell rather than schtasks, and that is not
    // decoration. `schtasks /create` cannot express the settings the
    // installer registers, so recreating the task with it silently handed
    // back two Windows defaults: do not start on battery, and stop after
    // three days. Toggling autostart from the tray would therefore have
    // stopped the program launching on battery - a setting nobody touched,
    // broken by a switch that appeared to do one thing.
    //
    // This is the same registration the installer performs, so the two can
    // never drift apart.
    public static void Enabled(bool on)
    {
        if (!on) { Run("/change /tn \"" + TASK + "\" /disable"); return; }

        string exe = Application.ExecutablePath;
        string where = System.IO.Path.GetDirectoryName(exe);
        string user = Environment.UserDomainName + "\\" + Environment.UserName;

        string command =
            "$a = New-ScheduledTaskAction -Execute '" + exe + "' -Argument '/tray' -WorkingDirectory '" + where + "'; "
          + "$i = New-ScheduledTaskTrigger -AtLogOn -User '" + user + "'; "
          + "$c = New-ScheduledTaskPrincipal -UserId '" + user + "' -LogonType Interactive -RunLevel Highest; "
          + "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries "
          + "-ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -StartWhenAvailable; "
          + "Unregister-ScheduledTask -TaskName '" + TASK + "' -Confirm:$false -EA SilentlyContinue; "
          + "Register-ScheduledTask -TaskName '" + TASK + "' -Action $a -Trigger $i -Principal $c "
          + "-Settings $s -Description 'Project Ananke - native control for Lenovo Legion laptops' | Out-Null";

        RunPowerShell(command);
        Run("/change /tn \"" + TASK + "\" /enable");
    }

    static void RunPowerShell(string command)
    {
        try
        {
            Process p = new Process();
            p.StartInfo = new ProcessStartInfo("powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -Command \"" + command + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            p.Start();
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(30000);
        }
        catch { }
    }

    public static bool Exists()
    {
        return !string.IsNullOrEmpty(Run("/query /tn \"" + TASK + "\" /xml ONE"));
    }
}

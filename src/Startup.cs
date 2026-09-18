// Startup.cs - starting with Windows stays a choice.
//
// The program runs from a scheduled task, which is the only way to hold the
// high privileges the Lenovo WMI classes need without a UAC prompt on every
// launch. The task always remains enabled so the Start menu shortcut can run
// it; turning autostart on and off adds or removes only its logon trigger.

using System;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;

static class Startup
{
    const string TASK = "ProjectAnanke";
    public static string LastError = "";

    static string Run(string arguments)
    {
        LastError = "";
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
            string error = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(5000))
            {
                try { p.Kill(); } catch { }
                LastError = "The Windows task command timed out.";
                return null;
            }
            if (p.ExitCode != 0)
            {
                LastError = string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim();
                if (LastError.Length == 0) LastError = "The Windows task command failed.";
                return null;
            }
            return output;
        }
        catch (Exception e) { LastError = e.Message; return null; }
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
    public static bool Enabled(bool on)
    {
        string exe = Application.ExecutablePath;
        string where = System.IO.Path.GetDirectoryName(exe);
        string user = Environment.UserDomainName + "\\" + Environment.UserName;
        string trigger = on
            ? "$i = New-ScheduledTaskTrigger -AtLogOn -User '" + Ps(user) + "'; "
            : "$i = $null; ";

        string command =
            "$ErrorActionPreference = 'Stop'; "
          + "$a = New-ScheduledTaskAction -Execute '" + Ps(exe) + "' -Argument '/tray' -WorkingDirectory '" + Ps(where) + "'; "
          + trigger
          + "$c = New-ScheduledTaskPrincipal -UserId '" + Ps(user) + "' -LogonType Interactive -RunLevel Highest; "
          + "$s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries "
          + "-ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew -StartWhenAvailable; "
          + "if ($i) { Register-ScheduledTask -TaskName '" + TASK + "' -Action $a -Trigger $i -Principal $c "
          + "-Settings $s -Description 'Project Ananke - native control for Lenovo Legion laptops' -Force | Out-Null } "
          + "else { Register-ScheduledTask -TaskName '" + TASK + "' -Action $a -Principal $c "
          + "-Settings $s -Description 'Project Ananke - native control for Lenovo Legion laptops' -Force | Out-Null }";

        return RunPowerShell(command);
    }

    static string Ps(string value) { return value.Replace("'", "''"); }

    static bool RunPowerShell(string command)
    {
        try
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(command));
            Process p = new Process();
            p.StartInfo = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            p.Start();
            string output = p.StandardOutput.ReadToEnd();
            string error = p.StandardError.ReadToEnd();
            if (!p.WaitForExit(30000))
            {
                try { p.Kill(); } catch { }
                LastError = "PowerShell timed out while updating the startup task.";
                return false;
            }
            if (p.ExitCode != 0)
            {
                LastError = string.IsNullOrWhiteSpace(error) ? output.Trim() : error.Trim();
                if (LastError.Length == 0) LastError = "PowerShell could not update the startup task.";
                return false;
            }
            return true;
        }
        catch (Exception e) { LastError = e.Message; return false; }
    }

    public static bool Exists()
    {
        return !string.IsNullOrEmpty(Run("/query /tn \"" + TASK + "\" /xml ONE"));
    }
}

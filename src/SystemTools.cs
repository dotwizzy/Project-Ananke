// SystemTools.cs - the Windows side of the machine, so the separate little
// tools that usually sit next to a vendor utility are not needed: screen
// brightness, the Windows power mode, keeping the machine awake, disk health
// and what starts with Windows.
//
// Everything here is a documented or long-stable Windows interface, checked
// on the 83M0 with a read-only probe before it was written (see CHANGELOG
// 3.1.0). Nothing touches the Lenovo firmware.

using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

// Internal panel brightness through the monitor WMI classes - the same path
// the Windows brightness slider takes.
static class Brightness
{
    // 0..100, or -1 where the panel does not expose it (external screens).
    public static int Get()
    {
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi",
                         "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE").Get())
                return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch { }
        return -1;
    }

    public static bool Set(int percent)
    {
        percent = Math.Max(0, Math.Min(100, percent));
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi",
                         "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE").Get())
            {
                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)percent });
                return true;
            }
        }
        catch { }
        return false;
    }
}

// The Windows power mode - the Best efficiency / Balanced / Best performance
// slider in Settings. It is an overlay on the power plan, separate from the
// Lenovo profile: the firmware decides the watts, Windows decides how eagerly
// the scheduler and the idle states use them. Out of step, the two fight.
static class PowerMode
{
    public static readonly Guid BestEfficiency  = new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");
    public static readonly Guid Balanced        = Guid.Empty;
    public static readonly Guid BestPerformance = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");

    [DllImport("powrprof.dll")] static extern uint PowerGetEffectiveOverlayScheme(out Guid g);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveOverlayScheme(Guid g);

    // 0 best efficiency, 1 balanced, 2 best performance, -1 unknown.
    public static int Get()
    {
        try
        {
            Guid g;
            if (PowerGetEffectiveOverlayScheme(out g) != 0) return -1;
            return IndexOf(g);
        }
        catch { return -1; }
    }

    public static bool Set(int mode)
    {
        if (mode < 0 || mode > 2) return false;
        try { return PowerSetActiveOverlayScheme(new Guid[] { BestEfficiency, Balanced, BestPerformance }[mode]) == 0; }
        catch { return false; }
    }

    public static int IndexOf(Guid g)
    {
        if (g == BestEfficiency) return 0;
        if (g == Balanced) return 1;
        if (g == BestPerformance) return 2;
        return -1;
    }

    // The Windows mode that matches a Lenovo profile (UI numbering): quiet
    // wants efficiency, the performance ones want performance.
    public static int ForProfile(int uiProfile)
    {
        switch (uiProfile)
        {
            case 0: return 0;
            case 1: return 1;
            case 2: case 3: case 4: return 2;
            default: return -1;
        }
    }

    public static readonly string[] Names = { "Best efficiency", "Balanced", "Best performance" };
}

// Keeps the machine and the screen awake, the way a presentation or a long
// download needs - what PowerToys Awake does. The request belongs to the
// thread that made it, so it is made from the window's thread and lasts until
// it is withdrawn or the program exits.
static class KeepAwake
{
    [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
    const uint ES_CONTINUOUS = 0x80000000, ES_SYSTEM_REQUIRED = 0x1, ES_DISPLAY_REQUIRED = 0x2;

    public static bool On { get; private set; }

    public static bool Set(bool on)
    {
        uint flags = on ? ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED : ES_CONTINUOUS;
        bool ok = SetThreadExecutionState(flags) != 0;
        if (ok) On = on;
        return ok;
    }
}

// Physical disks and their health, from the storage management classes
// Windows itself uses. The reliability counters (temperature, wear, hours)
// need elevation; without it they stay at -1.
static class DiskHealth
{
    public class Disk
    {
        public string Name = "", Id = "";
        public long SizeBytes;
        public string Health = "Unknown";   // Healthy, Warning, Unhealthy
        public int TemperatureC = -1, WearPercent = -1, PowerOnHours = -1;
    }

    public static List<Disk> Read()
    {
        List<Disk> disks = new List<Disk>();
        const string scope = @"root\microsoft\windows\storage";
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(scope, "SELECT * FROM MSFT_PhysicalDisk").Get())
            {
                Disk d = new Disk();
                d.Id = Convert.ToString(o["DeviceId"]);
                d.Name = Convert.ToString(o["FriendlyName"]);
                try { d.SizeBytes = Convert.ToInt64(o["Size"]); } catch { }
                int h = -1;
                try { h = Convert.ToInt32(o["HealthStatus"]); } catch { }
                d.Health = h == 0 ? "Healthy" : h == 1 ? "Warning" : h == 2 ? "Unhealthy" : "Unknown";
                // The storage stack can list one disk twice, with two device
                // ids (measured on the 83M0). Name and size together say it is
                // the same drive.
                if (!disks.Exists(delegate(Disk x) { return x.Id == d.Id || (x.Name == d.Name && x.SizeBytes == d.SizeBytes); }))
                    disks.Add(d);
            }
        }
        catch { }
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(scope, "SELECT * FROM MSFT_StorageReliabilityCounter").Get())
            {
                string id = Convert.ToString(o["DeviceId"]);
                Disk d = disks.Find(delegate(Disk x) { return x.Id == id; });
                if (d == null) continue;
                d.TemperatureC = Int(o["Temperature"]);
                d.WearPercent = Int(o["Wear"]);
                d.PowerOnHours = Int(o["PowerOnHours"]);
            }
        }
        catch { }
        return disks;
    }

    static int Int(object v)
    {
        try { return v == null ? -1 : Convert.ToInt32(v); } catch { return -1; }
    }
}

// What starts with Windows: the Run keys, with the enabled flag Task Manager
// keeps beside them. Disabling here is the same switch as Task Manager's
// Startup tab, and just as reversible - the entry itself is never deleted.
static class StartupApps
{
    public class Entry
    {
        public string Name = "", Command = "";
        public bool Machine;      // HKLM rather than HKCU
        public bool Enabled = true;
    }

    const string RUN = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string APPROVED = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    public static List<Entry> Read()
    {
        List<Entry> list = new List<Entry>();
        foreach (RegistryKey root in new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using (RegistryKey run = root.OpenSubKey(RUN))
                using (RegistryKey approved = root.OpenSubKey(APPROVED))
                {
                    if (run == null) continue;
                    foreach (string name in run.GetValueNames())
                    {
                        Entry e = new Entry();
                        e.Name = name;
                        e.Command = Convert.ToString(run.GetValue(name));
                        e.Machine = root == Registry.LocalMachine;
                        byte[] flag = approved == null ? null : approved.GetValue(name) as byte[];
                        e.Enabled = IsEnabled(flag);
                        list.Add(e);
                    }
                }
            }
            catch { }
        }
        list.Sort(delegate(Entry a, Entry b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
        return list;
    }

    // The first byte of the StartupApproved value: even means enabled (02,
    // 06), odd means disabled (03, 07). No value at all means enabled.
    public static bool IsEnabled(byte[] flag)
    {
        return flag == null || flag.Length == 0 || (flag[0] & 1) == 0;
    }

    // The value Task Manager writes: the state byte, three zero bytes, and
    // the time of the change as a FILETIME.
    public static byte[] Flag(bool enabled, DateTime when)
    {
        byte[] v = new byte[12];
        v[0] = enabled ? (byte)0x02 : (byte)0x03;
        if (!enabled) BitConverter.GetBytes(when.ToFileTimeUtc()).CopyTo(v, 4);
        return v;
    }

    public static bool SetEnabled(Entry e, bool enabled)
    {
        try
        {
            RegistryKey root = e.Machine ? Registry.LocalMachine : Registry.CurrentUser;
            using (RegistryKey approved = root.CreateSubKey(APPROVED))
                approved.SetValue(e.Name, Flag(enabled, DateTime.Now), RegistryValueKind.Binary);
            e.Enabled = enabled;
            return true;
        }
        catch { return false; }
    }
}

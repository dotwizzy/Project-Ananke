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

// Whether something is full screen on the main display: a game, a video, a
// presentation. Two opinions, either is enough:
//   - Windows' own, SHQueryUserNotificationState, the call Windows uses to
//     hold back its notifications: busy (a full-screen app), running
//     Direct3D full screen, or presentation mode;
//   - the foreground window covering its whole monitor, taskbar included,
//     without a title bar and not maximised,
//     for borderless games the first may not count. The desktop and the
//     taskbar cover it too and are not full-screen apps, nor is Ananke.
static class FullScreen
{
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO info);

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }

    const int QUNS_BUSY = 2, QUNS_RUNNING_D3D_FULL_SCREEN = 3, QUNS_PRESENTATION_MODE = 4;
    const uint MONITOR_DEFAULTTONEAREST = 2;
    const int GWL_STYLE = -16, WS_CAPTION = 0x00C00000;

    static readonly string[] SHELL = { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" };

    public static bool Active()
    {
        try
        {
            int state;
            if (SHQueryUserNotificationState(out state) == 0 &&
                (state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE))
                return true;

            IntPtr w = GetForegroundWindow();
            if (w == IntPtr.Zero) return false;
            uint pid;
            GetWindowThreadProcessId(w, out pid);
            if (pid == (uint)System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            System.Text.StringBuilder cls = new System.Text.StringBuilder(64);
            GetClassName(w, cls, cls.Capacity);
            if (Array.IndexOf(SHELL, cls.ToString()) >= 0) return false;
            // A maximised window with a title bar is not full screen, even
            // when an auto-hiding taskbar lets it cover the whole monitor
            // (measured here: VS Code, maximised, read as a game).
            if (IsZoomed(w) || (GetWindowLong(w, GWL_STYLE) & WS_CAPTION) == WS_CAPTION) return false;

            RECT r;
            MONITORINFO m = new MONITORINFO { Size = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (!GetWindowRect(w, out r) || !GetMonitorInfo(MonitorFromWindow(w, MONITOR_DEFAULTTONEAREST), ref m)) return false;
            return r.Left <= m.Monitor.Left && r.Top <= m.Monitor.Top && r.Right >= m.Monitor.Right && r.Bottom >= m.Monitor.Bottom;
        }
        catch { return false; }
    }
}

// Physical disks and their health, from the storage management classes
// Windows itself uses. The reliability counters (temperature, wear, hours)
// need elevation; without it they stay at -1.
static class DiskHealth
{
    public class Disk
    {
        public string Name = "", Id = "", Serial = "";
        public int Number = -1;
        public long SizeBytes;
        public string Health = "Unknown";   // Healthy, Warning, Unhealthy
        public int TemperatureC = -1, WearPercent = -1, PowerOnHours = -1;
        public List<string> Volumes = new List<string>();   // "C: Windows"
        public long FreeBytes = -1;

        // The model as people write it: the firmware string with its
        // underscores gone ("SKHynix_HFS001TEM4X182N" -> "SK hynix
        // HFS001TEM4X182N"). No marketing name is guessed: the drive does not
        // report one.
        public string Model
        {
            get
            {
                string m = (Name ?? "").Replace('_', ' ').Trim();
                if (m.StartsWith("SKHynix", StringComparison.OrdinalIgnoreCase)) m = "SK hynix" + m.Substring(7);
                return m;
            }
        }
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
                d.Serial = Convert.ToString(o["SerialNumber"]).Trim().TrimEnd('.');
                int number;
                if (int.TryParse(d.Id, out number)) d.Number = number;
                try { d.SizeBytes = Convert.ToInt64(o["Size"]); } catch { }
                int h = -1;
                try { h = Convert.ToInt32(o["HealthStatus"]); } catch { }
                d.Health = h == 0 ? "Healthy" : h == 1 ? "Warning" : h == 2 ? "Unhealthy" : "Unknown";
                // One entry per device id. Two drives of the same model and
                // size are two drives: the 83M0 carries a pair of identical
                // SK hynix SSDs, and 3.1.0 wrongly folded them into one.
                if (!disks.Exists(delegate(Disk x) { return x.Id == d.Id; })) disks.Add(d);
            }
        }
        catch { }
        // Which drive letters live on which disk, with their names and free
        // space: what tells two identical drives apart for a person.
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(scope, "SELECT DiskNumber, DriveLetter FROM MSFT_Partition").Get())
            {
                int number = Convert.ToInt32(o["DiskNumber"]);
                char letter = Convert.ToChar(Convert.ToUInt16(o["DriveLetter"]));
                if (letter == '\0' || !char.IsLetter(letter)) continue;
                Disk d = disks.Find(delegate(Disk x) { return x.Number == number; });
                if (d == null) continue;
                string label = "";
                try
                {
                    System.IO.DriveInfo drive = new System.IO.DriveInfo(letter + ":\\");
                    if (drive.IsReady)
                    {
                        label = drive.VolumeLabel;
                        d.FreeBytes = Math.Max(0, d.FreeBytes) + drive.AvailableFreeSpace;
                    }
                }
                catch { }
                d.Volumes.Add(letter + ":" + (label.Length > 0 ? " " + label : ""));
            }
        }
        catch { }
        disks.Sort(delegate(Disk a, Disk b) { return a.Number.CompareTo(b.Number); });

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

// The special keys of Lenovo laptops, as LENOVO_UTILITY_EVENT numbers them
// in PressTypeDataVal. The numbers are Lenovo Legion Toolkit's table
// (GPL-3.0, see CREDITS); Fn+F9 = 1 was seen arriving on the 83M0.
static class LaptopKeys
{
    public const int FN_F9 = 1, FN_LOCK_ON = 2, FN_LOCK_OFF = 3, FN_R = 16, FN_R2 = 0x0041002A;
    // Lenovo Legion Toolkit's SpecialKey table: the camera switch, the
    // Spectrum backlight levels (Fn+Space) and the six lighting slots.
    public const int CAMERA_ON = 12, CAMERA_OFF = 13, SLOT_FIRST = 32, SLOT_LAST = 37;
    // Fn+F11 (two screens), seen on the 83M0; not in Lenovo Legion Toolkit's table.
    public const int SWITCH_DISPLAY = 72;

    public static bool IsBacklight(int key) { return key == 24 || key == 25 || key == 26 || key == 38; }

    public static bool IsLightingSlot(int key) { return key >= SLOT_FIRST && key <= SLOT_LAST; }

    // The key number out of the event's properties as the listener writes
    // them ("... PressTypeDataVal=1 ..."), or -1.
    public static int FromEvent(string detail)
    {
        if (string.IsNullOrEmpty(detail)) return -1;
        const string name = "PressTypeDataVal=";
        int at = detail.IndexOf(name, StringComparison.Ordinal);
        if (at < 0) return -1;
        int start = at + name.Length, end = start;
        while (end < detail.Length && char.IsDigit(detail[end])) end++;
        int value;
        return end > start && int.TryParse(detail.Substring(start, end - start), out value) ? value : -1;
    }

    // When the firmware raised the event ("TIME_CREATED=...", a FILETIME in
    // 100 ns units), or -1. The moment of arrival is no use for telling
    // presses apart: while the screen changes mode the events queue up and
    // come out seconds later, all at once.
    public static long CreatedAt(string detail)
    {
        if (string.IsNullOrEmpty(detail)) return -1;
        const string name = "TIME_CREATED=";
        int at = detail.IndexOf(name, StringComparison.Ordinal);
        if (at < 0) return -1;
        int start = at + name.Length, end = start;
        while (end < detail.Length && char.IsDigit(detail[end])) end++;
        long value;
        return end > start && long.TryParse(detail.Substring(start, end - start), out value) ? value : -1;
    }
}

// One press of Fn+R reaches the program as three events a tenth of a second
// apart (seen on the 83M0), and each one switched the refresh rate: the
// screen went high, low, high, low, flickering three times for one change.
// Events of the same key closer than Window to the previous one are the same
// press.
class KeyDebounce
{
    public const long Window = 8000000;   // 0.8 s in 100 ns units

    int lastKey = -1;
    long lastAt = long.MinValue;

    public bool Accept(int key, long at)
    {
        bool same = key == lastKey && at >= lastAt && at - lastAt < Window;
        lastKey = key;
        lastAt = at;
        return !same;
    }
}

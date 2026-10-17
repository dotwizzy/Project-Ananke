// FnKeys.cs - the laptop's function keys without Lenovo's hotkey service.
//
// Lenovo answers Fn+F4, Fn+F9, Fn+F10 and Fn+Space with a service of its own,
// "Lenovo Fn and function keys" (LenovoFnAndFunctionKeys, which runs
// FnHotkeyUtility.exe). With Vantage not installed it answers Fn+F9 by
// opening the browser on Vantage's download page, and its on-screen pictures
// have no setting to turn them off. Ananke can take its place: the service is
// switched off - and back on, the same way - and the keys come to Ananke.
//
// Where each key comes from on the 83M0:
//   - Fn+F4, Fn+F8, Fn+F10, Fn+Space: the energy driver, \\.\EnergyDrv. A
//     program hands it an event, the driver sets it on a key press, and the
//     key is read back with a second call. The two control codes and the key
//     bits are Lenovo Legion Toolkit's (Drivers.cs, DriverKeyListener.cs).
//   - Fn+F9, Fn+R, Fn lock, camera, backlight: LENOVO_UTILITY_EVENT, already
//     handled in MainWindow.cs.
//
// The microphone is muted the way Lenovo Legion Toolkit does it: every active
// capture device through the Windows audio endpoint, the same switch as the
// one in Windows' sound settings.

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Threading;
using Microsoft.Win32;

static class DriverKeys
{
    public const int FN_F10 = 32, FN_F4 = 256, FN_SPACE = 4096, FN_F8 = 8192;

    const uint IOCTL_KEY_WAIT_HANDLE = 0x831020D8;
    const uint IOCTL_KEY_VALUE = 0x831020CC;

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr handle, uint code, byte[] input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr handle, uint code, ref uint input, int inputSize, out uint output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    static Thread thread;
    static volatile bool stopping;
    static ManualResetEvent wake;

    public static bool Has(int value, int key) { return (value & key) != 0; }

    public static bool Listening { get { return thread != null && thread.IsAlive; } }

    // Starts listening, once. Each key press calls back on a background
    // thread with the driver's bits. False when the driver could not be
    // reached or refused the event.
    public static bool Start(Action<int> pressed)
    {
        if (Listening) return true;
        IntPtr device = CreateFile(@"\\.\EnergyDrv", 0x1 | 0x2, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
        if (device == IntPtr.Zero || device == new IntPtr(-1)) return false;

        ManualResetEvent signal = new ManualResetEvent(false);
        // The driver takes the event's handle in a 16-byte buffer, as
        // Lenovo Legion Toolkit sends it; the rest of the buffer stays zero.
        byte[] buffer = new byte[16];
        BitConverter.GetBytes(signal.SafeWaitHandle.DangerousGetHandle().ToInt64()).CopyTo(buffer, 0);
        int returned;
        if (!DeviceIoControl(device, IOCTL_KEY_WAIT_HANDLE, buffer, buffer.Length, IntPtr.Zero, 0, out returned, IntPtr.Zero))
        {
            CloseHandle(device);
            signal.Close();
            return false;
        }
        uint stale;
        Read(device, out stale);   // whatever was pressed before we listened

        stopping = false;
        wake = new ManualResetEvent(false);
        ManualResetEvent stop = wake;
        thread = new Thread(delegate()
        {
            WaitHandle[] both = { signal, stop };
            try
            {
                while (!stopping)
                {
                    if (WaitHandle.WaitAny(both) != 0 || stopping) break;
                    uint value;
                    bool ok = Read(device, out value);
                    signal.Reset();
                    if (ok && value != 0)
                    {
                        try { pressed((int)value); } catch { }
                    }
                }
            }
            finally
            {
                CloseHandle(device);
                // The driver keeps the handle it was given: the event stays
                // alive with the process rather than be closed under it.
            }
        });
        thread.IsBackground = true;
        thread.Name = "Fn keys";
        thread.Start();
        return true;
    }

    public static void Stop()
    {
        stopping = true;
        if (wake != null) wake.Set();
        thread = null;
    }

    static bool Read(IntPtr device, out uint value)
    {
        uint input = 0;
        int returned;
        return DeviceIoControl(device, IOCTL_KEY_VALUE, ref input, 4, out value, 4, out returned, IntPtr.Zero);
    }
}

// Lenovo's hotkey service, switched off so its keys come to Ananke, and back
// on to give them back. The service's start type is the only record kept:
// there is no setting of ours that could disagree with it.
static class LenovoHotkeys
{
    public const string SERVICE = "LenovoFnAndFunctionKeys";
    static readonly string[] PROCESSES = { "FnHotkeyUtility", "FnHotkeyCapsLKNumLK", "LenovoUtilityService" };
    const string KEY = @"SYSTEM\CurrentControlSet\Services\" + SERVICE;

    // Start values of a Windows service: 2 automatic, 3 manual, 4 disabled.
    public const int AUTOMATIC = 2, DISABLED = 4;

    public static int StartType()
    {
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(KEY))
                if (k != null) return Convert.ToInt32(k.GetValue("Start", -1));
        }
        catch { }
        return -1;
    }

    public static bool Installed() { return StartType() >= 0; }

    // Ananke has the keys when the service is installed and switched off.
    public static bool Replaced() { return IsReplaced(StartType()); }

    public static bool IsReplaced(int startType) { return startType == DISABLED; }

    public static bool Running()
    {
        foreach (string name in PROCESSES)
        {
            Process[] found = Process.GetProcessesByName(name);
            bool any = found.Length > 0;
            foreach (Process p in found) p.Dispose();
            if (any) return true;
        }
        return false;
    }

    // Takes the keys (replace) or hands them back. True when the service
    // ended up as asked.
    public static bool Replace(bool replace)
    {
        if (!Installed()) return false;
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(KEY, true))
                k.SetValue("Start", replace ? DISABLED : AUTOMATIC, RegistryValueKind.DWord);

            using (ServiceController s = new ServiceController(SERVICE))
            {
                if (replace)
                {
                    if (s.Status != ServiceControllerStatus.Stopped)
                    {
                        s.Stop();
                        s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                    }
                }
                else if (s.Status != ServiceControllerStatus.Running)
                {
                    s.Start();
                    s.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                }
            }

            // Its helpers are separate processes and can outlive the service.
            if (replace)
                foreach (string name in PROCESSES)
                    foreach (Process p in Process.GetProcessesByName(name))
                        using (p)
                        {
                            try { p.Kill(); p.WaitForExit(3000); } catch { }
                        }
        }
        catch (Exception e)
        {
            Program.Record(e);
        }
        return replace ? Replaced() && !Running() : !Replaced();
    }
}

// Every active microphone, muted or live together.
static class Microphone
{
    public const int UNKNOWN = -1, LIVE = 0, MUTED = 1;

    // The state of a set of microphones as one switch: muted only when every
    // one of them is, as Lenovo Legion Toolkit counts it - a headset left
    // live next to a muted built-in microphone is not a muted machine.
    public static int Combine(bool[] muted)
    {
        if (muted == null || muted.Length == 0) return UNKNOWN;
        foreach (bool m in muted) if (!m) return LIVE;
        return MUTED;
    }

    public static int State()
    {
        bool[] states = null;
        Each(delegate(IAudioEndpointVolume[] all)
        {
            states = new bool[all.Length];
            for (int i = 0; i < all.Length; i++)
            {
                bool m;
                if (all[i].GetMute(out m) != 0) { states = null; return; }
                states[i] = m;
            }
        });
        return Combine(states);
    }

    public static bool Set(bool mute)
    {
        bool ok = false;
        Each(delegate(IAudioEndpointVolume[] all)
        {
            Guid context = Guid.Empty;
            ok = all.Length > 0;
            foreach (IAudioEndpointVolume v in all)
                if (v.SetMute(mute, ref context) < 0) ok = false;
        });
        return ok && State() == (mute ? MUTED : LIVE);
    }

    const int CAPTURE = 1, ACTIVE = 1, CLSCTX_ALL = 0x17;

    static void Each(Action<IAudioEndpointVolume[]> use)
    {
        IMMDeviceEnumerator enumerator = null;
        IMMDeviceCollection devices = null;
        IAudioEndpointVolume[] volumes = new IAudioEndpointVolume[0];
        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.EnumAudioEndpoints(CAPTURE, ACTIVE, out devices) != 0) return;
            int count;
            if (devices.GetCount(out count) != 0) return;
            volumes = new IAudioEndpointVolume[count];
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            for (int i = 0; i < count; i++)
            {
                IMMDevice device;
                if (devices.Item(i, out device) != 0) return;
                object o;
                int hr = device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o);
                Marshal.ReleaseComObject(device);
                if (hr != 0) return;
                volumes[i] = (IAudioEndpointVolume)o;
            }
            use(volumes);
        }
        catch (Exception e) { Program.Record(e); }
        finally
        {
            foreach (IAudioEndpointVolume v in volumes) if (v != null) Marshal.ReleaseComObject(v);
            if (devices != null) Marshal.ReleaseComObject(devices);
            if (enumerator != null) Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    // The methods in their table order: only the last two are used, the
    // others hold their places.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float level, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}

// Airplane mode through Windows' own radio manager, the object behind the
// switch in the Windows network flyout. It is not in the SDK headers, but it
// has had this shape since Windows 8 and is what the system itself calls;
// on the 83M0 it answers (management enabled, radios on). Every change is
// read back, and where it does not answer the settings page opens instead,
// which is all Lenovo Legion Toolkit does for Fn+F8.
static class Airplane
{
    public const int UNKNOWN = -1, OFF = 0, ON = 1;

    // The radio manager reports whether the radios are on; airplane mode is
    // the other way round.
    public static int FromRadios(int hr, int radiosOn)
    {
        if (hr != 0) return UNKNOWN;
        return radiosOn != 0 ? OFF : ON;
    }

    public static int State()
    {
        IRadioManager m = null;
        try
        {
            m = (IRadioManager)new RadioManagementApi();
            int radios, allowed, reason;
            return FromRadios(m.GetSystemRadioState(out radios, out allowed, out reason), radios);
        }
        catch { return UNKNOWN; }
        finally { if (m != null) Marshal.ReleaseComObject(m); }
    }

    public static bool Set(bool on)
    {
        IRadioManager m = null;
        try
        {
            m = (IRadioManager)new RadioManagementApi();
            if (m.SetSystemRadioState(on ? 0 : 1) != 0) return false;
        }
        catch { return false; }
        finally { if (m != null) Marshal.ReleaseComObject(m); }
        return State() == (on ? ON : OFF);
    }

    public static void OpenSettings()
    {
        try { Process.Start("ms-settings:network-airplanemode"); }
        catch (Exception e) { Program.Record(e); }
    }

    [ComImport, Guid("581333F6-28DB-41BE-BC7A-FF201F12F3F6")]
    class RadioManagementApi { }

    [ComImport, Guid("DB3AFBFB-08E6-46C6-AA70-BF9A34C30AB7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IRadioManager
    {
        [PreserveSig] int IsRadioManagementEnabled(out int enabled);
        [PreserveSig] int GetUIRadioInstances(out IntPtr instances);
        [PreserveSig] int GetSystemRadioState(out int radiosOn, out int changeAllowed, out int reason);
        [PreserveSig] int SetSystemRadioState(int radiosOn);
        [PreserveSig] int Refresh();
        [PreserveSig] int OnHardwareSliderChange(int a, int b);
    }
}

// Fn+F11, the key with two screens: Windows' own "Project" menu, the one
// Win+P opens, for choosing how a second display is used. Lenovo's service
// answered the key that way; the laptop reports it as LENOVO_UTILITY_EVENT
// 72 (seen on the 83M0, not in Lenovo Legion Toolkit's table).
static class DisplaySwitch
{
    [DllImport("user32.dll")]
    static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    const byte VK_LWIN = 0x5B, VK_P = 0x50;
    const uint KEYEVENTF_KEYUP = 0x2;

    public static void Open()
    {
        keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
        keybd_event(VK_P, 0, 0, UIntPtr.Zero);
        keybd_event(VK_P, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        keybd_event(VK_LWIN, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
    }
}

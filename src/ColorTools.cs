// ColorTools.cs - the built-in screen's colour and HDR, without Lenovo's or
// Windows' own apps in between.
//
// Colour: Lenovo measures every OLED panel at the factory and keeps the
// result online, one zip per machine, found by model and serial number. It is
// the request X-Rite Color Assistant makes, documented by the Lenovo Legion
// Toolkit project (issue 1480). Inside are ICC profiles carrying Microsoft's
// MHC2 tag, so Windows applies the correction on the GPU as soon as one is the
// screen's default profile. On the 83M0 (panel EDO 4245) the zip holds sRGB,
// Display P3, DCI-P3, Adobe RGB, Rec. 709, the panel's own gamut (Default)
// and Native, each with a quality report: sRGB measured 0.18 dE2000 on
// average. The zip is fetched once and kept.
//
// Those profiles describe SDR. With HDR on Windows sets them aside and runs
// the advanced colour pipeline. HDR on, HDR off and Auto HDR are switches
// here, and Windows' own HDR Calibration app is one click away.
//
// Ananke writes no HDR profile of its own. On the 83M0 games read 160 nits
// peak and 80 full screen, which looked wrong next to the panel's 1015 and
// 507. It is not: on a screen whose backlight Windows controls, Windows
// reports luminance relative to SDR white at the current brightness, taken
// as 80. 160 and 80 are the panel's own figures, scaled (both ratios are
// 2.0). A profile carrying the panel's values was tried and changed nothing.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

class ColourMode
{
    public string Name = "", File = "", Use = "", Detail = "";
}

class PanelHdr
{
    public bool Screen, Supported, On;
    public int Bits;
    // What the panel's EDID says; -1 unknown.
    public double PanelPeak = -1, PanelFull = -1, PanelBlack = -1;
    public string Panel = "";       // "EDO 4245"
    public string Profile = "";     // an HDR calibration profile in use, "" for none
    public bool AutoHdr;
}

static class PanelColour
{
    // ------------------------------------------------- the built-in screen

    [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    struct PATH
    {
        public LUID SourceAdapter; public uint SourceId, SourceMode, SourceFlags;
        public LUID TargetAdapter; public uint TargetId, TargetMode, Technology, Rotation, Scaling, RateN, RateD, Scan;
        public int Available; public uint TargetFlags, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MODE { public uint Type, Id; public LUID Adapter; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)] public byte[] Data; }

    [StructLayout(LayoutKind.Sequential)]
    struct HEADER { public uint Type, Size; public LUID Adapter; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    struct COLOUR_INFO { public HEADER Header; public uint Value, Encoding, Bits; }

    [StructLayout(LayoutKind.Sequential)]
    struct COLOUR_INFO_2 { public HEADER Header; public uint Value, Encoding, Bits, Mode; }

    [StructLayout(LayoutKind.Sequential)]
    struct SET_STATE { public HEADER Header; public uint Value; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TARGET_NAME
    {
        public HEADER Header; public uint Flags, Technology; public ushort Maker, Product; public uint Connector;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Friendly;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Path;
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint paths, [Out] PATH[] p, ref uint modes, [Out] MODE[] m, IntPtr topology);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOUR_INFO r);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref COLOUR_INFO_2 r);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME r);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(ref SET_STATE r);

    const uint ONLY_ACTIVE = 2;

    // The built-in screen's path. With the lid closed it is not listed, and
    // nothing here has a screen to act on.
    static bool Panel(out PATH found)
    {
        found = new PATH();
        uint np, nm;
        if (GetDisplayConfigBufferSizes(ONLY_ACTIVE, out np, out nm) != 0) return false;
        PATH[] p = new PATH[np];
        MODE[] m = new MODE[nm];
        if (QueryDisplayConfig(ONLY_ACTIVE, ref np, p, ref nm, m, IntPtr.Zero) != 0) return false;
        for (int i = 0; i < np; i++)
        {
            // Internal, LVDS, embedded DisplayPort, embedded UDI.
            uint t = p[i].Technology;
            if (t == 0x80000000 || t == 6 || t == 11 || t == 13) { found = p[i]; return true; }
        }
        return false;
    }

    static HEADER Header(uint type, Type layout, LUID adapter, uint id)
    {
        return new HEADER { Type = type, Size = (uint)Marshal.SizeOf(layout), Adapter = adapter, Id = id };
    }

    // ----------------------------------------------------------------- HDR

    public static PanelHdr ReadHdr()
    {
        PanelHdr h = new PanelHdr { AutoHdr = AutoHdr() };
        PATH p;
        if (!Panel(out p)) return h;
        h.Screen = true;

        // The second form (Windows 11 24H2) tells HDR apart from the SDR
        // colour management that the first one also counts as "advanced".
        COLOUR_INFO_2 c2 = new COLOUR_INFO_2 { Header = Header(15, typeof(COLOUR_INFO_2), p.TargetAdapter, p.TargetId) };
        if (DisplayConfigGetDeviceInfo(ref c2) == 0)
        {
            h.Supported = (c2.Value & 0x10) != 0;
            h.On = c2.Mode == 2;
            h.Bits = (int)c2.Bits;
        }
        else
        {
            COLOUR_INFO c = new COLOUR_INFO { Header = Header(9, typeof(COLOUR_INFO), p.TargetAdapter, p.TargetId) };
            if (DisplayConfigGetDeviceInfo(ref c) == 0)
            {
                h.Supported = (c.Value & 1) != 0;
                h.On = (c.Value & 2) != 0;
                h.Bits = (int)c.Bits;
            }
        }

        EdidFacts e = Edid(p);
        if (e != null)
        {
            h.Panel = e.Name;
            h.PanelPeak = e.Peak; h.PanelFull = e.Full; h.PanelBlack = e.Black;
        }
        h.Profile = DefaultProfile(p, Scope(p), true);
        return h;
    }

    public static bool SetHdr(bool on)
    {
        PATH p;
        if (!Panel(out p)) return false;
        SET_STATE s = new SET_STATE { Header = Header(16, typeof(SET_STATE), p.TargetAdapter, p.TargetId), Value = on ? 1u : 0u };
        if (DisplayConfigSetDeviceInfo(ref s) == 0) return true;
        // Before Windows 11 24H2 HDR was the "advanced colour" switch.
        s.Header.Type = 10;
        return DisplayConfigSetDeviceInfo(ref s) == 0;
    }

    // Auto HDR is a token in the DirectX settings Windows keeps per user:
    // "SwapEffectUpgradeEnable=1;AutoHDREnable=1;". Games read it at start.
    const string GPU_PREFS = @"Software\Microsoft\DirectX\UserGpuPreferences";
    const string GPU_VALUE = "DirectXUserGlobalSettings";

    static bool AutoHdr()
    {
        string s = Registry.GetValue(@"HKEY_CURRENT_USER\" + GPU_PREFS, GPU_VALUE, "") as string ?? "";
        foreach (string part in s.Split(';'))
            if (part.StartsWith("AutoHDREnable=")) return part != "AutoHDREnable=0";
        return false;
    }

    public static bool SetAutoHdr(bool on)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(GPU_PREFS))
            {
                List<string> parts = new List<string>();
                foreach (string part in (k.GetValue(GPU_VALUE) as string ?? "").Split(';'))
                    if (part.Length > 0 && !part.StartsWith("AutoHDREnable=")) parts.Add(part);
                parts.Add("AutoHDREnable=" + (on ? "1" : "0"));
                k.SetValue(GPU_VALUE, string.Join(";", parts.ToArray()) + ";");
            }
            return AutoHdr() == on;
        }
        catch { return false; }
    }

    // ------------------------------------------------------ the panel's EDID

    class EdidFacts
    {
        public string Name = "";
        public double Peak = -1, Full = -1, Black = -1;
    }

    static string edidFor;
    static EdidFacts edidRead;

    // The panel's own numbers. root\wmi hands out the extension blocks the
    // registry copy of the EDID leaves out, where the luminance is: CTA-861
    // HDR static metadata, and DisplayID 2.0 display parameters, which also
    // carry the full-screen figure. It needs the elevation Ananke runs with.
    // The EDID does not change, so it is read once per screen.
    static EdidFacts Edid(PATH p)
    {
        TARGET_NAME t = new TARGET_NAME { Header = Header(2, typeof(TARGET_NAME), p.TargetAdapter, p.TargetId) };
        if (DisplayConfigGetDeviceInfo(ref t) != 0 || string.IsNullOrEmpty(t.Path)) return null;
        // \\?\DISPLAY#EDO4245#5&10d00726&0&UID512#{...} -> DISPLAY\EDO4245\5&10d00726&0&UID512
        string path = t.Path.StartsWith(@"\\?\") ? t.Path.Substring(4) : t.Path;
        int cut = path.LastIndexOf('#');
        string instance = (cut > 0 ? path.Substring(0, cut) : path).Replace('#', '\\');
        if (instance == edidFor) return edidRead;

        List<byte[]> blocks = new List<byte[]>();
        try
        {
            using (ManagementClass c = new ManagementClass(@"root\wmi", "WmiMonitorDescriptorMethods", null))
                foreach (ManagementObject o in c.GetInstances())
                    using (o)
                    {
                        string name = o["InstanceName"] as string ?? "";
                        if (!name.StartsWith(instance, StringComparison.OrdinalIgnoreCase)) continue;
                        for (int b = 0; b < 8; b++)
                        {
                            ManagementBaseObject args = o.GetMethodParameters("WmiGetMonitorRawEEdidV1Block");
                            args["BlockId"] = (byte)b;
                            byte[] data;
                            try { data = o.InvokeMethod("WmiGetMonitorRawEEdidV1Block", args, null)["BlockContent"] as byte[]; }
                            catch { break; }
                            if (data == null || data.Length < 128) break;
                            blocks.Add(data);
                            if (b >= blocks[0][126]) break;
                        }
                        break;
                    }
        }
        catch { }
        edidFor = instance;
        edidRead = blocks.Count > 0 ? ParseEdid(blocks) : null;
        return edidRead;
    }

    static EdidFacts ParseEdid(List<byte[]> blocks)
    {
        byte[] b = blocks[0];
        EdidFacts f = new EdidFacts();
        int maker = (b[8] << 8) | b[9];
        f.Name = string.Format("{0}{1}{2} {3:X4}", (char)('@' + ((maker >> 10) & 31)), (char)('@' + ((maker >> 5) & 31)),
                               (char)('@' + (maker & 31)), b[10] | (b[11] << 8));
        for (int n = 1; n < blocks.Count; n++)
        {
            byte[] x = blocks[n];
            if (x[0] == 0x02) Cta(x, f);
            else if (x[0] == 0x70) DisplayId(x, f);
        }
        return f;
    }

    // CTA-861 HDR static metadata: extended tag 6 with the desired peak, the
    // frame average and the black level as coded values.
    static void Cta(byte[] x, EdidFacts f)
    {
        int end = Math.Min((int)x[2], 127);
        for (int i = 4; i < end; )
        {
            int tag = x[i] >> 5, len = x[i] & 31;
            if (tag == 7 && len >= 4 && x[i + 1] == 6 && f.Full < 0)
            {
                double peak = 50 * Math.Pow(2, x[i + 4] / 32.0);
                f.Peak = peak;
                if (len >= 5) f.Full = 50 * Math.Pow(2, x[i + 5] / 32.0);
                if (len >= 6) f.Black = peak * Math.Pow(x[i + 6] / 255.0, 2) / 100;
            }
            i += len + 1;
        }
    }

    // DisplayID 2.0 display parameters (tag 0x21): luminance as half floats
    // at 21 (full screen), 23 (10% of the screen) and 25 (black).
    static void DisplayId(byte[] x, EdidFacts f)
    {
        int end = Math.Min(5 + x[2], 127);
        for (int i = 5; i + 3 <= end; )
        {
            int tag = x[i], len = x[i + 2];
            if (tag == 0 && len == 0) break;
            if (tag == 0x21 && len >= 27 && i + 3 + 27 <= x.Length)
            {
                int p = i + 3;
                double full = Half(x[p + 21], x[p + 22]), peak = Half(x[p + 23], x[p + 24]), black = Half(x[p + 25], x[p + 26]);
                if (peak > 0) f.Peak = peak;
                if (full > 0) f.Full = full;
                if (black >= 0) f.Black = black;
            }
            i += 3 + len;
        }
    }

    static double Half(byte low, byte high)
    {
        int h = low | (high << 8);
        int exp = (h >> 10) & 31, mant = h & 1023;
        if (exp == 0) return mant / 1024.0 * Math.Pow(2, -14);
        if (exp == 31) return -1;
        return (1 + mant / 1024.0) * Math.Pow(2, exp - 15);
    }

    // ------------------------------------------------- profile associations

    [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern bool InstallColorProfileW(string machine, string path);
    [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern int ColorProfileAddDisplayAssociation(int scope, string profile, LUID adapter, uint source, bool makeDefault, bool advanced);
    [DllImport("mscms.dll", CharSet = CharSet.Unicode)] static extern int ColorProfileRemoveDisplayAssociation(int scope, string profile, LUID adapter, uint source, bool advanced);
    [DllImport("mscms.dll")] static extern int ColorProfileGetDisplayDefault(int scope, LUID adapter, uint source, int type, int subType, out IntPtr profile);
    [DllImport("mscms.dll")] static extern int ColorProfileGetDisplayUserScope(LUID adapter, uint source, out int scope);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    // Per user when "use my settings for this device" is ticked, else the
    // system's; the profiles go where Windows is reading.
    static int Scope(PATH p)
    {
        int s;
        try { return ColorProfileGetDisplayUserScope(p.TargetAdapter, p.SourceId, out s) == 0 ? s : 0; }
        catch { return 0; }
    }

    // The default profile's file name: the SDR list (standard display colour
    // mode, 7) or the advanced colour one HDR uses (8). "" for none.
    static string DefaultProfile(PATH p, int scope, bool advanced)
    {
        IntPtr name;
        try
        {
            if (ColorProfileGetDisplayDefault(scope, p.TargetAdapter, p.SourceId, 0, advanced ? 8 : 7, out name) != 0 || name == IntPtr.Zero)
                return "";
        }
        catch { return ""; }
        try { return Path.GetFileName(Marshal.PtrToStringUni(name) ?? ""); }
        finally { LocalFree(name); }
    }

    static string ColourStore()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"spool\drivers\color");
    }

    // A copy straight into the store replaces a profile written earlier,
    // which InstallColorProfile would keep; then Windows is told anyway.
    static bool Install(string file)
    {
        string target = Path.Combine(ColourStore(), Path.GetFileName(file));
        try { File.Copy(file, target, true); } catch { }
        try { InstallColorProfileW(null, file); } catch { }
        return File.Exists(target);
    }

    // ------------------------------------------------ the factory profiles

    static string Folder()
    {
        string d = Path.Combine(Settings.Folder(), "factory-colour");
        Directory.CreateDirectory(d);
        return d;
    }

    // Lenovo's file names end in these; Native is left out, being the
    // measurement Default is built on rather than a mode to pick.
    static readonly string[][] KNOWN =
    {
        new string[] { "sRGB", "sRGB", "Web, Windows and most games" },
        new string[] { "DisplayP3", "Display P3", "Photos and video from phones and Macs" },
        new string[] { "DCIP3", "DCI-P3", "Films as they were mastered" },
        new string[] { "AdobeRGB", "Adobe RGB", "Photos meant for print" },
        new string[] { "REC709", "Rec. 709", "TV and streaming video" },
        new string[] { "Default", "Vivid", "The panel's full gamut, with white and gamma calibrated" },
    };

    public static List<ColourMode> FactoryModes()
    {
        List<ColourMode> modes = new List<ColourMode>();
        string[] files;
        try { files = Directory.GetFiles(Folder(), "*.icm"); }
        catch { return modes; }
        foreach (string[] k in KNOWN)
            foreach (string f in files)
            {
                if (!f.EndsWith("_" + k[0] + ".icm", StringComparison.OrdinalIgnoreCase)) continue;
                modes.Add(new ColourMode { Name = k[1], File = Path.GetFileName(f), Use = k[2], Detail = Quality(f) });
                break;
            }
        return modes;
    }

    // "Gamma sRGB · ΔE 0.18 average, 0.42 at most", from the report Lenovo's
    // calibration tool wrote next to each profile.
    static string Quality(string profile)
    {
        string report = profile.Substring(0, profile.Length - 4) + "_Quality.txt";
        string gamma = "", mean = "", max = "";
        try
        {
            foreach (string line in File.ReadAllLines(report))
            {
                if (line.StartsWith("Gamma\t")) gamma = line.Substring(6).Trim();
                else if (line.StartsWith("dE2000 mean")) mean = Number(line);
                else if (line.StartsWith("dE2000 max")) max = Number(line);
            }
        }
        catch { }
        List<string> parts = new List<string>();
        if (gamma.Length > 0) parts.Add("Gamma " + gamma);
        if (mean.Length > 0 && max.Length > 0) parts.Add("ΔE " + mean + " average, " + max + " at most");
        else if (max.Length > 0) parts.Add("ΔE " + max + " at most");
        return string.Join(" · ", parts.ToArray());
    }

    static string Number(string line)
    {
        int eq = line.IndexOf('=');
        if (eq < 0) return "";
        string rest = line.Substring(eq + 1).Trim();
        int sp = rest.IndexOf(' ');
        double v;
        if (!double.TryParse(sp > 0 ? rest.Substring(0, sp) : rest, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return "";
        return v.ToString("0.00", CultureInfo.InvariantCulture);
    }

    static string Wmi(string query, string property)
    {
        try
        {
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(query))
                foreach (ManagementObject o in s.Get())
                    using (o) return (Convert.ToString(o[property]) ?? "").Trim();
        }
        catch { }
        return "";
    }

    // Asks Lenovo for this machine's profiles and keeps them. Null when they
    // arrived, else what went wrong. Sends Lenovo the model and serial number
    // and nothing else.
    public static string FetchFactoryProfiles()
    {
        string model = Wmi("SELECT Model FROM Win32_ComputerSystem", "Model");
        string serial = Wmi("SELECT SerialNumber FROM Win32_BIOS", "SerialNumber");
        if (model.Length == 0 || serial.Length == 0) return "Model or serial number not readable";
        try
        {
            // .NET 4.0 does not offer TLS 1.2 unless asked, and Lenovo wants it.
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            using (WebClient w = new WebClient())
            {
                string answer = w.DownloadString("https://supportapi.lenovo.com/ColorCalibration/GetFileBySn?sn=" +
                                                 Uri.EscapeDataString("1S" + model + serial)).Trim();
                // A JSON string: the temporary link to the zip.
                string link = answer.Trim('"').Replace("\\u0026", "&").Replace("\\/", "/");
                if (!link.StartsWith("https://download.lenovo.com/", StringComparison.OrdinalIgnoreCase))
                    return "Lenovo keeps no factory profiles for this machine";
                return Unpack(w.DownloadData(link));
            }
        }
        catch (WebException e) { return "Lenovo did not answer (" + e.Message + ")"; }
        catch (Exception e) { return e.Message; }
    }

    static string Unpack(byte[] zip)
    {
        int profiles = 0;
        using (ZipArchive a = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            foreach (ZipArchiveEntry e in a.Entries)
            {
                // Names only: nothing in the zip gets to pick its own folder.
                string name = Path.GetFileName(e.FullName);
                string ext = Path.GetExtension(name).ToLowerInvariant();
                if (ext != ".icm" && ext != ".txt" && ext != ".xml") continue;
                using (Stream s = e.Open())
                using (FileStream f = File.Create(Path.Combine(Folder(), name)))
                    s.CopyTo(f);
                if (ext == ".icm") profiles++;
            }
        return profiles > 0 ? null : "The download held no colour profiles";
    }

    // The mode in use: an index into modes, modes.Count when no factory
    // profile is (Off), -1 when another profile is, named in other.
    public static int CurrentMode(List<ColourMode> modes, out string other)
    {
        other = "";
        PATH p;
        if (!Panel(out p)) return -1;
        string now = DefaultProfile(p, Scope(p), false);
        for (int i = 0; i < modes.Count; i++)
            if (string.Equals(modes[i].File, now, StringComparison.OrdinalIgnoreCase)) return i;
        if (now.Length == 0 || Factory(now)) return modes.Count;
        // Windows' own sRGB default is no choice anybody made.
        if (now.StartsWith("sRGB Color Space Profile", StringComparison.OrdinalIgnoreCase)) return modes.Count;
        other = Path.GetFileNameWithoutExtension(now);
        return -1;
    }

    static bool Factory(string name) { return name.StartsWith("TPLCD_", StringComparison.OrdinalIgnoreCase); }

    // Makes a factory profile the screen's default, or with null takes the
    // factory profile in use away. Null when done, else the reason.
    public static string ApplyMode(ColourMode m)
    {
        PATH p;
        if (!Panel(out p)) return "The built-in screen is not active";
        int scope = Scope(p), hr;
        if (m == null)
        {
            string now = DefaultProfile(p, scope, false);
            if (now.Length == 0 || !Factory(now)) return null;
            hr = ColorProfileRemoveDisplayAssociation(scope, now, p.TargetAdapter, p.SourceId, false);
            return Checked(hr, DefaultProfile(p, scope, false) != now, "Windows kept the profile");
        }
        if (!Install(Path.Combine(Folder(), m.File))) return "Windows did not take the profile";
        hr = ColorProfileAddDisplayAssociation(scope, m.File, p.TargetAdapter, p.SourceId, true, false);
        return Checked(hr, string.Equals(DefaultProfile(p, scope, false), m.File, StringComparison.OrdinalIgnoreCase),
                       "Windows refused the profile");
    }

    // The association APIs answer success without elevation and change
    // nothing when the system's list is the one in use, so the result is
    // read back rather than trusted.
    static string Checked(int hr, bool took, string failure)
    {
        if (hr != 0) return failure + " (0x" + hr.ToString("X8") + ")";
        return took ? null : failure + ": Ananke needs to run as administrator";
    }

    // Takes the HDR calibration profile in use away, whoever wrote it, so
    // Windows goes back to the panel's own data.
    public static string ResetHdr()
    {
        PATH p;
        if (!Panel(out p)) return "The built-in screen is not active";
        int scope = Scope(p);
        string now = DefaultProfile(p, scope, true);
        if (now.Length == 0) return null;
        int hr = ColorProfileRemoveDisplayAssociation(scope, now, p.TargetAdapter, p.SourceId, true);
        return Checked(hr, DefaultProfile(p, scope, true) != now, "Windows kept the profile");
    }

    // Windows' own HDR Calibration app, for whoever prefers to set the
    // numbers by eye; its profile then shows up here like any other.
    const string HDR_APP = "MicrosoftCorporationII.WindowsHDRCalibration_8wekyb3d8bbwe";

    public static bool OpenCalibration()
    {
        string package = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", HDR_APP);
        try
        {
            if (Directory.Exists(package)) Process.Start("explorer.exe", @"shell:AppsFolder\" + HDR_APP + "!App");
            else Process.Start("ms-windows-store://pdp/?productid=9N7F2SM5D1LR");
            return true;
        }
        catch { return false; }
    }
}

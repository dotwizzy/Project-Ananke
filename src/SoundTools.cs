// SoundTools.cs - the speakers: Equalizer APO's equaliser driven from here,
// and Windows turning everything down during calls.
//
// Windows has no system-wide equaliser of its own. Equalizer APO stays
// installed as the engine and Ananke writes its filters. They go to their own
// file, ananke.txt, which config.txt includes: edits made in Equalizer APO's
// own editor survive, and Ananke never has to understand them. The first time
// config.txt is put aside as config-before-ananke.txt, because the one the
// installer leaves lowers the volume 6 dB for a demo. Equalizer APO rereads
// its files by itself after every change.
//
// The devices it sits on are chosen in its DeviceSelector, the only way it
// offers. Ananke opens it, then reads Equalizer APO's own record of them,
// HKLM\SOFTWARE\EqualizerAPO\Child APOs\{endpoint}. On the 83M0 the speakers
// run Nahimic and a Realtek effect; Equalizer APO wraps them and keeps both.
//
// Their bit depth is not offered: the effects take 16-bit 48 kHz only, and
// Windows refuses 24-bit with ERROR_NO_MATCH although the hardware takes it.

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

class SoundState
{
    public string Device = "", DeviceGuid = "";
    public bool EngineInstalled, EngineOnDevice;
    public string Preset = "Off";
    public double[] Gains = new double[Sound.BANDS.Length];
    public double[] Custom = new double[Sound.BANDS.Length];
    public bool Ducking;           // other sounds lowered during calls
}

static class Sound
{
    public static readonly int[] BANDS = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
    public static readonly string[] PRESETS = { "Off", "Speakers", "Bass", "Voice", "Custom" };
    public const double LIMIT = 12, Q = 1.41;

    // A starting point, not a measurement: no review has published these
    // speakers' response. Below 100 Hz they make distortion rather than bass,
    // so that is cut and the room goes to 125-250 Hz, with some presence on
    // top. Bass pushes the same region harder; Voice clears it for speech.
    static readonly double[][] PRESET_GAINS =
    {
        new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        new double[] { -12, -6, 3, 3, -1, 0, 1, 2, 2, 1 },
        new double[] { -12, -3, 5, 4, 1, 0, 0, 0, 0, 0 },
        new double[] { -12, -6, -3, -1, 0, 2, 3, 2, 0, -1 },
    };

    public static double[] PresetGains(string preset, double[] custom)
    {
        int i = Array.IndexOf(PRESETS, preset);
        if (i < 0 || i >= PRESET_GAINS.Length) return (double[])custom.Clone();
        return (double[])PRESET_GAINS[i].Clone();
    }

    // ------------------------------------------------------------- the curve

    // The ten peaking filters' combined response at f, in dB: the RBJ
    // cookbook's peaking EQ at 48 kHz, the same filter Equalizer APO runs.
    public static double Response(double[] gains, double f)
    {
        double db = 0;
        for (int i = 0; i < BANDS.Length; i++)
        {
            double g = gains[i];
            if (g == 0) continue;
            double a = Math.Pow(10, g / 40), w0 = 2 * Math.PI * BANDS[i] / 48000.0, al = Math.Sin(w0) / (2 * Q), c = Math.Cos(w0);
            double b0 = 1 + al * a, b1 = -2 * c, b2 = 1 - al * a, a0 = 1 + al / a, a1 = -2 * c, a2 = 1 - al / a;
            double w = 2 * Math.PI * f / 48000.0;
            double cr = Math.Cos(w), ci = -Math.Sin(w), c2r = Math.Cos(2 * w), c2i = -Math.Sin(2 * w);
            double nr = b0 + b1 * cr + b2 * c2r, ni = b1 * ci + b2 * c2i;
            double dr = a0 + a1 * cr + a2 * c2r, di = a1 * ci + a2 * c2i;
            db += 10 * Math.Log10((nr * nr + ni * ni) / (dr * dr + di * di));
        }
        return db;
    }

    // How far the volume goes down so the loudest boost cannot clip: the
    // curve's highest point, rounded up to half a dB.
    public static double Headroom(double[] gains)
    {
        double top = 0;
        for (int k = 0; k <= 240; k++) top = Math.Max(top, Response(gains, 20 * Math.Pow(1000, k / 240.0)));
        return Math.Ceiling(top * 2) / 2;
    }

    // -------------------------------------------------------------- reading

    const string EAPO = @"SOFTWARE\EqualizerAPO";

    static string EngineFolder()
    {
        string p = Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + EAPO, "InstallPath", null) as string;
        return !string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "EqualizerAPO.dll")) ? p : null;
    }

    static string ConfigFolder()
    {
        string engine = EngineFolder();
        if (engine == null) return null;
        string p = Registry.GetValue(@"HKEY_LOCAL_MACHINE\" + EAPO, "ConfigPath", null) as string;
        return !string.IsNullOrEmpty(p) && Directory.Exists(p) ? p : Path.Combine(engine, "config");
    }

    // Equalizer APO's own record: a key per device since 1.2, a value per
    // device before.
    static bool EngineOn(string guid)
    {
        if (guid.Length == 0) return false;
        try
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(EAPO + @"\Child APOs"))
            {
                if (k == null) return false;
                using (RegistryKey d = k.OpenSubKey(guid)) if (d != null) return true;
                return k.GetValue(guid) != null;
            }
        }
        catch { return false; }
    }

    public static SoundState Read()
    {
        SoundState s = new SoundState();
        string id = DefaultSpeakers();
        if (id != null)
        {
            s.DeviceGuid = id.Substring(id.LastIndexOf('.') + 1);
            s.Device = DeviceName(s.DeviceGuid);
        }
        s.EngineInstalled = EngineFolder() != null;
        s.EngineOnDevice = s.EngineInstalled && EngineOn(s.DeviceGuid);
        ReadEqualiser(s);
        s.Ducking = Ducking();
        return s;
    }

    // "Speakers · Realtek(R) Audio", in Windows' own language, from the
    // endpoint's properties.
    static string DeviceName(string guid)
    {
        string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render\" + guid + @"\Properties";
        string name = Registry.GetValue(key, "{a45c254e-df1c-4efd-8020-67d146a850e0},2", "") as string ?? "";
        string card = Registry.GetValue(key, "{b3f8fa53-0004-438e-9003-51a46e139bfc},6", "") as string ?? "";
        return name.Length > 0 && card.Length > 0 ? name + " · " + card : name + card;
    }

    static string OurFile(string config) { return Path.Combine(config, "ananke.txt"); }

    // The preset and the bands live in ananke.txt's own comments, so the
    // file is the one place they are kept.
    static void ReadEqualiser(SoundState s)
    {
        string config = ConfigFolder();
        if (config == null || !File.Exists(OurFile(config))) return;
        try
        {
            foreach (string line in File.ReadAllLines(OurFile(config)))
            {
                if (line.StartsWith("# preset=")) s.Preset = line.Substring(9).Trim();
                else if (line.StartsWith("# gains=")) Parse(line.Substring(8), s.Gains);
                else if (line.StartsWith("# custom=")) Parse(line.Substring(9), s.Custom);
            }
        }
        catch { }
        if (Array.IndexOf(PRESETS, s.Preset) < 0) s.Preset = "Custom";
    }

    static void Parse(string text, double[] into)
    {
        string[] parts = text.Split(',');
        for (int i = 0; i < into.Length && i < parts.Length; i++)
        {
            double v;
            if (double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                into[i] = Math.Max(-LIMIT, Math.Min(LIMIT, v));
        }
    }

    // -------------------------------------------------------------- writing

    static string F(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

    static string Join(double[] v)
    {
        string[] s = new string[v.Length];
        for (int i = 0; i < v.Length; i++) s[i] = v[i].ToString("0.#", CultureInfo.InvariantCulture);
        return string.Join(",", s);
    }

    // Null when written, else the reason.
    public static string WriteEqualiser(string preset, double[] gains, double[] custom, string device)
    {
        string config = ConfigFolder();
        if (config == null) return "Equalizer APO is not installed";
        string ours = OurFile(config), main = Path.Combine(config, "config.txt");
        StringBuilder b = new StringBuilder();
        b.AppendLine("# Written by Project Ananke, Colour & sound page. Ananke rewrites this file:");
        b.AppendLine("# change the equaliser there, or add your own lines to config.txt.");
        b.AppendLine("# preset=" + preset);
        b.AppendLine("# gains=" + Join(gains));
        b.AppendLine("# custom=" + Join(custom));
        // Tuned for the speakers, the filters would thin out a microphone or
        // headphones Equalizer APO is also on: they are tied to the speakers'
        // endpoint, and every device is selected again after them.
        if (device.Length > 0) b.AppendLine("Device: " + device);
        double room = Headroom(gains);
        if (room > 0) b.AppendLine("Preamp: " + F(-room) + " dB");
        for (int i = 0; i < BANDS.Length; i++)
            if (gains[i] != 0)
                b.AppendLine("Filter: ON PK Fc " + BANDS[i] + " Hz Gain " + F(gains[i]) + " dB Q " + Q.ToString("0.00", CultureInfo.InvariantCulture));
        if (device.Length > 0) b.AppendLine("Device: all");
        try
        {
            bool first = !File.Exists(ours);
            File.WriteAllText(ours, b.ToString());
            if (first && File.Exists(main))
            {
                File.Copy(main, Path.Combine(config, "config-before-ananke.txt"), true);
                File.WriteAllText(main, "Include: ananke.txt\r\n");
            }
            else if (!Includes(main))
                File.AppendAllText(main, "\r\nInclude: ananke.txt\r\n");
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    static bool Includes(string main)
    {
        if (!File.Exists(main)) return false;
        foreach (string line in File.ReadAllLines(main))
        {
            string t = line.Trim();
            if (t.StartsWith("Include:", StringComparison.OrdinalIgnoreCase) && t.EndsWith("ananke.txt", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------ the engine

    const string ENGINE_VERSION = "1.4.2";
    const string ENGINE_URL = "https://downloads.sourceforge.net/project/equalizerapo/" + ENGINE_VERSION +
                              "/EqualizerAPO-x64-" + ENGINE_VERSION + ".exe";

    // Downloads Equalizer APO's own installer and runs it; returns once it
    // closes, null when it went through. SourceForge sends a browser a page
    // with a countdown, a download tool the file itself.
    public static string InstallEngine()
    {
        string file = Path.Combine(Settings.Folder(), "EqualizerAPO-x64-" + ENGINE_VERSION + ".exe");
        try
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            using (WebClient w = new WebClient())
            {
                w.Headers[HttpRequestHeader.UserAgent] = "Wget/1.21";
                w.DownloadFile(ENGINE_URL, file);
            }
            byte[] head = new byte[2];
            using (FileStream f = File.OpenRead(file)) f.Read(head, 0, 2);
            if (head[0] != 'M' || head[1] != 'Z') return "SourceForge sent a page instead of the installer";
            using (Process p = Process.Start(file)) p.WaitForExit();
            return EngineFolder() != null ? null : "Equalizer APO was not installed";
        }
        catch (Exception e) { return e.Message; }
        finally { try { File.Delete(file); } catch { } }
    }

    // Equalizer APO's device choice; returns once it closes.
    public static string ChooseDevices()
    {
        string engine = EngineFolder();
        if (engine == null) return "Equalizer APO is not installed";
        try
        {
            using (Process p = Process.Start(Path.Combine(engine, "DeviceSelector.exe"))) p.WaitForExit();
            return null;
        }
        catch (Exception e) { return e.Message; }
    }

    // --------------------------------------------------------------- ducking

    const string AUDIO_PREFS = @"Software\Microsoft\Multimedia\Audio";

    // 0 mutes, 1 lowers by 80% (Windows' default, also when missing), 2 by
    // 50%, 3 leaves everything alone.
    static bool Ducking()
    {
        object v = Registry.GetValue(@"HKEY_CURRENT_USER\" + AUDIO_PREFS, "UserDuckingPreference", null);
        return !(v is int) || (int)v != 3;
    }

    public static bool SetDucking(bool on)
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(AUDIO_PREFS))
                k.SetValue("UserDuckingPreference", on ? 1 : 3, RegistryValueKind.DWord);
            return Ducking() == on;
        }
        catch { return false; }
    }

    // ------------------------------------------------------------ speakers

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object item);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    // The default output's endpoint ID, "{0.0.0.00000000}.{guid}".
    static string DefaultSpeakers()
    {
        try
        {
            IMMDeviceEnumerator e = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            IMMDevice d;
            int hr = e.GetDefaultAudioEndpoint(0, 1, out d);   // render, multimedia
            Marshal.ReleaseComObject(e);
            if (hr != 0) return null;
            try
            {
                string id;
                return d.GetId(out id) == 0 ? id : null;
            }
            finally { Marshal.ReleaseComObject(d); }
        }
        catch { return null; }
    }
}
// SpectrumKeyboard.cs - the six presets Fn+Space cycles through.
//
// This file exists because of a wrong turn worth recording.
//
// LENOVO_LIGHTING_DATA says the keyboard has six "state types", and it is
// tempting to read that as the six numbered presets the Lenovo on-screen
// display draws when you press Fn+Space. It is not. Selecting between those
// state types over WMI changes something, but it is not what the key changes,
// and the difference is obvious the moment you look at the keyboard: the
// effects are not the ones that were there.
//
// The real presets live in the keyboard itself. This chassis carries a
// per-key Spectrum keyboard - HID vendor 048D, product C195 - and Fn+Space
// tells that device to switch profile. So this talks to the device.
//
// The conversation is a 960-byte HID feature report, report id 7:
//
//     [0] 7          report id
//     [1] type       0xCA ask which profile, 0xC8 change profile,
//                    0xCD ask brightness, 0xCE set brightness,
//                    0xD1 are you a Spectrum keyboard at all
//     [2] 0xC0       payload size
//     [3] 3          tail
//     [4] payload    the profile number, for the calls that carry one
//
// Reading is write-then-read, and the device answers ONE REQUEST BEHIND: send
// "which profile are you on", read, and what comes back is the answer to
// whatever was asked before it. So every read is checked against its question
// and asked again until the reply matches. Reading once and trusting it is
// how the profile first came out as zero and every profile came back holding
// the previous one's effects.
//
// Writing an effect (0xCB) is the same frame with a description after it: one
// effect, its speed and direction, its colours, and the list of zones it
// covers. The zone list is never invented - the profile is read first and its
// own list handed straight back - so the only bytes that change are the ones
// being asked to change.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class SpectrumKeyboard
{
    const int REPORT_SIZE = 960;
    const byte REPORT_ID = 7;
    const byte TAIL = 3;
    const byte PAYLOAD_SIZE = 0xC0;

    const byte OP_PROFILE_CHANGE = 0xC8;
    const byte OP_PROFILE = 0xCA;
    const byte OP_GET_BRIGHTNESS = 0xCD;
    const byte OP_BRIGHTNESS = 0xCE;
    const byte OP_COMPATIBILITY = 0xD1;
    const byte OP_EFFECT = 0xCC;

    // Vendor 048D covers every Legion keyboard; the product id says which
    // family. Masked with FF00, C100 and C600 and C900 are the three Spectrum
    // variants across the generations - this machine answers C195.
    const ushort VENDOR = 0x048D;
    const ushort PRODUCT_MASK = 0xFF00;
    static readonly ushort[] PRODUCTS = { 0xC100, 0xC600, 0xC900 };

    static IntPtr handle = INVALID_HANDLE;
    static bool searched;
    static readonly object gate = new object();

    // --------------------------------------------------------------- device

    static IntPtr Handle()
    {
        if (handle != INVALID_HANDLE) return handle;
        if (searched) return INVALID_HANDLE;
        searched = true;

        foreach (string path in HidPaths())
        {
            IntPtr h = CreateFile(path, GENERIC_READ | GENERIC_WRITE,
                                  FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero,
                                  OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == INVALID_HANDLE) continue;

            if (Matches(h) && Compatible(h)) { handle = h; return handle; }
            CloseHandle(h);
        }
        return INVALID_HANDLE;
    }

    // The same vendor and product appear several times over - one HID
    // collection per usage, nine of them on this machine - and only one of
    // them takes the 960-byte feature report this protocol needs. The report
    // length is the discriminator: guessing at collection numbers works until
    // a firmware update reorders them.
    static bool Matches(IntPtr h)
    {
        HIDD_ATTRIBUTES attributes = new HIDD_ATTRIBUTES();
        attributes.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
        if (!HidD_GetAttributes(h, ref attributes)) return false;
        if (attributes.VendorID != VENDOR) return false;

        ushort masked = (ushort)(attributes.ProductID & PRODUCT_MASK);
        bool known = false;
        foreach (ushort p in PRODUCTS) if (masked == p) known = true;
        if (!known) return false;

        return FeatureReportLength(h) == REPORT_SIZE;
    }

    // HIDP_CAPS is read out of a raw buffer rather than a declared struct:
    // it carries a seventeen-element reserved array, and marshalling that by
    // value is more ceremony than reading one field is worth. The layout is
    // fixed - Usage, UsagePage, input length, output length, feature length,
    // all sixteen-bit - so the number wanted sits at byte eight.
    static int FeatureReportLength(IntPtr h)
    {
        IntPtr preparsed = IntPtr.Zero;
        IntPtr caps = IntPtr.Zero;
        try
        {
            if (!HidD_GetPreparsedData(h, out preparsed)) return 0;
            caps = Marshal.AllocHGlobal(CAPS_SIZE);
            for (int i = 0; i < CAPS_SIZE; i += 4) Marshal.WriteInt32(caps, i, 0);
            if (HidP_GetCaps(preparsed, caps) != HIDP_STATUS_SUCCESS) return 0;
            return (ushort)Marshal.ReadInt16(caps, 8);
        }
        catch { return 0; }
        finally
        {
            if (caps != IntPtr.Zero) Marshal.FreeHGlobal(caps);
            if (preparsed != IntPtr.Zero) HidD_FreePreparsedData(preparsed);
        }
    }

    // Having found a device of the right shape, ask it whether it really
    // speaks this protocol before trusting anything it says.
    static bool Compatible(IntPtr h)
    {
        try
        {
            if (!SetFeature(h, Frame(OP_COMPATIBILITY, -1))) return false;

            byte[] response = new byte[REPORT_SIZE];
            response[0] = REPORT_ID;
            if (!HidD_GetFeature(h, response, REPORT_SIZE)) return false;

            // The answer echoes the request type back. Anything else is a
            // device that accepted the write and did not understand it.
            return response[1] == OP_COMPATIBILITY;
        }
        catch { return false; }
    }

    public static bool Available()
    {
        lock (gate) { return Handle() != INVALID_HANDLE; }
    }

    // Every candidate the machine offers, what it looks like, and what it
    // says back. A keyboard that is found but silent is the hardest kind of
    // failure to reason about from a summary, so this prints the raw bytes.
    public static List<string> Diagnose()
    {
        List<string> lines = new List<string>();
        foreach (string path in HidPaths())
        {
            IntPtr h = CreateFile(path, GENERIC_READ | GENERIC_WRITE,
                                  FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero,
                                  OPEN_EXISTING, 0, IntPtr.Zero);
            if (h == INVALID_HANDLE) continue;
            try
            {
                HIDD_ATTRIBUTES a = new HIDD_ATTRIBUTES();
                a.Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES));
                if (!HidD_GetAttributes(h, ref a)) continue;
                if (a.VendorID != VENDOR) continue;

                int length = FeatureReportLength(h);
                string line = string.Format("VID_{0:X4} PID_{1:X4}  feature report {2}",
                                            a.VendorID, a.ProductID, length);

                if (length == REPORT_SIZE)
                {
                    line += "\n      compatibility -> " + Probe(h, OP_COMPATIBILITY);
                    line += "\n      profile       -> " + Probe(h, OP_PROFILE);
                    line += "\n      brightness    -> " + Probe(h, OP_GET_BRIGHTNESS);
                }
                lines.Add(line);
            }
            finally { CloseHandle(h); }
        }
        return lines;
    }

    static string Probe(IntPtr h, byte type)
    {
        bool sent = SetFeature(h, Frame(type, -1));
        int sendError = Marshal.GetLastWin32Error();
        byte[] response = new byte[REPORT_SIZE];
        response[0] = REPORT_ID;
        bool got = HidD_GetFeature(h, response, REPORT_SIZE);
        int readError = Marshal.GetLastWin32Error();

        string head = "";
        for (int i = 0; i < 8; i++) head += response[i].ToString("X2") + " ";
        return "set=" + (sent ? "ok" : "fail(" + sendError + ")")
             + " get=" + (got ? "ok" : "fail(" + readError + ")")
             + "  [" + head.Trim() + "]";
    }

    // ------------------------------------------------------------- protocol

    static byte[] Frame(byte type, int payload)
    {
        byte[] buffer = new byte[REPORT_SIZE];
        buffer[0] = REPORT_ID;
        buffer[1] = type;
        buffer[2] = PAYLOAD_SIZE;
        buffer[3] = TAIL;
        if (payload >= 0) buffer[4] = (byte)payload;
        return buffer;
    }

    // What the last call did, for when something answers on a fresh handle
    // and not on a kept one.
    public static string LastNote = "";

    // A kept handle goes stale for reasons that are not worth guessing at -
    // the device is re-enumerated across sleep, and something else may have
    // it open. So a failure drops the handle and asks once more with a fresh
    // one before giving up.
    static int Ask(byte type)
    {
        int value = AskOnce(type);
        if (value >= 0) return value;
        lock (gate) { Forget(); }
        return AskOnce(type);
    }

    static int AskOnce(byte type)
    {
        lock (gate)
        {
            IntPtr h = Handle();
            if (h == INVALID_HANDLE) { LastNote = "no device"; return -1; }
            byte[] response = Exchange(h, type, -1);
            return response == null ? -1 : response[4];
        }
    }

    static bool Tell(byte type, int payload)
    {
        if (TellOnce(type, payload)) return true;
        lock (gate) { Forget(); }
        return TellOnce(type, payload);
    }

    static bool TellOnce(byte type, int payload)
    {
        lock (gate)
        {
            IntPtr h = Handle();
            if (h == INVALID_HANDLE) { LastNote = "no device"; return false; }
            try
            {
                bool ok = SetFeature(h, Frame(type, payload));
                LastNote = ok ? "ok" : "set failed " + Marshal.GetLastWin32Error();
                return ok;
            }
            catch (Exception e) { LastNote = e.Message; return false; }
        }
    }

    // The handle goes stale when the keyboard is re-enumerated - it happens
    // across sleep - so a failure drops it and the next call looks again.
    static void Forget()
    {
        if (handle != INVALID_HANDLE) { try { CloseHandle(handle); } catch { } }
        handle = INVALID_HANDLE;
        searched = false;
    }

    // ------------------------------------------------------------- presets

    // The number on the on-screen display: 1 to 6. Zero means the keyboard
    // did not answer.
    public static int Profile()
    {
        int p = Ask(OP_PROFILE);
        return p < 0 ? 0 : p;
    }

    public static bool SetProfile(int profile)
    {
        if (profile < 1 || profile > 6) return false;
        return Tell(OP_PROFILE_CHANGE, profile);
    }

    public const int PROFILE_COUNT = 6;

    // Brightness as the keyboard itself counts it: TEN steps, 0 to 9.
    //
    // This is why the BIOS backlight switch appeared to do nothing. That
    // interface has its own three-level idea of brightness, it accepts a
    // level and reads it back unchanged, and the keyboard pays it no
    // attention whatsoever - it was sitting at 9 the entire time. The scale
    // that moves the light is this one.
    public const int BRIGHTNESS_MAX = 9;

    public static int Brightness()
    {
        return Ask(OP_GET_BRIGHTNESS);
    }

    public static bool SetBrightness(int level)
    {
        if (level < 0 || level > BRIGHTNESS_MAX) return false;
        return Tell(OP_BRIGHTNESS, level);
    }

    // -------------------------------------------------------------- effects

    // What one profile actually contains.
    //
    // A profile is a list of effects, and each effect owns a set of keys, its
    // own colours, a speed and a direction. That is why the OEM software can
    // do things a four-zone keyboard cannot: several effects at once, each on
    // its own group of keys. Reading it is how you find out whether a profile
    // is still the one Lenovo shipped or something that has been overwritten.
    public class Effect
    {
        public int Number;
        public int Type;
        public int Speed;
        public int ClockwiseDirection;
        public int Direction;
        public int ColorMode;
        public int[] Colors;      // packed 0xRRGGBB
        public int KeyCount;
    }

    static readonly string[] EFFECT_NAMES =
    {
        "?", "Screw rainbow", "Rainbow wave", "Colour change", "Colour pulse",
        "Colour wave", "Smooth", "Rain", "Ripple", "Audio bounce", "Audio ripple",
        "Always on", "Type lighting"
    };

    public static string EffectName(int type)
    {
        if (type >= 0 && type < EFFECT_NAMES.Length) return EFFECT_NAMES[type];
        if (type == EFFECT_OFF) return "Off";
        return "effect " + type;
    }

    // Zero means the effect has no speed at all - a static colour does not
    // travel - and one to three are the three the keyboard offers.
    static readonly string[] SPEED_NAMES = { "-", "slow", "medium", "fast" };
    public static string SpeedName(int speed)
    {
        if (speed >= 0 && speed < SPEED_NAMES.Length) return SPEED_NAMES[speed];
        return speed.ToString();
    }

    public static Effect[] Effects(int profile)
    {
        byte[] response = Raw(OP_EFFECT, profile);
        if (response == null) return new Effect[0];
        return Parse(response);
    }

    // The effect types the keyboard knows, by the numbers it uses.
    public const int EFFECT_OFF = 255;
    public const int EFFECT_SCREW_RAINBOW = 1, EFFECT_RAINBOW_WAVE = 2, EFFECT_COLOUR_CHANGE = 3;
    public const int EFFECT_COLOUR_PULSE = 4, EFFECT_COLOUR_WAVE = 5, EFFECT_SMOOTH = 6;
    public const int EFFECT_RAIN = 7, EFFECT_RIPPLE = 8, EFFECT_AUDIO_BOUNCE = 9;
    public const int EFFECT_AUDIO_RIPPLE = 10, EFFECT_ALWAYS_ON = 11, EFFECT_TYPE_LIGHTING = 12;

    // Colour mode: none, let the keyboard pick, or use the list given.
    public const int COLOUR_NONE = 0, COLOUR_RANDOM = 1, COLOUR_LIST = 2;
    // Direction, for the effects that travel.
    public const int DIR_NONE = 0, DIR_BOTTOM_TO_TOP = 1, DIR_TOP_TO_BOTTOM = 2;
    public const int DIR_RIGHT_TO_LEFT = 3, DIR_LEFT_TO_RIGHT = 4;

    const byte OP_EFFECT_CHANGE = 0xCB;

    // Write an effect into one of the six profiles.
    //
    // The key list is not invented: the profile is read first and its own
    // zone list is reused, so whatever the keyboard thinks it has - 24 zones
    // here - is exactly what comes back to it. The only bytes that change are
    // the ones being asked to change.
    //
    // The size byte is the one thing this cannot simply copy. The Lenovo
    // tooling writes the total length; the device reports back four less than
    // that, which is the header it does not count. Rather than pick a side,
    // the write is tried one way, read back, and tried the other way if the
    // keyboard did not take it. Two attempts cost nothing and guessing wrong
    // silently costs an evening.
    public static bool SetEffect(int profile, int effectType, int speed,
                                 int direction, int colourMode, int[] colours)
    {
        if (profile < 1 || profile > PROFILE_COUNT) return false;

        ushort[] keys = Zones(profile);
        if (keys == null || keys.Length == 0) return false;

        for (int attempt = 0; attempt < 2; attempt++)
        {
            byte[] frame = BuildEffect(profile, effectType, speed, direction,
                                       colourMode, colours, keys, attempt == 0);
            lock (gate)
            {
                IntPtr h = Handle();
                if (h == INVALID_HANDLE) return false;
                if (!SetFeature(h, frame)) { LastNote = "set failed"; continue; }
            }

            // Ask the keyboard what it now holds. This is the whole point:
            // the device accepts writes it does not act on, and the only
            // honest confirmation is reading the profile back.
            System.Threading.Thread.Sleep(150);
            Effect[] now = Effects(profile);
            if (now.Length > 0 && now[0].Type == effectType)
            {
                LastNote = "ok";
                return true;
            }
        }

        LastNote = "the keyboard did not take the effect";
        return false;
    }

    // The zone list a profile already holds, which is the list to give back:
    // the keys of every effect in it, read the way Parse reads them. A
    // profile can hold several effects, each on its own keys, and writing
    // one effect with only the first one's keys would leave the rest dark.
    public static ushort[] Zones(int profile)
    {
        byte[] b = Raw(OP_EFFECT, profile);
        if (b == null) return null;
        List<ushort> keys = new List<ushort>();
        try
        {
            int i = 7, lastNumber = 1;
            while (i < b.Length - 2)
            {
                int number = b[i++];
                if (number < lastNumber) break;
                lastNumber = number;
                i += 13;                // the effect header
                int colours = b[i++];
                if (colours > 64) break;
                i += colours * 3;
                int count = b[i++];
                if (count < 1 || count > 200 || i + count * 2 > b.Length || keys.Count + count > 250) break;
                for (int k = 0; k < count; k++, i += 2)
                {
                    ushort key = (ushort)(b[i] | (b[i + 1] << 8));
                    if (!keys.Contains(key)) keys.Add(key);
                }
            }
        }
        catch { }
        return keys.Count > 0 ? keys.ToArray() : null;
    }

    static byte[] BuildEffect(int profile, int effectType, int speed, int direction,
                              int colourMode, int[] colours, ushort[] keys, bool countHeader)
    {
        byte[] b = new byte[REPORT_SIZE];
        int i = 0;
        b[i++] = REPORT_ID;
        b[i++] = OP_EFFECT_CHANGE;
        int sizeAt = i; b[i++] = 0;      // filled in at the end
        b[i++] = TAIL;

        b[i++] = (byte)profile;
        b[i++] = 1;
        b[i++] = 1;

        b[i++] = 1;                      // effect number

        // The odd bytes between the fields are not padding - they are field
        // markers, counting 1 to 6 - and the keyboard expects them.
        b[i++] = 6; b[i++] = 1;
        b[i++] = (byte)effectType;
        b[i++] = 2;
        b[i++] = (byte)speed;
        b[i++] = 3;
        b[i++] = 0;                      // clockwise direction, unused here
        b[i++] = 4;
        b[i++] = (byte)direction;
        b[i++] = 5;
        b[i++] = (byte)colourMode;
        b[i++] = 6;
        b[i++] = 0;

        int colourCount = colours == null ? 0 : colours.Length;
        b[i++] = (byte)colourCount;
        for (int c = 0; c < colourCount; c++)
        {
            b[i++] = (byte)((colours[c] >> 16) & 0xFF);
            b[i++] = (byte)((colours[c] >> 8) & 0xFF);
            b[i++] = (byte)(colours[c] & 0xFF);
        }

        b[i++] = (byte)keys.Length;
        for (int k = 0; k < keys.Length; k++)
        {
            b[i++] = (byte)(keys[k] & 0xFF);
            b[i++] = (byte)(keys[k] >> 8);
        }

        b[sizeAt] = (byte)((countHeader ? i : i - 4) % 255);
        return b;
    }

    // The first bytes of a profile's description, as they arrive. Reading a
    // structure out of an undocumented blob is guesswork until you have
    // looked at the blob, and two profiles that parse identically are either
    // identical or misread.
    public static string RawEffects(int profile, int count)
    {
        byte[] response = Raw(OP_EFFECT, profile);
        if (response == null) return "no answer";
        string s = "";
        for (int i = 0; i < count && i < response.Length; i++)
        {
            s += response[i].ToString("X2") + " ";
            if ((i + 1) % 16 == 0) s += "\n           ";
        }
        return s.Trim();
    }



    // Same drop-and-retry the simple reads get, and for the same measured
    // reason: the first exchange on a freshly opened handle comes back with
    // ERROR_INVALID_HANDLE often enough to matter. Ask had the retry and
    // worked; this did not and returned nothing, which is why the six
    // profiles read as empty in a fresh process while the profile number read
    // fine two lines earlier.
    static byte[] Raw(byte type, int payload)
    {
        byte[] answer = RawOnce(type, payload);
        if (answer != null) return answer;
        lock (gate) { Forget(); }
        return RawOnce(type, payload);
    }

    static byte[] RawOnce(byte type, int payload)
    {
        lock (gate)
        {
            IntPtr h = Handle();
            if (h == INVALID_HANDLE) { LastNote = "no device"; return null; }
            return Exchange(h, type, payload);
        }
    }

    // Ask, then keep listening until the answer is to the question.
    //
    // This device answers one request behind. Send "which profile are you
    // on", read, and what comes back is the reply to whatever was asked
    // before it - the compatibility probe, or the last effect query. Reading
    // once and trusting it is how the profile came out as 0 and every profile
    // came back holding the previous one's effects.
    //
    // So the reply is checked against the question: the type must match, and
    // for a request that names a profile, so must the profile. A few extra
    // reads cost microseconds and turn a plausible wrong answer into a right
    // one.
    static byte[] Exchange(IntPtr h, byte type, int payload)
    {
        try
        {
            if (!SetFeature(h, Frame(type, payload)))
            { LastNote = "set failed " + Marshal.GetLastWin32Error(); return null; }

            for (int attempt = 0; attempt < 6; attempt++)
            {
                byte[] response = new byte[REPORT_SIZE];
                response[0] = REPORT_ID;
                if (!HidD_GetFeature(h, response, REPORT_SIZE))
                { LastNote = "get failed " + Marshal.GetLastWin32Error(); return null; }

                bool right = response[1] == type;
                // Byte 4 of an effect description is the profile it describes.
                if (right && type == OP_EFFECT && payload >= 0 && response[4] != payload)
                    right = false;

                if (right) { LastNote = "ok"; return response; }

                // Not ours yet: ask again and read again.
                SetFeature(h, Frame(type, payload));
            }

            LastNote = "the keyboard kept answering something else";
            return null;
        }
        catch (Exception e) { Forget(); LastNote = e.Message; return null; }
    }

    // The layout, byte by byte, because there is no document for it:
    //
    //   0 report id, 1 type, 2 size, 3 tail
    //   4 profile, 5 and 6 unknown
    //   then, for each effect:
    //     effect number, two unknown, effect type, unknown, speed, unknown,
    //     clockwise direction, unknown, direction, unknown, colour mode,
    //     two unknown, colour count, then three bytes per colour,
    //     key count, then two bytes per key
    //
    // The list ends when the effect number stops rising, which is how the
    // firmware marks the end rather than with a count.
    static Effect[] Parse(byte[] b)
    {
        List<Effect> effects = new List<Effect>();
        try
        {
            int i = 7;
            int lastNumber = 1;
            while (i < b.Length - 2)
            {
                int number = b[i++];
                if (number < lastNumber) break;
                lastNumber = number;

                i += 2;
                Effect e = new Effect();
                e.Number = number;
                e.Type = b[i++]; i++;
                e.Speed = b[i++]; i++;
                e.ClockwiseDirection = b[i++]; i++;
                e.Direction = b[i++]; i++;
                e.ColorMode = b[i++]; i += 2;

                int colours = b[i++];
                if (colours > 64 || i + colours * 3 > b.Length) break;
                e.Colors = new int[colours];
                for (int c = 0; c < colours; c++)
                {
                    e.Colors[c] = (b[i] << 16) | (b[i + 1] << 8) | b[i + 2];
                    i += 3;
                }

                int keys = b[i++];
                if (i + keys * 2 > b.Length) break;
                e.KeyCount = keys;
                i += keys * 2;

                effects.Add(e);
                if (effects.Count > 32) break;
            }
        }
        catch { }
        return effects.ToArray();
    }

    // ----------------------------------------------------------- HID plumbing

    static IEnumerable<string> HidPaths()
    {
        List<string> paths = new List<string>();
        Guid hid;
        HidD_GetHidGuid(out hid);

        IntPtr set = SetupDiGetClassDevs(ref hid, IntPtr.Zero, IntPtr.Zero,
                                         DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == INVALID_HANDLE) return paths;

        try
        {
            uint index = 0;
            while (true)
            {
                SP_DEVICE_INTERFACE_DATA data = new SP_DEVICE_INTERFACE_DATA();
                data.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hid, index, ref data))
                    break;
                index++;

                int required = 0;
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, ref required, IntPtr.Zero);
                if (required <= 0) continue;

                IntPtr detail = Marshal.AllocHGlobal(required);
                try
                {
                    // cbSize is the size of the FIXED part of the structure,
                    // not of the buffer, and it is different between 32 and 64
                    // bit. Getting it wrong returns nothing at all, quietly.
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 4 + Marshal.SystemDefaultCharSize);
                    if (!SetupDiGetDeviceInterfaceDetail(set, ref data, detail, required,
                                                         ref required, IntPtr.Zero))
                        continue;
                    string path = Marshal.PtrToStringAuto(new IntPtr(detail.ToInt64() + 4));
                    if (!string.IsNullOrEmpty(path)) paths.Add(path);
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }

        return paths;
    }

    static bool SetFeature(IntPtr h, byte[] buffer)
    {
        return HidD_SetFeature(h, buffer, buffer.Length);
    }

    const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000;
    const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2;
    const uint OPEN_EXISTING = 3;
    const uint DIGCF_PRESENT = 0x02, DIGCF_DEVICEINTERFACE = 0x10;
    static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

    [StructLayout(LayoutKind.Sequential)]
    struct HIDD_ATTRIBUTES
    {
        public int Size;
        public ushort VendorID, ProductID, VersionNumber;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    // Comfortably larger than HIDP_CAPS, which is 68 bytes.
    const int CAPS_SIZE = 128;
    const int HIDP_STATUS_SUCCESS = 0x00110000;

    [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr preparsed);
    [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr preparsed);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr preparsed, IntPtr caps);

    [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] static extern bool HidD_GetAttributes(IntPtr h, ref HIDD_ATTRIBUTES attributes);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_SetFeature(IntPtr h, byte[] buffer, int length);
    [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(IntPtr h, byte[] buffer, int length);

    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid,
                                                   uint index, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", CharSet = CharSet.Auto)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data,
                                                       IntPtr detail, int size, ref int required,
                                                       IntPtr info);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security,
                                    uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
}

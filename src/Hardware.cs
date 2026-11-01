// Hardware.cs - hardware layer of Project Ananke, Legion edition.
//
// The OMEN edition of this file spoke to hpqBIntM, HP's BIOS WMI interface,
// with hand-assembled 128-byte packets. Lenovo publishes the same kind of
// firmware channel under root\WMI, but as named classes with named methods,
// so the packet building disappears and the opcodes become method names.
//
// What replaces what:
//   fan speeds, temperatures    -> LENOVO_OTHER_METHOD.GetFeatureValue
//   performance profile         -> LENOVO_GAMEZONE_DATA.Get/SetSmartFanMode
//   power budget (cTGP, PPAB)   -> GetFeatureValue, per profile
//   custom fan curve            -> LENOVO_FAN_METHOD.Fan_Set_Table
//   keyboard backlight          -> LENOVO_LIGHTING_METHOD
//   graphics mode               -> LENOVO_GAMEZONE_DATA.Get/SetIGPUModeStatus
//   Windows key lock            -> LENOVO_GAMEZONE_DATA.Get/SetWinKeyStatus
//   discrete GPU readings       -> nvml.dll, unchanged
//   load, clock, RAM, disk      -> Win32, unchanged
//
// Two things this machine does that the OMEN could not, and they are the
// reason this port is worth doing rather than a reskin:
//
//   - A custom fan curve goes through the BIOS. On the OMEN that needed a
//     kernel driver and the project refused to ship one. Here it is a
//     supported firmware call, so the line stays uncrossed and the feature
//     arrives anyway.
//   - The Windows key lock has a setter. On the OMEN it could only be
//     watched, because the embedded controller owned it.
//
// Two things are worse, and are treated as such rather than papered over:
//
//   - GetCPUTemp and GetGPUTemp exist on LENOVO_GAMEZONE_DATA, return
//     success, and answer zero. Measured on this machine, BIOS RGCN35WW.
//     The working path is GetFeatureValue, and that is the only one used.
//   - LENOVO_PANEL_METHOD has no instance here, so the panel controls the
//     class advertises are not reachable at all.
//
// Everything below runs elevated: like hpqBIntM, these classes report zero
// instances to a normal user and every reading would silently be empty.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;

// The Lenovo BIOS WMI channel.
//
// One instance per class, fetched once and kept: enumerating root\WMI costs
// milliseconds and the periodic reading loop would pay it several times a
// second. One lock guards the whole channel, because a click can land while
// the background loop is already mid-call and the instances are shared.
static class Firmware
{
    const string SCOPE = @"root\WMI";

    const string GAMEZONE = "LENOVO_GAMEZONE_DATA";
    const string OTHER    = "LENOVO_OTHER_METHOD";
    const string FAN      = "LENOVO_FAN_METHOD";
    const string LIGHTING = "LENOVO_LIGHTING_METHOD";

    // Feature identifiers, as the firmware numbers them. The low byte pair
    // selects which profile the value belongs to: 0x01 quiet, 0x02 balanced,
    // 0x03 performance, 0xFF the custom one. Readings that are the same in
    // every profile - temperatures, fan speeds - use 0x00.
    public const uint ID_CPU_TEMPERATURE = 0x05040000;
    public const uint ID_GPU_TEMPERATURE = 0x05050000;
    public const uint ID_PCH_TEMPERATURE = 0x05010000;
    public const uint ID_CPU_FAN_SPEED   = 0x04030001;
    public const uint ID_GPU_FAN_SPEED   = 0x04030002;
    public const uint ID_FAN_FULL_SPEED  = 0x04020000;
    public const uint ID_IGPU_MODE       = 0x00010000;
    public const uint ID_SUPPORTED_MODES = 0x00070000;
    public const uint ID_OVERDRIVE       = 0x001A0000;

    // Per-profile budgets. Base value, to be combined with the profile byte.
    public const uint BASE_CPU_SHORT_TERM   = 0x01010000;
    public const uint BASE_CPU_LONG_TERM    = 0x01020000;
    public const uint BASE_CPU_PEAK         = 0x01030000;
    public const uint BASE_CPU_TEMP_LIMIT   = 0x01040000;
    public const uint BASE_APU_SPPT         = 0x01050000;
    public const uint BASE_CPU_CROSSLOADING = 0x01060000;
    public const uint BASE_GPU_PPAB         = 0x02010000;
    public const uint BASE_GPU_CTGP         = 0x02020000;
    public const uint BASE_GPU_TEMP_LIMIT   = 0x02030000;
    public const uint BASE_GPU_DYNAMIC_BOOST = 0x020B0000;

    // Profile numbering, as the firmware wants it on the wire. The UI counts
    // from zero; this channel counts from one, and the two must not be
    // confused - asking for "0" here means nothing at all.
    public const int WIRE_QUIET       = 1;
    public const int WIRE_BALANCED    = 2;
    public const int WIRE_PERFORMANCE = 3;
    public const int WIRE_EXTREME     = 224;
    public const int WIRE_CUSTOM      = 255;

    static readonly object gate = new object();
    static readonly Dictionary<string, ManagementObject> instances =
        new Dictionary<string, ManagementObject>();

    static ManagementObject Instance(string className)
    {
        ManagementObject found;
        if (instances.TryGetValue(className, out found) && found != null) return found;
        try
        {
            found = new ManagementObjectSearcher(SCOPE, "SELECT * FROM " + className)
                    .Get().Cast<ManagementObject>().FirstOrDefault();
        }
        catch { found = null; }
        instances[className] = found;
        return found;
    }

    // Every call goes through here, and every failure ends up as null rather
    // than an exception crossing into the drawing code. A firmware that
    // refuses one opcode is normal; a window that dies because of it is not.
    static ManagementBaseObject Call(string className, string method,
                                     Dictionary<string, object> arguments)
    {
        bool ok;
        return Call(className, method, arguments, out ok);
    }

    // Some of these methods hand back nothing at all - Fan_Set_Table is one -
    // and for those a null result means "no output to give", not "it failed".
    // Reading success off the returned object was wrong: a write that had
    // plainly landed reported itself as refused. `ok` is the honest answer:
    // false only when the call actually threw.
    static ManagementBaseObject Call(string className, string method,
                                     Dictionary<string, object> arguments, out bool ok)
    {
        lock (gate)
        {
            try
            {
                ManagementObject instance = Instance(className);
                if (instance == null) { ok = false; return null; }

                ManagementBaseObject parameters = null;
                if (arguments != null && arguments.Count > 0)
                {
                    parameters = instance.GetMethodParameters(method);
                    foreach (KeyValuePair<string, object> a in arguments)
                        parameters[a.Key] = a.Value;
                }
                ManagementBaseObject result = instance.InvokeMethod(method, parameters, null);
                ok = true;
                return result;
            }
            catch
            {
                // The instance may have gone stale - it does across sleep -
                // so drop it and let the next call fetch a fresh one.
                instances[className] = null;
                ok = false;
                return null;
            }
        }
    }

    static int Int(ManagementBaseObject result, string property, int fallback)
    {
        if (result == null) return fallback;
        try
        {
            object v = result[property];
            if (v == null) return fallback;
            return Convert.ToInt32(v);
        }
        catch { return fallback; }
    }

    // ------------------------------------------------------------ readings

    public static int FeatureValue(uint id)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["IDs"] = id;
        return Int(Call(OTHER, "GetFeatureValue", args), "Value", -1);
    }

    public static bool SetFeatureValue(uint id, int value)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["IDs"] = id;
        args["value"] = value;
        return Call(OTHER, "SetFeatureValue", args) != null;
    }

    // The identifier for one budget in one profile. Pass WIRE_CUSTOM to
    // reach the values the custom profile is actually running.
    public static uint IdFor(uint baseId, int wireProfile)
    {
        return baseId | (uint)((wireProfile & 0xFF) << 8);
    }

    // Celsius. CPU, GPU, and the board sensor the GPU fan follows.
    //
    // GetCPUTemp and GetGPUTemp on LENOVO_GAMEZONE_DATA are the documented
    // way to ask, and on this machine they return zero with a success code.
    // Deliberately not used: a reading that is always zero is worse than no
    // reading, because it looks like a cold machine.
    public static double[] Temperatures()
    {
        return new double[]
        {
            FeatureValue(ID_CPU_TEMPERATURE),
            FeatureValue(ID_GPU_TEMPERATURE),
            FeatureValue(ID_PCH_TEMPERATURE)
        };
    }

    // RPM, both fans. Idle is 1800 on this chassis and the ceiling is 4600;
    // a zero here means the call failed, not that the fans stopped.
    public static int[] FanSpeeds()
    {
        int cpu = FeatureValue(ID_CPU_FAN_SPEED);
        int gpu = FeatureValue(ID_GPU_FAN_SPEED);
        if (cpu < 0 && gpu < 0) return null;
        return new int[] { Math.Max(0, cpu), Math.Max(0, gpu) };
    }

    public static bool FanFullSpeed()
    {
        return FeatureValue(ID_FAN_FULL_SPEED) > 0;
    }

    public static void FanFullSpeed(bool on)
    {
        SetFeatureValue(ID_FAN_FULL_SPEED, on ? 1 : 0);
    }

    // One budget of the custom profile, and only one the firmware lists.
    //
    // The value is checked against the capability table before it goes out:
    // a range with its step, or one of the discrete choices. An identifier
    // the table does not know is refused outright - writing to an address
    // nobody has measured is how firmware ends up in a state no menu undoes.
    //
    // A true here means the call went through, not that the machine now runs
    // at that figure: GetFeatureValue answers zero for these identifiers, so
    // there is no honest read-back.
    public static bool SetCustomBudget(uint baseId, int value)
    {
        uint id = IdFor(baseId, WIRE_CUSTOM);
        if (!Capabilities.Known(id)) return false;
        if (!Capabilities.Accepts(Capabilities.Get(id), value)) return false;
        return SetFeatureValue(id, value);
    }

    // The fan cleaning cycle. Its timing lives in DustCycle, where it can be
    // tested without a fan; here it is only wired to the real switch.
    public static readonly DustCycle Dust = new DustCycle(
        delegate(bool on) { FanFullSpeed(on); },
        delegate { return DateTime.UtcNow; });

    // --------------------------------------------------------- performance

    // The profile the firmware is in, on the wire. Callers wanting the UI
    // numbering should use Profile() instead.
    public static int WireProfile()
    {
        return Int(Call(GAMEZONE, "GetSmartFanMode", null), "Data", -1);
    }

    // The five profiles, in the order the interface shows them, with the
    // value each one takes on the wire. Everything else indexes into this:
    // there is one list, and no second place for the order to drift.
    public static readonly int[] WIRE_PROFILES =
    { WIRE_QUIET, WIRE_BALANCED, WIRE_PERFORMANCE, WIRE_EXTREME, WIRE_CUSTOM };

    // Which bit of SupportedPowerModes stands for each profile. These are not
    // consecutive: quiet, balanced, performance and extreme are bits 0 to 3,
    // and the custom profile is bit SIXTEEN. Reading bit 3 as "custom" is an
    // easy mistake and a quiet one - the machine then looks as though it has
    // no custom profile while it happily has both that and extreme.
    static readonly int[] PROFILE_BITS = { 0, 1, 2, 3, 16 };

    public const int UI_QUIET = 0, UI_BALANCED = 1, UI_PERFORMANCE = 2,
                     UI_EXTREME = 3, UI_CUSTOM = 4;

    // 0 quiet, 1 balanced, 2 performance, 3 extreme, 4 custom, -1 unknown.
    public static int Profile()
    {
        return ProfileFromWire(WireProfile());
    }

    public static int ProfileFromWire(int wire)
    {
        for (int i = 0; i < WIRE_PROFILES.Length; i++)
            if (WIRE_PROFILES[i] == wire) return i;
        return -1;
    }

    public static int WireFor(int uiProfile)
    {
        if (uiProfile < 0 || uiProfile >= WIRE_PROFILES.Length) return -1;
        return WIRE_PROFILES[uiProfile];
    }

    // A second, independent witness to which profile the machine is in.
    // GetSmartFanMode is what was asked for; GetThermalMode is what the
    // thermal side of the firmware thinks it is running. When a profile
    // change does not really take, these two are where it shows.
    public static int ThermalMode()
    {
        return Int(Call(GAMEZONE, "GetThermalMode", null), "Data", -1);
    }

    public static void SetWireProfile(int wireProfile)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Data"] = wireProfile;
        Call(GAMEZONE, "SetSmartFanMode", args);
    }

    public static void SetProfile(int uiProfile)
    {
        int wire = WireFor(uiProfile);
        if (wire < 0) return;
        SetWireProfile(wire);
    }

    // Which profiles the firmware admits to, as a bit set.
    public static int SupportedProfiles()
    {
        return FeatureValue(ID_SUPPORTED_MODES);
    }

    public static bool SupportsProfile(int uiProfile)
    {
        if (uiProfile < 0 || uiProfile >= PROFILE_BITS.Length) return false;
        int mask = SupportedProfiles();
        if (mask <= 0) return uiProfile <= UI_PERFORMANCE;   // assume the three basics
        return (mask & (1 << PROFILE_BITS[uiProfile])) != 0;
    }

    public static bool SupportsCustomProfile()
    {
        return SupportsProfile(UI_CUSTOM);
    }

    // Performance, Extreme and Custom are refused on battery by the firmware
    // on most of this family, and asking anyway leaves the interface showing
    // a profile the machine is not in. Better to know first.
    public static bool NeedsMains(int uiProfile)
    {
        return uiProfile >= UI_PERFORMANCE;
    }

    public static bool OnMains()
    {
        double[] battery = Sys.Battery();
        return battery != null && battery[1] == 1;
    }

    // One budget figure, for one profile.
    //
    // GetFeatureValue is the obvious way to ask and it is the wrong one:
    // measured here, it answers zero with a success code for every power
    // limit in every profile, including the custom one. What it is for is
    // the live readings above - temperatures, fan speeds - not the limits.
    //
    // The limits live in LENOVO_CAPABILITY_DATA_01, one row per identifier,
    // where the profile byte selects the row and DefaultValue carries the
    // watts. So the budget is read from the capability table, and only a
    // running custom profile is asked directly, because that is the one case
    // where the value can have moved since the table was written.
    public static int Budget(uint baseId, int wireProfile)
    {
        if (wireProfile == WIRE_CUSTOM)
        {
            int live = FeatureValue(IdFor(baseId, WIRE_CUSTOM));
            if (live > 0) return live;
        }
        return Capabilities.DefaultValue(IdFor(baseId, wireProfile));
    }

    // Watts the discrete GPU is allowed on top of its base: the configurable
    // TGP, the boost above it, and the share handed back to the CPU. The
    // OMEN edition read the same three numbers out of a four-byte struct;
    // here each one is its own identifier, and each one is per profile.
    public static int[] GpuPowerBudget()
    {
        int wire = WireProfile();
        if (wire < 0) return null;
        return new int[]
        {
            Budget(BASE_GPU_CTGP, wire),
            Budget(BASE_GPU_PPAB, wire),
            Budget(BASE_GPU_DYNAMIC_BOOST, wire)
        };
    }

    // The CPU side of the same picture: sustained, short-term and peak
    // watts, plus the temperature ceiling.
    public static int[] CpuPowerBudget()
    {
        int wire = WireProfile();
        if (wire < 0) return null;
        return new int[]
        {
            Budget(BASE_CPU_LONG_TERM, wire),
            Budget(BASE_CPU_SHORT_TERM, wire),
            Budget(BASE_CPU_PEAK, wire),
            Budget(BASE_CPU_TEMP_LIMIT, wire)
        };
    }

    // ------------------------------------------------------------ fan curve

    // The curve is ten fan levels, one per temperature step. The steps
    // themselves are fixed by the firmware and readable from FanCurve.Steps;
    // the levels index the speed ladder, which on this chassis runs
    // 1800 2000 2100 2300 2500 3000 3300 3500 4000 4600 RPM.
    //
    // The blob is 64 bytes: a table marker, a table id, a reserved word, and
    // then the ten levels as 16-bit values. Anything shorter is refused
    // whole, in silence.
    public static bool SetFanCurve(ushort[] levels)
    {
        if (levels == null || levels.Length != 10) return false;
        // The last gate before the firmware. The editor will not draw an
        // unsafe curve, but the editor is not the only caller, and a table
        // that never rises leaves the fans nearly stopped - see
        // FanCurveShape.IsSafeCurve for what was measured.
        if (!FanCurveShape.IsSafeCurve(levels)) return false;

        byte[] blob = new byte[64];
        blob[0] = 1;    // table marker
        blob[1] = 0;    // table id
                        // bytes 2..5 stay zero
        for (int i = 0; i < 10; i++)
        {
            byte[] v = BitConverter.GetBytes(levels[i]);
            blob[6 + i * 2] = v[0];
            blob[7 + i * 2] = v[1];
        }

        Dictionary<string, object> args = new Dictionary<string, object>();
        args["FanTable"] = blob;
        bool ok;
        Call(FAN, "Fan_Set_Table", args, out ok);
        return ok;
    }

    // The highest level the active profile will honour. Measured here: the
    // custom profile stops at 8, so the top two rungs of the ladder - 4000
    // and 4600 rpm - belong to Performance and Extreme and cannot be reached
    // by a curve. Writing a 10 is not refused, it is quietly clamped, which
    // is worse; the editor is told the real ceiling instead so it never
    // offers a level the machine will not give.
    public static int CurveCeiling()
    {
        int wire = WireProfile();
        if (wire < 0) wire = WIRE_CUSTOM;
        int ceiling = FanCurveShape.Ceiling(wire, 1, 1);
        return ceiling > 0 ? ceiling : 10;
    }

    // The curve currently in force for one sensor and fan pair. Answers ten
    // zeroes unless the custom profile is the active one - the firmware has
    // nothing custom to report while it is running a stock profile.
    public static ushort[] FanCurve(int sensorId, int fanId)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["SensorID"] = sensorId;
        args["FanID"] = fanId;
        ManagementBaseObject r = Call(FAN, "Fan_Get_Table", args);
        if (r == null) return null;
        try
        {
            object raw = r["FanTable"];
            if (raw == null) return null;
            Array a = (Array)raw;
            ushort[] table = new ushort[a.Length];
            for (int i = 0; i < a.Length; i++)
                table[i] = Convert.ToUInt16(a.GetValue(i));
            return table;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------ lighting

    // Brightness only, for now. The keyboard on this chassis answers on HID
    // as vendor 048D product C195, which is the per-key Spectrum family
    // rather than the four zones the OMEN edition drew - so the colour page
    // needs a different device conversation, not a different opcode, and it
    // is deliberately left unwired rather than half-wired.
    const int LIGHT_KEYBOARD = 0;

    // Brightness is ONE-BASED here, and that is not a detail. Level 1 is off,
    // 2 is dim, 3 is bright; level 0 is not a darker setting, it is an
    // invalid one, and the firmware ignores the whole call. Asking for 0 and
    // watching the keyboard stay lit is exactly how this was found.
    //
    // The interface counts brightness from zero like everything else, so the
    // conversion happens here and nowhere else.
    public const int BACKLIGHT_OFF = 0, BACKLIGHT_MAX_UI = 2;

    public static int[] Lighting()
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Lighting_ID"] = LIGHT_KEYBOARD;
        ManagementBaseObject r = Call(LIGHTING, "Get_Lighting_Current_Status", args);
        if (r == null) return null;
        return new int[] { Int(r, "Current_State_Type", -1), Int(r, "Current_Brightness_Level", -1) };
    }

    public static bool SetLighting(int stateType, int wireLevel)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Lighting_ID"] = LIGHT_KEYBOARD;
        args["Current_State_Type"] = stateType;
        args["Current_Brightness_Level"] = wireLevel;
        bool ok;
        Call(LIGHTING, "Set_Lighting_Current_Status", args, out ok);
        return ok;
    }

    // 0 off, 1 dim, 2 bright, -1 unknown.
    public static int BacklightLevel()
    {
        int[] state = Lighting();
        if (state == null || state[1] < 1) return -1;
        return state[1] - 1;
    }

    public static bool BacklightOn()
    {
        return BacklightLevel() > 0;
    }

    // The state type is read back first and handed straight back, so changing
    // brightness never quietly changes the lighting effect along with it.
    public static void SetBacklightLevel(int level)
    {
        if (level < 0) level = 0;
        int[] current = Lighting();
        int stateType = current == null ? 0 : Math.Max(0, current[0]);
        SetLighting(stateType, level + 1);
    }


    // ------------------------------------------------- Lenovo light presets

    // The six lighting states Fn+Space cycles through.
    //
    // They are the firmware's own presets - the numbered row 1 to 6 that the
    // Lenovo on-screen display draws when you press the key - and they live
    // in the same call as brightness, as Current_State_Type. How many there
    // are is not assumed: LENOVO_LIGHTING_DATA says so in State_Type_Num, and
    // on this chassis it says six.
    //
    // Nothing here defines what each one looks like. The firmware owns the
    // effects; this only selects between them, which is exactly what the key
    // does, and means the interface and the key can never disagree.
    public static int LightingPresetCount()
    {
        try
        {
            foreach (ManagementObject row in new ManagementObjectSearcher(
                        SCOPE, "SELECT * FROM LENOVO_LIGHTING_DATA WHERE Lighting_Id = 0").Get())
            {
                int count = Convert.ToInt32(row["State_Type_Num"]);
                if (count > 1 && count <= 16) return count;
            }
        }
        catch { }
        return 0;
    }

    // Zero-based, the way the firmware numbers it. The on-screen display
    // counts from one, so preset 0 here is the "1" on screen.
    public static int LightingPreset()
    {
        int[] state = Lighting();
        return state == null ? -1 : state[0];
    }


    // ------------------------------------------------------------ graphics

    public static bool SupportsGraphicsSwitching()
    {
        return Int(Call(GAMEZONE, "IsSupportIGPUMode", null), "Data", 0) > 0;
    }

    // 0 hybrid, 1 integrated only, 2 automatic. Unlike the OMEN, where the
    // MUX state could not be read back at all and had to be inferred from
    // which adapter was driving the screen, this one answers.
    public static int GraphicsMode()
    {
        return Int(Call(GAMEZONE, "GetIGPUModeStatus", null), "Data", -1);
    }

    public static void SetGraphicsMode(int mode)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["mode"] = mode;
        Call(GAMEZONE, "SetIGPUModeStatus", args);
    }

    public static string DiscreteGpuId()
    {
        ManagementBaseObject r = Call(GAMEZONE, "GetDGPUHWId", null);
        if (r == null) return null;
        try { return r["Data"] as string; }
        catch { return null; }
    }

    // ---------------------------------------------------------------- keys

    // Read and written, both. The OMEN edition had to follow notifications
    // and remember the answer on disk because the embedded controller owned
    // the lock and there was no command for it; here there is one, so the
    // switch is a real switch and the remembered file is not needed.
    public static bool SupportsWindowsKeyLock()
    {
        return Int(Call(GAMEZONE, "IsSupportDisableWinKey", null), "Data", 0) > 0;
    }

    public static bool WindowsKeyLocked()
    {
        return Int(Call(GAMEZONE, "GetWinKeyStatus", null), "Data", 0) > 0;
    }

    public static void WindowsKeyLocked(bool locked)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Data"] = locked ? 1 : 0;
        Call(GAMEZONE, "SetWinKeyStatus", args);
    }

    public static bool TouchpadLocked()
    {
        return Int(Call(GAMEZONE, "GetTPStatus", null), "Data", 0) > 0;
    }

    public static void TouchpadLocked(bool locked)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Data"] = locked ? 1 : 0;
        Call(GAMEZONE, "SetTPStatus", args);
    }

    // ------------------------------------------------------------ battery care
    //
    // Conservation mode and rapid charge are not in this WMI channel: the
    // identifiers once written here for them were invented. They live in
    // Lenovo's energy driver - see BatteryCharge.

    // ------------------------------------------------------------ display overdrive
    //
    // The panel overdrive has its own GameZone methods: IsSupportOD,
    // GetODStatus and SetODStatus(Data), all three listed in the class's
    // schema on the 83M0. 3.0.1 wrote feature 0x001A0000 instead, which
    // reads back but which the firmware does not take as a switch - on the
    // Legion, run elevated, every change came back refused. The GameZone
    // pair is the switch; the feature value is only read when GameZone does
    // not answer at all.

    public static bool SupportsOverdrive()
    {
        int gz = Int(Call(GAMEZONE, "IsSupportOD", null), "Data", -1);
        if (gz >= 0) return gz > 0;
        return FeatureValue(ID_OVERDRIVE) >= 0;
    }

    public static bool Overdrive()
    {
        int gz = Int(Call(GAMEZONE, "GetODStatus", null), "Data", -1);
        if (gz >= 0) return gz > 0;
        return FeatureValue(ID_OVERDRIVE) > 0;
    }

    // True only when the value reads back as written.
    public static bool SetOverdrive(bool on)
    {
        Dictionary<string, object> args = new Dictionary<string, object>();
        args["Data"] = on ? 1 : 0;
        Call(GAMEZONE, "SetODStatus", args);
        return Overdrive() == on;
    }

    // ------------------------------------------------------------- presence

    // Whether the firmware channel answers at all. Without elevation it does
    // not, and the honest thing is to say so rather than draw a window full
    // of dashes.
    public static bool Available()
    {
        return Instance(GAMEZONE) != null;
    }

    public static bool Elevated()
    {
        try
        {
            System.Security.Principal.WindowsIdentity id =
                System.Security.Principal.WindowsIdentity.GetCurrent();
            return new System.Security.Principal.WindowsPrincipal(id)
                .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }
}

// What the firmware says each setting may be.
//
// Two tables, read once and kept, because they describe the chassis and do
// not change while the machine is running:
//
//   CAPABILITY_DATA_01  one row per identifier, carrying the value that
//                       identifier holds plus the range it may move in
//   DISCRETE_DATA       for the settings that are not a range at all but a
//                       short list of allowed values - the GPU budgets are
//                       like this, so a slider would be the wrong control
//
// Nothing here is a guess at what the hardware allows. That matters: a watt
// figure invented in source is a watt figure that is wrong on the next model.
static class Capabilities
{
    public struct Limit
    {
        public uint Id;
        public int Value;       // what the firmware reports for this setting
        public int Min, Max, Step;
        public int[] Choices;   // non-null when the setting is a short list
        public bool Adjustable; // false when min, max and step are all zero
    }

    static Dictionary<uint, Limit> table;

    static void Load()
    {
        if (table != null) return;
        Dictionary<uint, Limit> loaded = new Dictionary<uint, Limit>();

        try
        {
            foreach (ManagementObject row in new ManagementObjectSearcher(
                        @"root\WMI", "SELECT * FROM LENOVO_CAPABILITY_DATA_01").Get())
            {
                Limit l = new Limit();
                l.Id = Convert.ToUInt32(row["IDs"]);
                l.Value = Convert.ToInt32(row["DefaultValue"]);
                l.Min = Convert.ToInt32(row["MinValue"]);
                l.Max = Convert.ToInt32(row["MaxValue"]);
                l.Step = Convert.ToInt32(row["Step"]);
                l.Adjustable = l.Max > l.Min && l.Step > 0;
                loaded[l.Id] = l;
            }
        }
        catch { }

        // The discrete lists arrive as one row per allowed value, so they
        // have to be gathered before they mean anything.
        Dictionary<uint, List<int>> choices = new Dictionary<uint, List<int>>();
        try
        {
            foreach (ManagementObject row in new ManagementObjectSearcher(
                        @"root\WMI", "SELECT * FROM LENOVO_DISCRETE_DATA").Get())
            {
                uint id = Convert.ToUInt32(row["IDs"]);
                if (id == 0) continue;
                if (!choices.ContainsKey(id)) choices[id] = new List<int>();
                choices[id].Add(Convert.ToInt32(row["Value"]));
            }
        }
        catch { }

        foreach (KeyValuePair<uint, List<int>> c in choices)
        {
            Limit l;
            if (!loaded.TryGetValue(c.Key, out l)) { l = new Limit(); l.Id = c.Key; }
            c.Value.Sort();
            l.Choices = c.Value.ToArray();
            l.Adjustable = l.Choices.Length > 1;
            loaded[c.Key] = l;
        }

        table = loaded;
    }

    public static Limit Get(uint id)
    {
        Load();
        Limit l;
        if (table.TryGetValue(id, out l)) return l;
        l = new Limit();
        l.Id = id;
        l.Value = -1;
        return l;
    }

    public static int DefaultValue(uint id)
    {
        return Get(id).Value;
    }

    // Whether the firmware would take this value for this setting: one of
    // the listed choices, or inside the range and on its step. A setting
    // that is not adjustable takes nothing.
    public static bool Accepts(Limit l, int value)
    {
        if (!l.Adjustable) return false;
        if (l.Choices != null) return Array.IndexOf(l.Choices, value) >= 0;
        if (value < l.Min || value > l.Max) return false;
        return l.Step <= 1 || (value - l.Min) % l.Step == 0;
    }

    // The nearest value the firmware would take: for a range, clamped and
    // put on its step; for a list, the closest choice.
    public static int Nearest(Limit l, int value)
    {
        if (l.Choices != null && l.Choices.Length > 0)
        {
            int best = l.Choices[0];
            foreach (int c in l.Choices)
                if (Math.Abs(c - value) < Math.Abs(best - value)) best = c;
            return best;
        }
        int v = Math.Max(l.Min, Math.Min(l.Max, value));
        if (l.Step > 1) v = l.Min + (int)Math.Round((double)(v - l.Min) / l.Step) * l.Step;
        return Math.Min(l.Max, v);
    }

    public static bool Known(uint id)
    {
        Load();
        return table.ContainsKey(id);
    }

    // Every identifier the firmware admits to, for the diagnostics page and
    // for reporting an unfamiliar model.
    public static uint[] AllIds()
    {
        Load();
        uint[] ids = new uint[table.Count];
        table.Keys.CopyTo(ids, 0);
        Array.Sort(ids);
        return ids;
    }
}

// The fixed parts of the cooling design, read once from the firmware's own
// tables rather than written down here: which sensor drives which fan, at
// what temperatures the steps sit, and what the fan can actually do.
static class FanCurveShape
{
    public struct Pair
    {
        public int Mode;            // the profile this row belongs to, on the wire
        public int SensorId;
        public int FanId;
        public string Name;
        public ushort[] Steps;      // temperature of each of the ten steps
        public int MinSpeed;
        public int MaxSpeed;
        // How far up the speed ladder this profile is allowed to go. This is
        // the only thing that differs between the stock profiles: the
        // temperature steps are identical in all of them, and what makes
        // Quiet quiet is that it stops at level 7.
        public int Ceiling;
    }

    // The floor the firmware will not go below, and the curve it treats as
    // stock. Neither is derivable: the floor is what the Lenovo tooling
    // refuses to undercut, and the last two rungs rise because a chip at the
    // top of its temperature range with the fan at idle is how hardware gets
    // hurt. They live here rather than in the editor so that the console
    // tools can use them without dragging a window framework along.
    public static readonly ushort[] Floor = { 1, 1, 1, 1, 1, 1, 1, 1, 3, 5 };
    public static readonly ushort[] Default = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

    // The highest the FIRST step may be, and it is a safety rule, not taste.
    //
    // Measured on this chassis, holding a steady light load for two minutes
    // and reading where the fans settled:
    //
    //     1 1 1 1 1 1 1 1 3 5   the minimum      1250 rpm at 38.7 C
    //     1 3 5 7 8 8 8 8 8 8   a steep ramp     1800 rpm at 41.2 C
    //     8 8 8 8 8 8 8 8 8 8   flat at the top   400 rpm at 37.3 C
    //
    // The flat table is the dangerous one. Every step at the ceiling reads
    // back correctly, is accepted without complaint, and leaves the fans
    // almost stopped - the worst cooling of the three, from the loudest
    // looking curve. Whatever the firmware does with a table that never
    // rises, it is not cooling, and a user dragging every point to the top
    // expecting maximum airflow would get the opposite.
    //
    // So a curve has to be a real ramp: it starts low and it climbs. One is
    // the value measured good and eight the value measured bad; two is the
    // conservative line between them.
    public const int MAX_FIRST_LEVEL = 2;

    // A curve is only written if it rises. Anything flat, or falling, is
    // refused before it reaches the firmware.
    public static bool IsSafeCurve(ushort[] levels)
    {
        if (levels == null || levels.Length != 10) return false;
        if (levels[0] > MAX_FIRST_LEVEL) return false;
        for (int i = 1; i < levels.Length; i++)
            if (levels[i] < levels[i - 1]) return false;
        for (int i = 0; i < levels.Length; i++)
            if (levels[i] < Floor[i] || levels[i] > 10) return false;
        return levels[levels.Length - 1] > levels[0];
    }

    static Pair[] cached;
    static ushort[] cachedLadder;

    static void Load()
    {
        if (cached != null) return;

        List<Pair> found = new List<Pair>();
        try
        {
            ManagementObjectSearcher search = new ManagementObjectSearcher(
                @"root\WMI", "SELECT * FROM LENOVO_FAN_TABLE_DATA");

            foreach (ManagementObject row in search.Get())
            {
                Pair p = new Pair();
                p.Mode = Convert.ToInt32(row["Mode"]);
                p.SensorId = Convert.ToInt32(row["Sensor_ID"]);
                p.FanId = Convert.ToInt32(row["Fan_Id"]);
                p.MinSpeed = Convert.ToInt32(row["CurrentFanMinSpeed"]);
                p.MaxSpeed = Convert.ToInt32(row["CurrentFanMaxSpeed"]);
                try { p.Ceiling = Convert.ToInt32(row["DesignMaxFanSpeedNumber"]); }
                catch { p.Ceiling = 0; }

                p.Steps = Ushorts(row["SensorTable_Data"]);

                if (p.SensorId == 1 && p.FanId == 1) p.Name = "CPU";
                else if (p.SensorId == 5 && p.FanId == 2) p.Name = "GPU";
                else if (p.SensorId == 4 && p.FanId == 1) p.Name = "Board";
                else p.Name = "Sensor " + p.SensorId;

                if (cachedLadder == null && p.FanId == 1 && p.SensorId == 1)
                    cachedLadder = Ushorts(row["FanTable_Data"]);

                found.Add(p);
            }
        }
        catch { }

        cached = found.ToArray();
        if (cachedLadder == null) cachedLadder = new ushort[0];
    }

    static ushort[] Ushorts(object value)
    {
        Array a = value as Array;
        if (a == null) return null;
        ushort[] result = new ushort[a.Length];
        for (int i = 0; i < a.Length; i++)
            result[i] = Convert.ToUInt16(a.GetValue(i));
        return result;
    }

    // The pairs for one profile. Mode 255 - the custom profile - is the one a
    // written curve replaces, so it is the default.
    public static Pair[] Pairs(int wireMode)
    {
        Load();
        List<Pair> some = new List<Pair>();
        foreach (Pair p in cached) if (p.Mode == wireMode) some.Add(p);
        return some.ToArray();
    }

    public static Pair[] Pairs()
    {
        return Pairs(Firmware.WIRE_CUSTOM);
    }

    // What a stock profile tops out at, in rpm, or zero when the firmware
    // does not say. This is the honest answer to "where is the Quiet fan
    // preset": there is no separate Quiet curve to show. Every profile shares
    // the same temperature steps and the same speed ladder, and differs only
    // in how far up that ladder it is allowed to climb.
    public static int CeilingRpm(int wireMode, int sensorId, int fanId)
    {
        Load();
        foreach (Pair p in cached)
        {
            if (p.Mode != wireMode || p.SensorId != sensorId || p.FanId != fanId) continue;
            if (p.Ceiling <= 0 || cachedLadder.Length == 0) return 0;
            int index = Math.Max(0, Math.Min(cachedLadder.Length - 1, p.Ceiling - 1));
            return cachedLadder[index];
        }
        return 0;
    }

    public static int Ceiling(int wireMode, int sensorId, int fanId)
    {
        Load();
        foreach (Pair p in cached)
            if (p.Mode == wireMode && p.SensorId == sensorId && p.FanId == fanId)
                return p.Ceiling;
        return 0;
    }

    // The RPM ladder the ten levels index into, taken from the firmware's own
    // fan table rather than assumed. Level 1 is the slowest the fan is
    // allowed to turn, not a stopped fan.
    public static ushort[] SpeedLadder()
    {
        Load();
        return cachedLadder;
    }
}

static class Sys
{
    [StructLayout(LayoutKind.Sequential)] struct FILETIME { public uint L, H; }
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kern, out FILETIME usr);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern bool GetDiskFreeSpaceEx(string p, out ulong a, out ulong b, out ulong c);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SPS s);
    [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int i, IntPtr ib, uint ibs, IntPtr ob, uint obs);

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct SPS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, Reserved1; public uint BatteryLifeTime, BatteryFullLifeTime; }
    [StructLayout(LayoutKind.Sequential)]
    struct PPI { public uint Number, MaxMhz, CurrentMhz, MhzLimit, MaxIdle, CurIdle; }

    static ulong previousIdle, previousTotal;
    static double lastLoad;
    static DateTime lastLoadAt;

    // Several samplers ask - the window, the overlay, a Sample() after a
    // click - and each call starts a new measuring window. A window of a few
    // milliseconds rounds to 0 or 100%, so a call soon after the last one
    // gets the last answer instead of cutting the window short.
    public static double CpuLoad()
    {
        if (previousTotal != 0 && (DateTime.UtcNow - lastLoadAt).TotalMilliseconds < 500) return lastLoad;
        FILETIME i, k, u;
        if (!GetSystemTimes(out i, out k, out u)) return 0;
        ulong idle = ((ulong)i.H << 32) | i.L, kern = ((ulong)k.H << 32) | k.L, usr = ((ulong)u.H << 32) | u.L;
        ulong total = kern + usr;
        double v = 0;
        if (previousTotal != 0 && total > previousTotal)
            v = (1.0 - (double)(idle - previousIdle) / (total - previousTotal)) * 100.0;
        previousIdle = idle; previousTotal = total;
        lastLoad = Math.Max(0, Math.Min(100, Math.Round(v, 1)));
        lastLoadAt = DateTime.UtcNow;
        return lastLoad;
    }

    public static double CpuMhz()
    {
        int n = Environment.ProcessorCount, size = Marshal.SizeOf(typeof(PPI));
        IntPtr buffer = Marshal.AllocHGlobal(size * n);
        try
        {
            CallNtPowerInformation(11, IntPtr.Zero, 0, buffer, (uint)(size * n));
            double sum = 0;
            for (int j = 0; j < n; j++)
                sum += ((PPI)Marshal.PtrToStructure(new IntPtr(buffer.ToInt64() + j * size), typeof(PPI))).CurrentMhz;
            return Math.Round(sum / n, 0);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static double[] Ram()
    {
        MEMORYSTATUSEX m = new MEMORYSTATUSEX();
        m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        GlobalMemoryStatusEx(ref m);
        return new double[] { (double)(m.ullTotalPhys - m.ullAvailPhys), (double)m.ullTotalPhys, (double)m.dwMemoryLoad };
    }

    // The RAM on the board, not the share the system was left with: the
    // firmware keeps a piece for itself and the total would read 31.3 GB
    // where the machine has 32.
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
    public static double RamInstalled()
    {
        ulong kb = 0;
        try { GetPhysicallyInstalledSystemMemory(out kb); } catch { }
        return kb * 1024.0;
    }

    public static double[] Disk()
    {
        ulong free, total, totalFree;
        // The system disk, not "C:" on faith: Windows need not be installed
        // there.
        string root = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System));
        GetDiskFreeSpaceEx(root, out free, out total, out totalFree);
        return new double[] { (double)(total - totalFree), (double)total };
    }

    public static double[] Battery()
    {
        SPS s; GetSystemPowerStatus(out s);
        return new double[] { s.BatteryLifePercent == 255 ? -1 : s.BatteryLifePercent, s.ACLineStatus };
    }
}

static class Nvml
{
    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] static extern int Init();
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] static extern int Handle(uint i, out IntPtr d);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] static extern int Temp(IntPtr d, int sensor, out uint t);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")] static extern int Util(IntPtr d, out Utilization u);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")] static extern int Clock(IntPtr d, int type, out uint c);
    [StructLayout(LayoutKind.Sequential)] struct Utilization { public uint gpu, memory; }
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")] static extern int Power(IntPtr d, out uint milliwatts);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetGraphicsRunningProcesses_v3")] static extern int GraphicsProcs(IntPtr d, ref uint count, [Out] ProcessInfo[] infos);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetComputeRunningProcesses_v3")] static extern int ComputeProcs(IntPtr d, ref uint count, [Out] ProcessInfo[] infos);
    [StructLayout(LayoutKind.Sequential)] struct ProcessInfo { public uint pid; public ulong usedGpuMemory; public uint gpuInstanceId, computeInstanceId; }

    // Opens NVML and takes a first power reading on the calling thread.
    // Measured on the 83M0: when the first power reading came from a
    // thread-pool thread, temperature and load worked but every power
    // reading failed with NVML_ERROR_UNKNOWN (999) for the life of the
    // process - opening NVML on the window's thread was not enough, the
    // first power reading has to happen there too. After that all of them
    // work from any thread. The window calls this at start.
    public static void Start() { Prepare(); PowerWatts(); }

    // Board power in watts, measured by the card, or -1.
    //
    // Measured on the 83M0: among readings of 13-15 W the driver now and then
    // answers 1125, 1733 or 2736 W. A laptop RTX cannot draw that; the
    // reading is thrown away and the last good one kept, the same way the
    // clock is treated.
    static double lastPower = -1;

    public static double PowerWatts()
    {
        Prepare();
        if (!ready) return -1;
        try
        {
            uint mw;
            if (Power(device, out mw) != 0) return lastPower;
            double w = mw / 1000.0;
            if (w >= 0 && w <= 250) lastPower = w;
            return lastPower;
        }
        catch { return -1; }
    }

    // The processes holding the discrete GPU - what keeps it from sleeping in
    // hybrid mode. Null when NVML is not there.
    public static int[] Processes()
    {
        Prepare();
        if (!ready) return null;
        System.Collections.Generic.List<int> pids = new System.Collections.Generic.List<int>();
        try
        {
            for (int kind = 0; kind < 2; kind++)
            {
                ProcessInfo[] list = new ProcessInfo[64];
                uint count = (uint)list.Length;
                int rc = kind == 0 ? GraphicsProcs(device, ref count, list) : ComputeProcs(device, ref count, list);
                if (rc != 0) continue;
                for (int i = 0; i < count && i < list.Length; i++)
                    if (!pids.Contains((int)list[i].pid)) pids.Add((int)list[i].pid);
            }
        }
        catch { return null; }
        return pids.ToArray();
    }

    static bool ready, attempted; static IntPtr device;
    static void Prepare()
    {
        if (attempted) return;
        attempted = true;
        try { ready = Init() == 0 && Handle(0, out device) == 0; } catch { ready = false; }
    }

    // Last good values. nvml calls can fail, or be unsupported in the GPU's
    // current state: without this memory the variable stays at zero and we
    // would publish that zero as though it were a measurement. That is how
    // the clock came out as 0 MHz while nvidia-smi read 1575.
    static double lastTemperature, lastClock;

    public static double[] Read()
    {
        Prepare();
        if (!ready) return null;
        uint t = 0, c = 0; Utilization u = new Utilization();
        try
        {
            if (Temp(device, 0, out t) == 0) lastTemperature = t;

            double load = 0;
            if (Util(device, out u) == 0) load = u.gpu;

            // Graphics clock only. Falling back to type 1 was wrong: it
            // returned 8152 MHz, the memory clock, which is impossible for a
            // GPU core. Better to keep the last good value than publish an
            // absurd one, and anything outside the plausible range is
            // discarded anyway.
            if (Clock(device, 0, out c) == 0 && c > 0 && c < 4000) lastClock = c;

            return new double[] { lastTemperature, load, lastClock };
        }
        catch { return null; }
    }
}

// Total GPU usage according to Windows.
//
// nvml sees only the discrete card. In hybrid mode the desktop is drawn by
// the integrated Radeon: at rest the RTX sits at 0% while the integrated one
// is at 20% and more. Showing only the NVIDIA figure means showing zero
// nearly always. The "GPU Engine" counters cover both adapters.
static class GpuUsage
{
    static double last; static DateTime when = DateTime.MinValue;

    public static double Total()
    {
        // Enumerating the instances costs: there is one per process and per
        // engine. With the cache it is paid once every two seconds.
        if ((DateTime.UtcNow - when).TotalMilliseconds < 2000) return last;
        when = DateTime.UtcNow;
        try
        {
            PerformanceCounterCategory category = new PerformanceCounterCategory("GPU Engine");
            List<PerformanceCounter> counters = new List<PerformanceCounter>();
            foreach (string instance in category.GetInstanceNames())
            {
                // 3D and compute engines only: adding copy and video would
                // inflate the total well past 100%.
                if (instance.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0 &&
                    instance.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) < 0) continue;
                counters.Add(new PerformanceCounter("GPU Engine", "Utilization Percentage", instance, true));
            }
            // These are rate counters: the first call only establishes the
            // starting point and always reads zero. A second sample a moment
            // later is required, or the total comes out as 0% with the GPU
            // hard at work.
            foreach (PerformanceCounter c in counters) { try { c.NextValue(); } catch { } }
            System.Threading.Thread.Sleep(120);
            double sum = 0;
            foreach (PerformanceCounter c in counters)
            {
                try { sum += c.NextValue(); } catch { }
                c.Dispose();
            }
            last = Math.Min(100.0, sum);
        }
        catch { }
        return last;
    }
}

// Which adapter is driving the screen.
//
// The firmware here does answer GetIGPUModeStatus, unlike the OMEN, so the
// mode is read rather than guessed. This is kept as the second opinion: the
// mode says what was asked for, the adapter says what is actually happening,
// and after a mode change without a reboot the two disagree - which is worth
// showing rather than hiding.
static class DisplayAdapter
{
    static int state = -1;   // 0 integrated, 1 discrete, -1 unknown

    public static int Current()
    {
        if (state >= 0) return state;
        try
        {
            foreach (ManagementObject v in new ManagementObjectSearcher(
                        "SELECT Name, CurrentHorizontalResolution FROM Win32_VideoController").Get())
            {
                object r = v["CurrentHorizontalResolution"];
                if (r == null || Convert.ToInt32(r) == 0) continue;
                string n = (v["Name"] == null ? "" : v["Name"].ToString()).ToUpperInvariant();
                if (n.Contains("NVIDIA") || n.Contains("RTX")) { state = 1; return state; }
                if (n.Contains("RADEON") || n.Contains("AMD")) { state = 0; return state; }
            }
        }
        catch { }
        return state;
    }
}

// The refresh rate of the primary display, read and switched through Win32.
// The rates offered are the ones Windows lists for the current resolution,
// never a number written here: 165 Hz is this panel, not every panel.
static class DisplaySettings
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    const int ENUM_CURRENT_SETTINGS = -1;
    const int CDS_UPDATEREGISTRY = 0x01;
    const int DISP_CHANGE_SUCCESSFUL = 0;
    const int DM_DISPLAYFREQUENCY = 0x400000;

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern int EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern int ChangeDisplaySettingsEx(string lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, int dwflags, IntPtr lParam);

    public static int CurrentRefreshRate()
    {
        DEVMODE dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) != 0)
        {
            return dm.dmDisplayFrequency;
        }
        return 0;
    }

    public static int[] SupportedRefreshRates()
    {
        List<int> rates = new List<int>();
        DEVMODE dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) == 0) return new int[] { 60 };

        int width = dm.dmPelsWidth;
        int height = dm.dmPelsHeight;
        int i = 0;

        DEVMODE testMode = new DEVMODE();
        testMode.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        while (EnumDisplaySettings(null, i, ref testMode) != 0)
        {
            if (testMode.dmPelsWidth == width && testMode.dmPelsHeight == height)
            {
                int hz = testMode.dmDisplayFrequency;
                if (hz > 0 && !rates.Contains(hz)) rates.Add(hz);
            }
            i++;
        }
        rates.Sort();
        if (rates.Count == 0) rates.Add(60);
        return rates.ToArray();
    }

    // The rate the switch should go to: the highest listed for "high", the
    // lowest for "low", or 0 when there is nothing to switch between.
    public static int Choice(int[] rates, bool high)
    {
        if (rates == null || rates.Length < 2) return 0;
        int lo = int.MaxValue, hi = 0;
        foreach (int r in rates) { if (r > 0 && r < lo) lo = r; if (r > hi) hi = r; }
        if (hi <= 0 || lo == hi) return 0;
        return high ? hi : lo;
    }

    // Only a rate Windows listed is attempted.
    public static bool SetRefreshRate(int hz)
    {
        if (Array.IndexOf(SupportedRefreshRates(), hz) < 0) return false;
        DEVMODE dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        if (EnumDisplaySettings(null, ENUM_CURRENT_SETTINGS, ref dm) == 0) return false;

        dm.dmDisplayFrequency = hz;
        dm.dmFields = DM_DISPLAYFREQUENCY;
        int result = ChangeDisplaySettingsEx(null, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        return result == DISP_CHANGE_SUCCESSFUL;
    }
}

// Fans at full speed for a fixed time, then everything put back as it was.
//
// The switch and the clock come from outside, so the timing can be tested
// without a fan and without waiting. What "put back" means is the caller's:
// it knows whether full speed was already on and which profile was running,
// and it hands that over as the restore action. The action runs exactly once,
// whether the time runs out or the cycle is stopped by hand.
class DustCycle
{
    readonly Action<bool> setFullSpeed;
    readonly Func<DateTime> clock;
    readonly object gate = new object();
    System.Threading.Timer timer;
    DateTime end = DateTime.MinValue;
    Action restore;

    public DustCycle(Action<bool> setFullSpeed, Func<DateTime> clock)
    {
        this.setFullSpeed = setFullSpeed;
        this.clock = clock;
    }

    public bool Running
    {
        get { lock (gate) return restore != null && clock() < end; }
    }

    public int Remaining
    {
        get
        {
            lock (gate)
            {
                if (restore == null) return 0;
                return Math.Max(0, (int)Math.Ceiling((end - clock()).TotalSeconds));
            }
        }
    }

    // False when a cycle is already running: the first one keeps its
    // restore action, or the second would record full speed as "before".
    public bool Start(int seconds, Action restoreAfter)
    {
        lock (gate)
        {
            if (restore != null) return false;
            restore = restoreAfter ?? delegate { };
            end = clock().AddSeconds(seconds);
            setFullSpeed(true);
            timer = new System.Threading.Timer(delegate { Stop(); }, null,
                                               seconds * 1000, System.Threading.Timeout.Infinite);
            return true;
        }
    }

    public void Stop()
    {
        Action pending;
        lock (gate)
        {
            pending = restore;
            restore = null;
            end = DateTime.MinValue;
            if (timer != null) { try { timer.Dispose(); } catch { } timer = null; }
        }
        if (pending != null) pending();
    }
}

// Whether the discrete GPU is powered, asked of Windows rather than of the
// GPU.
//
// Measured on the 83M0: one NVML reading takes the RTX out of D3 for about a
// second. Reading it every second, as 3.1.0 did, kept it awake for good -
// P0, 13 W on the board with nothing using it. Windows keeps each device's
// most recent power state in the device registry (SPDRP_DEVICE_POWER_DATA),
// and reading that touches nothing on the card. NVML is asked only when this
// says D0.
static class DiscreteGpu
{
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr parent, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref DeviceInfo info);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set, ref DeviceInfo info, int property,
                                                        out int type, byte[] buffer, int size, out int needed);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceInfo { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }

    const int DIGCF_PRESENT = 2, SPDRP_HARDWAREID = 1, SPDRP_DEVICE_POWER_DATA = 0x1E;
    static Guid DISPLAY = new Guid("4d36e968-e325-11ce-bfc1-08002be10318");

    // 0 for D0 (powered) up to 3 for D3 (off), -1 when there is no NVIDIA
    // adapter or Windows does not say.
    public static int PowerState()
    {
        IntPtr set = IntPtr.Zero;
        try
        {
            set = SetupDiGetClassDevs(ref DISPLAY, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT);
            if (set == IntPtr.Zero || set.ToInt64() == -1) return -1;
            DeviceInfo info = new DeviceInfo();
            info.cbSize = Marshal.SizeOf(typeof(DeviceInfo));
            for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                byte[] id = new byte[1024];
                int type, needed;
                if (!SetupDiGetDeviceRegistryProperty(set, ref info, SPDRP_HARDWAREID, out type, id, id.Length, out needed)) continue;
                string hardware = System.Text.Encoding.Unicode.GetString(id, 0, Math.Max(0, needed));
                if (hardware.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) < 0) continue;
                byte[] data = new byte[64];
                if (!SetupDiGetDeviceRegistryProperty(set, ref info, SPDRP_DEVICE_POWER_DATA, out type, data, data.Length, out needed)
                    || needed < 8) return -1;
                // CM_POWER_DATA: size, then the most recent DEVICE_POWER_STATE
                // (1 = D0 ... 4 = D3).
                int state = BitConverter.ToInt32(data, 4);
                return state >= 1 && state <= 4 ? state - 1 : -1;
            }
            return -1;
        }
        catch { return -1; }
        finally { if (set != IntPtr.Zero && set.ToInt64() != -1) SetupDiDestroyDeviceInfoList(set); }
    }

    // Powered, or not known to be off: an unknown state is treated as awake
    // so the readings do not silently stop on a machine that does not say.
    public static bool Awake()
    {
        int s = PowerState();
        return s != 1 && s != 2 && s != 3;
    }
}

// Battery charging mode - normal, rapid charge or conservation - through
// Lenovo's energy driver, \\.\EnergyDrv, the path Lenovo Vantage uses.
//
// The requests are the ones Lenovo Legion Toolkit sends (GPL-3.0, see
// CREDITS): IOCTL 0x831020F8, 0xFF to read, 3 / 5 to turn conservation on
// and off, 7 / 8 for rapid charge. Checked on the 83M0: the read answers
// without elevation, 0x10860A00, which decodes to Normal - the same mode
// Vantage has on record in the registry. Every write is read back.
static class BatteryCharge
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr handle, uint code, ref uint input, int inputSize, out uint output, int outputSize, out int returned, IntPtr overlapped);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    const uint IOCTL_CHARGE_MODE = 0x831020F8;
    const uint READ = 0xFF;
    public const int UNKNOWN = -1, NORMAL = 0, RAPID = 1, CONSERVATION = 2;

    // The driver's answer, in the byte order it comes in: what it says.
    public static int Decode(uint raw)
    {
        uint s = (raw >> 24) | ((raw >> 8) & 0xFF00) | ((raw << 8) & 0xFF0000) | (raw << 24);
        if (((s >> 17) & 1) != 0) return ((s >> 26) & 1) != 0 ? RAPID : NORMAL;
        if (((s >> 29) & 1) != 0) return CONSERVATION;
        return UNKNOWN;
    }

    // The requests that take the battery from one mode to another. Rapid
    // charge and conservation exclude each other, so leaving one is part of
    // entering the other.
    public static uint[] Codes(int from, int to)
    {
        switch (to)
        {
            case CONSERVATION: return from == RAPID ? new uint[] { 0x8, 0x3 } : new uint[] { 0x3 };
            case NORMAL: return from == CONSERVATION ? new uint[] { 0x5 } : new uint[] { 0x8 };
            case RAPID: return from == CONSERVATION ? new uint[] { 0x5, 0x7 } : new uint[] { 0x7 };
            default: return new uint[0];
        }
    }

    static bool Send(uint input, out uint output)
    {
        output = 0;
        IntPtr h = CreateFile(@"\\.\EnergyDrv", 0x1 | 0x2, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
        if (h == IntPtr.Zero || h.ToInt64() == -1) return false;
        try { int returned; return DeviceIoControl(h, IOCTL_CHARGE_MODE, ref input, 4, out output, 4, out returned, IntPtr.Zero); }
        finally { CloseHandle(h); }
    }

    public static int Get()
    {
        try { uint raw; return Send(READ, out raw) ? Decode(raw) : UNKNOWN; }
        catch { return UNKNOWN; }
    }

    // True when the mode reads back as asked.
    public static bool Set(int mode)
    {
        try
        {
            int now = Get();
            if (now == UNKNOWN) return false;
            if (now == mode) return true;
            foreach (uint code in Codes(now, mode))
            {
                uint ignored;
                if (!Send(code, out ignored)) return false;
            }
            for (int i = 0; i < 10; i++)
            {
                if (Get() == mode) { Remember(mode); return true; }
                System.Threading.Thread.Sleep(50);
            }
            return false;
        }
        catch { return false; }
    }

    // Vantage keeps the mode in the registry and puts it back at start-up;
    // left alone, it would undo a change made here at the next boot.
    static void Remember(int mode)
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                       @"Software\Lenovo\VantageService\AddinData\IdeaNotebookAddin", true))
                if (k != null && k.GetValue("BatteryChargeMode") != null)
                    k.SetValue("BatteryChargeMode", mode == CONSERVATION ? "Storage" : mode == RAPID ? "Quick" : "Normal");
        }
        catch { }
    }
}

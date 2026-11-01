// Radeon.cs - the AMD Software (Adrenalin) settings, through the libraries
// Adrenalin itself uses, and without Adrenalin.
//
// AMD keeps its global graphics and display settings behind ADLX, the AMD
// Device Library eXtra. Nothing has to be installed for it: amdadlx64.dll sits
// in System32 and is put there by the Radeon driver, the same way nvml.dll
// comes with the NVIDIA one. Without an AMD driver the DLL is missing, Read
// answers null and the page says so. AMD Software, the application, is not
// needed: two features ADLX only reaches through it, Super Resolution and
// Fluid Motion Frames, are switched through ADL, the driver's older library,
// instead - see the ADL section.
//
// ADLX is C++ with a C face: every object is a pointer to a table of
// functions, and a method is a slot in that table. There is no import library
// and no wrapper to carry; the slot is read from the table and called as a
// delegate. The slot numbers come from the SDK headers (GPUOpen ADLX,
// SDK/Include, identical in V1.4 and 2.0 for every table used here) and were
// checked on this machine by asking every object returned, through
// QueryInterface, which interface it really was. A slot off by one does not
// fail: it hands back the neighbouring interface, whose methods then crash.
// That happened while this was being written.
//
// Measured on the 83M0 (Radeon 780M, driver 32.0.21030, ADLX 1.4), with
// tools\radeon.ps1, with AMD Software installed and again after removing it:
//
//   for what the Radeon draws   Anti-Lag, Chill, Boost, Image Sharpening,
//                               frame rate target, vertical sync, Super
//                               Resolution, Fluid Motion Frames, shader cache
//                               reset; and the older image quality overrides:
//                               anti-aliasing mode, method and level,
//                               morphological AA, anisotropic filtering,
//                               tessellation. Enhanced Sync and the Anti-Lag 2
//                               level are not offered.
//   right now                   load, clock, memory clock, temperature,
//                               dedicated memory. Not the power: see Metrics.
//   for the built-in panel      Vari-Bright with its five levels, colour
//                               (temperature, saturation, contrast,
//                               brightness, hue), Virtual Super Resolution,
//                               GPU scaling and its mode. FreeSync, integer
//                               scaling, colour depth, pixel format and HDCP
//                               are not offered for this panel.
//   for video                   Video Super Resolution.
//   SmartShift                  neither Max nor Eco.
//
// The first group acts only on what the Radeon renders. In hybrid mode games
// normally run on the RTX and never see it; it matters in iGPU-only mode and
// for games Windows puts on the power-saving GPU. The panel settings act on
// everything on the screen, because in hybrid mode the Radeon drives the
// panel.
//
// Every write is read back, and the caller shows what came back: the driver
// applies Adrenalin's own rules and may refuse a value or move another
// setting, and the page has to say what the driver did, not what was asked.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// One setting as the driver reports it: whether this machine has it, whether
// it is on, and for the ones that carry a number, the number and the range
// the driver accepts.
class RadeonSetting
{
    public bool Supported, On;
    public int Value, Min, Max, Step = 1;
    public int Upper;    // Chill only: its upper limit, Value being the lower
}

// Everything the page shows, read in one pass.
class RadeonState
{
    public string Gpu = "", Panel = "";
    public RadeonSetting AntiLag, Chill, Boost, Sharpening, FrameTarget, Vsync,
                         SuperResolution, FluidMotion, ShaderCache;
    public RadeonSetting FreeSync, VirtualResolution, GpuScaling, ScalingMode,
                         IntegerScaling, VariBright;
    public RadeonSetting Temperature, Saturation, Contrast, Brightness, Hue;
    public RadeonSetting VideoResolution;
    // Image quality overrides. One interface each for anti-aliasing and
    // tessellation, but three and two numbers: the Value of each is one of
    // them, Supported is shared.
    public RadeonSetting AaMode, AaLevel, AaMethod, Mlaa, Anisotropic, TessMode, TessLevel;
    // The three older options kept only in the driver's registry (see the
    // UMD section): texture filtering quality 0-2, and two switches.
    public RadeonSetting TextureQuality, SurfaceFormat, TripleBuffering;
}

// What the Radeon is doing right now. -1 for anything the driver does not
// report.
class RadeonMetrics
{
    public double Load = -1, Temperature = -1;
    public int Clock = -1, MemoryClock = -1, MemoryUsed = -1, MemoryTotal = -1;
}

enum RadeonSwitch
{
    AntiLag, Chill, Boost, Sharpening, FrameTarget, SuperResolution, FluidMotion,
    FreeSync, VirtualResolution, GpuScaling, IntegerScaling, VariBright, VideoResolution,
    Mlaa, Anisotropic, SurfaceFormat, TripleBuffering
}

enum RadeonNumber
{
    ChillMin, ChillMax, BoostResolution, Sharpness, FrameTarget, SuperResolutionSharpness,
    VsyncMode, ScalingMode, VariBrightLevel, Temperature, Saturation, Contrast, Brightness, Hue,
    AaMode, AaLevel, AaMethod, AnisotropicLevel, TessMode, TessLevel, TextureQuality
}

static class Radeon
{
    // Vertical sync modes, in the driver's order.
    public static readonly string[] VSYNC_NAMES = { "Always off", "Off unless app", "On unless app", "Always on" };
    // Scaling modes, in the driver's order.
    public static readonly string[] SCALING_NAMES = { "Keep aspect", "Full panel", "Centred" };
    // Vari-Bright levels, from brightest to most frugal: the order of the
    // driver's IsCurrent and Set methods, named as Adrenalin names them.
    public static readonly string[] VARIBRIGHT_NAMES = { "Max brightness", "Brightness", "Balanced", "Battery", "Max battery" };
    // What Adrenalin's own reset puts the colour back to.
    public const int DEFAULT_TEMPERATURE = 6500, DEFAULT_SATURATION = 100, DEFAULT_CONTRAST = 100,
                     DEFAULT_BRIGHTNESS = 0, DEFAULT_HUE = 0;

    // The image quality enums. Modes count from zero; levels are the
    // driver's own numbers, which skip (2X is 2, 2X EQ is 3, 4X is 4), so
    // they go with their names rather than being worked out.
    public static readonly string[] AA_MODE_NAMES = { "Use app", "Enhance app", "Override app" };
    public static readonly int[] AA_LEVELS = { 2, 3, 4, 5, 8, 9 };
    public static readonly string[] AA_LEVEL_NAMES = { "2×", "2× EQ", "4×", "4× EQ", "8×", "8× EQ" };
    public static readonly string[] AA_METHOD_NAMES = { "Multisampling", "Adaptive", "Supersampling" };
    public static readonly int[] AF_LEVELS = { 2, 4, 8, 16 };
    public static readonly string[] AF_LEVEL_NAMES = { "2×", "4×", "8×", "16×" };
    public static readonly string[] TESS_MODE_NAMES = { "AMD optimised", "Use app", "Override app" };
    public static readonly int[] TESS_LEVELS = { 1, 2, 4, 6, 8, 16, 32, 64 };
    public static readonly string[] TESS_LEVEL_NAMES = { "Off", "2×", "4×", "6×", "8×", "16×", "32×", "64×" };
    // Texture filtering quality, in the driver's order: 0 is High.
    public static readonly string[] TEXTURE_QUALITY_NAMES = { "High", "Standard", "Performance" };
    // Adrenalin's one-click bundles; 0 is whatever the switches say.
    public static readonly string[] PROFILE_NAMES = { "Custom", "HYPR-RX", "HYPR-RX Eco" };

    // From System32 and nowhere else. The program runs elevated, and on a
    // machine without the AMD driver a bare name would send Windows looking
    // through the current folder and every PATH entry for a DLL to load as
    // administrator.
    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADLXQueryFullVersion(out ulong version);
    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADLXQueryVersion(out IntPtr version);
    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADLXInitialize(ulong version, out IntPtr system);
    [DllImport("amdadlx64.dll", CallingConvention = CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADLXTerminate();

    // ADLX_RESULT: OK, ALREADY_ENABLED and ALREADY_INITIALIZED all mean done.
    static bool Done(int rc) { return rc >= 0 && rc <= 2; }

    static readonly object gate = new object();
    static IntPtr system;
    static DateTime failedAt = DateTime.MinValue;
    static string version = "";

    // A failure is not final: right after a driver update, a driver reset or
    // a resume from sleep the library can refuse once and answer a moment
    // later. It is asked again, but not more than every few seconds, so a
    // machine without the AMD driver pays one failed DLL load per wait and
    // not one per reading.
    const double RETRY_SECONDS = 5;

    static bool Open()
    {
        if (system != IntPtr.Zero) return true;
        if ((DateTime.UtcNow - failedAt).TotalSeconds < RETRY_SECONDS) return false;
        failedAt = DateTime.UtcNow;
        try
        {
            ulong full;
            if (ADLXQueryFullVersion(out full) != 0) return false;
            IntPtr v;
            if (ADLXQueryVersion(out v) == 0 && v != IntPtr.Zero) version = Marshal.PtrToStringAnsi(v);
            IntPtr s;
            if (ADLXInitialize(full, out s) != 0 || s == IntPtr.Zero) return false;
            system = s;
            failedAt = DateTime.MinValue;
            return true;
        }
        catch { return false; }
    }

    // Lets the library go: its threads and its connection to the driver. The
    // next Read opens it again, even if the last attempt failed. Called when
    // the window goes to the tray, for the same reason the working set is
    // trimmed there.
    public static void Close()
    {
        lock (gate)
        {
            failedAt = DateTime.MinValue;
            adlFailedAt = DateTime.MinValue;
            if (adl != IntPtr.Zero)
            {
                try { ADL2_Main_Control_Destroy(adl); } catch { }
                adl = IntPtr.Zero;
            }
            if (system == IntPtr.Zero) return;
            try { ADLXTerminate(); } catch { }
            system = IntPtr.Zero;
        }
    }

    public static string Version { get { return version; } }

    // ---------------------------------------------------------------- read

    public static RadeonState Read()
    {
        lock (gate)
        {
            if (!Open()) return null;
            try
            {
                using (Session s = new Session())
                {
                    RadeonState r = new RadeonState();
                    if (s.Gpu != IntPtr.Zero) r.Gpu = Text(s.Gpu, GPU_NAME);
                    if (s.Panel != IntPtr.Zero) r.Panel = Text(s.Panel, DISPLAY_NAME);

                    r.AntiLag = Switch(s.Open(ANTILAG));
                    IntPtr chill = s.Open(CHILL);
                    r.Chill = Ranged(chill, 5, 6);
                    if (r.Chill.Supported) r.Chill.Upper = Int(chill, 7);
                    r.Boost = Ranged(s.Open(BOOST), 5, 6);
                    r.Sharpening = Ranged(s.Open(SHARPENING), 5, 6);
                    r.FrameTarget = Ranged(s.Open(FRAME_TARGET), 5, 6);
                    IntPtr vsync = s.Open(VSYNC);
                    r.Vsync = Switch(vsync);
                    r.Vsync.Max = VSYNC_NAMES.Length - 1;
                    if (r.Vsync.Supported) r.Vsync.Value = Int(vsync, 5);
                    // The switches of these two come from the driver (see
                    // the ADL section); ADLX only adds Super Resolution's
                    // sharpness, and only while AMD Software answers it.
                    r.SuperResolution = Ranged(s.Open(SUPER_RESOLUTION), 6, 7);
                    RadeonSetting upscale = Upscale();
                    if (upscale != null) { r.SuperResolution.Supported = upscale.Supported; r.SuperResolution.On = upscale.On; }
                    r.FluidMotion = FrameGeneration() ?? Switch(s.Open(FLUID_MOTION));
                    r.ShaderCache = new RadeonSetting { Supported = Bool(s.Open(SHADER_CACHE), 3) };

                    r.FreeSync = Switch(s.Open(FREESYNC));
                    r.VirtualResolution = Switch(s.Open(VSR));
                    r.GpuScaling = Switch(s.Open(GPU_SCALING));
                    IntPtr mode = s.Open(SCALING_MODE);
                    r.ScalingMode = new RadeonSetting { Supported = Bool(mode, 3), Max = 2 };
                    if (r.ScalingMode.Supported) r.ScalingMode.Value = Int(mode, 4);
                    r.IntegerScaling = Switch(s.Open(INTEGER_SCALING));
                    IntPtr vari = s.Open(VARIBRIGHT);
                    r.VariBright = Switch(vari);
                    r.VariBright.Max = VARIBRIGHT_NAMES.Length - 1;
                    r.VariBright.Value = -1;
                    if (r.VariBright.Supported)
                        for (int i = 0; i < VARIBRIGHT_NAMES.Length; i++)
                            if (Bool(vari, VARIBRIGHT_IS + i)) { r.VariBright.Value = i; break; }

                    IntPtr colour = s.Open(COLOUR);
                    r.Hue = Colour(colour, COLOUR_HUE);
                    r.Saturation = Colour(colour, COLOUR_SATURATION);
                    r.Brightness = Colour(colour, COLOUR_BRIGHTNESS);
                    r.Contrast = Colour(colour, COLOUR_CONTRAST);
                    r.Temperature = Colour(colour, COLOUR_TEMPERATURE);

                    r.VideoResolution = Switch(s.Open(VIDEO_RESOLUTION));

                    // No ranges on these: the values are the lists above,
                    // and a level reads 0, the driver's "none", while its
                    // feature is not in use.
                    IntPtr aa = s.Open(ANTI_ALIASING);
                    r.AaMode = Choice(aa, 4);
                    r.AaLevel = Choice(aa, 5);
                    r.AaMethod = Choice(aa, 6);
                    r.Mlaa = Switch(s.Open(MLAA));
                    IntPtr af = s.Open(ANISOTROPIC);
                    r.Anisotropic = Switch(af);
                    if (r.Anisotropic.Supported) r.Anisotropic.Value = Int(af, 5);
                    IntPtr tess = s.Open(TESSELLATION);
                    r.TessMode = Choice(tess, 4);
                    r.TessLevel = Choice(tess, 5);

                    r.TextureQuality = UmdSetting(UMD_TEXTURE_QUALITY, true);
                    r.SurfaceFormat = UmdSetting(UMD_SURFACE_FORMAT, false);
                    r.TripleBuffering = UmdSetting(UMD_TRIPLE_BUFFERING, false);
                    return r;
                }
            }
            catch { return null; }
        }
    }

    // A plain switch: IsSupported in slot 3, IsEnabled in 4 on every one.
    static RadeonSetting Switch(IntPtr f)
    {
        RadeonSetting r = new RadeonSetting();
        if (f == IntPtr.Zero) return r;
        r.Supported = Bool(f, 3);
        r.On = r.Supported && Bool(f, 4);
        return r;
    }

    // A switch with a number: the range and the value are in slots that
    // differ from one interface to the next.
    static RadeonSetting Ranged(IntPtr f, int rangeSlot, int valueSlot)
    {
        RadeonSetting r = Switch(f);
        if (!r.Supported) return r;
        Range range = RangeOf(f, rangeSlot);
        r.Min = range.Min; r.Max = range.Max; r.Step = Math.Max(1, range.Step);
        r.Value = Int(f, valueSlot);
        return r;
    }

    // A number with no switch of its own: a mode or a level, on an interface
    // whose only IsSupported is slot 3.
    static RadeonSetting Choice(IntPtr f, int valueSlot)
    {
        RadeonSetting r = new RadeonSetting();
        if (f == IntPtr.Zero) return r;
        r.Supported = Bool(f, 3);
        if (r.Supported) r.Value = Int(f, valueSlot);
        r.On = r.Supported;
        return r;
    }

    // One of the five colour controls: supported, range and value follow
    // each other from the control's first slot.
    static RadeonSetting Colour(IntPtr f, int first)
    {
        RadeonSetting r = new RadeonSetting();
        if (f == IntPtr.Zero) return r;
        r.Supported = Bool(f, first);
        if (!r.Supported) return r;
        Range range = RangeOf(f, first + 1);
        r.Min = range.Min; r.Max = range.Max; r.Step = Math.Max(1, range.Step);
        r.Value = Int(f, first + 2);
        r.On = true;
        return r;
    }

    // --------------------------------------------------------------- write

    // Turns a setting on or off and says whether the driver now reports it
    // that way.
    public static bool Set(RadeonSwitch which, bool on)
    {
        if (which == RadeonSwitch.SurfaceFormat) lock (gate) return UmdWrite(UMD_SURFACE_FORMAT, on ? 1 : 0);
        if (which == RadeonSwitch.TripleBuffering) lock (gate) return UmdWrite(UMD_TRIPLE_BUFFERING, on ? 1 : 0);

        // The driver's own switches first, where ADL has them: they do not
        // need AMD Software. ADLX is the way only if ADL does not answer.
        if (which == RadeonSwitch.FluidMotion || which == RadeonSwitch.SuperResolution)
        {
            lock (gate)
            {
                bool frames = which == RadeonSwitch.FluidMotion;
                RadeonSetting now = frames ? FrameGeneration() : Upscale();
                if (now != null)
                {
                    if (!now.Supported) return false;
                    if (!(frames ? SetFrameGeneration(on) : SetUpscale(on))) return false;
                    // Adrenalin turns GPU scaling on with Super Resolution
                    // (measured): the game's lower resolution has to reach
                    // the Radeon's scaler, not the panel's. Left on when
                    // Super Resolution goes off, as Adrenalin leaves it.
                    if (!frames && on)
                    {
                        RadeonState s = Read();
                        if (s != null && s.GpuScaling.Supported && !s.GpuScaling.On) Set(RadeonSwitch.GpuScaling, true);
                    }
                    return true;
                }
            }
        }

        Feature where; int setSlot;
        switch (which)
        {
            case RadeonSwitch.AntiLag:           where = ANTILAG;          setSlot = 5; break;
            case RadeonSwitch.Chill:             where = CHILL;            setSlot = 8; break;
            case RadeonSwitch.Boost:             where = BOOST;            setSlot = 7; break;
            case RadeonSwitch.Sharpening:        where = SHARPENING;       setSlot = 7; break;
            case RadeonSwitch.FrameTarget:       where = FRAME_TARGET;     setSlot = 7; break;
            case RadeonSwitch.SuperResolution:   where = SUPER_RESOLUTION; setSlot = 5; break;
            case RadeonSwitch.FluidMotion:       where = FLUID_MOTION;     setSlot = 5; break;
            case RadeonSwitch.FreeSync:          where = FREESYNC;         setSlot = 5; break;
            case RadeonSwitch.VirtualResolution: where = VSR;              setSlot = 5; break;
            case RadeonSwitch.GpuScaling:        where = GPU_SCALING;      setSlot = 5; break;
            case RadeonSwitch.IntegerScaling:    where = INTEGER_SCALING;  setSlot = 5; break;
            case RadeonSwitch.VariBright:        where = VARIBRIGHT;       setSlot = 5; break;
            case RadeonSwitch.VideoResolution:   where = VIDEO_RESOLUTION; setSlot = 5; break;
            case RadeonSwitch.Mlaa:              where = MLAA;             setSlot = 5; break;
            case RadeonSwitch.Anisotropic:       where = ANISOTROPIC;      setSlot = 6; break;
            default: return false;
        }
        lock (gate)
        {
            if (!Open()) return false;
            try
            {
                using (Session s = new Session())
                {
                    IntPtr f = s.Open(where);
                    if (f == IntPtr.Zero || !Bool(f, 3)) return false;
                    if (!Done(Call<FSetBool>(f, setSlot)(f, (byte)(on ? 1 : 0)))) return false;
                    return Bool(f, 4) == on;
                }
            }
            catch { return false; }
        }
    }

    // Writes a number and says whether the driver now reports that number.
    // Values outside the range the driver gave are not sent.
    public static bool Set(RadeonNumber which, int value)
    {
        Feature where; int getSlot, setSlot;
        // The colour controls each have their own IsSupported, two slots
        // before their getter; everything else has one, in slot 3.
        int colour = -1;
        switch (which)
        {
            case RadeonNumber.ChillMin:                 where = CHILL;            getSlot = 6;  setSlot = 9;  break;
            case RadeonNumber.ChillMax:                 where = CHILL;            getSlot = 7;  setSlot = 10; break;
            case RadeonNumber.BoostResolution:          where = BOOST;            getSlot = 6;  setSlot = 8;  break;
            case RadeonNumber.Sharpness:                where = SHARPENING;       getSlot = 6;  setSlot = 8;  break;
            case RadeonNumber.FrameTarget:              where = FRAME_TARGET;     getSlot = 6;  setSlot = 8;  break;
            case RadeonNumber.SuperResolutionSharpness: where = SUPER_RESOLUTION; getSlot = 7;  setSlot = 8;  break;
            case RadeonNumber.VsyncMode:                where = VSYNC;            getSlot = 5;  setSlot = 6;  break;
            case RadeonNumber.ScalingMode:              where = SCALING_MODE;     getSlot = 4;  setSlot = 5;  break;
            case RadeonNumber.AaMode:                   where = ANTI_ALIASING;    getSlot = 4;  setSlot = 7;  break;
            case RadeonNumber.AaLevel:                  where = ANTI_ALIASING;    getSlot = 5;  setSlot = 8;  break;
            case RadeonNumber.AaMethod:                 where = ANTI_ALIASING;    getSlot = 6;  setSlot = 9;  break;
            case RadeonNumber.AnisotropicLevel:         where = ANISOTROPIC;      getSlot = 5;  setSlot = 7;  break;
            case RadeonNumber.TessMode:                 where = TESSELLATION;     getSlot = 4;  setSlot = 6;  break;
            case RadeonNumber.TessLevel:                where = TESSELLATION;     getSlot = 5;  setSlot = 7;  break;
            case RadeonNumber.Hue:        colour = COLOUR_HUE;         where = COLOUR; getSlot = colour + 2; setSlot = colour + 3; break;
            case RadeonNumber.Saturation:  colour = COLOUR_SATURATION;  where = COLOUR; getSlot = colour + 2; setSlot = colour + 3; break;
            case RadeonNumber.Brightness:  colour = COLOUR_BRIGHTNESS;  where = COLOUR; getSlot = colour + 2; setSlot = colour + 3; break;
            case RadeonNumber.Contrast:    colour = COLOUR_CONTRAST;    where = COLOUR; getSlot = colour + 2; setSlot = colour + 3; break;
            case RadeonNumber.Temperature: colour = COLOUR_TEMPERATURE; where = COLOUR; getSlot = colour + 2; setSlot = colour + 3; break;
            case RadeonNumber.VariBrightLevel: return SetVariBrightLevel(value);
            case RadeonNumber.TextureQuality:
                if (value < 0 || value >= TEXTURE_QUALITY_NAMES.Length) return false;
                lock (gate) return UmdWrite(UMD_TEXTURE_QUALITY, value);
            default: return false;
        }
        lock (gate)
        {
            if (!Open()) return false;
            try
            {
                using (Session s = new Session())
                {
                    IntPtr f = s.Open(where);
                    if (f == IntPtr.Zero) return false;
                    if (!Bool(f, colour >= 0 ? colour : 3)) return false;
                    if (!InRange(f, which, getSlot, value)) return false;
                    if (!Done(Call<FSetInt>(f, setSlot)(f, value))) return false;
                    return Int(f, getSlot) == value;
                }
            }
            catch { return false; }
        }
    }

    // The ranges the driver publishes, applied before writing: the enum ones
    // are fixed by the headers, the others are asked of the interface.
    static bool InRange(IntPtr f, RadeonNumber which, int getSlot, int value)
    {
        switch (which)
        {
            case RadeonNumber.VsyncMode: return value >= 0 && value < VSYNC_NAMES.Length;
            case RadeonNumber.ScalingMode: return value >= 0 && value < SCALING_NAMES.Length;
            case RadeonNumber.AaMode: return value >= 0 && value < AA_MODE_NAMES.Length;
            case RadeonNumber.AaMethod: return value >= 0 && value < AA_METHOD_NAMES.Length;
            case RadeonNumber.TessMode: return value >= 0 && value < TESS_MODE_NAMES.Length;
            case RadeonNumber.AaLevel: return Array.IndexOf(AA_LEVELS, value) >= 0;
            case RadeonNumber.AnisotropicLevel: return Array.IndexOf(AF_LEVELS, value) >= 0;
            case RadeonNumber.TessLevel: return Array.IndexOf(TESS_LEVELS, value) >= 0;
        }
        int rangeSlot;
        switch (which)
        {
            case RadeonNumber.ChillMin: case RadeonNumber.ChillMax:
            case RadeonNumber.BoostResolution: case RadeonNumber.Sharpness:
            case RadeonNumber.FrameTarget:
                rangeSlot = 5; break;
            case RadeonNumber.SuperResolutionSharpness: rangeSlot = 6; break;
            default: rangeSlot = getSlot - 1; break;    // the colour controls
        }
        Range r = RangeOf(f, rangeSlot);
        if (r.Max <= r.Min || value < r.Min || value > r.Max) return false;
        return r.Step <= 1 || (value - r.Min) % r.Step == 0;
    }

    // Vari-Bright has no level number: it has five Set methods without
    // arguments and five IsCurrent ones, brightest first.
    static bool SetVariBrightLevel(int level)
    {
        if (level < 0 || level >= VARIBRIGHT_NAMES.Length) return false;
        lock (gate)
        {
            if (!Open()) return false;
            try
            {
                using (Session s = new Session())
                {
                    IntPtr f = s.Open(VARIBRIGHT);
                    if (f == IntPtr.Zero || !Bool(f, 3)) return false;
                    if (!Done(Call<FCall>(f, VARIBRIGHT_SET + level)(f))) return false;
                    return Bool(f, VARIBRIGHT_IS + level);
                }
            }
            catch { return false; }
        }
    }

    // Throws away the compiled shaders the driver keeps for every game.
    // They are rebuilt the next time each game runs, which is slower once.
    public static bool ResetShaderCache()
    {
        lock (gate)
        {
            if (!Open()) return false;
            try
            {
                using (Session s = new Session())
                {
                    IntPtr f = s.Open(SHADER_CACHE);
                    if (f == IntPtr.Zero || !Bool(f, 3)) return false;
                    return Done(Call<FCall>(f, 4)(f));
                }
            }
            catch { return false; }
        }
    }

    // ------------------------------------------------------------- HYPR-RX

    // Adrenalin's one-click bundles, made of switches this page already has
    // (AMD's description, amd.com/en/products/software/adrenalin/hypr-rx):
    // HYPR-RX is Anti-Lag, Boost, Super Resolution and Fluid Motion Frames;
    // HYPR-RX Eco is Chill, Super Resolution and Fluid Motion Frames, without
    // Boost or Anti-Lag, which would turn Chill off. A switch the GPU does not
    // have is left out rather than failing the whole profile.
    public static int ProfileOf(RadeonState s)
    {
        if (s == null) return 0;
        bool frames = s.FluidMotion.On || !s.FluidMotion.Supported;
        if (s.AntiLag.On && s.Boost.On && s.SuperResolution.On && frames) return 1;
        if (s.Chill.On && s.SuperResolution.On && frames && !s.Boost.On && !s.AntiLag.On) return 2;
        return 0;
    }

    // Applies HYPR-RX (1) or HYPR-RX Eco (2), or goes back to Custom (0), and
    // says whether the state now reads that profile.
    //
    // Custom works the way Adrenalin's does: leaving it for a bundle writes
    // the switches down, and choosing it again puts them back. Without this
    // Custom could not be chosen at all once a bundle was on - the selection
    // follows the switches, and they still read HYPR-RX. A bundle that does
    // not fully take is undone, so a half-applied state is never what Custom
    // remembers next time.
    public static bool ApplyProfile(int profile)
    {
        bool remembered;
        return ApplyProfile(profile, out remembered);
    }

    // remembered: for Custom, whether the switches came from what was written
    // down, rather than the bundle simply being switched off.
    public static bool ApplyProfile(int profile, out bool remembered)
    {
        remembered = false;
        RadeonState s = Read();
        if (s == null || profile < 0 || profile > 2) return false;
        int now = ProfileOf(s);
        if (profile == 0) return now == 0 || RestoreCustom(s, now, out remembered);

        bool saved = now == 0 && RememberCustom(s);
        if (profile == 1)
        {
            if (s.AntiLag.Supported) Set(RadeonSwitch.AntiLag, true);
            if (s.Boost.Supported) Set(RadeonSwitch.Boost, true);
        }
        else
        {
            if (s.Boost.On) Set(RadeonSwitch.Boost, false);
            if (s.AntiLag.On) Set(RadeonSwitch.AntiLag, false);
            if (s.Chill.Supported) Set(RadeonSwitch.Chill, true);
        }
        if (s.SuperResolution.Supported) Set(RadeonSwitch.SuperResolution, true);
        if (s.FluidMotion.Supported) Set(RadeonSwitch.FluidMotion, true);

        RadeonState after = Read();
        if (after != null && ProfileOf(after) == profile) return true;
        if (saved) RestoreCustom(after ?? s, ProfileOf(after ?? s), out remembered);
        return false;
    }

    // Forgets what Custom would put back. Called when the switches are seen
    // reading Custom: from then on, what was written down is out of date.
    public static void ForgetCustom()
    {
        try { if (System.IO.File.Exists(CustomFile())) System.IO.File.Delete(CustomFile()); } catch { }
    }

    // The switches a bundle moves, in the order Custom puts them back. GPU
    // scaling is among them because Super Resolution turns it on; Chill is
    // last because Boost and Anti-Lag going on turn it off.
    static readonly RadeonSwitch[] BUNDLE =
    {
        RadeonSwitch.SuperResolution, RadeonSwitch.FluidMotion, RadeonSwitch.AntiLag,
        RadeonSwitch.Boost, RadeonSwitch.GpuScaling, RadeonSwitch.Chill
    };

    static RadeonSetting Of(RadeonState s, RadeonSwitch which)
    {
        switch (which)
        {
            case RadeonSwitch.SuperResolution: return s.SuperResolution;
            case RadeonSwitch.FluidMotion: return s.FluidMotion;
            case RadeonSwitch.AntiLag: return s.AntiLag;
            case RadeonSwitch.Boost: return s.Boost;
            case RadeonSwitch.GpuScaling: return s.GpuScaling;
            case RadeonSwitch.Chill: return s.Chill;
            default: throw new ArgumentException("not a bundle switch: " + which);
        }
    }

    // Kept beside the other settings so it survives a restart: one
    // "Switch=0|1" line per switch.
    static string CustomFile() { return System.IO.Path.Combine(Settings.Folder(), "radeon-custom.txt"); }

    // Says whether it was written. A write that fails also removes the old
    // copy, so Custom falls back to switching the bundle off rather than
    // putting back something older.
    static bool RememberCustom(RadeonState s)
    {
        string text = "";
        foreach (RadeonSwitch w in BUNDLE)
            if (Of(s, w).Supported) text += w + "=" + (Of(s, w).On ? 1 : 0) + Environment.NewLine;
        try { System.IO.File.WriteAllText(CustomFile(), text); return true; }
        catch { ForgetCustom(); return false; }
    }

    // What Custom puts back: the switches written down when the bundle went
    // on, or with nothing written down, the bundle's own switches off. GPU
    // scaling is then left alone: how it was before is not known.
    static Dictionary<RadeonSwitch, bool> CustomSwitches(int from, out bool remembered)
    {
        Dictionary<RadeonSwitch, bool> want = new Dictionary<RadeonSwitch, bool>();
        try
        {
            if (System.IO.File.Exists(CustomFile()))
                foreach (string line in System.IO.File.ReadAllLines(CustomFile()))
                {
                    string[] kv = line.Split('=');
                    RadeonSwitch w;
                    if (kv.Length == 2 && Enum.TryParse(kv[0].Trim(), out w) && Array.IndexOf(BUNDLE, w) >= 0)
                        want[w] = kv[1].Trim() == "1";
                }
        }
        catch { }
        remembered = want.Count > 0;
        if (remembered) return want;

        want[RadeonSwitch.SuperResolution] = false;
        want[RadeonSwitch.FluidMotion] = false;
        if (from == 1) { want[RadeonSwitch.AntiLag] = false; want[RadeonSwitch.Boost] = false; }
        else want[RadeonSwitch.Chill] = false;
        return want;
    }

    // Off first, then on, each in BUNDLE's order. Done when the state reads
    // Custom; what was written down is used once and forgotten.
    static bool RestoreCustom(RadeonState s, int from, out bool remembered)
    {
        Dictionary<RadeonSwitch, bool> want = CustomSwitches(from, out remembered);
        foreach (bool on in new[] { false, true })
        {
            foreach (RadeonSwitch w in BUNDLE)
            {
                bool wanted;
                RadeonSetting now = Of(s, w);
                if (want.TryGetValue(w, out wanted) && wanted == on && now.Supported && now.On != on)
                    Set(w, on);
            }
            s = Read() ?? s;
        }
        ForgetCustom();
        return ProfileOf(s) == 0;
    }

    // ----------------------------------------------------------------- UMD
    //
    // Three older 3D options neither ADLX nor ADL offers: texture filtering
    // quality, surface format optimization, OpenGL triple buffering. The
    // driver keeps them as text in the adapter's UMD key - "1" stored as the
    // bytes 31 00 - next to the anti-aliasing and tessellation values ADLX
    // writes there, and its user-mode half reads them when a game starts, so
    // a change reaches the next game launched. Each has a "not applicable"
    // flag in the adapter key, set by the driver when the GPU lacks it.
    //
    // Read on the 83M0: TFQ = 1 with TFQ_DEF = 1; SurfaceFormatReplacements
    // = 0; EnableTripleBuffering = 0; their _NA flags all clear. TFQ's
    // numbers - 0 high, 1 standard, 2 performance - are the community's
    // reading of AMD's driver, and agree with Adrenalin's default, Standard,
    // being the driver's default, 1. Writing needs administrator rights,
    // which Ananke runs with; without them the write is refused and says so.

    const string CLASS_KEY = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";

    struct UmdValue
    {
        public string Name, NotApplicable;
        public UmdValue(string name, string notApplicable) { Name = name; NotApplicable = notApplicable; }
    }

    static readonly UmdValue UMD_TEXTURE_QUALITY  = new UmdValue("TFQ", "TFQ_NA");
    static readonly UmdValue UMD_SURFACE_FORMAT   = new UmdValue("SurfaceFormatReplacements", "SurfaceFormatReplacements_NA");
    static readonly UmdValue UMD_TRIPLE_BUFFERING = new UmdValue("EnableTripleBuffering", "ogltriplebuffering_ui_component_na");

    static string adapterKey;

    // The Radeon's key under the display class, found once.
    static string AdapterKey()
    {
        if (adapterKey != null) return adapterKey;
        try
        {
            using (Microsoft.Win32.RegistryKey root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(CLASS_KEY))
            {
                if (root == null) return null;
                foreach (string sub in root.GetSubKeyNames())
                {
                    if (sub.Length != 4) continue;
                    try
                    {
                        using (Microsoft.Win32.RegistryKey k = root.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            string desc = "" + k.GetValue("DriverDesc"), provider = "" + k.GetValue("ProviderName");
                            if (desc.IndexOf("Radeon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                provider.IndexOf("Advanced Micro Devices", StringComparison.OrdinalIgnoreCase) >= 0)
                            { adapterKey = CLASS_KEY + "\\" + sub; break; }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }
        return adapterKey;
    }

    // The value as a number: ASCII digits in a binary value, a string, or a
    // DWORD. False when it is not there or not a number.
    static bool UmdRead(string name, out int value)
    {
        value = 0;
        string key = AdapterKey();
        if (key == null) return false;
        try
        {
            using (Microsoft.Win32.RegistryKey umd = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key + "\\UMD"))
            {
                object v = umd == null ? null : umd.GetValue(name);
                if (v is int) { value = (int)v; return true; }
                string text = v is byte[] ? System.Text.Encoding.ASCII.GetString((byte[])v) : v as string;
                return text != null && int.TryParse(text.Trim('\0', ' '), out value);
            }
        }
        catch { return false; }
    }

    static bool UmdNotApplicable(string name)
    {
        string key = AdapterKey();
        if (key == null) return true;
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key))
            {
                string v = ("" + (k == null ? "" : k.GetValue(name))).Trim().ToLowerInvariant();
                return v == "1" || v == "true";
            }
        }
        catch { return false; }
    }

    static RadeonSetting UmdSetting(UmdValue u, bool number)
    {
        RadeonSetting r = new RadeonSetting();
        int v;
        if (UmdNotApplicable(u.NotApplicable) || !UmdRead(u.Name, out v)) return r;
        r.Supported = true;
        r.On = v != 0;
        if (number) { r.Value = v; r.Min = 0; r.Max = TEXTURE_QUALITY_NAMES.Length - 1; }
        return r;
    }

    // Writes the number in the form the value already has - the same digits
    // as ASCII, followed by a NUL if the old one had it - and reads it back.
    // Only an existing value is written: one the driver did not create is
    // one it may not read.
    static bool UmdWrite(UmdValue u, int value)
    {
        string key = AdapterKey();
        if (key == null || UmdNotApplicable(u.NotApplicable)) return false;
        try
        {
            using (Microsoft.Win32.RegistryKey umd = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(key + "\\UMD", true))
            {
                if (umd == null) return false;
                object old = umd.GetValue(u.Name);
                if (old is byte[])
                {
                    byte[] was = (byte[])old, digits = System.Text.Encoding.ASCII.GetBytes(value.ToString());
                    bool nul = was.Length > 0 && was[was.Length - 1] == 0;
                    byte[] now = new byte[digits.Length + (nul ? 1 : 0)];
                    Array.Copy(digits, now, digits.Length);
                    umd.SetValue(u.Name, now, Microsoft.Win32.RegistryValueKind.Binary);
                }
                else if (old is string) umd.SetValue(u.Name, value.ToString(), Microsoft.Win32.RegistryValueKind.String);
                else if (old is int) umd.SetValue(u.Name, value, Microsoft.Win32.RegistryValueKind.DWord);
                else return false;
            }
            int back;
            return UmdRead(u.Name, out back) && back == value;
        }
        catch { return false; }   // UnauthorizedAccessException without administrator rights
    }

    // ----------------------------------------------------------------- ADL
    //
    // Fluid Motion Frames and Super Resolution, from the driver itself.
    //
    // Through ADLX both need AMD Software, the application: ADLX hands Super
    // Resolution to it ("RSR command failed because Radeon Settings is not
    // running", in amdadlx64.dll) and refuses to switch Fluid Motion Frames on
    // without it, administrator or not. Measured on the 83M0 with AMD
    // Software uninstalled. Every other setting on the page works without it.
    //
    // Under ADLX sits ADL, the older AMD Display Library, which the driver
    // ships as well (atiadlxx.dll in System32), and it has the two as driver
    // settings: ADL2_DriverFrameGeneration_* and ADL2_DriverUpscale_*. They
    // are exported but not in the public headers, so their shapes were found,
    // not read:
    //   - a Get handed buffers full of a marker byte writes exactly its
    //     structure. Checked first on ADL2_DELAG_Settings_Get, which is
    //     documented: it wrote six ints, as documented. The frame generation
    //     Get writes one int, the upscale Get two - ADL_DRIVERUPSCALE_SETTINGS,
    //     which ADL does document, {GlobalEnabled, ModeOverrideEnabled};
    //   - a Set takes the shape of its documented siblings (ADL2_DELAG_ and
    //     ADL2_BOOST_Settings_Set): context, adapter, the settings by value,
    //     the change reason by value, an error reason out. Structures of up
    //     to eight bytes travel in a register, so each is passed as a long.
    // Measured as a normal user, with AMD Software gone: each switch reads
    // back as written, and the driver's registry value follows it -
    // DrvFrameGenEnabled for frame generation, Gmx_RSREnabled for Super
    // Resolution, the same values AMD Software's own switches land in.
    //
    // What ADL does not have here is Super Resolution's sharpness, which AMD
    // Software kept for itself: that slider works only while it is running.

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr AdlMalloc(int size);

    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Main_Control_Create(AdlMalloc callback, int enumConnected, out IntPtr context);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Main_Control_Destroy(IntPtr context);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int count);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, IntPtr info, int size);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverFrameGenerationSupport_Get(IntPtr context, int adapter, out int supported);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverFrameGeneration_Settings_Get(IntPtr context, int adapter, out int enabled);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverFrameGeneration_Settings_Set(IntPtr context, int adapter, long settings, long reason, IntPtr error);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverUpscaleSupport_Get(IntPtr context, int adapter, out int supported);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverUpscale_Settings_Get(IntPtr context, int adapter, out long settings);
    [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int ADL2_DriverUpscale_Settings_Set(IntPtr context, int adapter, long settings, long reason, IntPtr error);

    // ADL hands memory it returns through this; kept in a field so the
    // collector never takes the delegate from under it.
    static readonly AdlMalloc adlMalloc = delegate(int size) { return Marshal.AllocHGlobal(size); };
    static IntPtr adl;
    static int adlAdapter = -1;
    static DateTime adlFailedAt = DateTime.MinValue;

    // AdapterInfo on Windows: 1572 bytes, the index at 4, the PCI vendor at
    // 276 (ADL writes 1002 for AMD), the present flag at 792.
    const int ADL_INFO_SIZE = 1572, ADL_INFO_INDEX = 4, ADL_INFO_VENDOR = 276, ADL_INFO_PRESENT = 792;

    // ADL: zero is OK, the positive codes are OK with a remark.
    static bool AdlDone(int rc) { return rc >= 0; }

    // Opens ADL once, like ADLX, and retries a failure on the same terms.
    // The adapter is the first present AMD one: ADL lists the 780M once per
    // display output, all the same GPU.
    static bool AdlOpen()
    {
        if (adl != IntPtr.Zero) return true;
        if ((DateTime.UtcNow - adlFailedAt).TotalSeconds < RETRY_SECONDS) return false;
        adlFailedAt = DateTime.UtcNow;
        adlAdapter = -1;
        IntPtr info = IntPtr.Zero, context = IntPtr.Zero;
        try
        {
            if (!AdlDone(ADL2_Main_Control_Create(adlMalloc, 1, out context))) return false;
            int count;
            if (!AdlDone(ADL2_Adapter_NumberOfAdapters_Get(context, out count)) || count <= 0 || count > 64) return false;
            info = Marshal.AllocHGlobal(ADL_INFO_SIZE * count);
            for (int i = 0; i < ADL_INFO_SIZE * count; i++) Marshal.WriteByte(info, i, 0);
            if (!AdlDone(ADL2_Adapter_AdapterInfo_Get(context, info, ADL_INFO_SIZE * count))) return false;
            for (int i = 0; i < count; i++)
            {
                IntPtr a = info + i * ADL_INFO_SIZE;
                if (Marshal.ReadInt32(a, ADL_INFO_VENDOR) == 1002 && Marshal.ReadInt32(a, ADL_INFO_PRESENT) != 0)
                { adlAdapter = Marshal.ReadInt32(a, ADL_INFO_INDEX); break; }
            }
            if (adlAdapter < 0) return false;
            adl = context;
            context = IntPtr.Zero;
            adlFailedAt = DateTime.MinValue;
            return true;
        }
        catch { return false; }
        finally
        {
            if (info != IntPtr.Zero) Marshal.FreeHGlobal(info);
            if (context != IntPtr.Zero) { try { ADL2_Main_Control_Destroy(context); } catch { } }
        }
    }

    // Driver frame generation (Fluid Motion Frames): supported and on, or
    // null when ADL does not answer and ADLX has to be asked instead.
    static RadeonSetting FrameGeneration()
    {
        try
        {
            if (!AdlOpen()) return null;
            int supported, enabled;
            if (!AdlDone(ADL2_DriverFrameGenerationSupport_Get(adl, adlAdapter, out supported))) return null;
            RadeonSetting r = new RadeonSetting { Supported = supported != 0 };
            if (r.Supported && AdlDone(ADL2_DriverFrameGeneration_Settings_Get(adl, adlAdapter, out enabled))) r.On = enabled != 0;
            return r;
        }
        catch { return null; }
    }

    // Driver upscaling (Super Resolution): supported and on, or null.
    static RadeonSetting Upscale()
    {
        try
        {
            if (!AdlOpen()) return null;
            int supported; long settings;
            if (!AdlDone(ADL2_DriverUpscaleSupport_Get(adl, adlAdapter, out supported))) return null;
            RadeonSetting r = new RadeonSetting { Supported = supported != 0 };
            if (r.Supported && AdlDone(ADL2_DriverUpscale_Settings_Get(adl, adlAdapter, out settings))) r.On = (int)settings != 0;
            return r;
        }
        catch { return null; }
    }

    // Change reason: GlobalEnabledChanged set, in the low int.
    const long ADL_GLOBAL_CHANGED = 1;

    static bool SetFrameGeneration(bool on)
    {
        IntPtr error = Marshal.AllocHGlobal(64);
        try
        {
            if (!AdlDone(ADL2_DriverFrameGeneration_Settings_Set(adl, adlAdapter, on ? 1 : 0, ADL_GLOBAL_CHANGED, error))) return false;
            RadeonSetting now = FrameGeneration();
            return now != null && now.On == on;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(error); }
    }

    // Only GlobalEnabled, the low int, is changed; ModeOverrideEnabled keeps
    // whatever the driver holds.
    static bool SetUpscale(bool on)
    {
        IntPtr error = Marshal.AllocHGlobal(64);
        try
        {
            long settings;
            if (!AdlDone(ADL2_DriverUpscale_Settings_Get(adl, adlAdapter, out settings))) return false;
            settings = (settings & ~0xFFFFFFFFL) | (on ? 1L : 0L);
            if (!AdlDone(ADL2_DriverUpscale_Settings_Set(adl, adlAdapter, settings, ADL_GLOBAL_CHANGED, error))) return false;
            RadeonSetting now = Upscale();
            return now != null && now.On == on;
        }
        catch { return false; }
        finally { Marshal.FreeHGlobal(error); }
    }

    // ------------------------------------------------------------- metrics

    // What the Radeon is doing now, read in under a millisecond once the
    // library is open, so the page can ask every second.
    //
    // Left out on purpose: the "GPU power" reading. Measured on the 83M0 it
    // follows the CPU package, not the graphics - it climbed from 13 to 23 W
    // under a load on the CPU alone while the Radeon sat at 2% - so on this
    // APU it is the package power the Performance page already shows, and
    // naming it the Radeon's would be wrong.
    public static RadeonMetrics Metrics()
    {
        RadeonMetrics m = new RadeonMetrics();
        lock (gate)
        {
            if (!Open()) return null;
            try
            {
                using (Session s = new Session())
                {
                    IntPtr support = s.Open(METRICS_SUPPORT), now = s.Open(METRICS);
                    if (support == IntPtr.Zero || now == IntPtr.Zero) return null;
                    double d; int i;
                    if (Bool(support, 3) && Done(Call<FDouble>(now, 4)(now, out d))) m.Load = d;
                    if (Bool(support, 4) && Done(Call<FInt>(now, 5)(now, out i))) m.Clock = i;
                    if (Bool(support, 5) && Done(Call<FInt>(now, 6)(now, out i))) m.MemoryClock = i;
                    if (Bool(support, 6) && Done(Call<FDouble>(now, 7)(now, out d))) m.Temperature = d;
                    if (Bool(support, 11) && Done(Call<FInt>(now, 12)(now, out i))) m.MemoryUsed = i;
                    // IADLXGPU.TotalVRAM: the dedicated share carved out of
                    // system memory, on an integrated GPU.
                    if (s.Gpu != IntPtr.Zero && Done(Call<FInt>(s.Gpu, 11)(s.Gpu, out i)) && i > 0) m.MemoryTotal = i;
                    return m;
                }
            }
            catch { return null; }
        }
    }

    // --------------------------------------------------------- the map

    // Where a setting lives: which service hands it out, at which slot, and
    // whether that getter wants the GPU, the panel, or nothing at all. The
    // last part is not uniform - Super Resolution and Fluid Motion Frames are
    // global, the other 3D settings are per GPU - and passing an argument a
    // getter does not take shifts its output pointer into the wrong register.
    struct Feature
    {
        public int Service, Slot, Arg;
        public Feature(int service, int slot, int arg) { Service = service; Slot = slot; Arg = arg; }
    }

    const int SVC_3D = 0, SVC_3D1 = 1, SVC_DISPLAY = 2, SVC_MEDIA = 3, SVC_PERF = 4;
    const int ARG_NONE = 0, ARG_GPU = 1, ARG_PANEL = 2;

    // IADLX3DSettingsServices (and ...1 for Fluid Motion Frames).
    static readonly Feature ANTILAG          = new Feature(SVC_3D, 3, ARG_GPU);
    static readonly Feature CHILL            = new Feature(SVC_3D, 4, ARG_GPU);
    static readonly Feature BOOST            = new Feature(SVC_3D, 5, ARG_GPU);
    static readonly Feature SHARPENING       = new Feature(SVC_3D, 6, ARG_GPU);
    static readonly Feature VSYNC            = new Feature(SVC_3D, 8, ARG_GPU);
    static readonly Feature FRAME_TARGET     = new Feature(SVC_3D, 9, ARG_GPU);
    static readonly Feature SUPER_RESOLUTION = new Feature(SVC_3D, 14, ARG_NONE);
    static readonly Feature SHADER_CACHE     = new Feature(SVC_3D, 15, ARG_GPU);
    static readonly Feature FLUID_MOTION     = new Feature(SVC_3D1, 17, ARG_NONE);
    static readonly Feature ANTI_ALIASING    = new Feature(SVC_3D, 10, ARG_GPU);
    static readonly Feature MLAA             = new Feature(SVC_3D, 11, ARG_GPU);
    static readonly Feature ANISOTROPIC      = new Feature(SVC_3D, 12, ARG_GPU);
    static readonly Feature TESSELLATION     = new Feature(SVC_3D, 13, ARG_GPU);
    // IADLXPerformanceMonitoringServices: the current readings, and which of
    // them this GPU reports.
    static readonly Feature METRICS          = new Feature(SVC_PERF, 18, ARG_GPU);
    static readonly Feature METRICS_SUPPORT  = new Feature(SVC_PERF, 21, ARG_GPU);
    // IADLXDisplayServices.
    static readonly Feature FREESYNC         = new Feature(SVC_DISPLAY, 9, ARG_PANEL);
    static readonly Feature VSR              = new Feature(SVC_DISPLAY, 10, ARG_PANEL);
    static readonly Feature GPU_SCALING      = new Feature(SVC_DISPLAY, 11, ARG_PANEL);
    static readonly Feature SCALING_MODE     = new Feature(SVC_DISPLAY, 12, ARG_PANEL);
    static readonly Feature INTEGER_SCALING  = new Feature(SVC_DISPLAY, 13, ARG_PANEL);
    static readonly Feature COLOUR           = new Feature(SVC_DISPLAY, 16, ARG_PANEL);
    static readonly Feature VARIBRIGHT       = new Feature(SVC_DISPLAY, 19, ARG_PANEL);
    // IADLXMultimediaServices.
    static readonly Feature VIDEO_RESOLUTION = new Feature(SVC_MEDIA, 5, ARG_GPU);

    // IADLXDisplayCustomColor: four slots per control - supported, range,
    // get, set - hue first and temperature last.
    const int COLOUR_HUE = 3, COLOUR_SATURATION = 7, COLOUR_BRIGHTNESS = 11,
              COLOUR_CONTRAST = 15, COLOUR_TEMPERATURE = 19;
    // IADLXDisplayVariBright: IsCurrent* from slot 6, Set* from slot 11.
    const int VARIBRIGHT_IS = 6, VARIBRIGHT_SET = 11;
    // IADLXGPU.Name, IADLXGPU.Type, IADLXDisplay.Name, .DisplayType,
    // .ConnectorType.
    const int GPU_NAME = 7, GPU_TYPE = 5, DISPLAY_NAME = 6, DISPLAY_TYPE = 4, DISPLAY_CONNECTOR = 5;
    const int GPUTYPE_DISCRETE = 2, DISPLAY_TYPE_LCD_PANEL = 3, CONNECTOR_EDP = 15;

    // Everything one operation takes from the library, released together in
    // reverse order when it ends. The services, the GPU and the panel are
    // fetched the first time they are needed and only then.
    sealed class Session : IDisposable
    {
        readonly List<IntPtr> held = new List<IntPtr>();
        IntPtr s3d, s3d1, display, media, perf, gpu, panel;
        bool gpuLooked, panelLooked;

        IntPtr Hold(IntPtr p) { if (p != IntPtr.Zero) held.Add(p); return p; }

        public void Dispose()
        {
            for (int i = held.Count - 1; i >= 0; i--) { try { Release(held[i]); } catch { } }
            held.Clear();
        }

        IntPtr Service(int which)
        {
            switch (which)
            {
                case SVC_3D:
                    if (s3d == IntPtr.Zero) s3d = Hold(Get(system, 7));
                    return s3d;
                case SVC_3D1:
                    if (s3d1 == IntPtr.Zero && Service(SVC_3D) != IntPtr.Zero)
                        s3d1 = Hold(Query(s3d, "IADLX3DSettingsServices1"));
                    return s3d1;
                case SVC_DISPLAY:
                    if (display == IntPtr.Zero) display = Hold(Get(system, 3));
                    return display;
                case SVC_MEDIA:
                    if (media == IntPtr.Zero)
                    {
                        IntPtr system2 = Hold(Query(system, "IADLXSystem2"));
                        if (system2 != IntPtr.Zero) media = Hold(Get(system2, 4));
                    }
                    return media;
                case SVC_PERF:
                    if (perf == IntPtr.Zero) perf = Hold(Get(system, 9));
                    return perf;
            }
            return IntPtr.Zero;
        }

        // The discrete Radeon if there is one, since that is where games
        // run; otherwise the first, which here is the only one.
        public IntPtr Gpu
        {
            get
            {
                if (gpuLooked) return gpu;
                gpuLooked = true;
                IntPtr list = Hold(Get(system, 1));
                if (list == IntPtr.Zero) return gpu;
                uint n = Call<FSize>(list, 3)(list);
                for (uint i = 0; i < n && i < 8; i++)
                {
                    IntPtr g = Hold(At(list, i));
                    if (g == IntPtr.Zero) continue;
                    if (gpu == IntPtr.Zero || Int(g, GPU_TYPE) == GPUTYPE_DISCRETE) gpu = g;
                }
                return gpu;
            }
        }

        // The built-in screen: the eDP connection or the LCD panel, and
        // nothing else. With the lid closed and a monitor on a Radeon port
        // that monitor is the only display listed; falling back to it would
        // send the colour, scaling and Vari-Bright writes, and the blanking
        // that comes with some of them, to a screen the page does not claim
        // to drive. Without the panel the Screen view is simply unavailable.
        public IntPtr Panel
        {
            get
            {
                if (panelLooked) return panel;
                panelLooked = true;
                IntPtr services = Service(SVC_DISPLAY);
                if (services == IntPtr.Zero) return panel;
                IntPtr list = Hold(Get(services, 4));
                if (list == IntPtr.Zero) return panel;
                uint n = Call<FSize>(list, 3)(list);
                for (uint i = 0; i < n && i < 8; i++)
                {
                    IntPtr d = Hold(At(list, i));
                    if (d == IntPtr.Zero) continue;
                    if (Int(d, DISPLAY_CONNECTOR) == CONNECTOR_EDP || Int(d, DISPLAY_TYPE) == DISPLAY_TYPE_LCD_PANEL)
                    { panel = d; break; }
                }
                return panel;
            }
        }

        public IntPtr Open(Feature f)
        {
            IntPtr services = Service(f.Service);
            if (services == IntPtr.Zero) return IntPtr.Zero;
            if (f.Arg == ARG_NONE) return Hold(Get(services, f.Slot));
            IntPtr arg = f.Arg == ARG_GPU ? Gpu : Panel;
            if (arg == IntPtr.Zero) return IntPtr.Zero;
            IntPtr p;
            if (!Done(Call<FGetFor>(services, f.Slot)(services, arg, out p))) return IntPtr.Zero;
            return Hold(p);
        }
    }

    // -------------------------------------------------------- the calls

    [StructLayout(LayoutKind.Sequential)] struct Range { public int Min, Max, Step; }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FCall(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate uint FSize(IntPtr self);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGet(IntPtr self, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FGetFor(IntPtr self, IntPtr arg, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FAt(IntPtr self, uint index, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FQuery(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string iid, out IntPtr result);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FBool(IntPtr self, out byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FInt(IntPtr self, out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FDouble(IntPtr self, out double value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FRange(IntPtr self, out Range value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSetBool(IntPtr self, byte value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int FSetInt(IntPtr self, int value);

    // One delegate per function address and signature, made once. Keyed by
    // both because the linker may fold identical method bodies of different
    // interfaces into one address.
    static class Stubs<T> where T : class
    {
        public static readonly Dictionary<IntPtr, T> Made = new Dictionary<IntPtr, T>();
    }

    static T Call<T>(IntPtr self, int slot) where T : class
    {
        IntPtr fn = Marshal.ReadIntPtr(Marshal.ReadIntPtr(self), slot * IntPtr.Size);
        T d;
        if (!Stubs<T>.Made.TryGetValue(fn, out d))
        {
            d = (T)(object)Marshal.GetDelegateForFunctionPointer(fn, typeof(T));
            Stubs<T>.Made[fn] = d;
        }
        return d;
    }

    static void Release(IntPtr p) { if (p != IntPtr.Zero) Call<FCall>(p, 1)(p); }

    static IntPtr Get(IntPtr self, int slot)
    {
        if (self == IntPtr.Zero) return IntPtr.Zero;
        IntPtr p;
        return Done(Call<FGet>(self, slot)(self, out p)) ? p : IntPtr.Zero;
    }

    static IntPtr At(IntPtr list, uint index)
    {
        IntPtr p;
        return Done(Call<FAt>(list, 11)(list, index, out p)) ? p : IntPtr.Zero;
    }

    static IntPtr Query(IntPtr self, string iid)
    {
        if (self == IntPtr.Zero) return IntPtr.Zero;
        IntPtr p;
        return Done(Call<FQuery>(self, 2)(self, iid, out p)) ? p : IntPtr.Zero;
    }

    static bool Bool(IntPtr f, int slot)
    {
        if (f == IntPtr.Zero) return false;
        byte b;
        return Done(Call<FBool>(f, slot)(f, out b)) && b != 0;
    }

    static int Int(IntPtr f, int slot)
    {
        if (f == IntPtr.Zero) return 0;
        int v;
        return Done(Call<FInt>(f, slot)(f, out v)) ? v : 0;
    }

    static Range RangeOf(IntPtr f, int slot)
    {
        Range r;
        if (f == IntPtr.Zero || !Done(Call<FRange>(f, slot)(f, out r))) return new Range();
        return r;
    }

    static string Text(IntPtr f, int slot)
    {
        IntPtr p;
        if (!Done(Call<FGet>(f, slot)(f, out p)) || p == IntPtr.Zero) return "";
        return (Marshal.PtrToStringAnsi(p) ?? "").Trim();
    }
}

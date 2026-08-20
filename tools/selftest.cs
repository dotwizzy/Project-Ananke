// selftest.cs - reads every value the hardware layer offers and prints it.
//
// The point is not to test the code in the abstract but to put the numbers
// next to each other on the machine in front of you: if a reading is wrong,
// it is usually obvious here and invisible in the window.
//
// Build and run through tools\selftest.ps1. It needs elevation, like the
// program itself.

using System;

static class SelfTest
{
    static void Main()
    {
        // Same reason the program itself does this: on an Italian machine the
        // numbers would print with commas and stop matching the rest.
        System.Threading.Thread.CurrentThread.CurrentCulture =
            System.Globalization.CultureInfo.InvariantCulture;

        Console.WriteLine();
        Console.WriteLine("  Project Ananke - hardware layer self test");
        Console.WriteLine();

        Line("elevated", Firmware.Elevated());
        Line("firmware channel", Firmware.Available() ? "answering" : "SILENT");

        if (!Firmware.Available())
        {
            Console.WriteLine();
            Console.WriteLine("  The Lenovo WMI classes report no instance.");
            Console.WriteLine("  Without elevation that is expected, and nothing below would be real.");
            Console.WriteLine();
            return;
        }

        Section("Profile");
        int wire = Firmware.WireProfile();
        Line("wire value", wire);
        Line("profile", Name(Firmware.Profile()));
        Line("supported mask", "0x" + Firmware.SupportedProfiles().ToString("X"));
        Line("custom profile", Firmware.SupportsCustomProfile());

        Section("Sensors");
        double[] t = Firmware.Temperatures();
        Line("cpu temperature", t[0] + " C");
        Line("gpu temperature", t[1] + " C");
        Line("board temperature", t[2] + " C");

        int[] fans = Firmware.FanSpeeds();
        if (fans == null) Line("fans", "no answer");
        else
        {
            Line("cpu fan", fans[0] + " rpm");
            Line("gpu fan", fans[1] + " rpm");
        }
        Line("full speed", Firmware.FanFullSpeed());

        Section("Power budget, current profile");
        int[] cpu = Firmware.CpuPowerBudget();
        if (cpu != null)
        {
            Line("cpu sustained", cpu[0] + " W");
            Line("cpu short term", cpu[1] + " W");
            Line("cpu peak", cpu[2] + " W");
            Line("cpu temp limit", cpu[3] + " C");
        }
        int[] gpu = Firmware.GpuPowerBudget();
        if (gpu != null)
        {
            Line("gpu cTGP", gpu[0] + " W");
            Line("gpu PPAB", gpu[1] + " W");
            Line("gpu dynamic boost", gpu[2] + " W");
        }

        Section("Power budget, per profile");
        Console.WriteLine("                              quiet  balanced   perf.  custom   room to move");
        Budget("cpu sustained", Firmware.BASE_CPU_LONG_TERM);
        Budget("cpu short term", Firmware.BASE_CPU_SHORT_TERM);
        Budget("cpu peak", Firmware.BASE_CPU_PEAK);
        Budget("cpu temp limit", Firmware.BASE_CPU_TEMP_LIMIT);
        Budget("gpu cTGP", Firmware.BASE_GPU_CTGP);
        Budget("gpu PPAB", Firmware.BASE_GPU_PPAB);
        Budget("gpu dynamic boost", Firmware.BASE_GPU_DYNAMIC_BOOST);
        Budget("gpu temp limit", Firmware.BASE_GPU_TEMP_LIMIT);

        Section("Fan curve");
        ushort[] ladder = FanCurveShape.SpeedLadder();
        Line("speed ladder", ladder == null ? "unknown" : string.Join(" ", Strings(ladder)));
        foreach (FanCurveShape.Pair p in FanCurveShape.Pairs())
        {
            Console.WriteLine("    {0,-8} sensor {1} -> fan {2}   {3}-{4} rpm",
                              p.Name, p.SensorId, p.FanId, p.MinSpeed, p.MaxSpeed);
            Console.WriteLine("             steps  {0}",
                              p.Steps == null ? "unknown" : string.Join(" ", Strings(p.Steps)));
            ushort[] active = Firmware.FanCurve(p.SensorId, p.FanId);
            Console.WriteLine("             active {0}",
                              active == null ? "no answer" : string.Join(" ", Strings(active)));
        }

        Section("Lighting");
        Line("backlight level", Firmware.BacklightLevel());
        Line("backlight on", Firmware.BacklightOn());

        Section("Graphics");
        Line("switching supported", Firmware.SupportsGraphicsSwitching());
        Line("graphics mode", Firmware.GraphicsMode());
        Line("discrete gpu", Firmware.DiscreteGpuId());
        Line("driving the screen", Firmware.GraphicsMode() >= 0
                                   ? (DisplayAdapter.Current() == 1 ? "discrete" : "integrated")
                                   : "unknown");
        double[] nv = Nvml.Read();
        if (nv == null) Line("nvml", "unavailable");
        else
        {
            Line("nvml temperature", nv[0] + " C");
            Line("nvml load", nv[1] + " %");
            Line("nvml clock", nv[2] + " MHz");
        }

        Section("Keys");
        Line("win key lock supported", Firmware.SupportsWindowsKeyLock());
        Line("win key locked", Firmware.WindowsKeyLocked());
        Line("touchpad locked", Firmware.TouchpadLocked());

        Section("System");
        Line("cpu load", Sys.CpuLoad() + " %");
        Line("cpu clock", Sys.CpuMhz() + " MHz");
        double[] ram = Sys.Ram();
        Line("ram", Gb(ram[0]) + " of " + Gb(Sys.RamInstalled()) + " GB");
        double[] disk = Sys.Disk();
        Line("disk", Gb(disk[0]) + " of " + Gb(disk[1]) + " GB");
        double[] battery = Sys.Battery();
        Line("battery", battery[0] + " %, " + (battery[1] == 1 ? "on mains" : "on battery"));

        Console.WriteLine();
    }

    static void Budget(string name, uint baseId)
    {
        Capabilities.Limit custom = Capabilities.Get(Firmware.IdFor(baseId, Firmware.WIRE_CUSTOM));
        string room;
        if (custom.Choices != null) room = "one of " + string.Join("/", Ints(custom.Choices));
        else if (custom.Adjustable) room = custom.Min + ".." + custom.Max + " step " + custom.Step;
        else room = "fixed";

        Console.WriteLine("    {0,-24} {1,6} {2,9} {3,7} {4,7}   {5}",
            name,
            Firmware.Budget(baseId, Firmware.WIRE_QUIET),
            Firmware.Budget(baseId, Firmware.WIRE_BALANCED),
            Firmware.Budget(baseId, Firmware.WIRE_PERFORMANCE),
            Firmware.Budget(baseId, Firmware.WIRE_CUSTOM),
            room);
    }

    static string[] Ints(int[] values)
    {
        string[] s = new string[values.Length];
        for (int i = 0; i < values.Length; i++) s[i] = values[i].ToString();
        return s;
    }

    static string[] Strings(ushort[] values)
    {
        string[] s = new string[values.Length];
        for (int i = 0; i < values.Length; i++) s[i] = values[i].ToString();
        return s;
    }

    static string Gb(double bytes) { return Math.Round(bytes / 1073741824.0, 1).ToString(); }

    static string Name(int profile)
    {
        switch (profile)
        {
            case 0: return "quiet";
            case 1: return "balanced";
            case 2: return "performance";
            case 3: return "extreme";
            case 4: return "custom";
            default: return "unknown";
        }
    }

    static void Section(string title)
    {
        Console.WriteLine();
        Console.WriteLine("  -- " + title + " " + new string('-', Math.Max(0, 50 - title.Length)));
    }

    static void Line(string name, object value)
    {
        Console.WriteLine("    {0,-24} {1}", name, value == null ? "<null>" : value.ToString());
    }
}

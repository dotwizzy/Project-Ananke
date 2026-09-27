// PowerMeter.cs - what the machine actually draws, not what it is allowed.
//
// Until 3.0 every "watts" figure on screen was a limit: the profile's
// budget, read from the capability table. Three real meters exist on this
// machine and none of them needs a driver:
//
//   - the CPU package, through the Windows "Energy Meter" counters. On this
//     Ryzen they are the RAPL channels, published by the Energy Metering
//     Interface in picowatt-hours. Measured on the 83M0: 55 W under a
//     sixteen-thread load in Balanced, whose sustained limit is 65 W;
//   - the discrete GPU, through NVML's power reading;
//   - the whole machine while on battery, through the battery's own
//     discharge rate in root\wmi.
//
// Each meter answers -1 when it has nothing honest to say.

using System;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;

static class PowerMeter
{
    // Joules per counter unit: one picowatt-hour is 3.6e-9 J.
    const double JOULES_PER_PWH = 3.6e-9;

    static PerformanceCounter package;
    static bool packageTried;
    static long lastEnergy = -1;
    static double lastWatts = -1;
    static Stopwatch lastTime;
    static readonly object gate = new object();

    // Watts from two energy readings in picowatt-hours taken `seconds`
    // apart. A counter that went backwards (reset, wrap) or an interval too
    // short to mean anything gives -1.
    public static double WattsFromEnergy(long before, long after, double seconds)
    {
        if (before < 0 || after < before || seconds < 0.2) return -1;
        return (after - before) * JOULES_PER_PWH / seconds;
    }

    // The CPU package, averaged since the previous call. The first call only
    // primes the meter and answers -1.
    public static double CpuWatts()
    {
        lock (gate)
        {
            try
            {
                if (!packageTried)
                {
                    packageTried = true;
                    PerformanceCounterCategory c = new PerformanceCounterCategory("Energy Meter");
                    foreach (string name in c.GetInstanceNames())
                        if (name.EndsWith("_PKG", StringComparison.OrdinalIgnoreCase))
                        { package = new PerformanceCounter("Energy Meter", "Energy", name, true); break; }
                }
                if (package == null) return -1;

                // Two readings asked for close together (a page change and
                // the timer) would measure an interval too short to mean
                // anything: the last figure stands until half a second has
                // passed, and the baseline is not moved.
                if (lastTime != null && lastTime.Elapsed.TotalSeconds < 0.5) return lastWatts;

                long energy = package.RawValue;
                double watts = -1;
                if (lastTime != null) watts = WattsFromEnergy(lastEnergy, energy, lastTime.Elapsed.TotalSeconds);
                lastEnergy = energy;
                lastTime = Stopwatch.StartNew();
                // Anything above what this chassis can feed the CPU is a
                // glitch in the counter, not a reading.
                if (watts >= 0 && watts <= 200) lastWatts = watts;
                return lastWatts;
            }
            catch { package = null; return -1; }
        }
    }

    // The discrete GPU's board power, or -1.
    public static double GpuWatts()
    {
        return Nvml.PowerWatts();
    }

    public struct BatteryInfo
    {
        public int DesignMWh, FullMWh, RemainingMWh, Cycles;
        public double Watts;        // positive: drawing from the battery; negative: charging
        public bool OnMains, Charging;
        public string Model, Maker;

        // Wear against the design capacity, 0 when the battery still holds
        // more than it was built for (a new one often does).
        public double WearPercent
        {
            get { return DesignMWh > 0 && FullMWh > 0 ? Math.Max(0, 100.0 * (DesignMWh - FullMWh) / DesignMWh) : -1; }
        }

        public double HealthPercent
        {
            get { return DesignMWh > 0 && FullMWh > 0 ? 100.0 * FullMWh / DesignMWh : -1; }
        }
    }

    // Everything the battery reports. Fields it does not report stay 0.
    public static BatteryInfo Battery()
    {
        BatteryInfo b = new BatteryInfo();
        b.Watts = double.NaN;
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM BatteryStaticData").Get())
            {
                b.DesignMWh = ToInt(o["DesignedCapacity"]);
                b.Model = o["DeviceName"] as string;
                b.Maker = o["ManufactureName"] as string;
                break;
            }
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM BatteryFullChargedCapacity").Get())
            { b.FullMWh = ToInt(o["FullChargedCapacity"]); break; }
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM BatteryCycleCount").Get())
            { b.Cycles = ToInt(o["CycleCount"]); break; }
            foreach (ManagementObject o in new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM BatteryStatus").Get())
            {
                b.OnMains = o["PowerOnline"] is bool && (bool)o["PowerOnline"];
                b.Charging = o["Charging"] is bool && (bool)o["Charging"];
                b.RemainingMWh = ToInt(o["RemainingCapacity"]);
                int discharge = ToInt(o["DischargeRate"]), charge = ToInt(o["ChargeRate"]);
                if (discharge > 0) b.Watts = discharge / 1000.0;
                else if (charge > 0) b.Watts = -charge / 1000.0;
                else b.Watts = 0;
                break;
            }
        }
        catch { }
        return b;
    }

    static int ToInt(object v)
    {
        try { return v == null ? 0 : Convert.ToInt32(v); } catch { return 0; }
    }
}

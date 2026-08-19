// Hardware.cs - strato hardware di Project Ananke.
//
// Estratto tale e quale da OmenBridge.cs, che era il ponte della GUI Python:
// tutto quello che c e qui dentro e gia stato verificato sulla macchina.
// Cambia solo chi lo chiama: prima un processo separato via stdin, ora
// direttamente la finestra, nello stesso processo. Meno RAM, meno pezzi.
//
// Legge comandi riga per riga da stdin e risponde con una riga JSON su stdout.
// Lo avvia il finto modulo pydbus: un processo solo, vivo quanto la GUI, cosi
// non si lancia PowerShell a ogni lettura.
//
// Sostituisce quello che su Fedora fanno il modulo kernel hp-wmi e hwmon:
//   ventole / profilo / RGB / MUX -> WMI del BIOS HP (hpqBIntM)
//   temperature                   -> zone termiche ACPI (root\wmi)
//   temperatura CPU               -> CLI dell SDK Ryzen Master (vedi sotto)
//   GPU                           -> nvml.dll, senza avviare nvidia-smi
//   carico e frequenza CPU        -> GetSystemTimes e CallNtPowerInformation
//   RAM / disco / batteria        -> API Win32 dirette, niente WMI
//
// Va eseguito elevato: hpqBIntM e le zone ACPI non sono leggibili altrimenti.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Temperatura della CPU.
//
// Su Fedora arriva da k10temp via hwmon. Su Windows non c e un equivalente
// senza driver: MSAcpi_ThermalZoneTemperature su questa macchina non e
// implementata (torna zero sensori) e il modulo MSR di PawnIO copre solo Intel.
//
// L SDK di AMD Ryzen Master pero e gia installato e porta con se una CLI
// funzionante. GetCurrentTemperature e deprecata e rimanda a GetPMTableData,
// che nella sua uscita include comunque la riga della temperatura.
static class Ryzen
{
    // Percorso ricavato da Windows, non scritto a mano: su un altro computer
    // "Program Files" puo stare su un altro disco o avere un altro nome.
    static readonly string CLI = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        @"AMD\RyzenMasterSDK\AMDRyzenMasterCLI\bin-prebuilt\AMDRyzenMasterCLI.exe");
    static double ultima; static DateTime quando = DateTime.MinValue;
    static readonly Regex RE = new Regex(@"GetCurrentTemperature[\s\.]+([0-9]+[\.,][0-9]+)\s*Celsius",
                                         RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // La CLI di Ryzen Master, se lanciata senza privilegi, non fallisce in
    // silenzio: apre una finestra di errore "Access Denied". Lanciata dal
    // ponte dentro la GUI significa un popup in faccia all'utente. Quindi
    // prima si controlla, e se non siamo elevati non la si chiama affatto.
    static bool? elevato;
    static bool Elevato()
    {
        if (elevato == null)
        {
            try
            {
                var id = System.Security.Principal.WindowsIdentity.GetCurrent();
                elevato = new System.Security.Principal.WindowsPrincipal(id)
                    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { elevato = false; }
        }
        return elevato.Value;
    }

    public static double Temperatura()
    {
        if (!Elevato()) return 0;
        // Qui si avvia un processo esterno, che costa molto piu di una lettura
        // WMI: la GUI aggiorna ogni secondo ma la temperatura non cambia cosi
        // in fretta, quindi 2,5 s di cache.
        if ((DateTime.UtcNow - quando).TotalMilliseconds < 2500) return ultima;
        quando = DateTime.UtcNow;
        try
        {
            if (!File.Exists(CLI)) return ultima;
            var psi = new ProcessStartInfo(CLI, "--api GetPMTableData")
            {
                UseShellExecute = false, RedirectStandardOutput = true,
                RedirectStandardError = true, CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(CLI)
            };
            using (var p = Process.Start(psi))
            {
                string txt = p.StandardOutput.ReadToEnd();
                if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } }
                var m = RE.Match(txt);
                if (m.Success)
                    ultima = double.Parse(m.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
            }
        }
        catch { }
        return ultima;
    }
}

static class Wmi
{
    const uint GAMING = 0x20008, BACKLIGHT = 0x20009, SCRITTURA = 0x02;
    static readonly byte[] SIGN = { 0x53, 0x45, 0x43, 0x55 };
    static ManagementObject istanza;

    static ManagementObject Istanza()
    {
        if (istanza == null)
            istanza = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM hpqBIntM")
                      .Get().Cast<ManagementObject>().FirstOrDefault();
        return istanza;
    }

    // Un lucchetto solo per tutto il canale: da quando le letture girano su
    // un thread di fondo, un click puo arrivare mentre il giro periodico sta
    // gia parlando col BIOS, e l istanza WMI e una sola e condivisa.
    static readonly object serratura = new object();

    public static byte[] Chiama(uint famiglia, uint tipo, byte[] dati)
    {
        lock (serratura)
        try
        {
            var ist = Istanza();
            if (ist == null) return null;
            ManagementObject inp = new ManagementClass(@"root\wmi", "hpqBDataIn", null).CreateInstance();
            inp["Sign"] = SIGN;
            inp["Command"] = famiglia;
            inp["CommandType"] = tipo;
            inp["Size"] = (uint)(dati == null ? 0 : dati.Length);
            inp["hpqBData"] = (dati == null || dati.Length == 0) ? new byte[128] : dati;
            ManagementBaseObject p = ist.GetMethodParameters("hpqBIOSInt128");
            p["InData"] = inp;
            var o = (ManagementBaseObject)ist.InvokeMethod("hpqBIOSInt128", p, null)["OutData"];
            if (Convert.ToUInt32(o["rwReturnCode"]) != 0) return null;
            return (byte[])o["Data"];
        }
        catch { return null; }
    }

    public static int[] Ventole()
    {
        byte[] r = Chiama(GAMING, 0x2D, new byte[] { 0 });
        return r == null ? null : new int[] { r[0], r[1] };
    }
    public static bool MaxFan()          { byte[] r = Chiama(GAMING, 0x26, null); return r != null && r[0] != 0; }
    public static void MaxFan(bool on)   { Chiama(GAMING, 0x27, new[] { on ? (byte)1 : (byte)0 }); }
    public static void Profilo(byte m)   { Chiama(GAMING, 0x1A, new byte[] { 0xFF, m }); }
    public static void Luci(bool on)     { Chiama(BACKLIGHT, 0x05, new byte[] { on ? (byte)0xE4 : (byte)0x64, 0, 0, 0 }); }
    public static bool LuciAccese()
    {
        byte[] r = Chiama(BACKLIGHT, 0x04, new byte[4]);
        return r != null && r[0] == 0xE4;
    }

    // Le quattro zone come stanno adesso, lette dalla stessa tabella che si
    // riscrive: mostrare il colore vero e meglio che ricordare l'ultimo
    // impostato, perche il BIOS lo conserva anche fra un riavvio e l'altro.
    public static int[] Zone()
    {
        byte[] t = Chiama(BACKLIGHT, 0x02, new byte[128]);
        if (t == null) return null;
        var z = new int[4];
        for (int i = 0; i < 4; i++)
            z[i] = (t[25 + i * 3] << 16) | (t[26 + i * 3] << 8) | t[27 + i * 3];
        return z;
    }

    // Una zona sola: si rilegge la tabella, si tocca il terzetto giusto e si
    // riscrive tutta. Una scrittura parziale non esiste.
    public static void ColoreZona(int zona, int rgb)
    {
        byte[] t = Chiama(BACKLIGHT, 0x02, new byte[128]);
        if (t == null || zona < 0 || zona > 3) return;
        t[25 + zona * 3] = (byte)(rgb >> 16);
        t[26 + zona * 3] = (byte)(rgb >> 8);
        t[27 + zona * 3] = (byte)rgb;
        Chiama(BACKLIGHT, 0x03, t);
        Luci(true);
    }

    public static void Colore(int rgb)
    {
        // Ricetta allineata al worker, che e quella verificata sulla macchina:
        //   - la lettura passa un buffer da 128 byte, non zero
        //   - si scrivono QUATTRO zone, non otto
        // Il driver Linux dichiara RGB_ZONE_COUNT 8 perche copre tutta la
        // famiglia OMEN/Victus, ma questo firmware e "FourZoneWithNumpad":
        // scrivendone 8 si sporcano 12 byte oltre la fine della tabella e il
        // BIOS scarta l'intera scrittura. Rispondeva 0 e non cambiava niente.
        byte[] t = Chiama(BACKLIGHT, 0x02, new byte[128]);
        if (t == null) return;
        for (int z = 0; z < 4; z++)
        {
            t[25 + z * 3] = (byte)(rgb >> 16); t[25 + z * 3 + 1] = (byte)(rgb >> 8); t[25 + z * 3 + 2] = (byte)rgb;
        }
        Chiama(BACKLIGHT, 0x03, t);
        Luci(true);
    }
    // cTGP e PPAB: struct da 4 byte {ctgp, ppab, dstate, temp_rallentamento}
    // letta con 0x21. Sono i watt extra concessi alla RTX sotto carico.
    // Super Key Lock: blocca il tasto Windows durante il gioco. Non passa
    // dalla famiglia gaming ma da HPWMI_GAMING_KEY (0x2000B) usata come
    // "command", con commandtype 0 e un byte di dato. Lo dice il driver
    // hp-rgb-lighting.c del repo Linux, che la usa allo stesso modo.
    // Blocco del tasto Windows: SI LEGGE, NON SI SCRIVE.
    //
    // Qui c'era una chiamata inventata (`0x2000B` con commandtype 0) usata sia
    // per leggere sia per scrivere: essendo identiche, il giro di lettura ogni
    // secondo scriveva "spento" e disattivava il blocco appena acceso con
    // Fn+F10. Sembrava che il tasto non funzionasse; funzionava, era l'app a
    // spegnerlo.
    //
    // Nel driver Linux (drivers/platform/x86/hp/hp-wmi.c) per questa funzione
    // NON esiste alcun comando WMI: ci sono solo due eventi in tabella,
    //     { KE_IGNORE, 0x21a4  },  Win Lock On
    //     { KE_IGNORE, 0x121a4 },  Win Lock Off
    // Il blocco lo fa l'EC da solo e al sistema arriva solo la notifica, sullo
    // stesso canale hpqBEvnt dei tasti OMEN. Lo stato quindi si insegue con
    // gli eventi e si ricorda fra un avvio e l'altro.
    // Su questa macchina il tasto manda EventID 4 con EventData 0 in TUTTI e
    // due i sensi: e una notifica di commutazione, non uno stato. I codici
    // 0x21a4/0x121a4 della tabella del driver Linux qui non arrivano mai.
    // Quindi lo stato si ribalta a ogni evento e si ricorda su disco.
    public const int EVENTO_WINLOCK = 4;
    public static byte[] ModiGpu() { return Chiama(GAMING, 0x21, new byte[4]); }

    public static bool Mux(bool discreta)
    {
        byte[] d = { discreta ? (byte)1 : (byte)0, 0, 0, 0 };
        return Chiama(SCRITTURA, 0x52, d) != null || Chiama(0x01, 0x52, d) != null;
    }

    public static Dictionary<string, double> Temperature()
    {
        var r = new Dictionary<string, double>();
        try
        {
            foreach (ManagementObject z in new ManagementObjectSearcher(
                        @"root\wmi", "SELECT * FROM MSAcpi_ThermalZoneTemperature").Get())
            {
                string nome = (string)z["InstanceName"];
                nome = nome.Substring(nome.LastIndexOf('\\') + 1).Replace("_0", "");
                double c = Convert.ToDouble(z["CurrentTemperature"]) / 10.0 - 273.15;
                // Sotto i 15 gradi e' spazzatura: TZ1 ogni tanto risponde 0,1 C.
                // Meglio non mostrare un sensore che inventare una temperatura.
                if (c > 15 && c < 130) r[nome] = Math.Round(c, 1);
            }
        }
        catch { }
        return r;
    }
}

static class Sistema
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

    static ulong pIdle, pTot;
    public static double CpuCarico()
    {
        FILETIME i, k, u;
        if (!GetSystemTimes(out i, out k, out u)) return 0;
        ulong idle = ((ulong)i.H << 32) | i.L, kern = ((ulong)k.H << 32) | k.L, usr = ((ulong)u.H << 32) | u.L;
        ulong tot = kern + usr;
        double v = 0;
        if (pTot != 0 && tot > pTot) v = (1.0 - (double)(idle - pIdle) / (tot - pTot)) * 100.0;
        pIdle = idle; pTot = tot;
        return Math.Max(0, Math.Min(100, Math.Round(v, 1)));
    }

    public static double CpuMhz()
    {
        int n = Environment.ProcessorCount, sz = Marshal.SizeOf(typeof(PPI));
        IntPtr buf = Marshal.AllocHGlobal(sz * n);
        try
        {
            CallNtPowerInformation(11, IntPtr.Zero, 0, buf, (uint)(sz * n));
            double s = 0;
            for (int j = 0; j < n; j++)
                s += ((PPI)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + j * sz), typeof(PPI))).CurrentMhz;
            return Math.Round(s / n, 0);
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    public static double[] Ram()
    {
        var m = new MEMORYSTATUSEX(); m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
        GlobalMemoryStatusEx(ref m);
        return new[] { (double)(m.ullTotalPhys - m.ullAvailPhys), (double)m.ullTotalPhys, (double)m.dwMemoryLoad };
    }
    // La RAM installata sul telaio, non quella che il sistema si vede
    // assegnata: il firmware se ne riserva un pezzo e il totale sembrerebbe
    // sbagliato (31,3 invece di 32).
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);
    public static double RamInstallata()
    {
        ulong kb = 0;
        try { GetPhysicallyInstalledSystemMemory(out kb); } catch { }
        return kb * 1024.0;
    }

    public static double[] Disco()
    {
        ulong lib, tot, totLib;
        // Il disco di sistema, non "C:" per forza: non e detto che Windows sia
        // installato li.
        string radice = Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.System));
        GetDiskFreeSpaceEx(radice, out lib, out tot, out totLib);
        return new[] { (double)(tot - totLib), (double)tot };
    }
    public static double[] Batteria()
    {
        SPS s; GetSystemPowerStatus(out s);
        return new double[] { s.BatteryLifePercent == 255 ? -1 : s.BatteryLifePercent, s.ACLineStatus };
    }
}

static class Nvml
{
    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")] static extern int Init();
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")] static extern int Handle(uint i, out IntPtr d);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")] static extern int Temp(IntPtr d, int sensore, out uint t);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")] static extern int Util(IntPtr d, out Utilizzo u);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")] static extern int Clock(IntPtr d, int tipo, out uint c);
    [StructLayout(LayoutKind.Sequential)] struct Utilizzo { public uint gpu, memoria; }

    static bool pronto; static IntPtr dev; static bool provato;
    static void Prepara()
    {
        if (provato) return;
        provato = true;
        try { pronto = Init() == 0 && Handle(0, out dev) == 0; } catch { pronto = false; }
    }
    // Ultimi valori buoni. Le chiamate nvml possono fallire (o non essere
    // supportate nello stato corrente della GPU): senza questa memoria la
    // variabile resta a zero e pubblicheremmo quello zero come se fosse una
    // misura. E cosi che il clock risultava 0 MHz mentre nvidia-smi ne
    // leggeva 1575.
    static double ultimaTemp, ultimoClock;

    public static double[] Leggi()
    {
        Prepara();
        if (!pronto) return null;
        uint t = 0, c = 0; Utilizzo u = new Utilizzo();
        try
        {
            if (Temp(dev, 0, out t) == 0) ultimaTemp = t;

            double carico = 0;
            if (Util(dev, out u) == 0) carico = u.gpu;

            // Solo il graphics clock (0). Il ripiego sul tipo 1 era sbagliato:
            // restituiva 8152 MHz, cioe il clock della memoria, che per un
            // core GPU e un valore impossibile. Meglio tenere l'ultimo valore
            // buono che pubblicarne uno assurdo, e comunque si scarta tutto
            // cio che esce dall'intervallo plausibile.
            if (Clock(dev, 0, out c) == 0 && c > 0 && c < 4000) ultimoClock = c;

            return new double[] { ultimaTemp, carico, ultimoClock };
        }
        catch { return null; }
    }
}

// Utilizzo complessivo delle GPU secondo Windows.
//
// nvml vede solo la RTX. Ma in modalita ibrida il desktop lo disegna la
// Radeon 610M integrata: a riposo la RTX e allo 0% mentre l'integrata sta al
// 20% e passa. Mostrare solo la NVIDIA significa mostrare zero quasi sempre.
// I contatori "GPU Engine" di Windows coprono entrambe le schede.
static class GpuWin
{
    static double ultimo; static DateTime quando = DateTime.MinValue;

    public static double CaricoTotale()
    {
        // Enumerare le istanze costa: sono una per processo e per motore.
        // Con la cache la si paga una volta ogni due secondi.
        if ((DateTime.UtcNow - quando).TotalMilliseconds < 2000) return ultimo;
        quando = DateTime.UtcNow;
        try
        {
            var cat = new PerformanceCounterCategory("GPU Engine");
            var contatori = new List<PerformanceCounter>();
            foreach (string ist in cat.GetInstanceNames())
            {
                // Solo i motori 3D e compute: sommare anche copy e video
                // gonfierebbe il totale ben oltre il 100%.
                if (ist.IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0 &&
                    ist.IndexOf("engtype_Compute", StringComparison.OrdinalIgnoreCase) < 0) continue;
                contatori.Add(new PerformanceCounter("GPU Engine", "Utilization Percentage", ist, true));
            }
            // Sono contatori a frazione: la prima chiamata stabilisce solo il
            // punto di partenza e vale sempre zero. Serve un secondo
            // campionamento a distanza di un attimo, altrimenti il totale
            // risulta 0% anche con la GPU al lavoro.
            foreach (var pc in contatori) { try { pc.NextValue(); } catch { } }
            System.Threading.Thread.Sleep(120);
            double somma = 0;
            foreach (var pc in contatori)
            {
                try { somma += pc.NextValue(); } catch { }
                pc.Dispose();
            }
            ultimo = Math.Min(100.0, somma);
        }
        catch { }
        return ultimo;
    }
}


// Quale scheda sta pilotando lo schermo. Il BIOS non sa rileggere lo stato
// del MUX - lo dice il driver stesso - quindi l'unica via e guardare chi ha
// una risoluzione valorizzata: in Hybrid e la Radeon integrata, in Discrete
// e la RTX. La risposta si tiene in cache: cambia solo dopo un riavvio.
static class MuxStato
{
    static int stato = -1;   // 0 hybrid, 1 discrete, -1 sconosciuto

    public static int Attuale()
    {
        if (stato >= 0) return stato;
        try
        {
            foreach (ManagementObject v in new ManagementObjectSearcher(
                        "SELECT Name, CurrentHorizontalResolution FROM Win32_VideoController").Get())
            {
                object r = v["CurrentHorizontalResolution"];
                if (r == null || Convert.ToInt32(r) == 0) continue;
                string n = (v["Name"] ?? "").ToString().ToUpperInvariant();
                if (n.Contains("NVIDIA") || n.Contains("RTX")) { stato = 1; return stato; }
                if (n.Contains("RADEON") || n.Contains("AMD"))  { stato = 0; return stato; }
            }
        }
        catch { }
        return stato;
    }
}

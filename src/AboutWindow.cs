// AboutWindow.cs - what this machine is, and what is talking to it.
//
// This used to be a MessageBox, which is the one part of the program that
// looked like it came from somewhere else: grey, square, system font, a blue
// circle with an "i" in it. A control panel that draws its own rings and
// pills has no business handing that to anybody.
//
// It is also the page that matters most in a bug report. Everything Ananke
// knows about a firmware was measured on ONE machine, so the first question
// about any strange behaviour is which machine it is - model, machine type,
// BIOS, CPU, memory, both graphics adapters, the Windows build. All of it is
// read here rather than typed, and it can be copied out in one click.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

class AboutWindow : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool GetPhysicallyInstalledSystemMemory(out ulong kb);

    PictureBox badge;
    Label title, motto, edition, privacy;
    Card cardMachine, cardProgram;
    DataRow[] machineRows, programRows;
    PillButton buttonCopy, buttonClose;

    const float REF_W = 620f, REF_H = 560f;

    readonly List<string[]> machine = new List<string[]>();
    readonly List<string[]> program = new List<string[]>();

    public AboutWindow()
    {
        Text = "About Project Ananke";
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

        HandleCreated += delegate
        {
            int dark = SystemTheme.Light ? 0 : 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            int corners = 2;
            DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };

        try { Icon = Assets.Icon(); } catch { }

        badge = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom };
        try { badge.Image = Image.FromFile(Assets.File("logo.png")); } catch { }

        title = new Label { Text = "Project Ananke", AutoSize = true, ForeColor = Theme.Text };
        edition = new Label
        {
            Text = Version.Number + " — " + Version.Edition,
            AutoSize = true, ForeColor = Theme.Purple
        };
        motto = new Label { Text = Version.Description, AutoSize = true, ForeColor = Theme.Faint };

        Gather();

        cardMachine = new Card { Title = "THIS MACHINE" };
        machineRows = Rows(cardMachine, machine);
        cardProgram = new Card { Title = "ANANKE SUPPORT" };
        programRows = Rows(cardProgram, program);

        privacy = new Label
        {
            Text = "Privacy: serial number and personal files are not included.",
            AutoSize = true,
            ForeColor = Theme.Faint
        };

        buttonCopy = new PillButton { Caption = "Copy diagnostic summary" };
        buttonCopy.Click += delegate { Copy(); };
        buttonClose = new PillButton { Caption = "Close", Primary = true };
        buttonClose.Click += delegate { Close(); };

        Controls.Add(badge); Controls.Add(title); Controls.Add(edition); Controls.Add(motto);
        Controls.Add(cardMachine); Controls.Add(cardProgram);
        Controls.Add(privacy);
        Controls.Add(buttonCopy); Controls.Add(buttonClose);

        Shown += delegate { Arrange(); };
        Arrange();
    }

    static DataRow[] Rows(Card card, List<string[]> items)
    {
        DataRow[] rows = new DataRow[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            rows[i] = new DataRow
            {
                Caption = items[i][0],
                Value = items[i][1],
                Divider = i < items.Count - 1
            };
            card.Controls.Add(rows[i]);
        }
        return rows;
    }

    // ---------------------------------------------------------- the facts

    void Gather()
    {
        string manufacturer = "", model = "", family = "";
        Read("SELECT * FROM Win32_ComputerSystem", delegate(ManagementObject o)
        {
            manufacturer = Str(o["Manufacturer"]);
            model = Str(o["Model"]);
            family = Str(o["SystemFamily"]);
        });

        string bios = "", biosDate = "";
        Read("SELECT * FROM Win32_BIOS", delegate(ManagementObject o)
        {
            bios = Str(o["SMBIOSBIOSVersion"]);
            string raw = Str(o["ReleaseDate"]);
            // WMI dates arrive as yyyymmddhhmmss and nobody wants to read
            // that.
            if (raw.Length >= 8)
                biosDate = raw.Substring(6, 2) + "/" + raw.Substring(4, 2) + "/" + raw.Substring(0, 4);
        });

        string cpu = ""; int cores = 0, threads = 0;
        Read("SELECT * FROM Win32_Processor", delegate(ManagementObject o)
        {
            if (cpu.Length > 0) return;
            cpu = Str(o["Name"]);
            cores = Int(o["NumberOfCores"]);
            threads = Int(o["NumberOfLogicalProcessors"]);
        });

        ulong ramKb = 0;
        try { GetPhysicallyInstalledSystemMemory(out ramKb); } catch { }
        string ramSpeed = "", ramKind = "";
        int sticks = 0;
        Read("SELECT * FROM Win32_PhysicalMemory", delegate(ManagementObject o)
        {
            sticks++;
            if (ramSpeed.Length == 0)
            {
                int speed = Int(o["Speed"]);
                if (speed > 0) ramSpeed = speed + " MT/s";
                ramKind = MemoryKind(Int(o["SMBIOSMemoryType"]));
            }
        });

        List<string> adapters = new List<string>();
        string refresh = "";
        Read("SELECT * FROM Win32_VideoController", delegate(ManagementObject o)
        {
            string name = Str(o["Name"]);
            if (name.Length > 0) adapters.Add(name);
            int hz = Int(o["CurrentRefreshRate"]);
            int wide = Int(o["CurrentHorizontalResolution"]);
            int high = Int(o["CurrentVerticalResolution"]);
            if (hz > 0 && wide > 0 && refresh.Length == 0)
                refresh = wide + " × " + high + " at " + hz + " Hz";
        });

        string windows = "", build = "";
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                       @"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                if (k != null)
                {
                    windows = (k.GetValue("ProductName") ?? "").ToString();
                    string display = (k.GetValue("DisplayVersion") ?? "").ToString();
                    string current = (k.GetValue("CurrentBuild") ?? "").ToString();
                    object ubr = k.GetValue("UBR");
                    build = current + (ubr == null ? "" : "." + ubr);
                    if (display.Length > 0) windows += " " + display;
                    // Windows 11 still calls itself 10 in the registry; the
                    // build number is what actually tells them apart.
                    int number;
                    if (int.TryParse(current, out number) && number >= 22000)
                        windows = windows.Replace("Windows 10", "Windows 11");
                }
        }
        catch { }

        Add(machine, "Model", (family.Length > 0 ? family : model));
        Add(machine, "Machine type", model);
        Add(machine, "Vendor", manufacturer);
        Add(machine, "BIOS", bios + (biosDate.Length > 0 ? "   ·   " + biosDate : ""));
        Add(machine, "Processor", cpu);
        Add(machine, "Cores", cores > 0 ? cores + " cores · " + threads + " threads" : "");
        Add(machine, "Memory", (ramKb > 0 ? (ramKb / 1048576) + " GB" : "")
                             + (sticks > 0 ? " · " + sticks + (sticks == 1 ? " module" : " modules") : "")
                             + (ramKind.Length > 0 ? " · " + ramKind : "")
                             + (ramSpeed.Length > 0 ? " · " + ramSpeed : ""));
        // One row per adapter. Two graphics cards on one line is a line that
        // does not fit on any window worth having, and this machine has two.
        for (int i = 0; i < adapters.Count; i++)
            Add(machine, i == 0 ? "Graphics" : "", Tidy(adapters[i]));
        Add(machine, "Display", refresh);
        Add(machine, "Windows", windows + (build.Length > 0 ? "   ·   build " + build : ""));

        Add(program, "Version", Version.Number + " — " + Version.Edition);
        Add(program, "Tested on", Version.TestedOn);
        Add(program, "Firmware channel",
            Firmware.Available() ? "answering" : (Firmware.Elevated() ? "silent" : "needs elevation"));
        Add(program, "Power profiles", ProfileSupport());
        Add(program, "Spectrum keyboard",
            SpectrumKeyboard.Available()
            ? "profile " + SpectrumKeyboard.Profile() + " of " + SpectrumKeyboard.PROFILE_COUNT
            : "not found");
    }

    static string ProfileSupport()
    {
        int mask = Firmware.SupportedProfiles();
        if (mask <= 0) return "unknown";
        string[] names = { "Quiet", "Balanced", "Performance", "Extreme", "Custom" };
        List<string> have = new List<string>();
        for (int i = 0; i < names.Length; i++)
            if (Firmware.SupportsProfile(i)) have.Add(names[i]);
        return string.Join(", ", have.ToArray());
    }

    static string MemoryKind(int smbios)
    {
        switch (smbios)
        {
            case 26: return "DDR4";
            case 34: return "DDR5";
            case 35: return "LPDDR5";
            case 30: return "LPDDR4";
            default: return "";
        }
    }

    // Vendors put trademark marks in the device name and nobody reading a
    // spec sheet needs them.
    static string Tidy(string name)
    {
        return name.Replace("(TM)", "").Replace("(R)", "").Replace("  ", " ").Trim();
    }

    static void Add(List<string[]> into, string name, string value)
    {
        if (value == null) value = "";
        value = value.Trim();
        if (value.Length == 0) value = "--";
        into.Add(new string[] { name, value });
    }

    delegate void OnRow(ManagementObject row);

    static void Read(string query, OnRow handler)
    {
        try
        {
            using (ManagementObjectSearcher search = new ManagementObjectSearcher(query))
                foreach (ManagementObject row in search.Get()) handler(row);
        }
        catch { }
    }

    static string Str(object v) { return v == null ? "" : v.ToString().Trim(); }
    static int Int(object v) { try { return v == null ? 0 : Convert.ToInt32(v); } catch { return 0; } }

    // Everything above, as plain text, ready to paste into an issue. The
    // whole point of collecting it is that somebody else can read it.
    void Copy()
    {
        StringBuilder text = new StringBuilder();
        text.AppendLine("Project Ananke " + Version.Number + " — " + Version.Edition);
        text.AppendLine();
        foreach (string[] row in machine) text.AppendLine(row[0] + ": " + row[1]);
        text.AppendLine();
        foreach (string[] row in program) text.AppendLine(row[0] + ": " + row[1]);
        try
        {
            Clipboard.SetText(text.ToString());
            buttonCopy.Caption = "Copied";
            buttonCopy.Invalidate();
        }
        catch { }
    }

    // ------------------------------------------------------------- layout

    void Arrange()
    {
        float s = 1f;
        try { if (IsHandleCreated) s = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        ClientSize = new Size(S(REF_W), S(REF_H));

        badge.SetBounds(S(28), S(24), S(64), S(64));
        title.Font = Px.B(24f * s);
        title.Location = new Point(S(108), S(26));
        edition.Font = Px.R(13f * s);
        edition.Location = new Point(S(110), S(58));
        motto.Font = Px.R(12f * s);
        motto.Location = new Point(S(110), S(78));

        int rowHeight = S(30), cardWidth = S(REF_W - 56);

        int machineHeight = S(38) + machineRows.Length * rowHeight + S(10);
        cardMachine.SetBounds(S(28), S(112), cardWidth, machineHeight);
        Place(machineRows, S, rowHeight, cardWidth, s);

        int programHeight = S(38) + programRows.Length * rowHeight + S(10);
        cardProgram.SetBounds(S(28), S(112) + machineHeight + S(14), cardWidth, programHeight);
        Place(programRows, S, rowHeight, cardWidth, s);

        cardMachine.Zoom = cardProgram.Zoom = s;

        int privacyY = S(112) + machineHeight + S(14) + programHeight + S(14);
        privacy.Font = Px.R(11f * s);
        privacy.Location = new Point(S(30), privacyY);

        int buttonY = privacyY + S(30);
        buttonClose.SetBounds(S(REF_W) - S(28) - S(120), buttonY, S(120), S(38));
        buttonCopy.SetBounds(S(REF_W) - S(28) - S(120) - S(210) - S(10), buttonY, S(210), S(38));
        buttonCopy.Zoom = buttonClose.Zoom = s;

        // The window is exactly as tall as its contents, whatever they turned
        // out to be: a machine that reports fewer adapters gets a shorter box
        // rather than a gap at the bottom.
        ClientSize = new Size(S(REF_W), buttonY + S(38) + S(24));
    }

    static void Place(DataRow[] rows, Func<float, int> S, int rowHeight, int cardWidth, float s)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].SetBounds(S(20), S(34) + i * rowHeight, cardWidth - S(40), rowHeight);
            rows[i].Zoom = s;
        }
    }
}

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
    PText title, motto, edition, privacy;
    Surface cardMachine, cardProgram;
    ListRow[] machineRows, programRows;
    PButton buttonCopy, buttonClose;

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

        title = new PText { TextSize = 28, Display = true };
        title.Ink = delegate { return Theme.Text; };
        title.Text = "Project Ananke";
        edition = new PText { TextSize = 14, Semibold = true };
        edition.Ink = delegate { return Theme.Purple; };
        edition.Text = Version.Number + " — " + Version.Edition;
        motto = new PText { TextSize = 13 };
        motto.Text = Version.Description;

        Gather();

        cardMachine = Card("This machine");
        machineRows = Rows(cardMachine, machine);
        cardProgram = Card("Ananke");
        programRows = Rows(cardProgram, program);

        privacy = new PText { TextSize = 12 };
        privacy.Text = "Privacy: serial number and personal files are not included.";

        buttonCopy = new PButton { Caption = "Copy diagnostic summary", Kind = ButtonKind.Tonal };
        buttonCopy.Click += delegate { Copy(); };
        buttonClose = new PButton { Caption = "Close" };
        buttonClose.Click += delegate { Close(); };

        Controls.Add(badge); Controls.Add(title); Controls.Add(edition); Controls.Add(motto);
        Controls.Add(cardMachine); Controls.Add(cardProgram);
        Controls.Add(privacy);
        Controls.Add(buttonCopy); Controls.Add(buttonClose);

        Shown += delegate { Arrange(); };
        Arrange();
    }

    static Surface Card(string title)
    {
        Surface s = new Surface { Title = title, TitleSize = 17, Radius = 24 };
        s.Fill = delegate { return Theme.Card; };
        return s;
    }

    static ListRow[] Rows(Surface card, List<string[]> items)
    {
        ListRow[] rows = new ListRow[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            rows[i] = new ListRow
            {
                Title = items[i][0],
                Trailing = RowTrailing.Value,
                TrailingText = items[i][1],
                Position = RowPosition.Middle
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
        // At 200 % the window was taller than the screen and its buttons
        // fell off the bottom. The scale gives way until it fits.
        float natural = 116 + (58 + machineRows.Length * 40 + 12) + 12 + (58 + programRows.Length * 40 + 12) + 16 + 32 + 44 + 24 + 40;
        try
        {
            float room = Screen.FromControl(this).WorkingArea.Height * 0.94f;
            if (natural * s > room) s = Math.Max(0.6f, room / natural);
        }
        catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        ClientSize = new Size(S(REF_W), S(REF_H));

        BackColor = Theme.Background;
        badge.SetBounds(S(28), S(24), S(64), S(64));
        Put(title, S(108), S(20), S(REF_W - 140), S(40), s);
        Put(edition, S(110), S(60), S(REF_W - 140), S(20), s);
        Put(motto, S(110), S(80), S(REF_W - 140), S(20), s);

        int rowHeight = S(40), cardWidth = S(REF_W - 56);

        int machineHeight = S(58) + machineRows.Length * rowHeight + S(12);
        cardMachine.SetBounds(S(28), S(116), cardWidth, machineHeight);
        Place(machineRows, S, rowHeight, cardWidth, s);

        int programHeight = S(58) + programRows.Length * rowHeight + S(12);
        cardProgram.SetBounds(S(28), S(116) + machineHeight + S(12), cardWidth, programHeight);
        Place(programRows, S, rowHeight, cardWidth, s);

        cardMachine.Zoom = cardProgram.Zoom = s;

        int privacyY = S(116) + machineHeight + S(12) + programHeight + S(16);
        Put(privacy, S(30), privacyY, S(REF_W - 60), S(18), s);

        int buttonY = privacyY + S(32);
        Put(buttonClose, S(REF_W) - S(28) - S(120), buttonY, S(120), S(44), s);
        Put(buttonCopy, S(REF_W) - S(28) - S(120) - S(250) - S(10), buttonY, S(250), S(44), s);

        // The window is exactly as tall as its contents, whatever they turned
        // out to be: a machine that reports fewer adapters gets a shorter box
        // rather than a gap at the bottom.
        ClientSize = new Size(S(REF_W), buttonY + S(44) + S(24));

        // Centred again at its real size: Windows centred it at the size it
        // had before the scale was known, and the resize kept the top-left
        // corner, pushing the bottom off the screen.
        try
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            Location = new Point(area.X + Math.Max(0, (area.Width - Width) / 2),
                                 area.Y + Math.Max(0, (area.Height - Height) / 2));
        }
        catch { }
    }

    static void Put(PixelControl c, int x, int y, int w, int h, float s)
    {
        c.SetBounds(x, y, w, h);
        c.Zoom = s;
    }

    static void Place(ListRow[] rows, Func<float, int> S, int rowHeight, int cardWidth, float s)
    {
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].SetBounds(S(4), S(54) + i * rowHeight, cardWidth - S(8), rowHeight);
            rows[i].Zoom = s;
        }
    }
}

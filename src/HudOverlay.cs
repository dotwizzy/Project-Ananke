// HudOverlay.cs - In-Game HUD overlay for Project Ananke.
//
// Borderless, topmost, semi-transparent hardware monitor, toggled from
// anywhere with Ctrl+Alt+F3 - the same family as the two shortcuts the main
// window already owns. It used to be Shift+F2, and a global hotkey takes the
// combination away from every other program: Excel edits a comment with it.
//
// Three rules the first version broke:
//   - it never takes the focus. A full-screen game that loses the focus to an
//     overlay minimises, which is the opposite of what an overlay is for;
//   - it reads the hardware off the drawing thread, like the main window.
//     Several of these calls cross into the firmware and take long enough to
//     make a window stutter;
//   - it shows what it could not read as "--", never as a plausible number.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class HudOverlay : Form
{
    [DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")]
    static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")]
    static extern int ReleaseCapture();
    [DllImport("user32.dll")]
    static extern int SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);
    [DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    const int HOTKEY_ID = 0x9001;
    const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
    const uint VK_F3 = 0x72;
    const int WM_HOTKEY = 0x0312;
    const int WM_NCLBUTTONDOWN = 0x00A1;
    const int HT_CAPTION = 0x2;
    const int WS_EX_TOPMOST = 0x00000008, WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;

    // The overlay sits on a fixed dark glass whatever the Windows theme, so
    // its inks are fixed too: the theme's dark text would vanish on it.
    static readonly Color Glass = Color.FromArgb(16, 15, 22);
    static readonly Color Ink = Color.FromArgb(235, 235, 242);
    static readonly Color Dim = Color.FromArgb(150, 150, 168);

    Timer sampleTimer;
    Snapshot now = new Snapshot();
    bool sampling;

    class Snapshot
    {
        public double CpuLoad, CpuTemp, CpuMhz, GpuLoad, GpuTemp, GpuMhz, RamUsedGb, RamTotalGb;
        public int CpuLimit, GpuLimit, CpuFan = -1, GpuFan = -1, RefreshRate, Profile = -1;
    }

    public static HudOverlay Instance { get; private set; }

    public static void Initialize(IntPtr mainHandle)
    {
        if (Instance == null)
        {
            Instance = new HudOverlay();
            // The hotkey is registered when the window handle is created, and
            // WinForms creates it only when the form is first shown - which
            // was only ever going to happen through the hotkey. Asking for
            // the handle creates it now, hidden.
            IntPtr created = Instance.Handle;
        }
    }

    public HudOverlay()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        FormBorderStyle = FormBorderStyle.None;
        TopMost = true;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Opacity = 0.88;
        BackColor = Glass;
        ForeColor = Ink;
        Size = new Size(270, 195);
        Location = new Point(24, 24);

        sampleTimer = new Timer { Interval = 1000 };
        sampleTimer.Tick += delegate { Sample(); };
        sampleTimer.Start();

        MouseDown += OnFormMouseDown;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    float Scale1
    {
        get
        {
            try { if (IsHandleCreated) return Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
            return 1f;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotKey(Handle, HOTKEY_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_F3);
        float s = Scale1;
        Size = new Size((int)(270 * s), (int)(195 * s));
        Location = new Point((int)(24 * s), (int)(24 * s));
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterHotKey(Handle, HOTKEY_ID);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HOTKEY_ID)
        {
            ToggleVisibility();
            return;
        }
        base.WndProc(ref m);
    }

    public void ToggleVisibility()
    {
        if (Visible)
        {
            Hide();
        }
        else
        {
            Show();
            Sample();
        }
    }

    void OnFormMouseDown(object sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            ReleaseCapture();
            SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
        }
    }

    void Sample()
    {
        if (!Visible || sampling) return;
        sampling = true;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            Snapshot s = new Snapshot();
            try
            {
                s.CpuLoad = Sys.CpuLoad();
                s.CpuMhz = Sys.CpuMhz();
                double[] temps = Firmware.Temperatures();
                if (temps != null) { s.CpuTemp = temps[0]; s.GpuTemp = temps[1]; }
                int[] fans = Firmware.FanSpeeds();
                if (fans != null) { s.CpuFan = fans[0]; s.GpuFan = fans[1]; }
                int[] cpuB = Firmware.CpuPowerBudget();
                if (cpuB != null) s.CpuLimit = cpuB[0];
                int[] gpuB = Firmware.GpuPowerBudget();
                if (gpuB != null) s.GpuLimit = gpuB[0];

                // A sleeping RTX is left asleep: an overlay that woke it every
                // second would cost more battery than the game.
                double[] nv = DiscreteGpu.Awake() ? Nvml.Read() : null;
                if (nv != null)
                {
                    if (nv[0] > 0) s.GpuTemp = nv[0];
                    s.GpuLoad = nv[1];
                    s.GpuMhz = nv[2];
                }
                else s.GpuLoad = GpuUsage.Total();

                double[] ram = Sys.Ram();
                if (ram != null)
                {
                    s.RamUsedGb = ram[0] / 1073741824.0;
                    s.RamTotalGb = ram[1] / 1073741824.0;
                }
                s.RefreshRate = DisplaySettings.CurrentRefreshRate();
                s.Profile = Firmware.Profile();
            }
            catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate { now = s; sampling = false; Invalidate(); });
            }
            catch { sampling = false; }
        });
    }

    static string Or(string text, bool known) { return known ? text : "--"; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float z = Scale1;
        Snapshot s = now;

        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Theme.Rounded(r, (int)(10 * z)))
        using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, Glass)))
        using (Pen border = new Pen(Theme.Purple, 1.4f * z))
        {
            g.FillPath(bg, p);
            g.DrawPath(border, p);
        }

        using (Font f = Px.B(11f * z))
        using (SolidBrush b = new SolidBrush(Theme.AccentSoft))
            g.DrawString("ANANKE OSD", f, b, 14 * z, 10 * z);

        using (Font f = Px.R(9.5f * z))
        using (SolidBrush b = new SolidBrush(Dim))
        {
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Far };
            string hz = s.RefreshRate > 0 ? s.RefreshRate + " Hz · " : "";
            g.DrawString(hz + "Ctrl+Alt+F3", f, b, Width - 14 * z, 11 * z, sf);
        }

        using (Pen pen = new Pen(Color.FromArgb(45, 42, 58)))
            g.DrawLine(pen, 14 * z, 28 * z, Width - 14 * z, 28 * z);

        float y = 36f * z;
        float lineH = 26f * z;

        // The watts are the profile's limit, not a measured draw: nothing on
        // this machine reports the draw, and a limit printed as "65W" next to
        // a load reads as consumption.
        DrawRow(g, 14 * z, y, z, "CPU", Theme.Purple,
                string.Format("{0:F0}%", s.CpuLoad),
                Or(string.Format("{0:F0}°C", s.CpuTemp), s.CpuTemp > 0),
                s.CpuMhz > 0 ? string.Format("{0:F1} GHz", s.CpuMhz / 1000.0) : "",
                s.CpuLimit > 0 ? string.Format("lim {0} W", s.CpuLimit) : "");
        y += lineH;

        DrawRow(g, 14 * z, y, z, "GPU", Theme.Cyan,
                string.Format("{0:F0}%", s.GpuLoad),
                Or(string.Format("{0:F0}°C", s.GpuTemp), s.GpuTemp > 0),
                s.GpuMhz > 0 ? string.Format("{0:F0} MHz", s.GpuMhz) : "",
                s.GpuLimit > 0 ? string.Format("lim {0} W", s.GpuLimit) : "");
        y += lineH;

        DrawRow(g, 14 * z, y, z, "FAN", Theme.Green,
                Or(s.CpuFan + " RPM", s.CpuFan >= 0),
                Or(s.GpuFan + " RPM", s.GpuFan >= 0),
                "", "");
        y += lineH;

        DrawRow(g, 14 * z, y, z, "RAM", Theme.Amber,
                Or(string.Format("{0:F1} GB", s.RamUsedGb), s.RamTotalGb > 0),
                s.RamTotalGb > 0 ? string.Format("/ {0:F0} GB", s.RamTotalGb) : "",
                "", "");
        y += lineH;

        string[] names = { "Quiet", "Balanced", "Performance", "Extreme", "Custom" };
        string profName = s.Profile >= 0 && s.Profile < names.Length ? names[s.Profile] : "--";
        using (Font f = Px.R(10f * z))
        using (SolidBrush b = new SolidBrush(Dim))
            g.DrawString("Mode: " + profName, f, b, 14 * z, y + 2 * z);
    }

    void DrawRow(Graphics g, float x, float y, float z, string label, Color accent,
                 string val1, string val2, string val3, string val4)
    {
        using (Font f = Px.B(11f * z))
        using (SolidBrush b = new SolidBrush(accent))
            g.DrawString(label, f, b, x, y);

        float textX = x + 38f * z;
        string combined = val1;
        if (!string.IsNullOrEmpty(val2)) combined += "  ·  " + val2;
        if (!string.IsNullOrEmpty(val3)) combined += "  ·  " + val3;
        if (!string.IsNullOrEmpty(val4)) combined += "  ·  " + val4;

        using (Font f = Px.R(11f * z))
        using (SolidBrush b = new SolidBrush(Ink))
            g.DrawString(combined, f, b, textX, y);
    }
}

// HudOverlay.cs - In-Game HUD overlay for Project Ananke.
//
// Borderless, topmost, semi-transparent hardware performance monitor.
// Activated globally from anywhere, including full-screen games, via Shift + F2.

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

    const int HOTKEY_ID = 0x9001;
    const uint MOD_SHIFT = 0x0004;
    const uint VK_F2 = 0x71;
    const int WM_HOTKEY = 0x0312;
    const int WM_NCLBUTTONDOWN = 0x00A1;
    const int HT_CAPTION = 0x2;

    Timer sampleTimer;
    double cpuLoad, cpuTemp, cpuClock;
    int cpuWatts;
    double gpuLoad, gpuTemp, gpuClock;
    int gpuWatts;
    int cpuFan, gpuFan;
    double ramUsedGb, ramTotalGb;
    int refreshRate = 165;

    public static HudOverlay Instance { get; private set; }

    public static void Initialize(IntPtr mainHandle)
    {
        if (Instance == null)
        {
            Instance = new HudOverlay();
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
        BackColor = Color.FromArgb(16, 15, 22);
        ForeColor = Color.FromArgb(235, 235, 240);
        Size = new Size(270, 195);
        Location = new Point(24, 24);

        sampleTimer = new Timer { Interval = 1000 };
        sampleTimer.Tick += delegate { Sample(); };
        sampleTimer.Start();

        MouseDown += OnFormMouseDown;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotKey(Handle, HOTKEY_ID, MOD_SHIFT, VK_F2);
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
            BringToFront();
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
        if (!Visible) return;
        try
        {
            cpuLoad = Sys.CpuLoad();
            cpuClock = Sys.CpuMhz();
            double[] temps = Firmware.Temperatures();
            if (temps != null)
            {
                cpuTemp = temps[0];
                gpuTemp = temps[1];
            }
            int[] fans = Firmware.FanSpeeds();
            if (fans != null)
            {
                cpuFan = fans[0];
                gpuFan = fans[1];
            }
            int[] cpuB = Firmware.CpuPowerBudget();
            if (cpuB != null) cpuWatts = cpuB[0];
            int[] gpuB = Firmware.GpuPowerBudget();
            if (gpuB != null) gpuWatts = gpuB[0];

            double[] nv = Nvml.Read();
            if (nv != null)
            {
                if (nv[0] > 0) gpuTemp = nv[0];
                gpuLoad = nv[1];
                gpuClock = nv[2];
            }
            else
            {
                gpuLoad = GpuUsage.Total();
            }

            double[] ram = Sys.Ram();
            if (ram != null)
            {
                ramUsedGb = ram[0] / (1024.0 * 1024.0 * 1024.0);
                ramTotalGb = ram[1] / (1024.0 * 1024.0 * 1024.0);
            }

            refreshRate = DisplaySettings.CurrentRefreshRate();
            if (refreshRate <= 0) refreshRate = 165;

            Invalidate();
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath p = Theme.Rounded(r, 10))
        using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 16, 15, 22)))
        using (Pen border = new Pen(Theme.Purple, 1.4f))
        {
            g.FillPath(bg, p);
            g.DrawPath(border, p);
        }

        // Header: Title & Shift+F2 hint
        using (Font f = Px.B(11f))
        using (SolidBrush b = new SolidBrush(Theme.Purple))
            g.DrawString("ANANKE OSD", f, b, 14, 10);

        using (Font f = Px.R(9.5f))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
        {
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(refreshRate + " Hz · Shift+F2", f, b, Width - 14, 11, sf);
        }

        using (Pen pen = new Pen(Theme.Divider))
            g.DrawLine(pen, 14, 28, Width - 14, 28);

        float y = 36f;
        float lineH = 26f;

        // CPU row
        DrawRow(g, 14, y, "CPU", Theme.Purple,
                string.Format("{0:F0}%", cpuLoad),
                string.Format("{0:F0}°C", cpuTemp),
                string.Format("{0:F1} GHz", cpuClock / 1000.0),
                cpuWatts > 0 ? string.Format("{0}W", cpuWatts) : "");
        y += lineH;

        // GPU row
        DrawRow(g, 14, y, "GPU", Theme.Cyan,
                string.Format("{0:F0}%", gpuLoad),
                string.Format("{0:F0}°C", gpuTemp),
                string.Format("{0:F0} MHz", gpuClock),
                gpuWatts > 0 ? string.Format("{0}W", gpuWatts) : "");
        y += lineH;

        // Fans row
        DrawRow(g, 14, y, "FAN", Theme.Green,
                string.Format("{0} RPM", cpuFan > 0 ? cpuFan.ToString() : "--"),
                string.Format("{0} RPM", gpuFan > 0 ? gpuFan.ToString() : "--"),
                "", "");
        y += lineH;

        // RAM row
        DrawRow(g, 14, y, "RAM", Theme.Amber,
                string.Format("{0:F1} GB", ramUsedGb),
                string.Format("/ {0:F0} GB", ramTotalGb),
                "", "");
        y += lineH;

        // Active Profile
        int prof = Firmware.Profile();
        string profName = prof >= 0 && prof < 5 ? (new string[] { "Quiet", "Balanced", "Performance", "Extreme", "Custom" })[prof] : "Stock";
        using (Font f = Px.R(10f))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString("Mode: " + profName, f, b, 14, y + 2);
    }

    void DrawRow(Graphics g, float x, float y, string label, Color accent,
                 string val1, string val2, string val3, string val4)
    {
        using (Font f = Px.B(11f))
        using (SolidBrush b = new SolidBrush(accent))
            g.DrawString(label, f, b, x, y);

        float textX = x + 38f;
        string combined = val1;
        if (!string.IsNullOrEmpty(val2)) combined += "  ·  " + val2;
        if (!string.IsNullOrEmpty(val3)) combined += "  ·  " + val3;
        if (!string.IsNullOrEmpty(val4)) combined += "  ·  " + val4;

        using (Font f = Px.R(11f))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(combined, f, b, textX, y);
    }
}

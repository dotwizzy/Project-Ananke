// Tray.cs - the quick panel and the tray menu.
//
// QuickPanel: the Performance page cut down to the bone, in a borderless
// panel above the clock. It changes profile without opening the full window,
// which at full screen is an overreaction to three buttons.
//
// It opens on the laptop's Fn+Q key. That key sends no scancode - it raises a
// WMI event - and the subscription lives in MainWindow.cs.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class QuickPanel : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    Label title;
    Segmented selector;
    StatusPill status;
    PictureBox badge;
    public event EventHandler<int> Chosen;

    const float REF_W = 540f, REF_H = 132f;

    // It closes itself: a panel that appears on a key press has no business
    // sitting on top of everything for ever. Every further press of the
    // shortcut pushes the countdown back.
    Timer closing;

    public QuickPanel()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Background;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;

        title = new Label { Text = "PERFORMANCE MODE", ForeColor = Theme.Faint, AutoSize = true };
        selector = new Segmented
        { Items = new string[] { "Quiet", "Balanced", "Performance", "Extreme", "Custom" }, Selected = 1 };
        selector.Chosen += delegate(object s, int i) { if (Chosen != null) Chosen(this, i); };
        status = new StatusPill();
        // The badge of the adapter driving the display: in the quick panel it
        // is the one place where hybrid and discrete are told apart at a
        // glance.
        badge = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, Visible = false };
        Controls.Add(title); Controls.Add(selector); Controls.Add(status); Controls.Add(badge);

        // Dark frame and rounded corners like the system windows: without
        // them a borderless panel looks like a leftover fragment of a window.
        HandleCreated += delegate
        {
            int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            int corners = 2; DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };
        // Clicking elsewhere dismisses it: it is a panel, not a window to
        // manage. Same with Esc.
        closing = new Timer { Interval = 4000 };
        closing.Tick += delegate { closing.Stop(); Hide(); };
        Deactivate += delegate { closing.Stop(); Hide(); };
        MouseMove += delegate { Rearm(); };
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Hide(); };
    }

    void Layout2()
    {
        float s = 1f;
        try { if (IsHandleCreated) s = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        Size = new Size(S(REF_W), S(REF_H));
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - S(16), area.Bottom - Height - S(16));

        title.Font = Px.R(11f * s);
        title.Location = new Point(S(52), S(16));
        badge.SetBounds(S(20), S(12), S(24), S(24));
        status.Zoom = s;
        status.SetBounds(S(350), S(12), S(170), S(26));
        selector.SetBounds(S(20), S(48), S(500), S(44));
        selector.Radius = S(22); selector.Zoom = s;
    }

    public void Open(int profile, string line)
    {
        // The handle first: GetDpiForWindow on a window that does not exist
        // yet does not answer, and the panel came up at half scale with its
        // margins computed from the wrong numbers.
        IntPtr handle = Handle;
        Layout2();
        selector.Selected = profile; selector.Invalidate();
        status.Update(line);
        Show();
        Layout2();
        BringToFront2();
        Rearm();
    }

    // The logo is loaded once: the panel opens and closes constantly and
    // rereading the file every time makes no sense.
    int badgeShown = -2;
    public void Badge(int mode)
    {
        if (badgeShown == mode) return;
        badgeShown = mode;
        try
        {
            if (badge.Image != null) { badge.Image.Dispose(); badge.Image = null; }
            if (mode == 0 || mode == 1)
            {
                badge.Image = Image.FromFile(Assets.File(mode == 1 ? "gpu-nvidia.png" : "gpu-amd.png"));
                badge.Visible = true;
            }
            else badge.Visible = false;
        }
        catch { badge.Visible = false; }
    }

    // Same problem as the main window: the panel appears on a firmware event,
    // so Windows does not grant us the right to the foreground, and without
    // this attachment it would come up without focus.
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    void BringToFront2()
    {
        try
        {
            uint mine = GetCurrentThreadId();
            uint theirs = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            bool attached = (theirs != 0 && theirs != mine && AttachThreadInput(theirs, mine, true));
            SetForegroundWindow(Handle);
            if (attached) AttachThreadInput(theirs, mine, false);
        }
        catch { }
        Activate();
    }

    public void Rearm()
    {
        if (!Visible) return;
        closing.Stop();
        closing.Start();
    }

    public void Refresh(int profile, string line)
    {
        if (!Visible) return;
        if (selector.Selected != profile) { selector.Selected = profile; selector.Invalidate(); }
        status.Update(line);
    }
}

// The little panel that says what just changed.
//
// Windows and Lenovo both put one of these on screen when a hardware key is
// pressed, and Ananke needs one for the same reason: the keyboard backlight,
// the touchpad lock and the Windows key lock all change something you cannot
// see from where you are looking. Without a word on screen, pressing the
// control and watching nothing happen is indistinguishable from a control
// that does not work - which is exactly what the BIOS backlight switch felt
// like before it was fixed.
//
// It is drawn the way the rest of the program is drawn, rather than borrowing
// the system's toast, so it belongs to the same application by sight.
class Toast : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    string message = "";
    readonly Timer life;
    float zoom = 1f;

    // No focus, ever. This appears while the user is in a game or a document
    // and stealing the keyboard for a second would be worse than saying
    // nothing at all.
    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            p.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
            p.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW: keep it out of Alt+Tab
            return p;
        }
    }

    public Toast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Card;
        DoubleBuffered = true;

        HandleCreated += delegate
        {
            int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            int corners = 2; DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };

        life = new Timer { Interval = 1600 };
        life.Tick += delegate { life.Stop(); Hide(); };
    }

    public void Say(string text)
    {
        message = text;
        IntPtr handle = Handle;
        try { zoom = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { zoom = 1f; }

        int width, height;
        using (Font f = Px.R(15f * zoom))
        using (Graphics g = CreateGraphics())
            width = (int)g.MeasureString(text, f).Width + (int)(56 * zoom);
        height = (int)(52 * zoom);
        width = Math.Max((int)(220 * zoom), width);

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        // Low and centred, where a game's own overlay would not be.
        SetBounds(area.X + (area.Width - width) / 2,
                  area.Bottom - height - (int)(96 * zoom), width, height);

        BackColor = Theme.Card;
        if (!Visible) Show();
        Invalidate();
        life.Stop();
        life.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

        using (System.Drawing.Drawing2D.GraphicsPath path = Theme.Rounded(r, r.Height / 2))
        using (SolidBrush b = new SolidBrush(Theme.Card))
        using (Pen pen = new Pen(Theme.Edge))
        { g.FillPath(b, path); g.DrawPath(pen, path); }

        int d = (int)(9 * zoom), x = (int)(20 * zoom);
        using (SolidBrush b = new SolidBrush(Theme.Purple))
            g.FillEllipse(b, x, (Height - d) / 2, d, d);

        using (Font f = Px.R(15f * zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(message, f, b,
                         new RectangleF(x + d + (int)(12 * zoom), 0,
                                        Width - x - d - (int)(28 * zoom), Height),
                         new StringFormat
                         {
                             LineAlignment = StringAlignment.Center,
                             FormatFlags = StringFormatFlags.NoWrap
                         });
    }
}

// A tray menu that looks like Windows 11 instead of the stock one.
//
// The default ContextMenuStrip is grey with hard edges: it looks like XP next
// to everything else. Palette, border drawing and corners are replaced here,
// and it follows the system theme the way the window does.
class MenuPalette : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground   { get { return Theme.Card; } }
    public override Color MenuBorder                    { get { return Theme.Edge; } }
    public override Color MenuItemBorder                { get { return Color.Transparent; } }
    public override Color MenuItemSelected              { get { return Theme.Selected; } }
    public override Color MenuItemSelectedGradientBegin { get { return Theme.Selected; } }
    public override Color MenuItemSelectedGradientEnd   { get { return Theme.Selected; } }
    public override Color MenuItemPressedGradientBegin  { get { return Theme.Selected; } }
    public override Color MenuItemPressedGradientEnd    { get { return Theme.Selected; } }
    public override Color ImageMarginGradientBegin      { get { return Theme.Card; } }
    public override Color ImageMarginGradientMiddle     { get { return Theme.Card; } }
    public override Color ImageMarginGradientEnd        { get { return Theme.Card; } }
    public override Color SeparatorDark                 { get { return Theme.Divider; } }
    public override Color SeparatorLight                { get { return Theme.Divider; } }
    public override Color CheckBackground               { get { return Theme.Selected; } }
    public override Color CheckSelectedBackground       { get { return Theme.Selected; } }
}

class ModernMenu : ToolStripProfessionalRenderer
{
    public ModernMenu() : base(new MenuPalette()) { }

    // The theme decides the text colour, not the system grey: without this
    // the entries stay black on a dark ground.
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Faint;
        base.OnRenderItemText(e);
    }

    // The selected entry as a pill, like the Windows 11 menus.
    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
        using (System.Drawing.Drawing2D.GraphicsPath path = Theme.Rounded(r, 6))
        using (SolidBrush b = new SolidBrush(Theme.Selected))
            g.FillPath(b, path);
    }
}

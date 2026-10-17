// Tray.cs - the quick panel and the tray menu.
//
// QuickPanel: the machine's everyday switches in a borderless panel above
// the clock, so the full window is not needed for them.
//
// It opens on the laptop's Fn+Q key. That key sends no scancode - it raises a
// WMI event - and the subscription lives in MainWindow.cs.

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// What the panel shows, handed over by the window on every reading.
class QuickState
{
    public string Caption = "--", Profile = "--";
    public string[] Stats = { "--", "--", "--" };
    public bool FullSpeed, Dust, HzHigh, HzEnabled, Overdrive, OverdriveEnabled, WinLocked, TouchpadLocked;
    public int DustLeft, KeysLevel = -1, Slot = -1, Mic = Microphone.UNKNOWN;
    public string Hz = "--";
}

// The tray panel: the Quick Settings shade of a Pixel, above the clock.
// Its shape is design F - state at the top, eight tiles, the keyboard bar,
// the way into the full window - drawn with the controls of design I.
class QuickPanel : Form
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);

    Glance glance;
    Tile tileProfile, tileFull, tileDust, tileHz, tileOd, tileWin, tileMic, tilePad;
    PillSlider keys;
    PText hint;
    PButton open;
    float zoom = 1f;

    // The actions by name: cycle, full, dust, hz, od, win, mic, pad, open.
    public event EventHandler<string> Command;
    public event EventHandler<int> KeyboardLevel;

    // Height = the last row (the button, ending at 550 in the design's
    // units) plus the same 18 of margin the sides have. 546 cut the button.
    const float REF_W = 400f, REF_H = 568f;

    // It closes itself: a panel that appears on a key press has no business
    // sitting on top of everything for ever. Any movement over it pushes the
    // countdown back.
    Timer closing;
    Motion motion;

    public QuickPanel()
    {
        // Layered from the start, so the fade does not have to rebuild the
        // window the first time it runs.
        AllowTransparency = true;
        motion = new Motion(this);
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Pane;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;

        // The program's mark where the profile's name was: the name is on
        // the profile tile already, and at this width a long one was cut.
        glance = new Glance { HeadlineSize = 36, ShowLogo = true };
        tileProfile = new Tile { Glyph = "bolt", Title = "Profile", On = true };
        tileFull = new Tile { Glyph = "fan", Title = "Full speed" };
        tileDust = new Tile { Glyph = "refresh", Title = "Dust clean", Subtitle = "30 s" };
        tileHz = new Tile { Glyph = "monitor", Title = "Refresh" };
        tileOd = new Tile { Glyph = "plus", Title = "Overdrive" };
        tileWin = new Tile { Glyph = "lock", Title = "Win key" };
        tileMic = new Tile { Glyph = "mic", Title = "Microphone" };
        tilePad = new Tile { Glyph = "touchpad", Title = "Touchpad" };
        tileProfile.Click += delegate { Raise("cycle"); };
        tileFull.Click += delegate { Raise("full"); };
        tileDust.Click += delegate { Raise("dust"); };
        tileHz.Click += delegate { Raise("hz"); };
        tileOd.Click += delegate { Raise("od"); };
        tileWin.Click += delegate { Raise("win"); };
        tileMic.Click += delegate { Raise("mic"); };
        tilePad.Click += delegate { Raise("pad"); };

        keys = new PillSlider { Glyph = "keyboard", Max = SpectrumKeyboard.BRIGHTNESS_MAX };
        keys.Label = delegate(int v) { return "Keyboard " + v + " / " + SpectrumKeyboard.BRIGHTNESS_MAX; };
        keys.ValueChanged += delegate(object s, int v) { Rearm(); if (KeyboardLevel != null) KeyboardLevel(this, v); };

        // The laptop's own keys: Fn+Q moves the profile (and brings this
        // panel up), Fn+F9 opens the full window.
        hint = new PText { TextSize = 12 };
        hint.Text = "Fn+Q profiles · Fn+F9 Ananke";
        open = new PButton { Caption = "Open Ananke", Kind = ButtonKind.Tonal, Glyph = "open" };
        open.Click += delegate { Raise("open"); };

        foreach (Control c in new Control[] { glance, tileProfile, tileFull, tileDust, tileHz, tileOd, tileWin, tileMic, tilePad, keys, hint, open })
        {
            Controls.Add(c);
            c.MouseMove += delegate { Rearm(); };
        }

        HandleCreated += delegate
        {
            int dark = SystemTheme.Light ? 0 : 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            int corners = 2; DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };
        // Clicking elsewhere dismisses it: it is a panel, not a window to
        // manage. Same with Esc.
        closing = new Timer { Interval = 6000 };
        closing.Tick += delegate { closing.Stop(); motion.Out(null); };
        VisibleChanged += delegate { if (!Visible) { passive = false; closing.Interval = 6000; } };
        Deactivate += delegate { closing.Stop(); if (!passive) motion.Out(null); };
        MouseMove += delegate { Rearm(); };
        KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) motion.Out(null); };
    }

    void Raise(string command)
    {
        Rearm();
        if (Command != null) Command(this, command);
    }

    static void Place(Control c, int x, int y, int w, int h, float z)
    {
        c.SetBounds(x, y, w, h);
        PixelControl p = c as PixelControl;
        if (p != null) p.Zoom = z;
    }

    void Layout2()
    {
        try { if (IsHandleCreated) zoom = Math.Max(1f, GetDpiForWindow(Handle) / 96f); }
        catch { zoom = 1f; }
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * zoom); };

        Size = new Size(S(REF_W), S(REF_H));
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(area.Right - Width - S(12), area.Bottom - Height - S(12));

        int pad = S(18), w = Width - 2 * pad, gap = S(8), th = S(68), cw = (w - gap) / 2;
        Place(glance, pad, S(20), w, S(96), zoom);
        int y = S(132);
        Tile[] tiles = { tileProfile, tileFull, tileDust, tileHz, tileOd, tileWin, tileMic, tilePad };
        for (int i = 0; i < tiles.Length; i++)
            Place(tiles[i], pad + (i % 2) * (cw + gap), y + (i / 2) * (th + gap), i % 2 == 0 ? cw : w - cw - gap, th, zoom);
        y += 4 * th + 3 * gap + S(14);
        Place(keys, pad, y, w, S(52), zoom);
        y += S(52) + S(16);
        Place(hint, pad + S(4), y + S(12), w - S(170), S(18), zoom);
        Place(open, Width - pad - S(160), y, S(160), S(40), zoom);
        Invalidate(true);
    }

    public void Open(int profile, string line)
    {
        // The handle first: GetDpiForWindow on a window that does not exist
        // yet does not answer, and the panel came up at half scale.
        IntPtr handle = Handle;
        passive = false;
        Layout2();
        motion.In(S(24));
        BringToFront2();
        Rearm();
    }

    int S(float v) { return (int)Math.Round(v * zoom); }

    // Up for a moment to show what a key just changed - the microphone on
    // Fn+F4 - and gone again by itself. It does not take the focus: the
    // key is pressed in the middle of a game or a call, and a panel that
    // grabbed the keyboard would be in the way of both.
    bool passive;

    protected override bool ShowWithoutActivation { get { return passive; } }

    public void Flash()
    {
        if (Visible && !motion.Leaving) { Rearm(); return; }
        passive = true;
        IntPtr handle = Handle;
        Layout2();
        motion.In(S(24));
        closing.Interval = 2500;
        closing.Stop();
        closing.Start();
    }

    // The adapter badge of the old panel; the tiles say it now.
    public void Badge(int mode) { }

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

    public void ApplyTheme()
    {
        BackColor = Theme.Pane;
        try
        {
            if (IsHandleCreated)
            {
                int dark = SystemTheme.Light ? 0 : 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            }
        }
        catch { }
        Invalidate(true);
    }

    // The old entry point: only the profile is known here.
    public void Refresh(int profile, string line, string cpu, string gpu, string fanPair, string battery) { }

    public void Show(QuickState s)
    {
        if (!Visible || s == null) return;
        glance.Set(s.Caption, s.Profile, s.Stats, new string[] { "CPU", "GPU", "rpm" });
        tileProfile.Set(true, s.Profile);
        tileFull.Set(s.FullSpeed, s.FullSpeed ? "On" : "Off");
        if (tileDust.Busy != s.Dust) { tileDust.Busy = s.Dust; tileDust.Invalidate(); }
        tileDust.Set(false, s.Dust ? s.DustLeft + " s · stop" : "30 s");
        if (tileHz.Title != s.Hz) { tileHz.Title = s.Hz; tileHz.Invalidate(); }
        tileHz.Enabled = s.HzEnabled;
        tileHz.Set(s.HzHigh, !s.HzEnabled ? "Fixed" : s.HzHigh ? "High" : "Low");
        tileOd.Enabled = s.OverdriveEnabled;
        tileOd.Set(s.Overdrive, !s.OverdriveEnabled ? "--" : s.Overdrive ? "On" : "Off");
        tileWin.Set(s.WinLocked, s.WinLocked ? "Locked" : "Unlocked");
        // Lit means live, like a microphone icon in a call: the tile goes
        // dark and crossed out when it is muted.
        bool live = s.Mic == Microphone.LIVE;
        string micGlyph = s.Mic == Microphone.MUTED ? "micoff" : "mic";
        if (tileMic.Glyph != micGlyph) { tileMic.Glyph = micGlyph; tileMic.Invalidate(); }
        tileMic.Enabled = s.Mic != Microphone.UNKNOWN;
        tileMic.Set(live, s.Mic == Microphone.UNKNOWN ? "--" : live ? "On" : "Muted");
        tilePad.Set(!s.TouchpadLocked, s.TouchpadLocked ? "Locked" : "On");
        if (keys.Enabled != s.KeysLevel >= 0) { keys.Enabled = s.KeysLevel >= 0; keys.Invalidate(); }
        if (s.KeysLevel >= 0 && !keys.Dragging) keys.SetValue(s.KeysLevel);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Pane);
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

    // What is on screen: a switch (glyph, name, state, on or off, and a
    // level from 0 to 1 when it has one), or a plain message under the
    // program's own mark.
    string glyph = "", title = "", state = "";
    bool on;
    float level = -1;

    readonly Timer life;
    readonly Motion motion;
    float zoom = 1f;

    const float W_SWITCH = 320f, H_SWITCH = 76f, H_LEVEL = 92f, H_MESSAGE = 64f;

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
            p.ExStyle |= 0x00000020;   // WS_EX_TRANSPARENT: clicks go through it
            return p;
        }
    }

    public Toast()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Pane;
        DoubleBuffered = true;
        Opacity = 0;

        HandleCreated += delegate
        {
            int dark = SystemTheme.Light ? 0 : 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            int corners = 2; DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };

        // In and out the way a Windows popup comes and goes, rather than
        // blinking on and off.
        motion = new Motion(this);
        life = new Timer { Interval = 1800 };
        life.Tick += delegate { life.Stop(); motion.Out(null); };
    }

    // A plain message: the program's mark and one line.
    public void Say(string text)
    {
        Present("", text, "", true, -1);
    }

    // A switch or a level: "Touchpad · Locked", "Keyboard light · 6 / 9".
    public void ShowSwitch(string glyph, string title, string state, bool on, float level)
    {
        Present(glyph, title, state, on, level);
    }

    void Present(string g, string t, string s, bool o, float l)
    {
        glyph = g ?? ""; title = t ?? ""; state = s ?? ""; on = o; level = l;
        IntPtr handle = Handle;
        try { zoom = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { zoom = 1f; }

        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        int width, height;
        if (glyph.Length == 0)
        {
            using (Font f = PFont.Text(15f * zoom))
                width = TextRenderer.MeasureText(title, f).Width + (int)(96 * zoom);
            width = Math.Min(Math.Max((int)(260 * zoom), width), area.Width * 2 / 3);
            height = (int)(H_MESSAGE * zoom);
        }
        else
        {
            width = (int)(W_SWITCH * zoom);
            height = (int)((level >= 0 ? H_LEVEL : H_SWITCH) * zoom);
        }

        // Low and centred, where Windows puts its own volume and brightness
        // popups and where a game's overlay would not be.
        SetBounds(area.X + (area.Width - width) / 2,
                  area.Bottom - height - (int)(72 * zoom), width, height);

        BackColor = Theme.Pane;
        Invalidate();
        life.Stop();
        motion.In((int)(16 * zoom));
        life.Start();
    }

    float Z(float v) { return v * zoom; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        // Filled edge to edge: Windows rounds the window itself, and a shape
        // drawn inside it would leave four corners of another colour.
        g.Clear(Theme.Pane);

        if (glyph.Length == 0)
        {
            float d = Z(36), x = Z(14);
            RectangleF mark = new RectangleF(x, (Height - d) / 2, d, d);
            AnankeLogo.Draw(g, mark);
            using (Font f = PFont.Text(Z(15)))
                PixelUi.Text(g, title, f, Theme.Text,
                             new RectangleF(mark.Right + Z(12), 0, Width - mark.Right - Z(28), Height),
                             PixelUi.Left(true));
            return;
        }

        // The icon in its circle: filled with the accent when the thing is
        // on, quiet when it is off - the same language as the tiles.
        float c = Z(48), left = Z(16), top = Z(14);
        RectangleF circle = new RectangleF(left, top, c, c);
        using (SolidBrush b = new SolidBrush(on ? Theme.Purple : Theme.Tile)) g.FillEllipse(b, circle);
        RectangleF icon = circle; icon.Inflate(-Z(12), -Z(12));
        Icons.Draw(g, glyph, icon, on ? Theme.OnPrimary : Theme.Text);

        float tx = circle.Right + Z(14), tw = Width - tx - Z(18);
        using (Font f = PFont.TextSemibold(Z(16)))
            PixelUi.Text(g, title, f, Theme.Text, new RectangleF(tx, top + Z(2), tw, Z(22)), PixelUi.Left(false));
        using (Font f = PFont.Text(Z(14)))
            PixelUi.Text(g, state, f, on ? Theme.Purple : Theme.Faint, new RectangleF(tx, top + Z(25), tw, Z(20)), PixelUi.Left(false));

        if (level >= 0)
        {
            // The level as a slim Material track under the text.
            RectangleF track = new RectangleF(left, Height - Z(18), Width - 2 * left, Z(6));
            PixelUi.Fill(g, track, track.Height / 2, Theme.Track);
            float fill = Math.Max(track.Height, track.Width * Math.Min(1f, level));
            if (level > 0) PixelUi.Fill(g, new RectangleF(track.X, track.Y, fill, track.Height), track.Height / 2, Theme.Purple);
        }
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

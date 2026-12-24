// ColorSoundPage.cs - the screen's colour and HDR, and the speakers' sound.
//
// Three cards: Lenovo's factory colour modes and HDR (ColorTools.cs), and the
// equaliser Equalizer APO runs for Ananke (SoundTools.cs). Every control shows what was read back after a change,
// not the click, as on the Radeon page.
//
// The readings take WMI, DXGI and the audio stack, a few hundred
// milliseconds, so they run off the window's thread whenever the page comes
// on screen. So do the downloads and Equalizer APO's own windows.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

class ColourSoundPage : Surface
{
    readonly Action<string> say;

    PanelHdr hdr;
    List<ColourMode> modes = new List<ColourMode>();
    int mode = -1;
    string otherProfile = "";
    SoundState sound;
    bool loading, fetching, installing, busyProfile;

    // Colour.
    Surface cardColour, descBox, noteBox;
    Badge badgeColour;
    PText labFactory, labUse, labDetail, note;
    Chips selModes;
    PButton btnDownload;

    // HDR.
    Surface cardHdr;
    Badge badgeHdr;
    ListRow rowHdr, rowAutoHdr;
    Figures figures;
    PText labFigures;
    PButton btnEye, btnReset;

    // Sound.
    Surface cardSound;
    Badge badgeSound;
    PText labDevice;
    ButtonGroup selPreset, selProfile;
    EqualiserView eq;
    ListRow rowHeadroom, rowDuck, rowEngine;

    static readonly string[] MODE_PLACEHOLDERS = { "sRGB", "Display P3", "DCI-P3", "Adobe RGB", "Rec. 709", "Vivid", "Off" };

    public ColourSoundPage(Action<string> say)
    {
        this.say = say;
        Title = "Colour & sound"; TitleLarge = true; TitleSize = 32; TitlePad = 36; TitleTop = 28; Visible = false;
        Fill = delegate { return Theme.Pane; };
        BuildColour();
        BuildHdr();
        BuildSound();
        MainWindow.Add(this, cardColour, cardHdr, cardSound);
    }

    // ------------------------------------------------------------ building

    void BuildColour()
    {
        cardColour = MainWindow.NewCard("Colour");
        badgeColour = new Badge();
        labFactory = Line(13, "Measured by Lenovo on this panel at the factory");
        selModes = new Chips { Items = MODE_PLACEHOLDERS, ChipHeight = 36, Enabled = false };
        selModes.Chosen += delegate(object s, int i) { ChangeMode(i); };

        descBox = new Surface { Radius = 16 };
        descBox.Fill = delegate { return Theme.Tile; };
        labUse = Line(14, "");
        labUse.Ink = delegate { return Theme.Text; };
        labDetail = Line(12.5f, "");
        btnDownload = new PButton { Caption = "Download", Kind = ButtonKind.Tonal, Visible = false };
        btnDownload.Click += delegate { Download(); };
        MainWindow.Add(descBox, labUse, labDetail, btnDownload);

        noteBox = new Surface { Radius = 16, Visible = false };
        noteBox.Fill = delegate { return Theme.TertiaryContainer; };
        note = new PText { TextSize = 13, Wrap = true };
        note.Ink = delegate { return Theme.OnTertiaryContainer; };
        note.Text = "HDR is on, so Windows manages colour. These modes apply when HDR is off.";
        noteBox.Controls.Add(note);

        MainWindow.Add(cardColour, badgeColour, labFactory, selModes, descBox, noteBox);
    }

    void BuildHdr()
    {
        cardHdr = MainWindow.NewCard("HDR");
        badgeHdr = new Badge();
        rowHdr = new ListRow { Title = "HDR", Subtitle = "--", Trailing = RowTrailing.Switch, Position = RowPosition.First, Raised = true };
        rowHdr.Toggled += delegate(object s, bool on) { SwitchHdr(on); };
        rowAutoHdr = new ListRow { Title = "Auto HDR", Subtitle = "--", Trailing = RowTrailing.Switch, Position = RowPosition.Last, Raised = true };
        rowAutoHdr.Toggled += delegate(object s, bool on) { SwitchAutoHdr(on); };
        figures = new Figures { Labels = new string[] { "nits peak", "nits full screen", "nits black" } };
        labFigures = Line(12.5f, "");
        btnEye = new PButton { Caption = "Calibrate by eye", Kind = ButtonKind.Tonal };
        btnEye.Click += delegate
        {
            say(PanelColour.OpenCalibration() ? "Windows HDR Calibration: its profile shows up here when done"
                                              : "Windows HDR Calibration did not open");
        };
        btnReset = new PButton { Caption = "Reset", Kind = ButtonKind.Text };
        btnReset.Click += delegate { ResetHdr(); };
        MainWindow.Add(cardHdr, badgeHdr, rowHdr, rowAutoHdr, figures, labFigures, btnEye, btnReset);
    }

    void BuildSound()
    {
        cardSound = MainWindow.NewCard("Sound");
        badgeSound = new Badge();
        labDevice = Line(13, "");
        selProfile = new ButtonGroup { Items = Sound.PROFILE_NAMES, Selected = -1, FontSize = 14 };
        selProfile.Chosen += delegate(object s, int i) { ChangeProfile(i); };
        selPreset = new ButtonGroup { Items = new string[] { "Equaliser off", "Custom" }, Selected = -1, FontSize = 14 };
        selPreset.Chosen += delegate(object s, int i) { ChangePreset(i); };
        eq = new EqualiserView();
        eq.Moving += delegate
        {
            selPreset.Selected = Array.IndexOf(Sound.PRESETS, "Custom");
            selPreset.Invalidate();
            ShowHeadroom(eq.Gains);
        };
        eq.Changed += delegate { WriteEqualiser("Custom", (double[])eq.Gains.Clone()); };

        rowHeadroom = new ListRow { Title = "Headroom", Subtitle = "--", Position = RowPosition.First, Raised = true };
        rowDuck = new ListRow { Title = "Lower other sounds during calls", Subtitle = "--", Trailing = RowTrailing.Switch, Position = RowPosition.Middle, Raised = true };
        rowDuck.Toggled += delegate(object s, bool on) { SwitchDucking(on); };
        rowEngine = new ListRow { Title = "Equalizer APO", Subtitle = "--", Trailing = RowTrailing.Button, TrailingText = "Install", Position = RowPosition.Last, Raised = true };
        rowEngine.Activated += delegate { Engine(); };
        MainWindow.Add(cardSound, badgeSound, labDevice, selProfile, selPreset, eq, rowHeadroom, rowDuck, rowEngine);
    }

    static PText Line(float size, string text)
    {
        PText t = new PText { TextSize = size };
        t.Text = text;
        return t;
    }

    // -------------------------------------------------------------- layout

    public void Arrange(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(24);
        int cw = (iw - S(12)) / 2, rx = x0 + cw + S(12), rw = iw - cw - S(12);
        int lw = cw - 2 * pad, sw = rw - 2 * pad;

        MainWindow.Put(cardColour, x0, y, cw, S(306), z);
        MainWindow.Put(badgeColour, pad + S(110), S(16), lw - S(110), S(30), z);
        MainWindow.Put(labFactory, pad, S(52), lw, S(20), z);
        MainWindow.Put(selModes, pad, S(80), lw, S(84), z);
        MainWindow.Put(descBox, pad, S(174), lw, S(64), z);
        MainWindow.Put(labUse, S(14), S(10), lw - S(28), S(22), z);
        MainWindow.Put(labDetail, S(14), S(34), lw - S(28), S(20), z);
        MainWindow.Put(btnDownload, lw - S(12) - S(116), S(12), S(116), S(40), z);
        FitDescription();
        MainWindow.Put(noteBox, pad, S(248), lw, S(44), z);
        MainWindow.Put(note, S(14), S(4), lw - S(28), S(36), z);

        int hy = y + S(318), hh = Math.Max(S(338), H - S(28) - hy);
        MainWindow.Put(cardHdr, x0, hy, cw, hh, z);
        MainWindow.Put(badgeHdr, pad + S(80), S(16), lw - S(80), S(30), z);
        MainWindow.Put(rowHdr, S(12), S(58), cw - S(24), S(56), z);
        MainWindow.Put(rowAutoHdr, S(12), S(116), cw - S(24), S(56), z);
        MainWindow.Put(figures, pad, S(184), lw, S(64), z);
        MainWindow.Put(labFigures, pad, S(254), lw, S(20), z);
        MainWindow.Put(btnEye, pad, S(282), S(160), S(40), z);
        MainWindow.Put(btnReset, pad + S(168), S(282), S(100), S(40), z);

        int sh = Math.Max(S(656), H - S(28) - y);
        MainWindow.Put(cardSound, rx, y, rw, sh, z);
        MainWindow.Put(badgeSound, pad + S(90), S(16), sw - S(90), S(30), z);
        MainWindow.Put(labDevice, pad, S(52), sw, S(20), z);
        MainWindow.Put(selProfile, pad, S(78), sw, S(42), z);
        MainWindow.Put(selPreset, pad, S(128), sw, S(42), z);
        MainWindow.Put(eq, pad, S(178), sw, S(250), z);
        ListRow[] rows = { rowHeadroom, rowDuck, rowEngine };
        for (int i = 0; i < rows.Length; i++)
            MainWindow.Put(rows[i], S(12), S(440) + i * S(58), rw - S(24), S(56), z);
    }

    // ---------------------------------------------------------------- fill

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && cardSound != null) Load();
    }

    // Slow work off the window's thread; done runs back on it.
    void Later(Func<string> work, Action<string> done)
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            string r;
            try { r = work(); }
            catch (Exception x) { r = x.Message; }
            try { BeginInvoke((MethodInvoker)delegate { done(r); }); }
            catch { }
        });
    }

    public void Load()
    {
        if (loading || !IsHandleCreated) return;
        loading = true;
        PanelHdr h = null;
        List<ColourMode> m = null;
        int current = -1;
        string other = "";
        SoundState s = null;
        Later(delegate
        {
            h = PanelColour.ReadHdr();
            m = PanelColour.FactoryModes();
            current = PanelColour.CurrentMode(m, out other);
            s = Sound.Read();
            return null;
        }, delegate
        {
            loading = false;
            hdr = h; modes = m; mode = current; otherProfile = other; sound = s;
            ShowState();
        });
    }

    void ShowState()
    {
        ShowColour();
        ShowHdr();
        ShowSound();
    }

    void ShowColour()
    {
        bool have = modes.Count > 0;
        if (have)
        {
            string[] names = new string[modes.Count + 1];
            for (int i = 0; i < modes.Count; i++) names[i] = modes[i].Name;
            names[modes.Count] = "Off";
            selModes.Items = names;
        }
        else selModes.Items = MODE_PLACEHOLDERS;
        selModes.Selected = have ? mode : -1;
        selModes.Enabled = have && hdr != null && hdr.Screen;
        selModes.Invalidate();

        if (btnDownload.Visible != !have) { btnDownload.Visible = !have; FitDescription(); }
        btnDownload.Enabled = !fetching;
        btnDownload.Invalidate();

        if (!have)
        {
            badgeColour.Show(fetching ? "Downloading" : "Not downloaded", BadgeKind.Plain);
            labUse.Say("Lenovo keeps this panel's measurements online");
            labDetail.Say(fetching ? "Asking Lenovo..." : "Download once: Lenovo gets the model and serial number");
        }
        else if (mode >= 0 && mode < modes.Count)
        {
            badgeColour.Show("Factory calibrated", BadgeKind.Good);
            labUse.Say(modes[mode].Use);
            labDetail.Say(modes[mode].Detail);
        }
        else if (mode == modes.Count)
        {
            badgeColour.Show("Off", BadgeKind.Warn);
            labUse.Say("No correction");
            labDetail.Say("Colours look oversaturated: the panel's gamut is wider than most content");
        }
        else
        {
            badgeColour.Show("Other profile", BadgeKind.Plain);
            labUse.Say("Another profile is in use");
            labDetail.Say(otherProfile);
        }
        noteBox.Visible = hdr != null && hdr.On;
    }

    void ShowHdr()
    {
        PanelHdr h = hdr ?? new PanelHdr();
        bool can = h.Screen && h.Supported;
        rowHdr.Enabled = can;
        rowHdr.Set(!h.Screen ? "The built-in screen is not active"
                   : !h.Supported ? "This screen does not support HDR"
                   : h.On ? "On · " + h.Bits + "-bit" : "Brighter highlights in HDR games and video", h.On, "");
        rowAutoHdr.Set("Adds HDR to DirectX 11 and 12 games", h.AutoHdr, "");

        figures.Values = new string[] { Nits(h.PanelPeak), Nits(h.PanelFull), Nits(h.PanelBlack) };
        figures.Invalidate();
        labFigures.Say(h.Profile.Length == 0 ? "The panel's own data, which Windows hands to games as it is"
                                             : "The panel's own data. Games now read the calibration instead");

        if (!can) badgeHdr.Show("", BadgeKind.Plain);
        else if (h.Profile.Length == 0) badgeHdr.Show("Panel's own values", BadgeKind.Good);
        else badgeHdr.Show("Calibrated by eye", BadgeKind.Plain);

        Enable(btnEye, can && h.On);
        Enable(btnReset, can && h.Profile.Length > 0);
    }

    void ShowSound()
    {
        SoundState s = sound ?? new SoundState();
        labDevice.Say(s.Device.Length > 0 ? s.Device : "No speakers found");
        if (!s.EngineInstalled) badgeSound.Show("Needs Equalizer APO", BadgeKind.Warn);
        else if (!s.EngineOnDevice) badgeSound.Show("Not on these speakers", BadgeKind.Warn);
        else badgeSound.Show("Equalizer APO on", BadgeKind.Good);

        selProfile.Selected = s.Nahimic;
        Enable(selProfile, s.Nahimic >= 0 && !busyProfile);
        selPreset.Selected = Array.IndexOf(Sound.PRESETS, s.Preset);
        Enable(selPreset, s.EngineInstalled);
        if (!eq.Dragging) eq.Gains = (double[])s.Gains.Clone();
        Enable(eq, s.EngineInstalled);
        ShowHeadroom(s.Gains);

        rowDuck.Set(s.Ducking ? "Windows turns everything else down by 80%" : "Calls leave other sounds alone", s.Ducking, "");

        rowEngine.Enabled = !installing;
        rowEngine.Set(installing ? "Working: finish in Equalizer APO's window"
                      : !s.EngineInstalled ? "Free and open source, it runs the equaliser"
                      : !s.EngineOnDevice ? "Tick these speakers in its device list"
                      : "Runs the equaliser on these speakers",
                      false, s.EngineInstalled ? "Devices" : "Install");
    }

    void ShowHeadroom(double[] gains)
    {
        double room = Sound.Headroom(gains);
        rowHeadroom.Set(room > 0 ? "Volume lowered " + room.ToString("0.#", CultureInfo.InvariantCulture) + " dB so boosts never clip"
                                 : "No boost, so nothing is lowered", false, "");
    }

    static void Enable(Control c, bool on)
    {
        if (c.Enabled != on) c.Enabled = on;
        c.Invalidate();
    }

    static string Nits(double v)
    {
        if (v < 0) return "--";
        if (v >= 10) return Math.Round(v).ToString(CultureInfo.InvariantCulture);
        if (v >= 1) return v.ToString("0.0", CultureInfo.InvariantCulture);
        if (v == 0) return "0";
        return v.ToString("0.####", CultureInfo.InvariantCulture);
    }

    // The download button takes room from the description only while shown.
    void FitDescription()
    {
        int right = btnDownload.Visible ? btnDownload.Left - labUse.Left / 2 : descBox.Width - labUse.Left;
        labUse.Width = labDetail.Width = Math.Max(1, right - labUse.Left);
    }

    // ------------------------------------------------------------- changes

    void Download()
    {
        if (fetching) return;
        fetching = true;
        ShowColour();
        Later(PanelColour.FetchFactoryProfiles, delegate(string error)
        {
            fetching = false;
            say(error == null ? "Factory colour profiles downloaded" : error);
            Load();
        });
    }

    void ChangeMode(int i)
    {
        if (i < 0 || i > modes.Count) return;
        ColourMode m = i < modes.Count ? modes[i] : null;
        string error = PanelColour.ApplyMode(m);
        mode = PanelColour.CurrentMode(modes, out otherProfile);
        ShowColour();
        say(error ?? (m != null ? "Colour: " + m.Name : "Colour correction off"));
    }

    void SwitchHdr(bool on)
    {
        bool ok = PanelColour.SetHdr(on);
        say(ok ? (on ? "HDR on" : "HDR off") : "Windows did not switch HDR");
        // The screen takes a moment to change mode before it reads back.
        System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 1500 };
        t.Tick += delegate { t.Stop(); t.Dispose(); Load(); };
        t.Start();
    }

    void SwitchAutoHdr(bool on)
    {
        bool ok = PanelColour.SetAutoHdr(on);
        say(ok ? (on ? "Auto HDR on, from the next game started" : "Auto HDR off") : "Auto HDR did not change");
        Load();
    }

    void ResetHdr()
    {
        string error = PanelColour.ResetHdr();
        say(error ?? "HDR calibration removed");
        Load();
    }

    // The service restarts to read the profile: a few seconds, off the thread.
    void ChangeProfile(int i)
    {
        if (busyProfile || i < 0 || i >= Sound.PROFILE_NAMES.Length) return;
        busyProfile = true;
        ShowSound();
        Later(delegate { return Sound.SetNahimicProfile(i); }, delegate(string error)
        {
            busyProfile = false;
            say(error ?? "Sound: " + Sound.PROFILE_NAMES[i]);
            Load();
        });
    }

    void ChangePreset(int i)
    {
        if (sound == null || i < 0 || i >= Sound.PRESETS.Length) return;
        string p = Sound.PRESETS[i];
        WriteEqualiser(p, Sound.PresetGains(p, sound.Custom));
    }

    void WriteEqualiser(string preset, double[] gains)
    {
        if (sound == null) return;
        if (preset == "Custom") sound.Custom = (double[])gains.Clone();
        string error = Sound.WriteEqualiser(preset, gains, sound.Custom, sound.DeviceGuid);
        if (error == null) { sound.Preset = preset; sound.Gains = gains; }
        ShowSound();
        say(error ?? "Equaliser: " + preset);
    }

    void SwitchDucking(bool on)
    {
        bool ok = Sound.SetDucking(on);
        say(ok ? (on ? "Other sounds lowered during calls" : "Calls leave other sounds alone") : "The setting did not change");
        Load();
    }

    // Installs Equalizer APO, or once it is there opens its device list.
    // Both are its own windows, so the page waits for them off the thread.
    void Engine()
    {
        if (installing || sound == null) return;
        installing = true;
        bool install = !sound.EngineInstalled;
        ShowSound();
        say(install ? "Downloading Equalizer APO" : "Equalizer APO: tick the speakers, then close it");
        Later(install ? (Func<string>)Sound.InstallEngine : Sound.ChooseDevices, delegate(string error)
        {
            installing = false;
            if (error != null) say(error);
            else if (install) say("Equalizer APO installed");
            Load();
        });
    }
}

// --------------------------------------------------------------- pieces

enum BadgeKind { Plain, Good, Warn }

// A small state pill at the right of a card's title.
class Badge : PixelControl
{
    public BadgeKind Kind;

    public void Show(string text, BadgeKind kind)
    {
        if (Text == text && Kind == kind) return;
        Text = text; Kind = kind;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        if (string.IsNullOrEmpty(Text)) return;
        using (Font f = PFont.TextSemibold(Z(12.5f)))
        {
            Size size = TextRenderer.MeasureText(g, Text, f, Size.Empty, TextFormatFlags.NoPadding);
            float h = Math.Min(Height, Z(28)), w = Math.Min(Width, size.Width + Z(28)), x = Width - w, y = (Height - h) / 2;
            Color ground = PixelUi.GroundOf(Parent);
            Color back = Kind == BadgeKind.Good ? Theme.TertiaryContainer
                       : Kind == BadgeKind.Warn ? PixelUi.Mix(Theme.Amber, ground, 70) : Theme.Tile;
            Color ink = Kind == BadgeKind.Good ? Theme.OnTertiaryContainer : Theme.Text;
            PixelUi.Fill(g, new RectangleF(x, y, w, h), h / 2, back);
            PixelUi.Text(g, Text, f, ink, new RectangleF(x, y, w, h), PixelUi.Center());
        }
    }
}

// Numbers side by side in raised boxes: value above, unit below.
class Figures : PixelControl
{
    public string[] Values = { "--", "--", "--" }, Labels = { "", "", "" };

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        int n = Values.Length;
        float gap = Z(8), w = (Width - gap * (n - 1)) / n;
        using (Font big = PFont.DisplaySemibold(Z(20)))
        using (Font small = PFont.Text(Z(12)))
            for (int i = 0; i < n; i++)
            {
                RectangleF r = new RectangleF(i * (w + gap), 0, w, Height);
                PixelUi.Fill(g, r, Z(14), Theme.Tile);
                PixelUi.Text(g, Values[i], big, Enabled ? Theme.Text : Theme.Faint, new RectangleF(r.X + Z(10), Z(6), w - Z(20), Z(30)), PixelUi.Left(false));
                PixelUi.Text(g, i < Labels.Length ? Labels[i] : "", small, Theme.Faint, new RectangleF(r.X + Z(10), Height - Z(24), w - Z(20), Z(18)), PixelUi.Left(false));
            }
    }
}

// Ten bands from -12 to +12 dB, dragged up and down, over the curve they
// make together. Moving fires while dragging, Changed once on release.
class EqualiserView : PixelControl
{
    public double[] Gains = new double[Sound.BANDS.Length];
    public event EventHandler Moving, Changed;
    int dragging = -1;

    public bool Dragging { get { return dragging >= 0; } }

    public EqualiserView() { Cursor = Cursors.Hand; }

    RectangleF Plot() { return new RectangleF(Z(10), Z(16), Width - Z(20), Height - Z(16) - Z(50)); }

    float Band(RectangleF r) { return r.Width / Gains.Length; }

    float Y(RectangleF r, double db)
    {
        double clamped = Math.Max(-Sound.LIMIT, Math.Min(Sound.LIMIT, db));
        return r.Y + r.Height / 2 - (float)(clamped / Sound.LIMIT) * (r.Height / 2);
    }

    void FromMouse(int y)
    {
        RectangleF r = Plot();
        double db = Math.Round((r.Y + r.Height / 2 - y) / (r.Height / 2) * Sound.LIMIT);
        db = Math.Max(-Sound.LIMIT, Math.Min(Sound.LIMIT, db));
        if (Gains[dragging] == db) return;
        Gains[dragging] = db;
        Invalidate();
        if (Moving != null) Moving(this, EventArgs.Empty);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Enabled && e.Button == MouseButtons.Left)
        {
            RectangleF r = Plot();
            int i = (int)Math.Floor((e.X - r.X) / Band(r));
            if (i >= 0 && i < Gains.Length) { dragging = i; FromMouse(e.Y); }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging >= 0) FromMouse(e.Y);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging >= 0)
        {
            dragging = -1;
            if (Changed != null) Changed(this, EventArgs.Empty);
        }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        PixelUi.Fill(g, new RectangleF(0, 0, Width, Height), Z(18), Theme.Tile);
        RectangleF r = Plot();
        float bw = Band(r), zero = Y(r, 0);
        Color accent = Enabled ? Theme.Purple : Theme.Outline;

        using (Pen dash = new Pen(Theme.Outline, Math.Max(1f, Z(1))) { DashStyle = DashStyle.Dash })
            g.DrawLine(dash, r.X, zero, r.Right, zero);

        // The curve, with each band's centre frequency under its slider:
        // 31.25 Hz doubled once per band.
        List<PointF> curve = new List<PointF>();
        for (float x = r.X; x <= r.Right; x += Math.Max(1f, Z(2)))
        {
            double f = 31.25 * Math.Pow(2, (x - r.X) / bw - 0.5);
            curve.Add(new PointF(x, Y(r, Sound.Response(Gains, f))));
        }
        if (curve.Count > 1)
        {
            List<PointF> area = new List<PointF>(curve);
            area.Add(new PointF(curve[curve.Count - 1].X, zero));
            area.Add(new PointF(curve[0].X, zero));
            using (SolidBrush b = new SolidBrush(PixelUi.Mix(accent, Theme.Tile, 50))) g.FillPolygon(b, area.ToArray());
            using (Pen p = new Pen(accent, Z(2.5f)) { LineJoin = LineJoin.Round }) g.DrawLines(p, curve.ToArray());
        }

        using (Font value = PFont.TextSemibold(Z(12)))
        using (Font hz = PFont.Text(Z(11.5f)))
            for (int i = 0; i < Gains.Length; i++)
            {
                float cx = r.X + bw * (i + 0.5f), cy = Y(r, Gains[i]), knob = Z(8);
                PixelUi.Fill(g, new RectangleF(cx - Z(2), r.Y, Z(4), r.Height), Z(2), Theme.Track);
                using (SolidBrush ring = new SolidBrush(Theme.Tile)) g.FillEllipse(ring, cx - knob - Z(2), cy - knob - Z(2), 2 * knob + Z(4), 2 * knob + Z(4));
                using (SolidBrush b = new SolidBrush(i == dragging ? Theme.AccentStrong : accent)) g.FillEllipse(b, cx - knob, cy - knob, 2 * knob, 2 * knob);

                string db = Gains[i] > 0 ? "+" + Gains[i] : Gains[i].ToString(CultureInfo.InvariantCulture);
                PixelUi.Text(g, db, value, Enabled ? Theme.Text : Theme.Faint, new RectangleF(cx - bw / 2, r.Bottom + Z(8), bw, Z(18)), PixelUi.Center());
                int f = Sound.BANDS[i];
                PixelUi.Text(g, f >= 1000 ? f / 1000 + "k" : f.ToString(), hz, Theme.Faint, new RectangleF(cx - bw / 2, r.Bottom + Z(28), bw, Z(18)), PixelUi.Center());
            }
    }
}

// RadeonPage.cs - the AMD Software (Adrenalin) settings, as a page.
//
// Three views behind one selector, because Adrenalin's settings act on
// different things: the games the Radeon draws, and the built-in screen,
// which the Radeon drives in hybrid mode. Mixing them on one page would put
// a switch that changes every pixel on screen next to one that only matters
// in iGPU-only mode. The third view holds the old image quality overrides,
// which only older games read. Everything Adrenalin offers globally is here,
// HYPR-RX included; its per-game profiles are deliberately not.
//
// The settings are not polled. The page reads them when it is opened and
// again after every change, and every control shows the reading, not the
// click: the driver applies Adrenalin's rules and does not always do what it
// is asked. Only the line under the title - what the Radeon is doing right
// now - refreshes, once a second, and only while the page is on screen.
// Measured on the 83M0 with tools\radeon.ps1:
//
//   - Boost or Anti-Lag switched on turn Chill off. Chill and the frame rate
//     target can both be on.
//   - Super Resolution switched on turns GPU scaling on, and switched off
//     leaves it on.
//   - Chill, Boost, Image Sharpening and the frame rate target refuse their
//     number while they are off, so those sliders wait for their switch.
//   - None of it needs AMD Software installed. Super Resolution's sharpness
//     is the one thing only AMD Software kept; without it that slider stays
//     greyed while Super Resolution itself still switches.
//
// When a change moves another setting, the message says so.

using System;
using System.Collections.Generic;
using System.Windows.Forms;

class RadeonPage : Surface
{
    readonly Action<string> say;
    RadeonState state;

    ButtonGroup selView;
    PText labDevice;

    // Games.
    Surface cardFeatures, cardTuning, noteBox;
    PText note;
    ListRow rowFluid, rowRsr, rowAntiLag, rowChill, rowBoost, rowSharpen, rowTarget, rowShader;
    ESlider sliderSharpness, sliderRsr, sliderChillMin, sliderChillMax, sliderTarget;
    PText labProfile, labBoost, labVsync;
    ButtonGroup selProfile;
    Chips selBoost, selVsync;
    int[] boostChoices = new int[0];

    // Screen.
    Surface cardVari, cardColour, cardDisplay;
    ListRow rowVari, rowVsr, rowGpuScaling, rowInteger, rowFreeSync, rowVideo;
    ButtonGroup selVari, selScaling;
    PText labScaling;
    ESlider sliderTemperature, sliderSaturation, sliderContrast, sliderBrightness, sliderHue;
    PButton btnColourReset;

    // Advanced.
    Surface cardAa, cardOther, cardFiltering, cardTess, noteAdvancedBox;
    PText noteAdvanced, labAaMode, labAaMethod, labAaLevel, labAfLevel, labTextureQuality, labTessMode, labTessLevel;
    ButtonGroup selAaMode, selAaMethod, selTessMode, selTextureQuality;
    Chips selAaLevel, selAfLevel, selTessLevel;
    ListRow rowMlaa, rowAf, rowSurfaceFormat, rowTripleBuffering;

    Control[] games, screen, advanced;

    // The driver allows a frame rate target up to 1000. A slider that long
    // cannot land on a number, so it stops at 300, Chill's own ceiling on the
    // same driver - or at the value already set, if Adrenalin put it higher.
    const int TARGET_SLIDER_MAX = 300;

    // The page's own clock for the readings under the title: it runs only
    // while the page is on screen, so the page needs nothing from the
    // window's sampling loop.
    readonly Timer clock = new Timer { Interval = 1000 };

    public RadeonPage(Action<string> say)
    {
        this.say = say;
        Title = "Radeon"; TitleLarge = true; TitleSize = 32; TitlePad = 36; TitleTop = 28; Visible = false;
        Fill = delegate { return Theme.Pane; };
        clock.Tick += delegate { Tick(); };

        selView = new ButtonGroup { Items = new string[] { "Games", "Screen", "Advanced" }, Selected = 0, FontSize = 14 };
        selView.Chosen += delegate(object s, int i) { ShowView(i); };
        labDevice = new PText { TextSize = 13, Align = System.Drawing.StringAlignment.Far };

        BuildGames();
        BuildScreen();
        BuildAdvanced();
        MainWindow.Add(this, selView, labDevice);
        MainWindow.Add(this, games);
        MainWindow.Add(this, screen);
        MainWindow.Add(this, advanced);
        ShowView(0);
    }

    // --------------------------------------------------------------- games

    void BuildGames()
    {
        cardFeatures = MainWindow.NewCard("Features");
        rowFluid   = SwitchRow("Fluid Motion Frames", RowPosition.First, RadeonSwitch.FluidMotion);
        rowRsr     = SwitchRow("Super Resolution", RowPosition.Middle, RadeonSwitch.SuperResolution);
        rowAntiLag = SwitchRow("Anti-Lag", RowPosition.Middle, RadeonSwitch.AntiLag);
        rowChill   = SwitchRow("Chill", RowPosition.Middle, RadeonSwitch.Chill);
        rowBoost   = SwitchRow("Boost", RowPosition.Middle, RadeonSwitch.Boost);
        rowSharpen = SwitchRow("Image Sharpening", RowPosition.Middle, RadeonSwitch.Sharpening);
        rowTarget  = SwitchRow("Frame rate target", RowPosition.Last, RadeonSwitch.FrameTarget);
        MainWindow.Add(cardFeatures, rowFluid, rowRsr, rowAntiLag, rowChill, rowBoost, rowSharpen, rowTarget);

        rowShader = new ListRow { Title = "Shader cache", Subtitle = "--", Trailing = RowTrailing.Button, TrailingText = "Reset", Glyph = "refresh" };
        rowShader.Activated += delegate { ResetShaderCache(); };

        noteBox = NoteBox("These act on games the Radeon draws. In hybrid mode games normally run on the RTX: " +
                          "they apply in iGPU-only mode and to games Windows puts on the power-saving GPU.", out note);

        cardTuning = MainWindow.NewCard("Settings");
        // Adrenalin's profiles: the bundles switch their switches on, Custom
        // puts back the ones from before (see Radeon.ApplyProfile). The
        // selection follows the switches, so it reads Custom again as soon
        // as one of the bundle goes off.
        labProfile = Label("Profile");
        selProfile = new ButtonGroup { Items = Radeon.PROFILE_NAMES, Selected = -1, FontSize = 14 };
        selProfile.Chosen += delegate(object s, int i) { ChangeProfile(i); };
        sliderSharpness = NumberSlider("Image Sharpening", "%", RadeonNumber.Sharpness, "Sharpening {0}%");
        sliderRsr = NumberSlider("Super Resolution sharpness", "%", RadeonNumber.SuperResolutionSharpness, "Super Resolution sharpness {0}%");
        sliderTarget = NumberSlider("Frame rate target", "fps", RadeonNumber.FrameTarget, "Frame rate target {0} fps");

        // Chill's two limits stay in order: the driver is not asked for a
        // floor above the ceiling.
        sliderChillMin = new ESlider { Caption = "Chill lowest", Unit = "fps", ShowRange = false };
        sliderChillMin.ValueChanged += delegate(object s, int v)
        {
            if (state != null && v > state.Chill.Upper) v = state.Chill.Upper;
            ChangeNumber(RadeonNumber.ChillMin, v, "Chill from " + v + " fps");
        };
        sliderChillMax = new ESlider { Caption = "Chill highest", Unit = "fps", ShowRange = false };
        sliderChillMax.ValueChanged += delegate(object s, int v)
        {
            if (state != null && v < state.Chill.Value) v = state.Chill.Value;
            ChangeNumber(RadeonNumber.ChillMax, v, "Chill up to " + v + " fps");
        };

        labBoost = Label("Boost lowest resolution");
        selBoost = new Chips { ChipHeight = 36 };
        selBoost.Chosen += delegate(object s, int i)
        {
            if (i >= 0 && i < boostChoices.Length)
                ChangeNumber(RadeonNumber.BoostResolution, boostChoices[i], "Boost down to " + boostChoices[i] + "%");
        };
        labVsync = Label("Vertical sync");
        selVsync = new Chips { Items = Radeon.VSYNC_NAMES, ChipHeight = 36 };
        selVsync.Chosen += delegate(object s, int i)
        { ChangeNumber(RadeonNumber.VsyncMode, i, "Vertical sync: " + Radeon.VSYNC_NAMES[i]); };

        MainWindow.Add(cardTuning, labProfile, selProfile, sliderSharpness, sliderRsr, sliderChillMin, sliderChillMax, sliderTarget,
                       labBoost, selBoost, labVsync, selVsync);

        games = new Control[] { cardFeatures, rowShader, noteBox, cardTuning };
    }

    // -------------------------------------------------------------- screen

    void BuildScreen()
    {
        cardVari = MainWindow.NewCard("");
        rowVari = new ListRow { Title = "Vari-Bright", Subtitle = "--", Trailing = RowTrailing.Switch, Glyph = "sun" };
        rowVari.Toggled += delegate(object s, bool on) { ChangeSwitch(RadeonSwitch.VariBright, on, "Vari-Bright"); };
        selVari = new ButtonGroup { Items = Radeon.VARIBRIGHT_NAMES, Selected = -1, FontSize = 14 };
        selVari.Chosen += delegate(object s, int i)
        { ChangeNumber(RadeonNumber.VariBrightLevel, i, "Vari-Bright: " + Radeon.VARIBRIGHT_NAMES[i]); };
        MainWindow.Add(cardVari, rowVari, selVari);

        cardColour = MainWindow.NewCard("Colour");
        sliderTemperature = NumberSlider("Temperature", "K", RadeonNumber.Temperature, "Colour temperature {0} K");
        sliderSaturation = NumberSlider("Saturation", "%", RadeonNumber.Saturation, "Saturation {0}%");
        sliderContrast = NumberSlider("Contrast", "%", RadeonNumber.Contrast, "Contrast {0}%");
        sliderBrightness = NumberSlider("Brightness", "", RadeonNumber.Brightness, "Colour brightness {0}");
        sliderHue = NumberSlider("Hue", "°", RadeonNumber.Hue, "Hue {0}°");
        btnColourReset = new PButton { Caption = "Reset", Kind = ButtonKind.Tonal };
        btnColourReset.Click += delegate { ResetColour(); };
        MainWindow.Add(cardColour, sliderTemperature, sliderSaturation, sliderContrast, sliderBrightness, sliderHue, btnColourReset);

        cardDisplay = MainWindow.NewCard("Display");
        rowVsr        = SwitchRow("Virtual Super Resolution", RowPosition.First, RadeonSwitch.VirtualResolution);
        rowGpuScaling = SwitchRow("GPU scaling", RowPosition.Middle, RadeonSwitch.GpuScaling);
        rowInteger    = SwitchRow("Integer scaling", RowPosition.Middle, RadeonSwitch.IntegerScaling);
        rowFreeSync   = SwitchRow("FreeSync", RowPosition.Last, RadeonSwitch.FreeSync);
        labScaling = Label("Scaling mode");
        selScaling = new ButtonGroup { Items = Radeon.SCALING_NAMES, Selected = -1, FontSize = 14 };
        selScaling.Chosen += delegate(object s, int i)
        { ChangeNumber(RadeonNumber.ScalingMode, i, "Scaling: " + Radeon.SCALING_NAMES[i]); };
        rowVideo = SwitchRow("Video Super Resolution", RowPosition.Single, RadeonSwitch.VideoResolution);
        MainWindow.Add(cardDisplay, rowVsr, rowGpuScaling, rowInteger, rowFreeSync, labScaling, selScaling, rowVideo);

        screen = new Control[] { cardVari, cardColour, cardDisplay };
    }

    // ------------------------------------------------------------ advanced

    void BuildAdvanced()
    {
        cardAa = MainWindow.NewCard("Anti-aliasing");
        labAaMode = Label("Mode");
        selAaMode = ListGroup(Radeon.AA_MODE_NAMES, RadeonNumber.AaMode, "Anti-aliasing: {0}");
        labAaMethod = Label("Method");
        selAaMethod = ListGroup(Radeon.AA_METHOD_NAMES, RadeonNumber.AaMethod, "Anti-aliasing method: {0}");
        labAaLevel = Label("Level");
        selAaLevel = ListChips(Radeon.AA_LEVEL_NAMES, Radeon.AA_LEVELS, RadeonNumber.AaLevel, "Anti-aliasing {0}");
        rowMlaa = SwitchRow("Morphological AA", RowPosition.Single, RadeonSwitch.Mlaa);
        MainWindow.Add(cardAa, labAaMode, selAaMode, labAaMethod, selAaMethod, labAaLevel, selAaLevel, rowMlaa);

        // The two options only the driver's registry keeps (Radeon.cs, UMD).
        cardOther = MainWindow.NewCard("Surfaces and OpenGL");
        rowSurfaceFormat   = SwitchRow("Surface format optimization", RowPosition.First, RadeonSwitch.SurfaceFormat);
        rowTripleBuffering = SwitchRow("OpenGL triple buffering", RowPosition.Last, RadeonSwitch.TripleBuffering);
        MainWindow.Add(cardOther, rowSurfaceFormat, rowTripleBuffering);

        cardFiltering = MainWindow.NewCard("Texture filtering");
        rowAf = SwitchRow("Anisotropic filtering", RowPosition.Single, RadeonSwitch.Anisotropic);
        labAfLevel = Label("Level");
        selAfLevel = ListChips(Radeon.AF_LEVEL_NAMES, Radeon.AF_LEVELS, RadeonNumber.AnisotropicLevel, "Anisotropic filtering {0}");
        labTextureQuality = Label("Quality");
        selTextureQuality = ListGroup(Radeon.TEXTURE_QUALITY_NAMES, RadeonNumber.TextureQuality, "Texture filtering quality: {0}");
        MainWindow.Add(cardFiltering, rowAf, labAfLevel, selAfLevel, labTextureQuality, selTextureQuality);

        cardTess = MainWindow.NewCard("Tessellation");
        labTessMode = Label("Mode");
        selTessMode = ListGroup(Radeon.TESS_MODE_NAMES, RadeonNumber.TessMode, "Tessellation: {0}");
        labTessLevel = Label("Highest level");
        selTessLevel = ListChips(Radeon.TESS_LEVEL_NAMES, Radeon.TESS_LEVELS, RadeonNumber.TessLevel, "Tessellation up to {0}");
        MainWindow.Add(cardTess, labTessMode, selTessMode, labTessLevel, selTessLevel);

        noteAdvancedBox = NoteBox("Overrides that older games read (DirectX 9 to 11, OpenGL), only when the Radeon " +
                                  "draws them, from the next time a game starts. Newer games decide these themselves.", out noteAdvanced);

        advanced = new Control[] { cardAa, cardOther, cardFiltering, cardTess, noteAdvancedBox };
    }

    // Chips over one of the driver's levels: values are the driver's own
    // numbers, which skip (2, 3, 4, 5, 8), so they go with their names.
    Chips ListChips(string[] names, int[] values, RadeonNumber which, string message)
    {
        Chips c = new Chips { Items = names, ChipHeight = 36 };
        c.Chosen += delegate(object s, int i)
        {
            if (i < 0 || i >= names.Length) return;
            ChangeNumber(which, values[i], string.Format(message, names[i]));
        };
        return c;
    }

    // A connected group over one of the driver's modes, which count from 0.
    ButtonGroup ListGroup(string[] names, RadeonNumber which, string message)
    {
        ButtonGroup g = new ButtonGroup { Items = names, Selected = -1, FontSize = 14 };
        g.Chosen += delegate(object s, int i)
        {
            if (i < 0 || i >= names.Length) return;
            ChangeNumber(which, i, string.Format(message, names[i]));
        };
        return g;
    }


    // ------------------------------------------------------------- pieces

    ListRow SwitchRow(string title, RowPosition position, RadeonSwitch which)
    {
        ListRow r = new ListRow { Title = title, Subtitle = "--", Trailing = RowTrailing.Switch, Position = position, Raised = true };
        r.Toggled += delegate(object s, bool on) { ChangeSwitch(which, on, title); };
        return r;
    }

    ESlider NumberSlider(string caption, string unit, RadeonNumber which, string message)
    {
        ESlider e = new ESlider { Caption = caption, Unit = unit, ShowRange = false };
        e.ValueChanged += delegate(object s, int v) { ChangeNumber(which, v, string.Format(message, v)); };
        return e;
    }

    // The tertiary note the Display page uses under the graphics mode.
    static Surface NoteBox(string text, out PText label)
    {
        Surface box = new Surface { Radius = 16 };
        box.Fill = delegate { return Theme.TertiaryContainer; };
        label = new PText { TextSize = 13, Wrap = true };
        label.Ink = delegate { return Theme.OnTertiaryContainer; };
        label.Text = text;
        box.Controls.Add(label);
        return box;
    }

    static PText Label(string text)
    {
        PText t = new PText { TextSize = 15 };
        t.Ink = delegate { return Theme.Text; };
        t.Text = text;
        return t;
    }

    void ShowView(int i)
    {
        if (selView.Selected != i) { selView.Selected = i; selView.Invalidate(); }
        foreach (Control c in games) c.Visible = i == 0;
        foreach (Control c in screen) c.Visible = i == 1;
        foreach (Control c in advanced) c.Visible = i == 2;
        Clock();
    }

    // Read again whenever the page comes on screen - opened from the
    // navigation, or the window brought back from the tray - since Adrenalin
    // may have changed something meanwhile, and the library was let go while
    // the window was hidden.
    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (selView == null) return;
        if (Visible) Load();
        Clock();
    }

    void Clock()
    {
        // The constructor's own Visible = false lands here before the
        // selector exists.
        if (selView == null) return;
        bool live = Visible;
        if (live && !clock.Enabled) { Tick(); clock.Start(); }
        else if (!live && clock.Enabled) clock.Stop();
    }

    // -------------------------------------------------------------- layout

    public void Arrange(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(24);
        int cw = (iw - S(12)) / 2, rx = x0 + cw + S(12), rw = iw - cw - S(12);

        MainWindow.Put(selView, x0 + iw - S(330), S(28), S(330), S(44), z);
        MainWindow.Put(labDevice, x0 + S(150), S(40), iw - S(330) - S(162), S(22), z);

        // Advanced.
        int aw = cw - 2 * pad, bw = rw - 2 * pad;
        MainWindow.Put(cardAa, x0, y, cw, S(416), z);
        MainWindow.Put(labAaMode, pad, S(58), aw, S(22), z);
        MainWindow.Put(selAaMode, pad, S(84), aw, S(44), z);
        MainWindow.Put(labAaMethod, pad, S(140), aw, S(22), z);
        MainWindow.Put(selAaMethod, pad, S(166), aw, S(44), z);
        MainWindow.Put(labAaLevel, pad, S(222), aw, S(22), z);
        MainWindow.Put(selAaLevel, pad, S(248), aw, S(84), z);
        MainWindow.Put(rowMlaa, S(12), S(344), cw - S(24), S(60), z);
        MainWindow.Put(cardOther, x0, y + S(428), cw, S(184), z);
        MainWindow.Put(rowSurfaceFormat, S(12), S(58), cw - S(24), S(56), z);
        MainWindow.Put(rowTripleBuffering, S(12), S(116), cw - S(24), S(56), z);

        MainWindow.Put(cardFiltering, rx, y, rw, S(288), z);
        MainWindow.Put(rowAf, S(12), S(56), rw - S(24), S(60), z);
        MainWindow.Put(labAfLevel, pad, S(128), bw, S(22), z);
        MainWindow.Put(selAfLevel, pad, S(154), bw, S(40), z);
        MainWindow.Put(labTextureQuality, pad, S(206), bw, S(22), z);
        MainWindow.Put(selTextureQuality, pad, S(232), bw, S(44), z);
        MainWindow.Put(cardTess, rx, y + S(300), rw, S(262), z);
        MainWindow.Put(labTessMode, pad, S(58), bw, S(22), z);
        MainWindow.Put(selTessMode, pad, S(84), bw, S(44), z);
        MainWindow.Put(labTessLevel, pad, S(140), bw, S(22), z);
        MainWindow.Put(selTessLevel, pad, S(166), bw, S(84), z);
        int ay = y + S(574), ah = Math.Max(S(76), H - S(28) - ay);
        MainWindow.Put(noteAdvancedBox, rx, ay, rw, ah, z);
        MainWindow.Put(noteAdvanced, S(16), S(8), rw - S(32), ah - S(16), z);

        // Games.
        MainWindow.Put(cardFeatures, x0, y, cw, S(474), z);
        ListRow[] rows = { rowFluid, rowRsr, rowAntiLag, rowChill, rowBoost, rowSharpen, rowTarget };
        for (int i = 0; i < rows.Length; i++)
            MainWindow.Put(rows[i], S(12), S(58) + i * S(58), cw - S(24), S(56), z);
        MainWindow.Put(rowShader, x0, y + S(486), cw, S(60), z);
        int ny = y + S(558), nh = Math.Max(S(80), H - S(28) - ny);
        MainWindow.Put(noteBox, x0, ny, cw, nh, z);
        MainWindow.Put(note, S(18), S(12), cw - S(36), nh - S(24), z);

        int tw = rw - 2 * pad, half = (tw - S(16)) / 2;
        MainWindow.Put(cardTuning, rx, y, rw, S(654), z);
        MainWindow.Put(labProfile, pad, S(58), tw, S(22), z);
        MainWindow.Put(selProfile, pad, S(84), tw, S(44), z);
        MainWindow.Put(sliderSharpness, pad, S(142), tw, S(76), z);
        MainWindow.Put(sliderRsr, pad, S(220), tw, S(76), z);
        MainWindow.Put(sliderChillMin, pad, S(298), half, S(76), z);
        MainWindow.Put(sliderChillMax, pad + half + S(16), S(298), tw - half - S(16), S(76), z);
        MainWindow.Put(sliderTarget, pad, S(376), tw, S(76), z);
        MainWindow.Put(labBoost, pad, S(460), tw, S(22), z);
        MainWindow.Put(selBoost, pad, S(486), tw, S(40), z);
        MainWindow.Put(labVsync, pad, S(536), tw, S(22), z);
        MainWindow.Put(selVsync, pad, S(562), tw, S(84), z);

        // Screen.
        MainWindow.Put(cardVari, x0, y, iw, S(150), z);
        MainWindow.Put(rowVari, S(4), S(8), iw - S(8), S(64), z);
        MainWindow.Put(selVari, pad, S(84), iw - 2 * pad, S(48), z);

        int y2 = y + S(162), ch = Math.Max(S(480), H - S(28) - y2);
        MainWindow.Put(cardColour, x0, y2, cw, ch, z);
        MainWindow.Put(btnColourReset, cw - pad - S(110), S(14), S(110), S(40), z);
        ESlider[] colour = { sliderTemperature, sliderSaturation, sliderContrast, sliderBrightness, sliderHue };
        for (int i = 0; i < colour.Length; i++)
            MainWindow.Put(colour[i], pad, S(66) + i * S(82), cw - 2 * pad, S(76), z);

        MainWindow.Put(cardDisplay, rx, y2, rw, ch, z);
        ListRow[] display = { rowVsr, rowGpuScaling, rowInteger, rowFreeSync };
        for (int i = 0; i < display.Length; i++)
            MainWindow.Put(display[i], S(12), S(60) + i * S(62), rw - S(24), S(60), z);
        MainWindow.Put(labScaling, pad, S(320), rw - 2 * pad, S(22), z);
        MainWindow.Put(selScaling, pad, S(346), rw - 2 * pad, S(44), z);
        MainWindow.Put(rowVideo, S(12), S(404), rw - S(24), S(64), z);
    }

    // ---------------------------------------------------------------- fill

    // Reads the driver and shows it. Called whenever the page comes on screen.
    public void Load()
    {
        state = Radeon.Read();
        ShowState();
    }

    void ShowState()
    {
        RadeonState s = state;
        bool live = s != null;
        if (selView.Enabled != live) { selView.Enabled = live; selView.Invalidate(); }
        // The readings join the name on the next Tick.
        if (!live) labDevice.Say("No AMD driver answered");
        else if (labDevice.Text.Length == 0 || labDevice.Text.StartsWith("No AMD")) labDevice.Say(ShortName(s.Gpu));
        if (!live)
        {
            foreach (Control c in Controls) if (c != selView && c != labDevice) Disable(c);
            return;
        }
        // With the lid closed the panel is not listed, and the screen
        // settings are missing for that reason, not for want of support.
        string noScreen = s.Panel.Length == 0 ? "The built-in screen is not active" : "Not offered for this screen";

        Row(rowFluid, s.FluidMotion, "Generated frames between the game's own");
        Row(rowRsr, s.SuperResolution, "Upscales games run below native resolution");
        Row(rowAntiLag, s.AntiLag, "Shorter delay between input and picture");
        Row(rowChill, s.Chill, "Lowers the frame rate while the picture is still");
        Row(rowBoost, s.Boost, "Drops the resolution during fast motion");
        Row(rowSharpen, s.Sharpening, "Restores detail softened by upscaling");
        Row(rowTarget, s.FrameTarget, "Caps the frame rate");
        rowShader.Enabled = s.ShaderCache.Supported;
        rowShader.Set(s.ShaderCache.Supported ? "Games rebuild it on their next run" : "Not offered here", false, "Reset");

        Slider(sliderSharpness, s.Sharpening, s.Sharpening.Value, s.Sharpening.On);
        // Its sharpness has a range only while AMD Software answers for it;
        // without, the slider stays greyed and Super Resolution itself works.
        Slider(sliderRsr, s.SuperResolution, s.SuperResolution.Value, s.SuperResolution.On);
        Slider(sliderChillMin, s.Chill, s.Chill.Value, s.Chill.On);
        Slider(sliderChillMax, s.Chill, s.Chill.Upper, s.Chill.On);
        // Shortened only when the driver gave a real range: an empty one has
        // to reach Slider as it is, so the slider stays disabled.
        RadeonSetting target = s.FrameTarget;
        if (target.Supported && target.Max > target.Min)
            target = new RadeonSetting
            {
                Supported = true, On = target.On, Value = target.Value, Min = target.Min, Step = target.Step,
                Max = Math.Max(target.Min + 1, Math.Max(Math.Min(target.Max, TARGET_SLIDER_MAX), target.Value))
            };
        Slider(sliderTarget, target, target.Value, target.On);

        boostChoices = Choices(s.Boost);
        string[] labels = new string[boostChoices.Length];
        for (int i = 0; i < labels.Length; i++) labels[i] = boostChoices[i] + "%";
        selBoost.Items = labels;
        Pick(selBoost, s.Boost.On ? Array.IndexOf(boostChoices, s.Boost.Value) : -1, s.Boost.On);
        Pick(selVsync, s.Vsync.Supported ? s.Vsync.Value : -1, s.Vsync.Supported);
        int profile = Radeon.ProfileOf(s);
        Pick(selProfile, profile, s.SuperResolution.Supported);
        // Switches that read Custom are the user's now: what was written down
        // before a bundle went on no longer describes them.
        if (profile == 0) Radeon.ForgetCustom();

        Row(rowVari, s.VariBright, "Dims the backlight to the picture to save battery", noScreen);
        Pick(selVari, s.VariBright.On ? s.VariBright.Value : -1, s.VariBright.On);

        Slider(sliderTemperature, s.Temperature, s.Temperature.Value, s.Temperature.Supported);
        Slider(sliderSaturation, s.Saturation, s.Saturation.Value, s.Saturation.Supported);
        Slider(sliderContrast, s.Contrast, s.Contrast.Value, s.Contrast.Supported);
        Slider(sliderBrightness, s.Brightness, s.Brightness.Value, s.Brightness.Supported);
        Slider(sliderHue, s.Hue, s.Hue.Value, s.Hue.Supported);
        bool anyColour = s.Temperature.Supported || s.Saturation.Supported || s.Contrast.Supported
                         || s.Brightness.Supported || s.Hue.Supported;
        if (btnColourReset.Enabled != anyColour) { btnColourReset.Enabled = anyColour; btnColourReset.Invalidate(); }

        Row(rowVsr, s.VirtualResolution, "Resolutions above the panel's own", noScreen);
        Row(rowGpuScaling, s.GpuScaling, "The Radeon scales, not the panel", noScreen);
        Row(rowInteger, s.IntegerScaling, "Whole pixels, for pixel art and old games", noScreen);
        Row(rowFreeSync, s.FreeSync, "The screen follows the game's frame rate", noScreen);
        Pick(selScaling, s.GpuScaling.On && s.ScalingMode.Supported ? s.ScalingMode.Value : -1,
             s.GpuScaling.On && s.ScalingMode.Supported);
        Row(rowVideo, s.VideoResolution, "Upscales low-resolution video");

        // Method and level only matter when the driver, not the game, picks
        // the anti-aliasing; the tessellation level only when overriding.
        // That is how Adrenalin shows them too.
        bool aa = s.AaMode.Supported, aaOwn = aa && s.AaMode.Value != 0;
        Pick(selAaMode, aa ? s.AaMode.Value : -1, aa);
        Pick(selAaMethod, aaOwn ? s.AaMethod.Value : -1, aaOwn);
        Pick(selAaLevel, aaOwn ? Array.IndexOf(Radeon.AA_LEVELS, s.AaLevel.Value) : -1, aaOwn);
        Row(rowMlaa, s.Mlaa, "Smooths edges after the picture is drawn");
        Row(rowAf, s.Anisotropic, "Sharper textures seen at an angle");
        Pick(selAfLevel, s.Anisotropic.On ? Array.IndexOf(Radeon.AF_LEVELS, s.Anisotropic.Value) : -1, s.Anisotropic.On);
        bool tess = s.TessMode.Supported, tessOwn = tess && s.TessMode.Value == 2;
        Pick(selTessMode, tess ? s.TessMode.Value : -1, tess);
        Pick(selTessLevel, tessOwn ? Array.IndexOf(Radeon.TESS_LEVELS, s.TessLevel.Value) : -1, tessOwn);
        Pick(selTextureQuality, s.TextureQuality.Supported ? s.TextureQuality.Value : -1, s.TextureQuality.Supported);
        Row(rowSurfaceFormat, s.SurfaceFormat, "Lighter texture formats where a game allows it");
        Row(rowTripleBuffering, s.TripleBuffering, "Smoother OpenGL games with vertical sync on");
    }

    // The values Boost's range allows, at most eight: a driver counting in
    // single percent would otherwise give fifty chips. Thinned evenly,
    // keeping both ends and the value already set.
    static int[] Choices(RadeonSetting s)
    {
        List<int> all = new List<int>();
        if (!s.Supported || s.Max <= s.Min) return all.ToArray();
        for (int v = s.Min; v <= s.Max; v += Math.Max(1, s.Step)) all.Add(v);
        if (all.Count <= 8) return all.ToArray();
        List<int> some = new List<int>();
        for (int i = 0; i < 8; i++) some.Add(all[(int)Math.Round(i * (all.Count - 1) / 7.0)]);
        if (all.Contains(s.Value) && !some.Contains(s.Value)) some.Add(s.Value);
        some.Sort();
        return some.ToArray();
    }

    // Refreshes the line under the title with what the Radeon is doing:
    // "Radeon 780M · 35 °C · 2% · 800 MHz · 384 of 512 MB". Called by the
    // page's own clock every second, which runs only while the page is on
    // screen, so the library is not asked while nobody is looking. Hiding the
    // window tells the page before the window itself reads as hidden, so the
    // clock can outlive it by one tick: that tick stops it.
    public void Tick()
    {
        if (!Visible) { clock.Stop(); return; }
        if (state == null) return;
        RadeonMetrics m = Radeon.Metrics();
        List<string> parts = new List<string> { ShortName(state.Gpu) };
        if (m != null)
        {
            if (m.Temperature >= 0) parts.Add(Math.Round(m.Temperature) + " °C");
            if (m.Load >= 0) parts.Add(Math.Round(m.Load) + "%");
            if (m.Clock >= 0) parts.Add(m.Clock + " MHz");
            if (m.MemoryUsed >= 0) parts.Add(m.MemoryUsed + (m.MemoryTotal > 0 ? " of " + m.MemoryTotal : "") + " MB");
        }
        labDevice.Say(string.Join(" · ", parts.ToArray()));
    }

    static void Row(ListRow r, RadeonSetting s, string subtitle)
    {
        Row(r, s, subtitle, "Not offered for this machine");
    }

    static void Row(ListRow r, RadeonSetting s, string subtitle, string missing)
    {
        if (r.Enabled != s.Supported) { r.Enabled = s.Supported; r.Invalidate(); }
        r.Set(s.Supported ? subtitle : missing, s.On, "");
    }

    static void Slider(ESlider e, RadeonSetting s, int value, bool enabled)
    {
        if (s.Supported && s.Max > s.Min)
        {
            e.Min = s.Min; e.Max = s.Max; e.Step = Math.Max(1, s.Step);
            if (!e.Dragging) e.SetValue(value);
        }
        enabled = enabled && s.Supported && s.Max > s.Min;
        if (e.Enabled != enabled) e.Enabled = enabled;
        e.Invalidate();
    }

    static void Pick(Control c, int selected, bool enabled)
    {
        ButtonGroup g = c as ButtonGroup;
        Chips k = c as Chips;
        if (g != null) g.Selected = selected;
        if (k != null) k.Selected = selected;
        c.Enabled = enabled;
        c.Invalidate();
    }

    // Greys out every control under c. Cards and texts are left enabled: a
    // disabled card would keep its children deaf after ShowState enables them
    // again, if the driver answers on a later visit.
    static void Disable(Control c)
    {
        if (!(c is Surface) && !(c is PText)) c.Enabled = false;
        foreach (Control child in c.Controls) Disable(child);
        c.Invalidate();
    }

    static string ShortName(string gpu)
    {
        return gpu.Replace("AMD ", "").Replace("(TM)", "").Replace("(R)", "").Replace(" Graphics", "").Trim();
    }

    // ------------------------------------------------------------- changes

    // "Before" is read fresh, not taken from the page: Adrenalin may have
    // changed something since, and its change would otherwise be reported
    // as a side effect of this click.
    void ChangeSwitch(RadeonSwitch which, bool on, string name)
    {
        RadeonState before = Radeon.Read() ?? state;
        bool ok = Radeon.Set(which, on);
        state = Radeon.Read();
        ShowState();
        say(ok ? name + (on ? " on" : " off") + Moved(before, state, name) : name + ": the driver did not take it");
    }

    void ChangeProfile(int profile)
    {
        RadeonState before = Radeon.Read() ?? state;
        int was = Radeon.ProfileOf(before);
        if (profile == 0 && was == 0) { ShowState(); return; }
        bool remembered;
        bool ok = Radeon.ApplyProfile(profile, out remembered);
        state = Radeon.Read();
        ShowState();
        string done = profile != 0 ? Radeon.PROFILE_NAMES[profile] + " on"
                    : remembered ? "Custom: your switches from before are back"
                    : "Custom: " + Radeon.PROFILE_NAMES[was] + " switched off";
        string failed = profile != 0 ? Radeon.PROFILE_NAMES[profile] + " did not fully take"
                      : "Custom: some switches did not go back";
        say((ok ? done : failed) + Moved(before, state, null));
    }

    void ChangeNumber(RadeonNumber which, int value, string message)
    {
        RadeonState before = Radeon.Read() ?? state;
        bool ok = Radeon.Set(which, value);
        state = Radeon.Read();
        ShowState();
        say(ok ? message + Moved(before, state, null) : "The driver did not take it");
    }

    // Every colour control back to what Adrenalin's own reset gives.
    void ResetColour()
    {
        RadeonState s = state;
        if (s == null) return;
        bool ok = true;
        ok &= Back(RadeonNumber.Temperature, s.Temperature, Radeon.DEFAULT_TEMPERATURE);
        ok &= Back(RadeonNumber.Saturation, s.Saturation, Radeon.DEFAULT_SATURATION);
        ok &= Back(RadeonNumber.Contrast, s.Contrast, Radeon.DEFAULT_CONTRAST);
        ok &= Back(RadeonNumber.Brightness, s.Brightness, Radeon.DEFAULT_BRIGHTNESS);
        ok &= Back(RadeonNumber.Hue, s.Hue, Radeon.DEFAULT_HUE);
        state = Radeon.Read();
        ShowState();
        say(ok ? "Colour back to default" : "Colour partly reset: the driver refused a value");
    }

    static bool Back(RadeonNumber which, RadeonSetting s, int value)
    {
        if (!s.Supported || s.Value == value) return true;
        return Radeon.Set(which, value);
    }

    void ResetShaderCache()
    {
        DialogResult r = MessageBox.Show(
            "Reset the shader cache?\n\nEvery game rebuilds its shaders the next time it runs, so its first minutes may stutter.",
            "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (r != DialogResult.OK) return;
        say(Radeon.ResetShaderCache() ? "Shader cache reset" : "The driver did not reset the shader cache");
    }

    // The switches a change moved besides its own, said in the same message:
    // " · Chill turned off".
    static string Moved(RadeonState before, RadeonState after, string except)
    {
        if (before == null || after == null) return "";
        List<string> parts = new List<string>();
        Compare(parts, except, "Fluid Motion Frames", before.FluidMotion, after.FluidMotion);
        Compare(parts, except, "Super Resolution", before.SuperResolution, after.SuperResolution);
        Compare(parts, except, "Anti-Lag", before.AntiLag, after.AntiLag);
        Compare(parts, except, "Chill", before.Chill, after.Chill);
        Compare(parts, except, "Boost", before.Boost, after.Boost);
        Compare(parts, except, "Image Sharpening", before.Sharpening, after.Sharpening);
        Compare(parts, except, "Frame rate target", before.FrameTarget, after.FrameTarget);
        Compare(parts, except, "Vari-Bright", before.VariBright, after.VariBright);
        Compare(parts, except, "Virtual Super Resolution", before.VirtualResolution, after.VirtualResolution);
        Compare(parts, except, "GPU scaling", before.GpuScaling, after.GpuScaling);
        Compare(parts, except, "Integer scaling", before.IntegerScaling, after.IntegerScaling);
        Compare(parts, except, "FreeSync", before.FreeSync, after.FreeSync);
        Compare(parts, except, "Video Super Resolution", before.VideoResolution, after.VideoResolution);
        Compare(parts, except, "Morphological AA", before.Mlaa, after.Mlaa);
        Compare(parts, except, "Anisotropic filtering", before.Anisotropic, after.Anisotropic);
        Compare(parts, except, "Surface format optimization", before.SurfaceFormat, after.SurfaceFormat);
        Compare(parts, except, "OpenGL triple buffering", before.TripleBuffering, after.TripleBuffering);
        return parts.Count == 0 ? "" : " · " + string.Join(", ", parts.ToArray());
    }

    static void Compare(List<string> parts, string except, string name, RadeonSetting a, RadeonSetting b)
    {
        if (name == except || a.On == b.On) return;
        parts.Add(name + (b.On ? " turned on" : " turned off"));
    }
}

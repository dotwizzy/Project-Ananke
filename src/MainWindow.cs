// MainWindow.cs - Project Ananke, Legion edition.
//
// The layout is the one the OMEN edition arrived at: fewer boxes and more
// air, the rings sharing one card with memory, storage and battery, the
// selectors side by side under their own labels, a pill top right that always
// says profile and rpm.
//
// What changed with the chassis:
//
//   - A COOLING page exists. On the OMEN the fan curve was the one feature
//     the project refused to ship, because writing a curve meant writing to
//     the embedded controller and that meant a kernel driver. Lenovo puts it
//     behind a BIOS call, so the page is here and nothing was installed to
//     get it.
//   - The keyboard page is backlight only for now. This chassis has a per-key
//     Spectrum keyboard on HID rather than the OMEN's four BIOS-addressable
//     zones, so the colour grid would be a different conversation with a
//     different device - and a half-wired one would be worse than none.
//   - The Windows key lock is a real switch. The OMEN could only watch it.
//   - cTGP and PPAB are watts, not on and off, because here the firmware says
//     how many.
//
// Every string the user sees is English.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Management;
using System.Windows.Forms;

class MainWindow : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    // The frame of design I: a navigation column and one rounded pane per
    // page, drawn by the controls in Pixel.cs.
    Panel navPanel;
    PText navTitle;
    NavItem[] nav;
    NavItem navAbout;
    Surface pageHome, pagePerf, pageCool, pageKeys, pageGpu, pageSystem, pageApps;
    RadeonPage pageRadeon;
    ColourSoundPage pageColour;
    Surface[] pages = new Surface[0];
    Timer clock, safetyClock, autoClock;

#pragma warning disable 0169, 0649
    // Asked after by logic below that the new layout has no place for; they
    // stay null and every use is guarded.
    Segmented selBacklight;
    DataRow rowEffect, rowEffectDetail;
#pragma warning restore 0169, 0649

    // Overview.
    Glance glance;
    Tile tileProfile, tileFull, tileDust, tileHz, tileOd, tileWin, tileLight;
    PillSlider pillHomeKeys;
    ListRow rowHomeGraphics, rowHomeLimits, rowHomePower, rowHomeBattery;

    // Performance: the limits of the custom profile, and only the ones the
    // firmware lists. Ranges and choices come from its capability table.
    ButtonGroup selProfile;
    Surface cardCpuTuning, cardGpuTuning;
    PText labCpuModel, labGpuModel, labGpuCtgp, labGpuPpab, notePerf;
    ESlider sliderCpuPpt, sliderCpuFpl, sliderCpuTemp, sliderGpuTemp;
    Chips selGpuCtgp, selGpuPpab;
    PButton btnResetPerf, btnApplyPerf;
    int[] ctgpChoices = new int[0], ppabChoices = new int[0];

    // Fans.
    Surface cardCurve, cardNow;
    ButtonGroup selSensor;
    FanCurveEditor curve;
    Chips selPresetCool;
    PButton buttonApply;
    WavyBar wavyCpu, wavyGpu;
    ListRow rowFullSpeed, rowDust;

    // Keyboard.
    PButton buttonExport, buttonImport, buttonWrite;
    Surface cardMap, cardLibrary;
    VisualKeyboardMap visualKeyboard;
    EffectGrid effectGrid;
    ButtonGroup selEffectSpeed, selEffectDirection;
    SwatchRow selEffectColours;
    PText labEffectSpeed, labEffectDirection, labEffectColours;
    // What has been chosen for each effect, so going back to one finds it as
    // it was left.
    int[] effectSpeed, effectDirection, effectPreset;
    ButtonGroup selKeyboardSlots;
    PillSlider sliderKeyBrightness;
    ListRow toggleWinKey, toggleTouchpad;

    // Display & battery.
    Surface cardMode, cardScreen, cardBattery, noteGraphicsBox;
    ButtonGroup selGraphics, selRefresh;
    PText noteGraphics, labRefresh, labRefreshNote, batteryPercent, batteryState, batteryHealth, noteBattery, labGpuSection;
    ListRow rowConservation, rowRapid;
    ListRow toggleOverdrive;
    ESlider sliderBrightness;
    BatteryGauge batteryGauge;
    ListRow rowGpuTemp, rowGpuLoad, rowGpuClock, rowGpuPower;
    int[] refreshRates = new int[0];

    // System.
    Surface cardPowerMode, cardAuto, cardDisks;
    ButtonGroup selWinMode;
    ListRow rowKeepAwake, rowOverlay, rowQuiet, rowSyncWinMode, rowAutoOn, rowAutoRefresh, rowAutoApps;
    ListRow rowMic, rowFnKeys;
    PText labAutoBattery, labAutoMains;
    Chips selAutoBattery, selAutoMains;
    List<ListRow> diskRows = new List<ListRow>();
    AutomationRules rules = new AutomationRules();
    AutomationRules.Target lastAutomation;
    bool automationPrimed;

    // Apps.
    Surface cardStartup, cardDgpu;
    PText noteDgpu;
    List<ListRow> startupRows = new List<ListRow>();
    List<ListRow> dgpuRows = new List<ListRow>();

    // The design's canvas: the boards were drawn at 1280 x 800, so the
    // layout below uses their numbers directly and scales them.
    const float REF_W = 1280f, REF_H = 800f;

    // Five, not four. Extreme is bit 3 of SupportedPowerModes and Custom is
    // bit SIXTEEN - reading bit 3 as "custom" hides both of them, which is
    // what happened here first.
    static readonly string[] PROFILE_NAMES =
    { "Quiet", "Balanced", "Performance", "Extreme", "Custom" };

    // Curve shapes the interface offers, applied to the single firmware
    // table. They are named for what they do to this chassis, and every one
    // of them is clamped to the safe floor and to the profile's ceiling
    // before it is written, so none can ask for something the machine
    // refuses.
    struct Preset
    {
        public string Name;
        public ushort[] Levels;
        public Preset(string name, ushort[] levels) { Name = name; Levels = levels; }
    }

    // Every one of them is a ramp that starts low, because that is the only
    // shape this firmware actually cools with. The steep one is not a guess:
    // held under a steady light load it settled at 1800 rpm where the
    // minimum curve settled at 1250, and a flat table at the ceiling settled
    // at 400 - see FanCurveShape for the measurements.
    static readonly Preset[] PRESETS =
    {
        new Preset("Silent",     new ushort[] { 1, 1, 1, 2, 3, 4, 5, 6, 7,  8 }),
        new Preset("Default",    new ushort[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }),
        new Preset("Cooler",     new ushort[] { 1, 2, 4, 6, 8, 9, 10, 10, 10, 10 }),
        new Preset("Aggressive", new ushort[] { 1, 3, 5, 7, 9, 10, 10, 10, 10, 10 })
    };

    // The three sensor and fan pairs this chassis exposes, filled in from the
    // firmware at construction. Names come from FanCurveShape, not from here.
    FanCurveShape.Pair[] pairs = new FanCurveShape.Pair[0];
    ushort[] ladder = new ushort[0];

    // ONE curve, not three.
    //
    // The interface lets you look at the curve against any of the three
    // sensors, because each of them crosses its steps at different
    // temperatures and which one you care about depends on what you are
    // doing. But there is a single table in the firmware: writing it and then
    // reading all three pairs back gives the same ten levels every time.
    // Offering three editable curves would have been a lie the hardware
    // quietly corrects.
    ushort[] editedCurve = (ushort[])FanCurveShape.Default.Clone();

    public MainWindow(bool hidden)
    {
        // The interface is English, so are its numbers: "84.6 Wh", not the
        // "84,6" an Italian Windows would format.
        System.Globalization.CultureInfo english = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Threading.Thread.CurrentThread.CurrentCulture = english;
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = english;
        startHidden = hidden;
        SystemTheme.Reread();
        Text = "Project Ananke";
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Regular(9.5f);
        // NOT AutoScaleMode.Dpi: the window is already DPI-aware and receives
        // physical pixels, so letting WinForms scale on top multiplied a
        // second time. The sizes are computed here.
        AutoScaleMode = AutoScaleMode.None;
        MinimumSize = new Size(1024, 640);
        WindowState = FormWindowState.Maximized;
        try { Icon = Assets.Icon(); } catch { }

        pairs = FanCurveShape.Pairs();
        ladder = FanCurveShape.SpeedLadder();
        if (ladder == null) ladder = new ushort[0];

        // Dark title bar and rounded corners: the two DWM attributes the
        // Windows 11 system apps use. Without the first the bar stays white
        // and clashes with everything else.
        HandleCreated += delegate
        {
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); SystemTheme.StyleWindow(Handle);
            int corners = 2;
            DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
        };

        // 1/2/3/4 change page, with or without Ctrl. Without a modifier
        // because the only way to drive the program from outside is
        // PostMessage, which delivers the key but not the state of Ctrl; and
        // there is not one text field in here, so a digit has no other job.
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9)
            { ShowPage(e.KeyCode - Keys.D1); e.Handled = true; }
        };

        try { HudOverlay.Initialize(Handle); } catch { }

        // Nothing is docked: the whole layout is one arithmetic in Arrange,
        // so there is no docking order to get wrong (the old sidebar vanished
        // mid-resize for exactly that reason).
        refreshRates = DisplaySettings.SupportedRefreshRates();
        rules = AutomationRules.Load(AutomationPath());
        Nvml.Start();
        BuildNavigation();
        pageHome = BuildHome();
        pagePerf = BuildPerformance();
        pageCool = BuildCooling();
        pageKeys = BuildKeyboard();
        pageGpu  = BuildGraphics();
        pageSystem = BuildSystem();
        pageApps = BuildApps();
        pageRadeon = new RadeonPage(Osd);
        pageColour = new ColourSoundPage(Osd);
        pages = new Surface[] { pageHome, pagePerf, pageCool, pageKeys, pageGpu, pageColour, pageRadeon, pageSystem, pageApps };
        foreach (Surface p in pages) Controls.Add(p);
        Controls.Add(navPanel);
        ShowPage(0);

        Resize += delegate { Arrange(); };
        Shown += delegate { SystemTheme.Reread(); ApplyTheme(); Arrange(); };
        DpiChanged += delegate { Arrange(); };
        Arrange();

        BuildTray();
        // Clicking the X does not kill the program: it stays in the tray, or
        // the shortcuts and the notifications would go with it. It quits from
        // the tray menu, like any tool of this kind.
        FormClosing += delegate(object s, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideToTray(); }
        };
        Resize += delegate { if (WindowState == FormWindowState.Minimized) HideToTray(); };
        ListenForKeys();
        if (LenovoHotkeys.Replaced()) StartFnKeys();

        clock = new Timer { Interval = 1000 };
        clock.Tick += delegate { Sample(); };
        safetyClock = new Timer { Interval = 1000 };
        safetyClock.Tick += delegate { SafetySample(); };
        if (hidden) StartSafetyPolling();
        else StartVisiblePolling();
        // One full reading at startup even in the tray: the first call to the
        // Windows counters costs half a second (GPU load alone), and it is
        // better paid now than when the window is opened.
        if (IsHandleCreated) Sample();
        else HandleCreated += delegate { Sample(); };

        // Automation runs whether or not the window is open: the charger
        // comes out while the program sits in the tray.
        autoClock = new Timer { Interval = 3000 };
        autoClock.Tick += delegate { RunAutomation(false); };
        autoClock.Start();
        Microsoft.Win32.SystemEvents.PowerModeChanged += delegate
        {
            try { BeginInvoke((MethodInvoker)delegate { RunAutomation(false); }); } catch { }
        };
    }

    // ------------------------------------------------------------ building

    static Surface NewPage(string title)
    {
        Surface p = new Surface { Title = title, TitleLarge = true, TitleSize = 32, TitlePad = 36, TitleTop = 28, Visible = false };
        p.Fill = delegate { return Theme.Pane; };
        return p;
    }

    internal static Surface NewCard(string title)
    {
        Surface c = new Surface { Title = title, TitleSize = 18, Radius = 28 };
        c.Fill = delegate { return Theme.Card; };
        return c;
    }

    internal static void Add(Control parent, params Control[] children)
    {
        foreach (Control c in children) parent.Controls.Add(c);
    }

    // Places a control and hands it the scale.
    internal static void Put(Control c, int x, int y, int w, int h, float zoom)
    {
        c.SetBounds(x, y, Math.Max(1, w), Math.Max(1, h));
        PixelControl pc = c as PixelControl;
        if (pc != null) pc.Zoom = zoom;
        Surface sf = c as Surface;
        if (sf != null) sf.Zoom = zoom;
        FanCurveEditor fc = c as FanCurveEditor;
        if (fc != null) fc.Zoom = zoom;
        VisualKeyboardMap km = c as VisualKeyboardMap;
        if (km != null) km.Zoom = zoom;
    }

    static readonly string[] PAGE_GLYPHS = { "home", "bolt", "fan", "keyboard", "monitor", "sound", "gpu", "chip", "list" };
    static readonly string[] PAGE_TITLES = { "Overview", "Performance", "Fans", "Keyboard", "Display & battery", "Colour & sound", "Radeon", "System", "Apps" };
    static readonly string[] PAGE_NOTES =
    {
        "--", "Profiles and power limits", "Curve, full speed, cleaning", "Lighting slots and locks",
        "Refresh rate, graphics, charge", "Calibration, HDR, equaliser", "Adrenalin: games, screen, quality",
        "Power mode, automation, disks", "Startup and GPU apps"
    };
    // Each page keeps its own colour in the navigation, as the Pixel settings
    // do; the overview takes the accent itself.
    static readonly double[] PAGE_HUES = { -1, 95, 185, 330, 60, 235, 15, 280, 140 };

    void BuildNavigation()
    {
        navPanel = new Panel { BackColor = Theme.Background };
        navTitle = new PText { TextSize = 40, Display = true };
        navTitle.Ink = delegate { return Theme.Text; };
        navTitle.Text = "Ananke";
        navPanel.Controls.Add(navTitle);

        nav = new NavItem[PAGE_TITLES.Length];
        for (int i = 0; i < nav.Length; i++)
        {
            int index = i;
            NavItem n = new NavItem { Glyph = PAGE_GLYPHS[i], Title = PAGE_TITLES[i], Subtitle = PAGE_NOTES[i] };
            n.Click += delegate { ShowPage(index); };
            nav[i] = n;
            navPanel.Controls.Add(n);
        }
        navAbout = new NavItem { Glyph = "chip", Title = "About this machine" };
        navAbout.Click += delegate { ShowAbout(); };
        navPanel.Controls.Add(navAbout);
        ApplyNavColours();
    }

    void ApplyNavColours()
    {
        if (nav == null) return;
        bool dark = !SystemTheme.Light;
        for (int i = 0; i < nav.Length; i++)
        {
            double hue = PAGE_HUES[i] >= 0 ? PAGE_HUES[i] : Tonal.Hue(Theme.Seed);
            nav[i].IconBack = Tonal.Tone(hue, 30, dark ? 22 : 90);
            nav[i].IconInk = Tonal.Tone(hue, 40, dark ? 85 : 30);
            nav[i].Invalidate();
        }
        if (navAbout != null)
        {
            navAbout.IconBack = Theme.Tile;
            navAbout.IconInk = Theme.Faint;
        }
    }

    int currentPage;

    void ShowPage(int index)
    {
        if (index < 0 || index >= pages.Length) return;
        currentPage = index;
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = i == index;
            nav[i].Active = i == index;
            nav[i].Invalidate();
        }
        // Entering a page reads its values straight away rather than waiting
        // for the timer: that would be a second of empty boxes.
        if (clock != null) Sample();
        if (index == 1) LoadTuning(false);
        if (index == 2) LoadCurve();
        if (index == 3)
        {
            LoadLibrary();
            int now = SpectrumKeyboard.Profile();
            if (now >= 1 && now <= SpectrumKeyboard.PROFILE_COUNT)
            {
                selKeyboardSlots.Selected = now - 1;
                selKeyboardSlots.Invalidate();
                DescribeProfile(now);
            }
        }
        // The colour and sound page (5) and the Radeon page (6) read
        // themselves whenever they come on screen, including when the window
        // comes back from the tray.
        if (index == 7) LoadSystem();
        if (index == 8) LoadApps();
    }

    // ------------------------------------------------------------ overview

    Surface BuildHome()
    {
        Surface p = NewPage("");
        glance = new Glance();

        tileProfile = new Tile { Glyph = "bolt", Title = "Profile", Subtitle = "--", On = true };
        tileProfile.Click += delegate { CycleProfile(); };
        tileFull = new Tile { Glyph = "fan", Title = "Full speed", Subtitle = "--" };
        tileFull.Click += delegate { SetFanFullSpeed(!tileFull.On); };
        tileDust = new Tile { Glyph = "refresh", Title = "Dust clean", Subtitle = "30 s" };
        tileDust.Click += delegate { ToggleDustCleaning(); };
        tileHz = new Tile { Glyph = "monitor", Title = "Refresh", Subtitle = "--" };
        tileHz.Click += delegate { SwitchRefreshRate(!tileHz.On); };
        tileOd = new Tile { Glyph = "plus", Title = "Overdrive", Subtitle = "--" };
        tileOd.Click += delegate { SwitchOverdrive(!tileOd.On); };
        tileWin = new Tile { Glyph = "lock", Title = "Win key", Subtitle = "--" };
        tileWin.Click += delegate { SetWinKeyLock(!tileWin.On); };
        tileLight = new Tile { Glyph = "keyboard", Title = "Lighting", Subtitle = "--" };
        tileLight.Click += delegate { NextLightingSlot(); };

        pillHomeKeys = new PillSlider { Glyph = "sun", Max = SpectrumKeyboard.BRIGHTNESS_MAX };
        pillHomeKeys.Label = delegate(int v) { return "Keyboard " + v + " / " + SpectrumKeyboard.BRIGHTNESS_MAX; };
        pillHomeKeys.ValueChanged += delegate(object s, int v) { SetKeyboardBrightness(v); };

        rowHomeGraphics = new ListRow { Title = "Graphics mode", Subtitle = "--", Trailing = RowTrailing.Chevron, Position = RowPosition.First };
        rowHomeGraphics.Activated += delegate { ShowPage(4); };
        rowHomeLimits = new ListRow { Title = "Power limits", Subtitle = "--", Trailing = RowTrailing.Chevron, Position = RowPosition.Middle };
        rowHomeLimits.Activated += delegate { ShowPage(1); };
        rowHomePower = new ListRow { Title = "Power draw", Subtitle = "Measured by the processor and the graphics card", Trailing = RowTrailing.Value, TrailingText = "--", Position = RowPosition.Middle };
        rowHomeBattery = new ListRow { Title = "Battery", Subtitle = "--", Trailing = RowTrailing.Chevron, Position = RowPosition.Last };
        rowHomeBattery.Activated += delegate { ShowPage(4); };

        Add(p, glance, tileProfile, tileFull, tileDust, tileHz, tileOd, tileWin, tileLight, pillHomeKeys,
               rowHomeGraphics, rowHomeLimits, rowHomePower, rowHomeBattery);
        return p;
    }

    // --------------------------------------------------------- performance

    Surface BuildPerformance()
    {
        Surface p = NewPage("Performance");
        selProfile = new ButtonGroup { Items = PROFILE_NAMES, Selected = -1 };
        selProfile.Chosen += delegate(object s, int i) { SetProfile(i); };

        // The undervolt, PBO and GPU clock offsets are not offered: the
        // undervolt is read and not written by design (docs/hardware-83M0.md)
        // and the rest have no firmware path on this machine.
        cardCpuTuning = NewCard("CPU");
        labCpuModel = new PText { TextSize = 13, Align = StringAlignment.Far };
        labCpuModel.Text = CpuName();
        sliderCpuPpt = new ESlider { Caption = "Sustained power", Unit = "W" };
        sliderCpuFpl = new ESlider { Caption = "Short boost", Unit = "W" };
        sliderCpuTemp = new ESlider { Caption = "Temperature limit", Unit = "°C" };
        Add(cardCpuTuning, labCpuModel, sliderCpuPpt, sliderCpuFpl, sliderCpuTemp);

        // cTGP and PPAB are short lists, not ranges, so they are chips rather
        // than sliders that would land between two allowed values.
        cardGpuTuning = NewCard("GPU");
        labGpuModel = new PText { TextSize = 13, Align = StringAlignment.Far };
        labGpuModel.Text = GpuName();
        labGpuCtgp = new PText { TextSize = 15 };
        labGpuCtgp.Ink = delegate { return Theme.Text; };
        labGpuCtgp.Text = "Power (cTGP)";
        selGpuCtgp = new Chips();
        selGpuCtgp.Chosen += delegate(object s, int i) { selGpuCtgp.Selected = i; selGpuCtgp.Invalidate(); };
        labGpuPpab = new PText { TextSize = 15 };
        labGpuPpab.Ink = delegate { return Theme.Text; };
        labGpuPpab.Text = "Dynamic boost (PPAB)";
        selGpuPpab = new Chips();
        selGpuPpab.Chosen += delegate(object s, int i) { selGpuPpab.Selected = i; selGpuPpab.Invalidate(); };
        sliderGpuTemp = new ESlider { Caption = "Temperature limit", Unit = "°C" };
        Add(cardGpuTuning, labGpuModel, labGpuCtgp, selGpuCtgp, labGpuPpab, selGpuPpab, sliderGpuTemp);

        notePerf = new PText { TextSize = 14, Wrap = true };
        btnResetPerf = new PButton { Caption = "Factory values", Kind = ButtonKind.Tonal };
        btnResetPerf.Click += delegate { LoadTuning(true); };
        btnApplyPerf = new PButton { Caption = "Apply to Custom" };
        btnApplyPerf.Click += delegate { ApplyTuning(); };

        Add(p, selProfile, cardCpuTuning, cardGpuTuning, notePerf, btnResetPerf, btnApplyPerf);
        return p;
    }

    // ---------------------------------------------------------------- fans

    Surface BuildCooling()
    {
        Surface p = NewPage("Fans");

        cardCurve = NewCard("Fan curve");
        string[] sensors = new string[pairs.Length];
        for (int i = 0; i < pairs.Length; i++) sensors[i] = pairs[i].Name;
        selSensor = new ButtonGroup { Items = sensors, Selected = pairs.Length > 0 ? 0 : -1, FontSize = 13 };
        selSensor.Chosen += delegate(object s, int i) { selSensor.Selected = i; selSensor.Invalidate(); LoadCurve(); };

        curve = new FanCurveEditor();
        curve.Edited += delegate
        {
            UpdateCurveButtons();
            selPresetCool.Selected = -1;
            selPresetCool.Invalidate();
        };

        // The names come from PRESETS itself: a separate list once said
        // "Aggressive" over the Cooler curve and left the real one out.
        string[] presetNames = new string[PRESETS.Length];
        for (int i = 0; i < PRESETS.Length; i++) presetNames[i] = PRESETS[i].Name;
        selPresetCool = new Chips { Items = presetNames, Selected = -1 };
        selPresetCool.Chosen += delegate(object s, int i)
        {
            selPresetCool.Selected = i;
            selPresetCool.Invalidate();
            editedCurve = (ushort[])PRESETS[i].Levels.Clone();
            curve.Load(Steps(), ladder, editedCurve, Firmware.CurveCeiling());
            UpdateCurveButtons();
        };
        buttonApply = new PButton { Caption = "Apply curve" };
        buttonApply.Click += delegate { ApplyCurve(); };
        Add(cardCurve, selSensor, curve, selPresetCool, buttonApply);

        cardNow = NewCard("Right now");
        wavyCpu = new WavyBar { Caption = "CPU fan" };
        wavyGpu = new WavyBar { Caption = "GPU fan" };
        Add(cardNow, wavyCpu, wavyGpu);

        rowFullSpeed = new ListRow { Title = "Full speed", Subtitle = "Custom profile only", Trailing = RowTrailing.Switch, Position = RowPosition.First };
        rowFullSpeed.Toggled += delegate(object s, bool on) { SetFanFullSpeed(on); };
        rowDust = new ListRow { Title = "Dust cleaning", Subtitle = "30 s at full speed, then back", Trailing = RowTrailing.Button, TrailingText = "Start", Position = RowPosition.Last };
        rowDust.Activated += delegate { ToggleDustCleaning(); };

        Add(p, cardCurve, cardNow, rowFullSpeed, rowDust);
        return p;
    }

    // The temperature steps to draw the curve against: whichever sensor the
    // view selector is on.
    ushort[] Steps()
    {
        int i = SensorIndex();
        return (i >= 0 && i < pairs.Length) ? pairs[i].Steps : new ushort[] { 30, 40, 50, 60, 70, 75, 80, 85, 90, 95 };
    }

    // ------------------------------------------------------------ keyboard

    Surface BuildKeyboard()
    {
        Surface p = NewPage("Keyboard");
        buttonImport = new PButton { Caption = "Import", Kind = ButtonKind.Outlined };
        buttonImport.Click += delegate { ImportLighting(); };
        buttonExport = new PButton { Caption = "Export", Kind = ButtonKind.Outlined };
        buttonExport.Click += delegate { ExportLighting(); };

        cardMap = NewCard("");
        visualKeyboard = new VisualKeyboardMap();
        cardMap.Controls.Add(visualKeyboard);

        cardLibrary = NewCard("");
        effectGrid = new EffectGrid();
        effectGrid.Chosen += delegate { ShowEffectSettings(); UpdateWriteButton(); UpdateEffectPreview(); };
        selEffectSpeed = new ButtonGroup { Items = new[] { "Slow", "Medium", "Fast" }, Enabled = false };
        selEffectSpeed.Chosen += delegate(object s, int i) { ChangeEffect(i + 1, -1, -1); };
        selEffectDirection = new ButtonGroup { Items = new[] { "←", "→", "↑", "↓" }, FontSize = 17, Enabled = false };
        selEffectDirection.Chosen += delegate(object s, int i)
        {
            EffectKind kind = ChosenEffect();
            if (kind != null && kind.Directions != null) ChangeEffect(-1, kind.Directions[i], -1);
        };
        selEffectColours = new SwatchRow { Enabled = false };
        selEffectColours.Items = new int[LightingLibrary.Presets.Length][];
        selEffectColours.Names = new string[LightingLibrary.Presets.Length];
        for (int i = 0; i < LightingLibrary.Presets.Length; i++)
        {
            selEffectColours.Items[i] = LightingLibrary.Presets[i].Colours;
            selEffectColours.Names[i] = LightingLibrary.Presets[i].Name;
        }
        selEffectColours.Chosen += delegate(object s, int i) { ChangeEffect(-1, -1, i); };
        labEffectSpeed = new PText { Text = "Speed", Semibold = true, TextSize = 13 };
        labEffectDirection = new PText { Text = "Direction", Semibold = true, TextSize = 13 };
        labEffectColours = new PText { Text = "Colours", Semibold = true, TextSize = 13 };
        buttonWrite = new PButton { Caption = "Choose an effect", Enabled = false };
        buttonWrite.Click += delegate { ApplySelectedLibraryProfile(); };
        Add(cardLibrary, effectGrid, labEffectSpeed, selEffectSpeed, labEffectDirection, selEffectDirection,
            labEffectColours, selEffectColours, buttonWrite);

        string[] slots = new string[SpectrumKeyboard.PROFILE_COUNT];
        for (int i = 0; i < slots.Length; i++) slots[i] = (i + 1).ToString();
        selKeyboardSlots = new ButtonGroup { Items = slots, Selected = 0 };
        selKeyboardSlots.Chosen += delegate(object s, int i)
        {
            selKeyboardSlots.Selected = i;
            selKeyboardSlots.Invalidate();
            if (SpectrumKeyboard.SetProfile(i + 1)) Popup("keyboard", "Lighting", "Slot " + (i + 1), true);
            else Osd("Keyboard slot not changed");
            DescribeProfile(i + 1);
            UpdateWriteButton();
        };

        // The firmware's own ten levels, not a percentage that rounds onto
        // them. The speed of an effect belongs to the effect in the library.
        sliderKeyBrightness = new PillSlider { Glyph = "sun", Max = SpectrumKeyboard.BRIGHTNESS_MAX };
        sliderKeyBrightness.Label = delegate(int v) { return v + " / " + SpectrumKeyboard.BRIGHTNESS_MAX; };
        sliderKeyBrightness.ValueChanged += delegate(object s, int v) { SetKeyboardBrightness(v); };

        toggleWinKey = new ListRow { Title = "Windows key lock", Subtitle = "Keeps the Start menu out of games", Trailing = RowTrailing.Switch, Position = RowPosition.First };
        toggleWinKey.Toggled += delegate(object s, bool v) { SetWinKeyLock(v); };
        toggleTouchpad = new ListRow { Title = "Touchpad lock", Subtitle = "Fn+F10", Trailing = RowTrailing.Switch, Position = RowPosition.Middle };
        toggleTouchpad.Toggled += delegate(object s, bool v)
        { Firmware.TouchpadLocked(v); ShowTouchpad(); Sample(); };

        rowMic = new ListRow { Title = "Microphone", Subtitle = "Fn+F4 · every microphone at once", Trailing = RowTrailing.Switch, Glyph = "mic", Position = RowPosition.Middle };
        rowMic.Toggled += delegate(object s, bool live) { if (live != (micState == Microphone.LIVE)) ToggleMic(); };

        rowFnKeys = new ListRow { Title = "Fn keys by Ananke", Trailing = RowTrailing.Switch, Glyph = "keyboard", Position = RowPosition.Last };
        rowFnKeys.Toggled += delegate(object s, bool on) { SetFnKeysReplaced(on); };
        ShowFnKeysRow();

        Add(p, buttonImport, buttonExport, cardMap, cardLibrary, selKeyboardSlots, sliderKeyBrightness, toggleWinKey, toggleTouchpad, rowMic, rowFnKeys);
        return p;
    }

    // --------------------------------------------------- display & battery

    Surface BuildGraphics()
    {
        Surface p = NewPage("Display & battery");

        cardMode = NewCard("Graphics mode");
        selGraphics = new ButtonGroup { Items = new string[] { "Hybrid", "iGPU only", "Auto" }, Selected = -1 };
        selGraphics.Chosen += delegate(object s, int i) { ChangeGraphicsMode(i); };
        noteGraphicsBox = new Surface { Radius = 16 };
        noteGraphicsBox.Fill = delegate { return Theme.TertiaryContainer; };
        noteGraphics = new PText { TextSize = 14 };
        noteGraphics.Ink = delegate { return Theme.OnTertiaryContainer; };
        noteGraphics.Text = "A change takes effect after a restart.";
        noteGraphicsBox.Controls.Add(noteGraphics);
        Add(cardMode, selGraphics, noteGraphicsBox);

        cardScreen = NewCard("Screen");
        labRefresh = new PText { TextSize = 16 };
        labRefresh.Ink = delegate { return Theme.Text; };
        labRefresh.Text = "Refresh rate";
        labRefreshNote = new PText { TextSize = 13 };
        labRefreshNote.Text = "Lower saves battery";
        int lo = DisplaySettings.Choice(refreshRates, false), hi = DisplaySettings.Choice(refreshRates, true);
        selRefresh = new ButtonGroup { Items = hi > 0 ? new string[] { lo + " Hz", hi + " Hz" } : new string[] { "Fixed" }, Selected = -1, Enabled = hi > 0 };
        selRefresh.Chosen += delegate(object s, int i) { SwitchRefreshRate(i == 1); };
        toggleOverdrive = new ListRow { Title = "Overdrive", Subtitle = "Faster pixel response", Trailing = RowTrailing.Switch };
        toggleOverdrive.Toggled += delegate(object s, bool on) { SwitchOverdrive(on); };
        sliderBrightness = new ESlider { Caption = "Brightness", Unit = "%", Min = 0, Max = 100, ShowRange = false };
        sliderBrightness.ValueChanged += delegate(object s, int v)
        { if (!Brightness.Set(v)) Osd("Brightness not changed"); };
        Add(cardScreen, labRefresh, labRefreshNote, selRefresh, toggleOverdrive, sliderBrightness);

        cardBattery = NewCard("Battery");
        batteryGauge = new BatteryGauge();
        batteryPercent = new PText { TextSize = 48, Display = true };
        batteryPercent.Ink = delegate { return Theme.Text; };
        batteryPercent.Text = "--";
        batteryState = new PText { TextSize = 15 };
        batteryHealth = new PText { TextSize = 14, Wrap = true };
        batteryHealth.Ink = delegate { return Theme.Text; };
        // One at a time, as in Vantage: turning one on turns the other off.
        rowConservation = new ListRow { Title = "Conservation", Subtitle = "Stops charging early to spare the battery", Trailing = RowTrailing.Switch };
        rowConservation.Toggled += delegate(object s, bool on) { SetChargeMode(on ? BatteryCharge.CONSERVATION : BatteryCharge.NORMAL); };
        rowRapid = new ListRow { Title = "Rapid charge", Subtitle = "Charges faster, warmer", Trailing = RowTrailing.Switch };
        rowRapid.Toggled += delegate(object s, bool on) { SetChargeMode(on ? BatteryCharge.RAPID : BatteryCharge.NORMAL); };
        noteBattery = new PText { TextSize = 13, Wrap = true };
        Add(cardBattery, batteryGauge, batteryPercent, batteryState, batteryHealth, rowConservation, rowRapid, noteBattery);

        labGpuSection = new PText { TextSize = 14, Semibold = true };
        labGpuSection.Ink = delegate { return Theme.Purple; };
        labGpuSection.Text = GpuName();
        rowGpuTemp = new ListRow { Title = "Temperature", Trailing = RowTrailing.Value, TrailingText = "--", Position = RowPosition.First };
        rowGpuLoad = new ListRow { Title = "Load", Trailing = RowTrailing.Value, TrailingText = "--", Position = RowPosition.Middle };
        rowGpuClock = new ListRow { Title = "Core clock", Trailing = RowTrailing.Value, TrailingText = "--", Position = RowPosition.Middle };
        rowGpuPower = new ListRow { Title = "Power draw", Trailing = RowTrailing.Value, TrailingText = "--", Position = RowPosition.Last };

        Add(p, cardMode, cardScreen, cardBattery, labGpuSection, rowGpuTemp, rowGpuLoad, rowGpuClock, rowGpuPower);
        return p;
    }

    // -------------------------------------------------------------- system

    static readonly string[] AUTO_CHOICES = { "Leave it", "Quiet", "Balanced", "Performance", "Extreme", "Custom" };

    Surface BuildSystem()
    {
        Surface p = NewPage("System");

        cardPowerMode = NewCard("Windows power mode");
        selWinMode = new ButtonGroup { Items = PowerMode.Names, Selected = -1, FontSize = 14 };
        selWinMode.Chosen += delegate(object s, int i)
        {
            Osd(PowerMode.Set(i) ? "Windows: " + PowerMode.Names[i].ToLower() : "Windows power mode not changed");
            Sample();
        };
        rowSyncWinMode = new ListRow { Title = "Follow the Lenovo profile", Subtitle = "Quiet → efficiency, fast profiles → performance", Trailing = RowTrailing.Switch };
        rowSyncWinMode.Toggled += delegate(object s, bool on)
        {
            rules.SyncWindowsPowerMode = on;
            SaveRules();
            if (on) SyncWindowsMode(Firmware.Profile());
        };
        Add(cardPowerMode, selWinMode, rowSyncWinMode);

        rowOverlay = new ListRow { Title = "In-game overlay", Subtitle = "Temperatures, clocks and fans over the game", Trailing = RowTrailing.Switch, Glyph = "graph", Position = RowPosition.Middle };
        rowOverlay.Toggled += delegate(object s, bool on) { if (on != (HudOverlay.Instance != null && HudOverlay.Instance.Visible)) ToggleOverlay(); };

        rowKeepAwake = new ListRow { Title = "Keep awake", Subtitle = "No sleep, and the screen stays on", Trailing = RowTrailing.Switch, Glyph = "cup", Position = RowPosition.First };
        rowKeepAwake.Toggled += delegate(object s, bool on)
        {
            if (KeepAwake.Set(on)) Popup("cup", "Keep awake", on ? "On · no sleep" : "Off · sleep allowed", on);
            else { Osd("Windows refused the request"); rowKeepAwake.Set(rowKeepAwake.Subtitle, KeepAwake.On, ""); }
        };

        cardDisks = NewCard("Disks");

        cardAuto = NewCard("Automation");
        rowAutoOn = new ListRow { Title = "Switch with the power source", Subtitle = "Applied when the charger goes in or out", Trailing = RowTrailing.Switch };
        rowAutoOn.Toggled += delegate(object s, bool on) { rules.Enabled = on; SaveRules(); automationPrimed = false; RunAutomation(true); };
        labAutoBattery = new PText { TextSize = 15 };
        labAutoBattery.Ink = delegate { return Theme.Text; };
        labAutoBattery.Text = "On battery";
        selAutoBattery = new Chips { Items = AUTO_CHOICES, ChipHeight = 34 };
        selAutoBattery.Chosen += delegate(object s, int i)
        { selAutoBattery.Selected = i; selAutoBattery.Invalidate(); rules.ProfileOnBattery = i - 1; SaveRules(); automationPrimed = false; RunAutomation(true); };
        labAutoMains = new PText { TextSize = 15 };
        labAutoMains.Ink = delegate { return Theme.Text; };
        labAutoMains.Text = "On mains";
        selAutoMains = new Chips { Items = AUTO_CHOICES, ChipHeight = 34 };
        selAutoMains.Chosen += delegate(object s, int i)
        { selAutoMains.Selected = i; selAutoMains.Invalidate(); rules.ProfileOnMains = i - 1; SaveRules(); automationPrimed = false; RunAutomation(true); };
        rowAutoRefresh = new ListRow { Title = "Lowest refresh rate on battery", Subtitle = "Highest again on mains", Trailing = RowTrailing.Switch };
        rowAutoRefresh.Toggled += delegate(object s, bool on)
        {
            rules.RefreshOnBattery = on ? 0 : -1;
            rules.RefreshOnMains = on ? 1 : -1;
            SaveRules(); automationPrimed = false; RunAutomation(true);
        };
        rowAutoApps = new ListRow { Title = "Game profiles", Subtitle = "--", Trailing = RowTrailing.Button, TrailingText = "Edit" };
        rowAutoApps.Activated += delegate { EditAppRules(); };
        Add(cardAuto, rowAutoOn, labAutoBattery, selAutoBattery, labAutoMains, selAutoMains, rowAutoRefresh, rowAutoApps);

        rowQuiet = new ListRow { Title = "Quiet in full screen", Subtitle = "No popups over games and full-screen apps", Trailing = RowTrailing.Switch, Glyph = "monitor", Position = RowPosition.Last };
        rowQuiet.Toggled += delegate(object s, bool on) { rules.QuietInFullScreen = on; SaveRules(); };
        Add(p, cardPowerMode, rowKeepAwake, rowOverlay, rowQuiet, cardDisks, cardAuto);
        return p;
    }

    // ---------------------------------------------------------------- apps

    Surface BuildApps()
    {
        Surface p = NewPage("Apps");
        cardStartup = NewCard("Starts with Windows");
        cardDgpu = NewCard("Keeping the RTX awake");
        noteDgpu = new PText { TextSize = 13, Wrap = true };
        noteDgpu.Text = "In hybrid mode the RTX sleeps when no program uses it. These ones are keeping it on.";
        cardDgpu.Controls.Add(noteDgpu);
        Add(p, cardStartup, cardDgpu);
        return p;
    }

    // ------------------------------------------------------------- layout

    // Laying out must not lay out again while it is still going: a pass
    // asked for meanwhile is remembered and run after, bounded, because a
    // layout that will not settle in four passes has a bug in it.
    bool arranging, arrangeAgain;

    void Arrange()
    {
        if (arranging) { arrangeAgain = true; return; }
        arranging = true;
        try
        {
            for (int pass = 0; pass < 4; pass++)
            {
                arrangeAgain = false;
                ArrangeCore();
                if (!arrangeAgain) break;
            }
        }
        finally { arranging = false; arrangeAgain = false; }
    }

    void ArrangeCore()
    {
        if (navPanel == null || pages.Length == 0) return;
        // The real DPI is asked of the window: WinForms' DeviceDpi reports
        // 96 even when drawing at 192.
        float dpi = 1f;
        try { if (IsHandleCreated) dpi = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        float s = Math.Min(ClientSize.Width / REF_W, ClientSize.Height / REF_H);
        if (s < 0.5f) s = 0.5f;
        // 0.8 of the canvas: below that the captions stop being readable.
        Size smallest = new Size((int)(REF_W * dpi * 0.8f), (int)(REF_H * dpi * 0.8f));
        if (MinimumSize != smallest) MinimumSize = smallest;
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        int navW = S(300);
        navPanel.SetBounds(0, 0, S(12) + navW, ClientSize.Height);
        Put(navTitle, S(28), S(30), navW - S(28), S(56), s);
        for (int i = 0; i < nav.Length; i++)
            Put(nav[i], S(12), S(104) + i * S(68), navW - S(12), S(64), s);
        Put(navAbout, S(12), ClientSize.Height - S(12) - S(56), navW - S(12), S(56), s);

        int px = S(12) + navW + S(12), py = S(12);
        int pw = Math.Max(1, ClientSize.Width - px - S(12)), ph = Math.Max(1, ClientSize.Height - S(24));
        foreach (Surface pg in pages) Put(pg, px, py, pw, ph, s);

        ArrangeHome(S, s, pw, ph);
        ArrangePerformance(S, s, pw, ph);
        ArrangeCooling(S, s, pw, ph);
        ArrangeKeyboard(S, s, pw, ph);
        ArrangeGraphics(S, s, pw, ph);
        ArrangeSystem(S, s, pw, ph);
        ArrangeApps(S, s, pw, ph);
        pageRadeon.Arrange(S, s, pw, ph);
        pageColour.Arrange(S, s, pw, ph);
    }

    void ArrangeHome(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(32);
        Put(glance, x0, y, iw, S(130), z);
        y += S(152);

        int gap = S(8), th = S(76), cw = (iw - 3 * gap) / 4;
        Put(tileProfile, x0, y, 2 * cw + gap, th, z);
        Put(tileFull, x0 + 2 * (cw + gap), y, cw, th, z);
        Put(tileDust, x0 + 3 * (cw + gap), y, iw - 3 * (cw + gap), th, z);
        int y2 = y + th + gap;
        Put(tileHz, x0, y2, cw, th, z);
        Put(tileOd, x0 + (cw + gap), y2, cw, th, z);
        Put(tileWin, x0 + 2 * (cw + gap), y2, cw, th, z);
        Put(tileLight, x0 + 3 * (cw + gap), y2, iw - 3 * (cw + gap), th, z);
        y = y2 + th + S(20);

        Put(pillHomeKeys, x0, y, iw, S(56), z);
        y += S(76);

        int rh = S(70);
        ListRow[] rows = { rowHomeGraphics, rowHomeLimits, rowHomePower, rowHomeBattery };
        for (int i = 0; i < rows.Length; i++) Put(rows[i], x0, y + i * (rh + S(2)), iw, rh, z);
    }

    void ArrangePerformance(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92);
        Put(selProfile, x0, y, iw, S(56), z);
        y += S(76);

        int yb = H - S(28) - S(48);
        int ch = Math.Max(S(100), yb - S(20) - y);
        int cw = (iw - S(12)) / 2, rw = iw - cw - S(12), pad = S(24);
        Put(cardCpuTuning, x0, y, cw, ch, z);
        Put(cardGpuTuning, x0 + cw + S(12), y, rw, ch, z);

        Put(labCpuModel, cw / 2, S(24), cw / 2 - pad, S(22), z);
        ESlider[] cpu = { sliderCpuPpt, sliderCpuFpl, sliderCpuTemp };
        for (int i = 0; i < cpu.Length; i++) Put(cpu[i], pad, S(66) + i * S(110), cw - 2 * pad, S(96), z);

        Put(labGpuModel, rw / 2, S(24), rw / 2 - pad, S(22), z);
        Put(labGpuCtgp, pad, S(66), rw - 2 * pad, S(22), z);
        Put(selGpuCtgp, pad, S(94), rw - 2 * pad, S(80), z);
        Put(labGpuPpab, pad, S(184), rw - 2 * pad, S(22), z);
        Put(selGpuPpab, pad, S(212), rw - 2 * pad, S(40), z);
        Put(sliderGpuTemp, pad, S(270), rw - 2 * pad, S(96), z);

        Put(notePerf, x0, yb + S(2), iw - S(420), S(48), z);
        Put(btnApplyPerf, x0 + iw - S(200), yb, S(200), S(48), z);
        Put(btnResetPerf, x0 + iw - S(200) - S(12) - S(180), yb, S(180), S(48), z);
    }

    void ArrangeCooling(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(24);
        int lw = (int)(iw * 0.63f), rx = x0 + lw + S(12), rw = iw - lw - S(12);
        int ch = H - S(28) - y;

        Put(cardCurve, x0, y, lw, ch, z);
        Put(selSensor, lw - pad - S(240), S(14), S(240), S(38), z);
        Put(curve, pad, S(66), lw - 2 * pad, ch - S(66) - S(88), z);
        Put(selPresetCool, pad, ch - S(66), lw - 2 * pad - S(162), S(40), z);
        Put(buttonApply, lw - pad - S(150), ch - S(70), S(150), S(48), z);

        Put(cardNow, rx, y, rw, S(164), z);
        Put(wavyCpu, pad, S(60), rw - 2 * pad, S(42), z);
        Put(wavyGpu, pad, S(108), rw - 2 * pad, S(42), z);
        Put(rowFullSpeed, rx, y + S(176), rw, S(76), z);
        Put(rowDust, rx, y + S(176) + S(78), rw, S(76), z);
    }

    void ArrangeKeyboard(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(20);
        Put(buttonExport, x0 + iw - S(110), S(28), S(110), S(40), z);
        Put(buttonImport, x0 + iw - S(228), S(28), S(110), S(40), z);

        Put(cardMap, x0, y, iw, S(196), z);
        Put(visualKeyboard, S(18), S(18), iw - S(36), S(160), z);

        int y2 = y + S(210);
        int lw = (int)(iw * 0.56f), rx = x0 + lw + S(12), rw = iw - lw - S(12);
        int ch = H - S(28) - y2;
        Put(cardLibrary, x0, y2, lw, ch, z);
        // The effects above, their settings below, the write button last.
        int sy = ch - S(212), lab = S(86);
        Put(effectGrid, pad, S(18), lw - 2 * pad, sy - S(32), z);
        Put(labEffectSpeed, pad, sy + S(9), lab, S(22), z);
        Put(selEffectSpeed, pad + lab, sy, Math.Min(S(330), lw - 2 * pad - lab), S(38), z);
        Put(labEffectDirection, pad, sy + S(55), lab, S(22), z);
        Put(selEffectDirection, pad + lab, sy + S(46), Math.Min(S(250), lw - 2 * pad - lab), S(38), z);
        Put(labEffectColours, pad, sy + S(101), lab, S(22), z);
        Put(selEffectColours, pad + lab, sy + S(92), lw - 2 * pad - lab, S(38), z);
        Put(buttonWrite, lw - pad - S(210), ch - S(64), S(210), S(48), z);

        Put(selKeyboardSlots, rx, y2, rw, S(48), z);
        Put(sliderKeyBrightness, rx, y2 + S(60), rw, S(56), z);
        Put(toggleWinKey, rx, y2 + S(128), rw, S(70), z);
        Put(toggleTouchpad, rx, y2 + S(200), rw, S(70), z);
        Put(rowMic, rx, y2 + S(272), rw, S(70), z);
        Put(rowFnKeys, rx, y2 + S(344), rw, S(70), z);
    }

    void ArrangeGraphics(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(24);
        int cw = (iw - S(12)) / 2, rx = x0 + cw + S(12), rw = iw - cw - S(12);
        int top = S(296);

        Put(cardMode, x0, y, cw, top, z);
        Put(selGraphics, pad, S(64), cw - 2 * pad, S(52), z);
        Put(noteGraphicsBox, pad, S(132), cw - 2 * pad, S(56), z);
        Put(noteGraphics, S(18), S(17), cw - 2 * pad - S(36), S(24), z);

        Put(cardScreen, rx, y, rw, top, z);
        // Kept clear of the selector: a text draws its own ground and would
        // paint over the first segment.
        Put(labRefresh, pad, S(62), rw - 2 * pad - S(212), S(22), z);
        Put(labRefreshNote, pad, S(86), rw - 2 * pad - S(212), S(20), z);
        Put(selRefresh, rw - pad - S(200), S(62), S(200), S(44), z);
        Put(toggleOverdrive, S(4), S(116), rw - S(8), S(64), z);
        Put(sliderBrightness, pad, S(194), rw - 2 * pad, S(80), z);

        int y3 = y + top + S(12), bh = H - S(28) - y3;
        Put(cardBattery, x0, y3, cw, bh, z);
        Put(batteryGauge, pad, S(62), S(56), S(96), z);
        Put(batteryPercent, S(96), S(58), cw - S(120), S(60), z);
        Put(batteryState, S(98), S(120), cw - S(122), S(22), z);
        Put(batteryHealth, pad, S(166), cw - 2 * pad, S(22), z);
        Put(rowConservation, S(4), S(194), cw - S(8), S(62), z);
        Put(rowRapid, S(4), S(256), cw - S(8), S(62), z);
        Put(noteBattery, pad, S(322), cw - 2 * pad, S(20), z);

        Put(labGpuSection, rx + S(20), y3 + S(6), rw - S(40), S(22), z);
        ListRow[] rows = { rowGpuTemp, rowGpuLoad, rowGpuClock, rowGpuPower };
        for (int i = 0; i < rows.Length; i++) Put(rows[i], rx, y3 + S(38) + i * S(62), rw, S(60), z);
    }

    void ArrangeSystem(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92), pad = S(24);
        int cw = (iw - S(12)) / 2, rx = x0 + cw + S(12), rw = iw - cw - S(12);

        Put(cardPowerMode, x0, y, cw, S(208), z);
        Put(selWinMode, pad, S(62), cw - 2 * pad, S(48), z);
        Put(rowSyncWinMode, S(4), S(124), cw - S(8), S(72), z);
        Put(rowKeepAwake, x0, y + S(220), cw, S(70), z);
        Put(rowOverlay, x0, y + S(292), cw, S(70), z);
        Put(rowQuiet, x0, y + S(364), cw, S(70), z);

        int dy = y + S(446);
        Put(cardDisks, x0, dy, cw, H - S(28) - dy, z);
        for (int i = 0; i < diskRows.Count; i++)
            Put(diskRows[i], S(12), S(60) + i * S(70), cw - S(24), S(68), z);

        Put(cardAuto, rx, y, rw, H - S(28) - y, z);
        Put(rowAutoOn, S(4), S(56), rw - S(8), S(72), z);
        Put(labAutoBattery, pad, S(140), rw - 2 * pad, S(22), z);
        Put(selAutoBattery, pad, S(166), rw - 2 * pad, S(80), z);
        Put(labAutoMains, pad, S(256), rw - 2 * pad, S(22), z);
        Put(selAutoMains, pad, S(282), rw - 2 * pad, S(80), z);
        Put(rowAutoRefresh, S(4), S(372), rw - S(8), S(72), z);
        Put(rowAutoApps, S(4), S(448), rw - S(8), S(72), z);
    }

    void ArrangeApps(Func<float, int> S, float z, int W, int H)
    {
        int x0 = S(36), iw = W - S(72), y = S(92);
        int cw = (iw - S(12)) / 2, rx = x0 + cw + S(12), rw = iw - cw - S(12);
        int ch = H - S(28) - y;
        Put(cardStartup, x0, y, cw, ch, z);
        for (int i = 0; i < startupRows.Count; i++)
            Put(startupRows[i], S(12), S(60) + i * S(68), cw - S(24), S(66), z);
        Put(cardDgpu, rx, y, rw, ch, z);
        Put(noteDgpu, S(24), S(58), rw - S(48), S(44), z);
        for (int i = 0; i < dgpuRows.Count; i++)
            Put(dgpuRows[i], S(12), S(110) + i * S(68), rw - S(24), S(66), z);
    }

    // ------------------------------------------------------- small actions

    void SetChargeMode(int mode)
    {
        string[] names = { "Normal charging", "Rapid charge", "Conservation" };
        if (BatteryCharge.Set(mode))
        {
            lastChargeMode = mode;
            Osd(names[mode] + (mode == BatteryCharge.NORMAL ? "" : " on"));
        }
        else
        {
            lastChargeMode = BatteryCharge.Get();
            Osd("The battery did not take " + names[mode].ToLower());
        }
        Sample();
    }

    void ToggleOverlay()
    {
        if (HudOverlay.Instance == null) return;
        HudOverlay.Instance.ToggleVisibility();
        Popup("graph", "In-game overlay", HudOverlay.Instance.Visible ? "On" : "Off", HudOverlay.Instance.Visible);
    }

    void SetWinKeyLock(bool locked)
    {
        Firmware.WindowsKeyLocked(locked);
        Popup("lock", "Windows key", locked ? "Locked" : "Unlocked", locked);
        Sample();
    }

    void NextLightingSlot()
    {
        int now = SpectrumKeyboard.Profile();
        int next = now >= 1 ? now % SpectrumKeyboard.PROFILE_COUNT + 1 : 1;
        if (SpectrumKeyboard.SetProfile(next)) Popup("keyboard", "Lighting", "Slot " + next, true);
        else Osd("Keyboard slot not changed");
        Sample();
    }

    void SetKeyboardBrightness(int level)
    {
        if (!SpectrumKeyboard.SetBrightness(level)) Osd("Keyboard brightness not changed");
        Sample();
    }

    static string ModeName(int mode)
    {
        switch (mode)
        {
            case 0: return "Hybrid";
            case 1: return "iGPU only";
            case 2: return "Auto";
            default: return "--";
        }
    }

    // The processor's marketing name, trimmed to the part people say.
    static string CpuName()
    {
        try
        {
            using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                       @"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                string n = k == null ? "" : Convert.ToString(k.GetValue("ProcessorNameString")).Trim();
                n = n.Replace("AMD ", "").Replace("(R)", "").Replace("(TM)", "");
                int w = n.IndexOf(" w/"); if (w > 0) n = n.Substring(0, w);
                int c = n.IndexOf(" with "); if (c > 0) n = n.Substring(0, c);
                return n.Trim();
            }
        }
        catch { return ""; }
    }

    static string gpuName;

    static string GpuName()
    {
        if (gpuName != null) return gpuName;
        gpuName = "";
        try
        {
            foreach (ManagementObject o in new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController").Get())
            {
                string n = Convert.ToString(o["Name"]);
                if (n.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0)
                { gpuName = n.Replace("NVIDIA GeForce ", "").Replace("NVIDIA ", "").Replace(" GPU", ""); break; }
            }
        }
        catch { }
        return gpuName;
    }

    // ---------------------------------------------------------- automation

    static string AutomationPath()
    {
        return System.IO.Path.Combine(Settings.Folder(), "automation.txt");
    }

    void SaveRules()
    {
        // The app list is edited in Notepad, so it is taken from the file:
        // saving what was in memory would write back the list as it was
        // before the edit, and the new lines would be gone.
        rules.Apps = AutomationRules.Load(AutomationPath()).Apps;
        if (!rules.Save(AutomationPath())) Osd("Automation rules not saved");
        ShowRules();
    }

    // Reads the rules file again when it changed - an app list saved from
    // Notepad, most likely - so automation acts on it without waiting for
    // the System page to be opened again.
    DateTime rulesStamp;

    void PickUpRuleEdits()
    {
        try
        {
            string path = AutomationPath();
            DateTime stamp = System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (stamp == rulesStamp) return;
            rulesStamp = stamp;
            rules = AutomationRules.Load(path);
            ShowRules();
        }
        catch (Exception e) { Program.Record(e); }
    }

    // The profile that was on before a game's own rule took over, put back
    // when the game closes if nothing else decides one. -1: none recorded.
    int profileBeforeApp = -1;

    // The Windows power mode that goes with a Lenovo profile.
    void SyncWindowsMode(int uiProfile)
    {
        int mode = PowerMode.ForProfile(uiProfile);
        if (mode >= 0) PowerMode.Set(mode);
    }

    // Decides what the machine should be doing and applies it when that
    // changed. Never asks anything: a rule that cannot be applied (Extreme on
    // battery) is skipped, not turned into a dialog in the middle of a game.
    void RunAutomation(bool announce)
    {
        PickUpRuleEdits();
        if (!rules.Enabled) { automationPrimed = false; return; }
        try
        {
            List<string> running = new List<string>();
            if (rules.Apps.Count > 0)
                foreach (Process pr in Process.GetProcesses())
                {
                    try { running.Add(pr.ProcessName); } catch { }
                    pr.Dispose();
                }
            bool onMains = Sys.Battery()[1] == 1;
            AutomationRules.Target t = rules.Decide(onMains, running);
            if (automationPrimed && t.SameAs(lastAutomation))
            {
                // Same profile either way, but whether a game decides it is
                // kept current, or a later change would put back a stale one.
                lastAutomation.ForApp = t.ForApp;
                if (!t.ForApp) profileBeforeApp = -1;
                return;
            }

            // A game's rule ending with no other rule deciding: the profile
            // from before the game, not the game's left on.
            if (t.ForApp && !lastAutomation.ForApp) profileBeforeApp = Firmware.Profile();
            if (!t.ForApp && lastAutomation.ForApp && t.Profile < 0 && profileBeforeApp >= 0)
            {
                t.Profile = profileBeforeApp;
                t.Reason = "the game closed";
            }
            if (!t.ForApp) profileBeforeApp = -1;

            lastAutomation = t;
            automationPrimed = true;

            List<string> did = new List<string>();
            if (t.Profile >= 0 && t.Profile != Firmware.Profile()
                && Firmware.SupportsProfile(t.Profile)
                && !(Firmware.NeedsMains(t.Profile) && !onMains))
            {
                Firmware.SetProfile(t.Profile);
                if (rules.SyncWindowsPowerMode) SyncWindowsMode(t.Profile);
                did.Add(PROFILE_NAMES[t.Profile]);
            }
            if (t.RefreshHigh >= 0)
            {
                int hz = DisplaySettings.Choice(refreshRates, t.RefreshHigh == 1);
                if (hz > 0 && hz != DisplaySettings.CurrentRefreshRate() && DisplaySettings.SetRefreshRate(hz))
                    did.Add(hz + " Hz");
            }
            if (did.Count > 0 || announce)
                Osd("Automation: " + (did.Count > 0 ? string.Join(", ", did.ToArray()) : "nothing to change") + " (" + t.Reason + ")");
            Sample();
        }
        catch (Exception e) { Program.Record(e); }
    }

    void EditAppRules()
    {
        // The app list lives in the rules file, one "app=name:profile" line
        // each; Notepad is a better editor for a list than anything drawn
        // here. Automation reads the file again as soon as it is saved.
        try
        {
            if (!System.IO.File.Exists(AutomationPath())) rules.Save(AutomationPath());
            Process.Start("notepad.exe", "\"" + AutomationPath() + "\"");
            Osd("Add lines like  app=game.exe:2  (0 Quiet · 1 Balanced · 2 Performance · 3 Extreme · 4 Custom)");
        }
        catch (Exception e) { Osd("Could not open the rules: " + e.Message); }
    }

    // Fills the System page from the rules file and the machine.
    void LoadSystem()
    {
        if (cardAuto == null) return;
        rules = AutomationRules.Load(AutomationPath());
        ShowRules();
        ShowDisks();
    }

    // The rules as they are in memory, on the System page.
    void ShowRules()
    {
        if (cardAuto == null) return;
        rowAutoOn.Set(rowAutoOn.Subtitle, rules.Enabled, "");
        selAutoBattery.Selected = rules.ProfileOnBattery + 1; selAutoBattery.Invalidate();
        selAutoMains.Selected = rules.ProfileOnMains + 1; selAutoMains.Invalidate();
        rowAutoRefresh.Set(rowAutoRefresh.Subtitle, rules.RefreshOnBattery == 0, "");
        rowSyncWinMode.Set(rowSyncWinMode.Subtitle, rules.SyncWindowsPowerMode, "");
        rowAutoApps.Set(rules.Apps.Count == 0 ? "None yet: a profile while a game runs"
                        : rules.Apps.Count + (rules.Apps.Count == 1 ? " app" : " apps") + " with their own profile", false, "Edit");
        rowKeepAwake.Set(rowKeepAwake.Subtitle, KeepAwake.On, "");
        rowQuiet.Set(rowQuiet.Subtitle, rules.QuietInFullScreen, "");
    }

    // The disks read from WMI: slow enough that only opening the page does it.
    void ShowDisks()
    {
        foreach (ListRow r in diskRows) { cardDisks.Controls.Remove(r); r.Dispose(); }
        diskRows.Clear();
        List<DiskHealth.Disk> disks = DiskHealth.Read();
        int shownDisks = Math.Min(disks.Count, 4);
        for (int i = 0; i < shownDisks; i++)
        {
            DiskHealth.Disk d = disks[i];
            string detail = d.Health;
            if (d.TemperatureC > 0) detail += " · " + d.TemperatureC + " °C";
            if (d.WearPercent >= 0) detail += " · wear " + d.WearPercent + "%";
            // The model names the drive; the letters, volume names and free
            // space tell two identical ones apart.
            string where = d.Volumes.Count > 0 ? string.Join(", ", d.Volumes.ToArray()) : "no drive letter";
            string space = d.FreeBytes >= 0
                ? string.Format("{0:N0} GB free of {1:N0}", d.FreeBytes / 1e9, d.SizeBytes / 1e9)
                : string.Format("{0:N0} GB", d.SizeBytes / 1e9);
            ListRow row = new ListRow
            {
                Title = d.Model,
                Subtitle = where + " · " + space + (d.Number >= 0 ? " · disk " + d.Number : ""), Glyph = "disk", Raised = true,
                Trailing = RowTrailing.Value, TrailingText = detail,
                Position = shownDisks == 1 ? RowPosition.Single : i == 0 ? RowPosition.First : i == shownDisks - 1 ? RowPosition.Last : RowPosition.Middle
            };
            diskRows.Add(row);
            cardDisks.Controls.Add(row);
        }
        Arrange();
    }

    // Fills the Apps page: what starts with Windows, and what holds the RTX.
    void LoadApps()
    {
        if (cardStartup == null) return;
        foreach (ListRow r in startupRows) { cardStartup.Controls.Remove(r); r.Dispose(); }
        startupRows.Clear();
        List<StartupApps.Entry> entries = StartupApps.Read();
        int shownCount = Math.Min(entries.Count, 8);
        for (int i = 0; i < shownCount; i++)
        {
            StartupApps.Entry entry = entries[i];
            ListRow row = new ListRow
            {
                Title = entry.Name, Subtitle = (entry.Machine ? "All users · " : "") + ShortCommand(entry.Command),
                Trailing = RowTrailing.Switch, On = entry.Enabled, Raised = true,
                Position = shownCount == 1 ? RowPosition.Single : i == 0 ? RowPosition.First : i == shownCount - 1 ? RowPosition.Last : RowPosition.Middle
            };
            row.Toggled += delegate(object s, bool on)
            {
                if (StartupApps.SetEnabled(entry, on)) Osd(entry.Name + (on ? " starts with Windows" : " no longer starts with Windows"));
                else { Osd("Could not change " + entry.Name); LoadApps(); }
            };
            startupRows.Add(row);
            cardStartup.Controls.Add(row);
        }

        foreach (ListRow r in dgpuRows) { cardDgpu.Controls.Remove(r); r.Dispose(); }
        dgpuRows.Clear();
        // Asking NVML for its processes would wake a sleeping RTX just to
        // report that nothing is using it.
        int[] pids = DiscreteGpu.Awake() ? Nvml.Processes() : new int[0];
        if (pids == null)
            AddDgpuRow("The NVIDIA driver does not answer", "", -1);
        else if (pids.Length == 0)
            AddDgpuRow("Nothing", DiscreteGpu.Awake() ? "The RTX can go to sleep" : "The RTX is asleep", -1);
        else
            foreach (int pid in pids)
            {
                string name = "PID " + pid;
                try { using (Process pr = Process.GetProcessById(pid)) name = pr.ProcessName; } catch { }
                AddDgpuRow(name, "PID " + pid, pid);
            }
        for (int i = 0; i < dgpuRows.Count; i++)
            dgpuRows[i].Position = dgpuRows.Count == 1 ? RowPosition.Single : i == 0 ? RowPosition.First
                                 : i == dgpuRows.Count - 1 ? RowPosition.Last : RowPosition.Middle;
        Arrange();
    }

    void AddDgpuRow(string title, string subtitle, int pid)
    {
        ListRow row = new ListRow { Title = title, Subtitle = subtitle, Raised = true, Glyph = "gpu" };
        if (pid > 0)
        {
            row.Trailing = RowTrailing.Button;
            row.TrailingText = "Close";
            row.Destructive = true;
            row.Activated += delegate { CloseGpuApp(pid, title); };
        }
        dgpuRows.Add(row);
        cardDgpu.Controls.Add(row);
    }

    // Asks the program to close, the way its own window would; forcing it
    // is a second, explicit step, because unsaved work dies with a kill.
    void CloseGpuApp(int pid, string name)
    {
        try
        {
            using (Process pr = Process.GetProcessById(pid))
            {
                if (MessageBox.Show("Close " + name + "?\n\nUnsaved work in it may be lost.", "Project Ananke",
                                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                bool asked = pr.CloseMainWindow();
                if (!asked || !pr.WaitForExit(3000))
                {
                    if (MessageBox.Show(name + " did not close. Force it?", "Project Ananke",
                                        MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                        pr.Kill();
                }
            }
        }
        catch (Exception e) { Osd("Could not close " + name + ": " + e.Message); }
        LoadApps();
    }

    static string ShortCommand(string command)
    {
        if (string.IsNullOrEmpty(command)) return "";
        string c = command.Trim();
        if (c.StartsWith("\"")) { int end = c.IndexOf('"', 1); if (end > 1) c = c.Substring(1, end - 1); }
        else { int sp = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (sp > 0) c = c.Substring(0, sp + 4); }
        return System.IO.Path.GetFileName(c);
    }

    // ------------------------------------------------------------- library

    LightingProfile[] shown = new LightingProfile[0];

    void LoadLibrary()
    {
        if (effectGrid == null) return;
        EffectKind[] kinds = LightingLibrary.Kinds;
        if (effectSpeed == null)
        {
            effectSpeed = new int[kinds.Length];
            effectDirection = new int[kinds.Length];
            effectPreset = new int[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
            {
                effectSpeed[i] = 2;
                effectDirection[i] = kinds[i].Direction;
                effectPreset[i] = kinds[i].Preset;
            }
        }

        shown = new LightingProfile[kinds.Length];
        for (int i = 0; i < kinds.Length; i++)
            shown[i] = LightingLibrary.Make(kinds[i], effectSpeed[i], effectDirection[i], effectPreset[i]);
        effectGrid.Load(shown);
        ShowEffectSettings();
        UpdateWriteButton();
        UpdateEffectPreview();
    }

    EffectKind ChosenEffect()
    {
        int k = effectGrid == null ? -1 : effectGrid.Selected;
        return k >= 0 && k < LightingLibrary.Kinds.Length ? LightingLibrary.Kinds[k] : null;
    }

    // A setting changed for the chosen effect: -1 leaves that one alone. The
    // tile plays the result twice, so the change can be seen before writing.
    void ChangeEffect(int speed, int direction, int preset)
    {
        int k = effectGrid.Selected;
        if (ChosenEffect() == null) return;
        if (speed > 0) effectSpeed[k] = speed;
        if (direction >= 0) effectDirection[k] = direction;
        if (preset >= 0) effectPreset[k] = preset;
        shown[k] = LightingLibrary.Make(LightingLibrary.Kinds[k], effectSpeed[k], effectDirection[k], effectPreset[k]);
        effectGrid.Load(shown);
        effectGrid.Play(k);
        ShowEffectSettings();
        UpdateEffectPreview();
    }

    // The settings the chosen effect takes are live; the others stay where
    // they are, greyed, so nothing moves when the effect changes.
    void ShowEffectSettings()
    {
        if (selEffectSpeed == null) return;
        EffectKind kind = ChosenEffect();
        int k = effectGrid.Selected;

        selEffectSpeed.Enabled = kind != null && kind.HasSpeed;
        selEffectSpeed.Selected = selEffectSpeed.Enabled ? effectSpeed[k] - 1 : -1;
        selEffectDirection.Enabled = kind != null && kind.Directions != null;
        selEffectDirection.Selected = selEffectDirection.Enabled ? Array.IndexOf(kind.Directions, effectDirection[k]) : -1;
        selEffectColours.Enabled = kind != null && kind.Preset >= 0;
        selEffectColours.Selected = selEffectColours.Enabled ? effectPreset[k] : -1;

        selEffectSpeed.Invalidate();
        selEffectDirection.Invalidate();
        selEffectColours.Invalidate();
    }

    void UpdateEffectPreview()
    {
        if (effectGrid == null) return;
        if (visualKeyboard != null)
        {
            int chosen = effectGrid.Selected;
            if (chosen >= 0 && chosen < shown.Length)
            {
                LightingProfile lp = shown[chosen];
                visualKeyboard.Show(lp.ColourMode == SpectrumKeyboard.COLOUR_RANDOM
                                    || lp.Effect == SpectrumKeyboard.EFFECT_RAINBOW_WAVE
                                    || lp.Effect == SpectrumKeyboard.EFFECT_SCREW_RAINBOW,
                                    lp.Effect == SpectrumKeyboard.EFFECT_OFF, lp.Colours);
            }
        }
    }

    void UpdateWriteButton()
    {
        if (buttonWrite == null || effectGrid == null) return;
        int slot = selKeyboardSlots == null ? 1 : selKeyboardSlots.Selected + 1;
        if (slot < 1 || slot > SpectrumKeyboard.PROFILE_COUNT) slot = 1;
        bool chosen = effectGrid.Selected >= 0 && effectGrid.Selected < shown.Length;
        buttonWrite.Enabled = chosen;
        buttonWrite.Caption = chosen ? "Write to slot " + slot : "Choose an effect";
        buttonWrite.Invalidate();
    }

    void ApplySelectedLibraryProfile()
    {
        if (effectGrid == null) return;
        ApplyLibraryProfile(effectGrid.Selected);
    }

    void ApplyLibraryProfile(int index)
    {
        if (index < 0 || index >= shown.Length) return;
        int slot = selKeyboardSlots == null ? 1 : selKeyboardSlots.Selected + 1;
        if (slot < 1 || slot > SpectrumKeyboard.PROFILE_COUNT) slot = 1;

        LightingProfile profile = shown[index];
        if (!LightingLibrary.Apply(profile, slot))
        {
            Osd("The keyboard refused " + profile.Name);
            return;
        }

        // Selecting the slot again is what makes the keyboard show it. Writing
        // the effect stores it; it does not switch to it.
        SpectrumKeyboard.SetProfile(slot);
        DescribeProfile(slot);
        Osd(profile.Name + " → slot " + slot);
    }

    void ExportLighting()
    {
        try
        {
            string name = "slots-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".ananke";
            string path = System.IO.Path.Combine(LightingLibrary.Folder(), name);
            LightingLibrary.Save(path, LightingLibrary.ReadAll());
            MessageBox.Show("All six slots written to\n\n" + path,
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception e)
        {
            MessageBox.Show("Could not export: " + e.Message,
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void ImportLighting()
    {
        try
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.InitialDirectory = LightingLibrary.Folder();
            dialog.Filter = "Ananke lighting (*.ananke)|*.ananke|All files (*.*)|*.*";
            dialog.Title = "Import keyboard lighting";
            if (dialog.ShowDialog() != DialogResult.OK) return;

            LightingProfile[] profiles = LightingLibrary.Load(dialog.FileName);
            if (profiles.Length == 0)
            {
                MessageBox.Show("Nothing readable in that file.",
                                "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // Into the slot each block names; a file from before blocks named
            // their slot goes by position, as it always did.
            int written = 0;
            for (int i = 0; i < profiles.Length; i++)
            {
                int slot = profiles[i].Slot > 0 ? profiles[i].Slot : i + 1;
                if (slot >= 1 && slot <= SpectrumKeyboard.PROFILE_COUNT && LightingLibrary.Apply(profiles[i], slot)) written++;
            }

            int active = selKeyboardSlots == null ? 1 : selKeyboardSlots.Selected + 1;
            if (active >= 1 && active <= SpectrumKeyboard.PROFILE_COUNT)
            {
                SpectrumKeyboard.SetProfile(active);
                DescribeProfile(active);
            }

            // Says how many landed rather than claiming success: the keyboard
            // refuses shapes it does not like, and a file written for another
            // model may hold some of them.
            MessageBox.Show(written + " of " + profiles.Length + " profiles written to the keyboard.",
                            "Project Ananke", MessageBoxButtons.OK,
                            written == profiles.Length ? MessageBoxIcon.Information
                                                       : MessageBoxIcon.Warning);
        }
        catch (Exception e)
        {
            MessageBox.Show("Could not import: " + e.Message,
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // Built fresh each time rather than kept: it reads the machine when it
    // opens, and a window kept from an hour ago would be showing an hour-old
    // answer to "what is this".
    void ShowAbout()
    {
        try
        {
            using (AboutWindow about = new AboutWindow())
                about.ShowDialog(this);
        }
        catch (Exception e)
        {
            MessageBox.Show("Could not read the machine: " + e.Message,
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ------------------------------------------------------------- the toast

    Toast toast;

    // Says on screen what just changed. Made on first use and kept: it
    // appears and disappears constantly and building a window each time would
    // be a window built for every keypress.
    // Nothing over a full-screen game or video, if the System page says so.
    bool Quiet() { return rules != null && rules.QuietInFullScreen && FullScreen.Active(); }

    void Osd(string text)
    {
        try
        {
            if (Quiet()) return;
            if (toast == null) toast = new Toast();
            toast.Say(text);
        }
        catch { }
    }

    // A switch that just moved, as Windows shows its own: icon, name, state.
    void Popup(string glyph, string title, string state, bool on)
    {
        Popup(glyph, title, state, on, -1);
    }

    void Popup(string glyph, string title, string state, bool on, float level)
    {
        try
        {
            if (Quiet()) return;
            if (toast == null) toast = new Toast();
            toast.ShowSwitch(glyph, title, state, on, level);
        }
        catch { }
    }

    // A moment's grace before reading back what the firmware changed on a
    // key press, so the popup shows where it went rather than where it was.
    void After(int ms, Action then)
    {
        Timer t = new Timer { Interval = ms };
        t.Tick += delegate { t.Stop(); t.Dispose(); then(); };
        t.Start();
    }

    void ShowTouchpad()
    {
        bool locked = Firmware.TouchpadLocked();
        Popup("touchpad", "Touchpad", locked ? "Locked" : "On", !locked);
    }

    void ShowKeyboardLight()
    {
        int level = SpectrumKeyboard.Brightness();
        if (level < 0) return;
        Popup("keyboard", "Keyboard light", level == 0 ? "Off" : level + " / " + SpectrumKeyboard.BRIGHTNESS_MAX,
              level > 0, level / (float)SpectrumKeyboard.BRIGHTNESS_MAX);
    }

    void ToggleAirplane()
    {
        int now = Airplane.State();
        if (now == Airplane.UNKNOWN || !Airplane.Set(now != Airplane.ON))
        {
            Airplane.OpenSettings();
            return;
        }
        bool on = Airplane.State() == Airplane.ON;
        Popup("plane", "Airplane mode", on ? "On" : "Off", on);
    }

    // The four rungs this interface offers, on the keyboard's ten-step scale.
    static readonly int[] BACKLIGHT_STEPS = { 0, 3, 6, 9 };

    void SetBacklight(int index)
    {
        if (index < 0 || index >= BACKLIGHT_STEPS.Length) return;

        if (SpectrumKeyboard.Available())
            SpectrumKeyboard.SetBrightness(BACKLIGHT_STEPS[index]);
        else
            Firmware.SetBacklightLevel(Math.Min(2, index));

        Osd(index == 0 ? "Backlight off" : "Backlight " + selBacklight.Items[index].ToLower());
        Sample();
    }

    // Which of the four rungs a raw brightness is nearest.
    static int BacklightIndex(int level)
    {
        if (level < 0) return -1;
        int best = 0;
        for (int i = 1; i < BACKLIGHT_STEPS.Length; i++)
            if (Math.Abs(BACKLIGHT_STEPS[i] - level) < Math.Abs(BACKLIGHT_STEPS[best] - level))
                best = i;
        return best;
    }

    // What the selected profile holds, read out of the keyboard rather than
    // remembered. A profile that has been changed in Lenovo's software shows
    // its new contents here the moment it is selected.
    void DescribeProfile(int profile)
    {
        if (rowEffect == null) return;

        SpectrumKeyboard.Effect[] effects = SpectrumKeyboard.Effects(profile);
        if (effects.Length == 0)
        {
            rowEffect.Update("--", Theme.Faint);
            rowEffectDetail.Update("--", Theme.Faint);
            return;
        }

        SpectrumKeyboard.Effect first = effects[0];
        // Effect 255 is the slot Lenovo leaves for "off". Saying "effect 255"
        // would be technically true and useless.
        string name = first.Type == 255 ? "Off" : SpectrumKeyboard.EffectName(first.Type);
        if (effects.Length > 1) name += " +" + (effects.Length - 1);
        rowEffect.Update(name, first.Type == 255 ? Theme.Faint : Theme.Text);

        string detail = "";
        if (first.Colors != null && first.Colors.Length > 0)
        {
            foreach (int c in first.Colors) detail += string.Format("#{0:X6} ", c);
        }
        else detail = "own colours · ";
        detail += first.KeyCount + " zones";
        if (first.Speed > 0) detail += " · " + SpectrumKeyboard.SpeedName(first.Speed);
        rowEffectDetail.Update(detail.Trim(), Theme.Text);
    }


    // ------------------------------------------------------------- cooling

    int SensorIndex()
    {
        int i = selSensor == null ? 0 : selSensor.Selected;
        if (i < 0 || i >= pairs.Length) return -1;
        return i;
    }

    void LoadCurve()
    {
        int i = SensorIndex();
        if (i < 0)
        {
            ushort[] defaultSteps = new ushort[] { 30, 40, 50, 60, 70, 75, 80, 85, 90, 95 };
            ushort[] defaultLadder = new ushort[] { 1800, 2000, 2100, 2300, 2500, 3000, 3300, 3500, 4000, 4600 };
            ushort[] defaultLevels = (editedCurve != null && editedCurve.Length == 10)
                ? editedCurve
                : new ushort[] { 1, 2, 2, 3, 4, 5, 6, 7, 8, 9 };
            curve.Load(defaultSteps, defaultLadder, defaultLevels, 10);
            UpdateCurveButtons();
            return;
        }

        // What the firmware is actually running, when it will say. Outside
        // the custom profile it answers ten zeroes, and rather than draw a
        // flat line at the bottom - which would read as "your fans are off" -
        // the last thing edited is kept on screen.
        ushort[] live = Firmware.FanCurve(pairs[i].SensorId, pairs[i].FanId);
        bool useful = false;
        if (live != null && live.Length == 10)
            foreach (ushort v in live) if (v > 0) { useful = true; break; }
        if (useful) editedCurve = live;

        curve.Load(pairs[i].Steps, ladder, editedCurve, Firmware.CurveCeiling());
        UpdateCurveButtons();
    }

    void UpdateCurveButtons()
    {
        curve.Enabled = true;
        buttonApply.Enabled = true;
        buttonApply.Invalidate(); curve.Invalidate();
        if (selPresetCool != null) selPresetCool.Enabled = true;
    }

    void ApplyCurve()
    {
        if (SensorIndex() < 0) return;
        if (Firmware.WireProfile() != Firmware.WIRE_CUSTOM)
        {
            MessageBox.Show("Switch to the Custom profile first. The firmware only accepts a "
                            + "curve for that profile.",
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        curve.Clamp();
        editedCurve = curve.Levels;
        if (!Firmware.SetFanCurve(curve.Levels))
        {
            MessageBox.Show("The firmware refused the curve. Nothing was changed.",
                            "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        // Read it straight back rather than assuming. The firmware clamps
        // silently - ask for level 10 in a profile that stops at 8 and it
        // stores an 8 without saying so - and the graph should show what the
        // machine has, not what it was asked for.
        int i = SensorIndex();
        ushort[] stored = Firmware.FanCurve(pairs[i].SensorId, pairs[i].FanId);
        if (stored != null && stored.Length == 10)
        {
            editedCurve = stored;
            curve.Load(pairs[i].Steps, ladder, editedCurve, Firmware.CurveCeiling());
        }
        Sample();
    }

    // ------------------------------------------------------------ graphics

    void ChangeGraphicsMode(int mode)
    {
        string[] names = { "Hybrid (Radeon + RTX)", "iGPU only (Radeon)", "Auto" };
        if (mode < 0 || mode >= names.Length) return;

        DialogResult r = MessageBox.Show(
            "Switch to " + names[mode] + "?\n\nA restart is required.",
            "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (r == DialogResult.OK) Firmware.SetGraphicsMode(mode);
        // Cancelling must put the selector back where it was: leaving it on
        // the entry just touched would say the mode changed, and it did not.
        else
        {
            selGraphics.Selected = Firmware.GraphicsMode();
            selGraphics.Invalidate();
        }
    }

    static Color TemperatureColour(double t)
    {
        return t >= 85 ? Theme.Red : t >= 70 ? Theme.Amber : Theme.Cyan;
    }

    // A clock, or nothing at all when there is no clock to report.
    static string Ghz(double mhz)
    {
        if (mhz <= 0) return "";
        return (mhz / 1000.0).ToString("0.00") + " GHz";
    }

    // -------------------------------------------------------------- sample

    // Everything read in one pass. It exists because the collection does not
    // happen on the drawing thread: several of these calls cross into the
    // firmware and waiting on them froze the window for whole seconds - from
    // outside it looked as though the program had stopped redrawing.
    class Readings
    {
        public int[] Fans;
        public double[] Gpu, Ram, Disk, Battery;
        public double[] Temperatures;
        public double CpuLoad, CpuMhz, GpuLoadWindows, RamInstalled;
        public int[] CpuBudget, GpuBudget;
        public bool FanFullSpeed;
        public int WireProfile = -1;
        public int GraphicsMode = -1;
        public int BacklightLevel = -1;
        public int SpectrumProfile = -1;
        public int SpectrumBrightness = -1;
        public bool WinKeyLocked, TouchpadLocked;
        public int Mic = Microphone.UNKNOWN;
        public bool WantKeyboard, WantGraphics, WantCooling;
        public bool Overdrive, OverdriveSupported, DustCleaning;
        public bool[] ProfileSupported;
        public int RefreshRate, DustCleanRemaining;
        public bool WantSystem;
        public double CpuWatts = -1, GpuWatts = -1;
        public bool GpuAwake = true;
        public int ChargeMode = BatteryCharge.UNKNOWN;
        public PowerMeter.BatteryInfo BatteryDetail;
        public int Brightness = -1, WinMode = -1;
    }

    // A request that arrives while a reading is out is kept, not dropped:
    // the reading in flight was planned for the page that was open when it
    // left, and the page just opened would wait a whole second for its own.
    bool sampling, sampleAgain;
    bool? overdriveSupport;
    int batteryTick;
    bool batteryRead;
    PowerMeter.BatteryInfo lastBattery;
    int lastChargeMode = BatteryCharge.UNKNOWN;

    void Sample()
    {
        if (sampling) { sampleAgain = true; return; }
        sampling = true;

        // What is needed is decided by the drawing thread, before it starts:
        // reading Visible from another thread is not done.
        // The page chosen, not Visible: with the window in the tray every
        // page reads as hidden, and the reading taken there ahead of opening
        // would leave the open page's tiles empty.
        bool home = currentPage == 0;
        bool keyboard = currentPage == 3 || home;
        bool graphics = currentPage == 4 || home;
        bool cooling = currentPage == 2 || home;
        bool system = currentPage == 7;
        bool panel = quickPanel != null && quickPanel.Visible;
        keyboard |= panel; graphics |= panel; cooling |= panel;

        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            Readings d = new Readings
            { WantKeyboard = keyboard, WantGraphics = graphics, WantCooling = cooling, WantSystem = system };
            try
            {
                d.Temperatures = Firmware.Temperatures();
                d.Fans = Firmware.FanSpeeds();
                d.FanFullSpeed = Firmware.FanFullSpeed();
                d.WireProfile = Firmware.WireProfile();
                d.CpuBudget = Firmware.CpuPowerBudget();
                d.GpuBudget = Firmware.GpuPowerBudget();
                // NVML only for a GPU that is already on: asking wakes it.
                d.GpuAwake = DiscreteGpu.Awake();
                d.Gpu = d.GpuAwake ? Nvml.Read() : null;
                d.Ram = Sys.Ram();
                d.Disk = Sys.Disk();
                d.Battery = Sys.Battery();
                d.RamInstalled = Sys.RamInstalled();
                d.CpuLoad = Sys.CpuLoad();
                d.CpuMhz = Sys.CpuMhz();
                d.GpuLoadWindows = GpuUsage.Total();
                d.ProfileSupported = new bool[PROFILE_NAMES.Length];
                for (int i = 0; i < PROFILE_NAMES.Length; i++)
                    d.ProfileSupported[i] = d.WireProfile < 0 || Firmware.SupportsProfile(i);
                d.DustCleaning = Firmware.Dust.Running;
                d.DustCleanRemaining = Firmware.Dust.Remaining;
                d.CpuWatts = PowerMeter.CpuWatts();
                d.GpuWatts = d.GpuAwake ? Nvml.PowerWatts() : -1;
                // The battery answers four WMI queries; every fifth second is
                // plenty for figures that move this slowly.
                if (batteryTick++ % 5 == 0 || !batteryRead)
                {
                    lastBattery = PowerMeter.Battery();
                    lastChargeMode = BatteryCharge.Get();
                    batteryRead = true;
                }
                d.ChargeMode = lastChargeMode;
                d.BatteryDetail = lastBattery;
                if (system) d.WinMode = PowerMode.Get();

                if (keyboard)
                {
                    d.BacklightLevel = Firmware.BacklightLevel();
                    d.SpectrumProfile = SpectrumKeyboard.Profile();
                    d.SpectrumBrightness = SpectrumKeyboard.Brightness();
                    d.WinKeyLocked = Firmware.WindowsKeyLocked();
                    d.TouchpadLocked = Firmware.TouchpadLocked();
                    d.Mic = Microphone.State();
                }
                if (graphics)
                {
                    d.GraphicsMode = Firmware.GraphicsMode();
                    d.RefreshRate = DisplaySettings.CurrentRefreshRate();
                    // The same GameZone pair the switch writes: the old
                    // feature value does not follow it, and the tile showed
                    // the state from before the change. Support does not
                    // change, so it is asked once.
                    if (overdriveSupport == null) overdriveSupport = Firmware.SupportsOverdrive();
                    d.OverdriveSupported = overdriveSupport.Value;
                    d.Overdrive = d.OverdriveSupported && Firmware.Overdrive();
                    d.Brightness = Brightness.Get();
                }
            }
            catch (Exception e) { Program.Record(e); }
            try { BeginInvoke((MethodInvoker)delegate { Publish(d); }); }
            catch { sampling = false; }
        });
    }

    void Publish(Readings d)
    {
        try
        {
            double[] gpu = d.Gpu;
            int[] fans = d.Fans;

            // Everything on screen goes through the smoothing first. The raw
            // readings are what the machine said; these are what a person can
            // actually read without the numbers dancing.
            double cpuTemp = d.Temperatures != null ? d.Temperatures[0] : 0;
            double gpuTemp = d.Temperatures != null && d.Temperatures[1] > 0
                             ? d.Temperatures[1]
                             : (gpu != null ? gpu[0] : 0);
            if (cpuTemp > 0) cpuTemp = dampCpuTemp.Next(cpuTemp);
            if (gpuTemp > 0) gpuTemp = dampGpuTemp.Next(gpuTemp);

            double cpuLoad = dampCpuLoad.Next(d.CpuLoad);
            double cpuMhz = d.CpuMhz > 0 ? dampCpuMhz.Next(d.CpuMhz) : 0;

            double nv = gpu != null ? gpu[1] : 0;
            double gpuLoad = dampGpuLoad.Next(nv >= 1 ? nv : Math.Max(nv, d.GpuLoadWindows));
            double gpuMhz = gpu != null && gpu[2] > 0 ? dampGpuMhz.Next(gpu[2]) : 0;
            // A discrete GPU parked in hybrid mode reports no clock at all,
            // and "0.00 GHz" would read as a broken card rather than a
            // sleeping one. Nothing is shown instead.
            string cpuDetail = cpuTemp > 0 ? (int)Math.Round(cpuTemp) + "°C" : "";
            string cpuClock = Ghz(cpuMhz);
            if (cpuClock.Length > 0) cpuDetail += (cpuDetail.Length > 0 ? "  ·  " : "") + cpuClock;
            if (cpuDetail.Length == 0) cpuDetail = "--";

            string gpuDetail = gpuTemp > 0 ? (int)Math.Round(gpuTemp) + "°C" : "";
            string gpuClock = Ghz(gpuMhz);
            if (gpuClock.Length > 0) gpuDetail += (gpuDetail.Length > 0 ? "  ·  " : "") + gpuClock;
            if (gpuDetail.Length == 0) gpuDetail = "--";

            // Real rpm. The OMEN reported hundreds and the value had to be
            // multiplied; this firmware answers in rpm and multiplying would
            // have shown a fan spinning at 180000.
            string fanText = "--";
            int cpuFanShown = 0, gpuFan = 0;
            if (fans != null)
            {
                // Rounded to ten as well as smoothed: a fan that reads 1847
                // then 1852 is one fan at one speed.
                cpuFanShown = (int)Math.Round(dampCpuFan.Next(fans[0]) / 10.0) * 10;
                gpuFan = (int)Math.Round(dampGpuFan.Next(fans[1]) / 10.0) * 10;
                if (cpuFanShown == 0 && gpuFan == 0)
                    fanText = "0 RPM (< 36°C)";
                else
                    fanText = cpuFanShown + " / " + gpuFan + " rpm";
            }

            string batteryValue = d.Battery[0] >= 0 ? string.Format("{0:N0}%", d.Battery[0]) : "--";
            bool onMains = d.Battery[1] == 1;

            quickCpu = (cpuTemp > 0 ? (int)Math.Round(cpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(cpuLoad) + "%";
            quickGpu = (gpuTemp > 0 ? (int)Math.Round(gpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(gpuLoad) + "%";
            quickFans = (fans == null) ? "--" : (cpuFanShown == 0 && gpuFan == 0) ? "0 RPM" : fanText;
            quickBattery = batteryValue
                         + (d.Battery[0] >= 0 ? (onMains ? "  ·  AC" : "  ·  battery") : "");

            Watchdog(cpuTemp, d.WireProfile);

            int profile = ProfileFromWire(d.WireProfile);
            string profileName = profile >= 0 ? PROFILE_NAMES[profile] : "--";
            rpmLine = (fans == null) ? "" : (cpuFanShown == 0 && gpuFan == 0) ? "0 RPM" : Math.Max(cpuFanShown, gpuFan) + " rpm";
            statusLine = (profile >= 0 ? profileName : "Unknown") + (rpmLine.Length > 0 ? " · " + rpmLine : "");
            if (tray != null) tray.Text = "Ananke · " + statusLine;
            if (quickPanel != null)
                quickPanel.Refresh(profile, rpmLine, quickCpu, quickGpu, quickFans, quickBattery);

            string cpuT = cpuTemp > 0 ? (int)Math.Round(cpuTemp) + "°" : "--";
            string gpuT = gpuTemp > 0 ? (int)Math.Round(gpuTemp) + "°" : !d.GpuAwake ? "off" : "--";
            string rpm = fans == null ? "--" : Math.Max(cpuFanShown, gpuFan).ToString();
            string cpuW = d.CpuWatts >= 0 ? Math.Round(d.CpuWatts) + " W" : "--";
            string gpuW = !d.GpuAwake ? "asleep" : d.GpuWatts >= 0 ? Math.Round(d.GpuWatts) + " W" : "--";
            int highRate = DisplaySettings.Choice(refreshRates, true);
            bool high = highRate > 0 && d.RefreshRate >= highRate;
            PowerMeter.BatteryInfo bi = d.BatteryDetail;

            nav[0].Subtitle = profileName + " · " + cpuT + " · " + rpm + " rpm";
            nav[0].Invalidate();
            if (selProfile.Selected != profile) { selProfile.Selected = profile; selProfile.Invalidate(); }

            // ------------------------------------------------------ tray panel
            quick.Caption = d.Battery[0] < 0 ? "--" : (onMains ? "Plugged in · " : "On battery · ") + batteryValue;
            quick.Profile = profileName;
            quick.Stats = new string[] { cpuT, gpuT, rpm };
            quick.FullSpeed = d.FanFullSpeed;
            quick.Dust = d.DustCleaning;
            quick.DustLeft = d.DustCleanRemaining;
            if (d.WantGraphics)
            {
                quick.HzEnabled = highRate > 0;
                quick.HzHigh = high;
                quick.Hz = d.RefreshRate > 0 ? d.RefreshRate + " Hz" : "Refresh";
                quick.Overdrive = d.Overdrive;
                quick.OverdriveEnabled = d.OverdriveSupported;
            }
            if (d.WantKeyboard)
            {
                quick.WinLocked = d.WinKeyLocked;
                quick.KeysLevel = d.SpectrumBrightness;
                quick.TouchpadLocked = d.TouchpadLocked;
                quick.Mic = d.Mic;
                if (d.Mic != Microphone.UNKNOWN) micState = d.Mic;
            }
            if (quickPanel != null) quickPanel.Show(quick);

            // ------------------------------------------------------ overview
            string power = d.Battery[0] < 0 ? "--" : (onMains ? "Plugged in · " : "On battery · ") + batteryValue;
            glance.Set(power, profileName, new string[] { cpuT, gpuT, rpm }, new string[] { "CPU", "GPU", "rpm" });
            tileProfile.Set(true, profile >= 0 ? profileName + " · tap to cycle" : "--");
            tileFull.Set(d.FanFullSpeed, d.FanFullSpeed ? "On" : "Off");
            if (tileDust.Busy != d.DustCleaning) { tileDust.Busy = d.DustCleaning; tileDust.Invalidate(); }
            tileDust.Set(false, d.DustCleaning ? d.DustCleanRemaining + " s · tap to stop" : "30 s");
            tileHz.Enabled = highRate > 0;
            if (d.WantGraphics)
            {
                string hz = d.RefreshRate > 0 ? d.RefreshRate + " Hz" : "Refresh";
                if (tileHz.Title != hz) { tileHz.Title = hz; tileHz.Invalidate(); }
                tileHz.Set(high, highRate <= 0 ? "Fixed" : high ? "High" : "Low · tap for " + highRate);
                tileOd.Enabled = d.OverdriveSupported;
                tileOd.Set(d.Overdrive, !d.OverdriveSupported ? (d.WireProfile < 0 ? "Needs admin" : "Not available") : d.Overdrive ? "On" : "Off");
                rowHomeGraphics.Set(ModeName(d.GraphicsMode) + " · a change needs a restart", false, "");
            }
            if (d.WantKeyboard)
            {
                tileWin.Set(d.WinKeyLocked, d.WinKeyLocked ? "Locked" : "Unlocked");
                tileLight.Set(false, d.SpectrumProfile >= 1 ? "Slot " + d.SpectrumProfile + " · tap for next" : "--");
                foreach (PillSlider pill in new PillSlider[] { pillHomeKeys, sliderKeyBrightness })
                {
                    if (pill.Enabled != d.SpectrumBrightness >= 0) { pill.Enabled = d.SpectrumBrightness >= 0; pill.Invalidate(); }
                    if (d.SpectrumBrightness >= 0 && !pill.Dragging) pill.SetValue(d.SpectrumBrightness);
                }
            }
            string limits = d.CpuBudget != null && d.GpuBudget != null && d.CpuBudget[0] > 0
                ? "CPU " + d.CpuBudget[0] + " W · GPU " + d.GpuBudget[0] + " W in " + profileName
                : "--";
            rowHomeLimits.Set(limits, false, "");
            rowHomePower.Set(rowHomePower.Subtitle, false, "CPU " + cpuW + " · GPU " + gpuW);
            string health = bi.HealthPercent > 0
                ? string.Format("health {0:N0}% · {1} cycles", Math.Min(100, bi.HealthPercent), bi.Cycles) : "";
            rowHomeBattery.Set(power + (health.Length > 0 ? " · " + health : ""), false, "");

            // ---------------------------------------------------------- fans
            if (d.WantCooling)
            {
                UpdateCurveButtons();
                wavyCpu.Set(fans == null ? "--" : cpuFanShown + " rpm", fans == null ? -1 : cpuFanShown / 4600f);
                wavyGpu.Set(fans == null ? "--" : gpuFan + " rpm", fans == null ? -1 : gpuFan / 4600f);
                rowFullSpeed.Set(rowFullSpeed.Subtitle, d.FanFullSpeed, "");
                rowDust.Set(d.DustCleaning ? d.DustCleanRemaining + " s left, then everything goes back" : "30 s at full speed, then back",
                            false, d.DustCleaning ? "Stop" : "Start");
            }

            // ------------------------------------------------------ keyboard
            if (d.WantKeyboard)
            {
                toggleWinKey.Set(toggleWinKey.Subtitle, d.WinKeyLocked, "");
                toggleTouchpad.Set(toggleTouchpad.Subtitle, d.TouchpadLocked, "");
                if (rowMic.Enabled != (d.Mic != Microphone.UNKNOWN)) { rowMic.Enabled = d.Mic != Microphone.UNKNOWN; rowMic.Invalidate(); }
                rowMic.Set(d.Mic == Microphone.MUTED ? "Muted · Fn+F4" : d.Mic == Microphone.LIVE ? "On · Fn+F4" : "No microphone found",
                           d.Mic == Microphone.LIVE, "");

                // Pressing Fn+Space moves the keyboard, not this program, so
                // the selector follows what the device says rather than what
                // was last clicked.
                if (d.SpectrumProfile >= 1 && d.SpectrumProfile <= SpectrumKeyboard.PROFILE_COUNT
                    && selKeyboardSlots.Selected != d.SpectrumProfile - 1)
                {
                    selKeyboardSlots.Selected = d.SpectrumProfile - 1;
                    selKeyboardSlots.Invalidate();
                    DescribeProfile(d.SpectrumProfile);
                    UpdateWriteButton();
                }
            }

            // ------------------------------------------- display & battery
            if (d.WantGraphics)
            {
                int m = d.GraphicsMode;
                if (m >= 0 && selGraphics.Selected != m) { selGraphics.Selected = m; selGraphics.Invalidate(); }
                int refreshChoice = highRate > 0 && d.RefreshRate > 0 ? (high ? 1 : 0) : -1;
                if (selRefresh.Selected != refreshChoice) { selRefresh.Selected = refreshChoice; selRefresh.Invalidate(); }
                if (toggleOverdrive.Enabled != d.OverdriveSupported) { toggleOverdrive.Enabled = d.OverdriveSupported; toggleOverdrive.Invalidate(); }
                toggleOverdrive.Set(d.OverdriveSupported ? "Faster pixel response"
                                    : d.WireProfile < 0 ? "Firmware not reachable: run Ananke as administrator"
                                    : "Not available on this panel", d.Overdrive, "");
                if (sliderBrightness.Enabled != d.Brightness >= 0) { sliderBrightness.Enabled = d.Brightness >= 0; sliderBrightness.Invalidate(); }
                if (d.Brightness >= 0 && !sliderBrightness.Dragging) sliderBrightness.SetValue(d.Brightness);

                // Asleep is a state, not a missing reading: in hybrid mode the
                // RTX spends most of its time there, and that is the point.
                string asleep = "Asleep, drawing nothing";
                rowGpuTemp.Set(d.GpuAwake ? "" : asleep, false, !d.GpuAwake ? "--" : gpu != null && gpu[0] > 0 ? (int)Math.Round(gpu[0]) + " °C" : "--");
                rowGpuLoad.Set("", false, !d.GpuAwake ? "0%" : gpu != null ? (int)Math.Round(gpu[1]) + "%" : "--");
                rowGpuClock.Set("", false, gpu != null && gpu[2] > 0 ? Ghz(gpu[2]) : "--");
                rowGpuPower.Set("", false, d.GpuAwake ? gpuW : "0 W");

                batteryGauge.Set(d.Battery[0] >= 0 ? (int)Math.Round(d.Battery[0]) : -1, bi.Charging);
                batteryPercent.Say(batteryValue);
                string flow = "";
                if (!double.IsNaN(bi.Watts) && bi.Watts > 0.1) flow = string.Format(" · drawing {0:N1} W", bi.Watts);
                else if (!double.IsNaN(bi.Watts) && bi.Watts < -0.1) flow = string.Format(" · charging at {0:N1} W", -bi.Watts);
                batteryState.Say(d.Battery[0] < 0 ? "--" : (onMains ? "Plugged in" : "On battery") + flow);
                bool chargeKnown = d.ChargeMode != BatteryCharge.UNKNOWN;
                foreach (ListRow r in new ListRow[] { rowConservation, rowRapid })
                    if (r.Enabled != chargeKnown) { r.Enabled = chargeKnown; r.Invalidate(); }
                rowConservation.Set(rowConservation.Subtitle, d.ChargeMode == BatteryCharge.CONSERVATION, "");
                rowRapid.Set(rowRapid.Subtitle, d.ChargeMode == BatteryCharge.RAPID, "");
                noteBattery.Say(chargeKnown ? "" : "Lenovo's energy driver does not answer on this machine.");
                batteryHealth.Say(bi.DesignMWh > 0 && bi.FullMWh > 0
                    ? string.Format("Holds {0:N1} of {1:N1} Wh it was designed for ({2:N0}%) · {3} cycles",
                                    bi.FullMWh / 1000.0, bi.DesignMWh / 1000.0, bi.HealthPercent, bi.Cycles)
                    : "Battery health not reported");
            }

            // --------------------------------------------------------- system
            if (d.WantSystem)
            {
                if (selWinMode.Selected != d.WinMode) { selWinMode.Selected = d.WinMode; selWinMode.Invalidate(); }
                rowKeepAwake.Set(rowKeepAwake.Subtitle, KeepAwake.On, "");
                rowOverlay.Set(rowOverlay.Subtitle, HudOverlay.Instance != null && HudOverlay.Instance.Visible, "");
            }
        }
        catch (Exception e) { Program.Record(e); }
        finally
        {
            sampling = false;
            if (sampleAgain) { sampleAgain = false; Sample(); }
        }
    }

    static int ProfileFromWire(int wire)
    {
        return Firmware.ProfileFromWire(wire);
    }

    // ---------------------------------------------------------- smoothing

    // One per figure on screen. The weights are not the same because the
    // things they measure are not: load is genuinely spiky and should look
    // responsive, a temperature that appears to jump four degrees in a second
    // is the sensor talking rather than the chip.
    readonly Damped dampCpuLoad = new Damped(0.40, 0.6);
    readonly Damped dampGpuLoad = new Damped(0.40, 0.6);
    readonly Damped dampCpuTemp = new Damped(0.25, 0.4);
    readonly Damped dampGpuTemp = new Damped(0.25, 0.4);
    readonly Damped dampCpuMhz = new Damped(0.30, 8);
    readonly Damped dampGpuMhz = new Damped(0.30, 8);
    readonly Damped dampCpuFan = new Damped(0.35, 15);
    readonly Damped dampGpuFan = new Damped(0.35, 15);
    readonly Damped dampRam = new Damped(0.35, 0.004);

    // ---------------------------------------------------------- watchdog

    // The firmware protects itself: held at 94 C with a lazy curve it pushed
    // the fans to 4000 rpm on its own, over the top of the table. So this is
    // not the last line of defence and it is not pretending to be.
    //
    // What it is for is the case where a curve this program wrote turns out
    // to be a bad idea on a hot day, in a bag, in a room warmer than the one
    // it was drawn in. If the chip sits at the limit for five seconds while
    // running a custom curve, the stock ramp goes back and the tray says so.
    // Cooling should never be worse because Ananke was running.
    const double WATCHDOG_C = 96;
    readonly ThermalGuard thermalGuard =
        new ThermalGuard(WATCHDOG_C, 8, Firmware.WIRE_CUSTOM, 5);

    void Watchdog(double cpuTemperature, int wireProfile)
    {
        if (!thermalGuard.Observe(cpuTemperature, wireProfile)) return;

        ushort[] safe = (ushort[])FanCurveShape.Default.Clone();
        if (!Firmware.SetFanCurve(safe))
        {
            thermalGuard.Retry();
            try
            {
                if (tray != null)
                    tray.ShowBalloonTip(6000, "Project Ananke",
                        "The CPU is hot, but the firmware refused the stock fan curve. Retrying.",
                        ToolTipIcon.Error);
            }
            catch { }
            return;
        }
        editedCurve = safe;
        if (curve != null && SensorIndex() >= 0)
            curve.Load(pairs[SensorIndex()].Steps, ladder, editedCurve, Firmware.CurveCeiling());

        try
        {
            if (tray != null)
                tray.ShowBalloonTip(6000, "Project Ananke",
                    "The CPU held " + (int)Math.Round(cpuTemperature) + " °C. "
                    + "The stock fan curve has been put back.",
                    ToolTipIcon.Warning);
        }
        catch { }
    }

    bool safetySampling;

    // When the interface is hidden only the two readings needed by the
    // watchdog remain active. The full dashboard polling stays asleep.
    void SafetySample()
    {
        if (safetySampling) return;
        safetySampling = true;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            double temperature = 0;
            int profile = -1;
            try
            {
                double[] temperatures = Firmware.Temperatures();
                if (temperatures != null && temperatures.Length > 0) temperature = temperatures[0];
                profile = Firmware.WireProfile();
            }
            catch (Exception e) { Program.Record(e); }

            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    try { Watchdog(temperature, profile); }
                    finally { safetySampling = false; }
                });
            }
            catch { safetySampling = false; }
        });
    }

    void StartVisiblePolling()
    {
        bool waking = clock != null && !clock.Enabled;
        if (safetyClock != null) safetyClock.Stop();
        if (clock != null) clock.Start();
        Sample();
        // The load and the watts are differences between two readings, so
        // the first one after a pause has nothing to compare with. A second
        // reading shortly after fills them in, instead of a second of dashes.
        if (waking)
        {
            Timer soon = new Timer { Interval = 600 };
            soon.Tick += delegate { soon.Stop(); soon.Dispose(); Sample(); };
            soon.Start();
        }
    }

    void StartSafetyPolling()
    {
        if (clock != null) clock.Stop();
        if (safetyClock != null) safetyClock.Start();
        SafetySample();
    }

    // Full speed belongs to the custom profile.
    //
    // Measured: from Balanced the flag flips, reads back as on, and the fans
    // carry on exactly as before. It is applied as part of a custom preset,
    // the way the Lenovo tooling applies it, and nowhere else. So rather than
    // let the button lie, it says what it needs and asks.
    void SetFanFullSpeed(bool on)
    {
        if (!on)
        {
            // Turning it off by hand also ends a cleaning cycle, or the cycle
            // would switch it back on for the seconds it had left.
            if (Firmware.Dust.Running) Firmware.Dust.Stop();
            Firmware.FanFullSpeed(false);
            Popup("fan", "Full speed", "Off · automatic curve", false);
            Sample();
            return;
        }

        if (Firmware.WireProfile() != Firmware.WIRE_CUSTOM)
        {
            if (Firmware.NeedsMains(Firmware.UI_CUSTOM) && !Firmware.OnMains())
            {
                MessageBox.Show("Full speed uses the Custom profile, which the firmware refuses on battery. "
                                + "Plug in the charger and try again.", "Project Ananke",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                Sample();
                return;
            }
            DialogResult r = MessageBox.Show(
                "Full speed is a setting of the Custom profile. From any other profile the "
                + "firmware accepts the flag and ignores it.\n\nSwitch to Custom and turn it on?",
                "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (r != DialogResult.OK) { Sample(); return; }
            Firmware.SetProfile(Firmware.UI_CUSTOM);
            System.Threading.Thread.Sleep(800);
        }

        // The flag reads back "on" in any profile, so the profile is checked
        // too: outside Custom the fans ignore it.
        Firmware.FanFullSpeed(true);
        if (Firmware.FanFullSpeed() && Firmware.WireProfile() == Firmware.WIRE_CUSTOM) Popup("fan", "Full speed", "On", true);
        else Osd("The firmware did not accept full speed");
        Sample();
    }

    // The cleaning cycle is full speed for thirty seconds, so it has the same
    // condition as full speed: the Custom profile. It asks before moving
    // there, and when the time is up it puts back both the profile and the
    // full-speed switch exactly as they were - a cycle started from Balanced
    // ends in Balanced, and one started with full speed on leaves it on.
    void ToggleDustCleaning()
    {
        if (Firmware.Dust.Running)
        {
            Firmware.Dust.Stop();
            Popup("refresh", "Dust cleaning", "Stopped", false);
            Sample();
            return;
        }

        int wireBefore = Firmware.WireProfile();
        if (wireBefore < 0) { Osd("Firmware unreachable: run Ananke as administrator"); return; }
        bool fullBefore = Firmware.FanFullSpeed();

        if (wireBefore != Firmware.WIRE_CUSTOM)
        {
            if (Firmware.NeedsMains(Firmware.UI_CUSTOM) && !Firmware.OnMains())
            {
                MessageBox.Show("Dust cleaning uses the Custom profile, which the firmware refuses on battery. "
                                + "Plug in the charger and try again.", "Project Ananke",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult r = MessageBox.Show(
                "Dust cleaning runs the fans at full speed for 30 seconds, and the firmware only does "
                + "that in the Custom profile.\n\nSwitch to Custom for the cleaning? The current profile comes back afterwards.",
                "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (r != DialogResult.OK) return;
            Firmware.SetProfile(Firmware.UI_CUSTOM);
            System.Threading.Thread.Sleep(800);
        }

        Firmware.Dust.Start(30, delegate
        {
            Firmware.FanFullSpeed(fullBefore);
            if (wireBefore != Firmware.WIRE_CUSTOM) Firmware.SetWireProfile(wireBefore);
        });
        Popup("refresh", "Dust cleaning", "30 seconds at full speed", true);
        Sample();
    }

    string RefreshCaption()
    {
        int hi = DisplaySettings.Choice(refreshRates, true);
        int lo = DisplaySettings.Choice(refreshRates, false);
        return hi > 0 ? string.Format("High refresh rate ({0} Hz, otherwise {1} Hz)", hi, lo)
                      : "Refresh rate (only one available)";
    }

    void SwitchRefreshRate(bool high)
    {
        int hz = DisplaySettings.Choice(refreshRates, high);
        if (hz <= 0) { Osd("The display has only one refresh rate"); return; }
        if (DisplaySettings.SetRefreshRate(hz)) Popup("monitor", "Refresh rate", hz + " Hz", high);
        else Osd("Refresh rate change failed");
        Sample();
    }

    void SwitchOverdrive(bool on)
    {
        if (!Firmware.SupportsOverdrive()) { Osd("Overdrive not available"); Sample(); return; }
        if (Firmware.SetOverdrive(on)) Popup("plus", "Overdrive", on ? "On" : "Off", on);
        else Osd("Overdrive: the firmware did not accept the change");
        Sample();
    }

    // ------------------------------------------------ custom profile limits

    // One slider per range the firmware lists for the custom profile. When
    // it lists none - the program is not elevated, or another model - the
    // slider is switched off rather than left on a made-up range.
    static bool Configure(ESlider slider, Capabilities.Limit l, int value)
    {
        bool usable = l.Adjustable && l.Choices == null;
        slider.Enabled = usable;
        if (!usable) { slider.Min = 0; slider.Max = 1; slider.Value = 0; slider.Invalidate(); return false; }
        slider.Min = l.Min;
        slider.Max = l.Max;
        slider.Step = Math.Max(1, l.Step);
        slider.Value = Capabilities.Nearest(l, value);
        slider.Invalidate();
        return true;
    }

    static int[] Configure(Chips list, Capabilities.Limit l, int value)
    {
        int[] choices = l.Choices != null && l.Choices.Length > 1 ? l.Choices : new int[0];
        string[] items = new string[choices.Length];
        for (int i = 0; i < choices.Length; i++) items[i] = choices[i] == 0 ? "Off" : choices[i] + " W";
        list.Items = items;
        list.Enabled = choices.Length > 0;
        list.Selected = choices.Length > 0 ? Array.IndexOf(choices, Capabilities.Nearest(l, value)) : -1;
        list.Invalidate();
        return choices;
    }

    static Capabilities.Limit CustomLimit(uint baseId)
    {
        return Capabilities.Get(Firmware.IdFor(baseId, Firmware.WIRE_CUSTOM));
    }

    // Fills the page from the firmware: the values the custom profile holds
    // now, or with factoryDefaults the ones it ships with.
    void LoadTuning(bool factoryDefaults)
    {
        if (sliderCpuPpt == null) return;
        Func<uint, int> value = delegate(uint baseId)
        {
            return factoryDefaults ? Capabilities.DefaultValue(Firmware.IdFor(baseId, Firmware.WIRE_CUSTOM))
                                   : Firmware.Budget(baseId, Firmware.WIRE_CUSTOM);
        };

        int usable = 0;
        if (Configure(sliderCpuPpt, CustomLimit(Firmware.BASE_CPU_LONG_TERM), value(Firmware.BASE_CPU_LONG_TERM))) usable++;
        if (Configure(sliderCpuFpl, CustomLimit(Firmware.BASE_CPU_SHORT_TERM), value(Firmware.BASE_CPU_SHORT_TERM))) usable++;
        if (Configure(sliderCpuTemp, CustomLimit(Firmware.BASE_CPU_TEMP_LIMIT), value(Firmware.BASE_CPU_TEMP_LIMIT))) usable++;
        if (Configure(sliderGpuTemp, CustomLimit(Firmware.BASE_GPU_TEMP_LIMIT), value(Firmware.BASE_GPU_TEMP_LIMIT))) usable++;
        ctgpChoices = Configure(selGpuCtgp, CustomLimit(Firmware.BASE_GPU_CTGP), value(Firmware.BASE_GPU_CTGP));
        ppabChoices = Configure(selGpuPpab, CustomLimit(Firmware.BASE_GPU_PPAB), value(Firmware.BASE_GPU_PPAB));
        if (ctgpChoices.Length > 0) usable++;
        if (ppabChoices.Length > 0) usable++;

        btnApplyPerf.Enabled = btnResetPerf.Enabled = usable > 0;
        btnApplyPerf.Invalidate(); btnResetPerf.Invalidate();
        notePerf.Say(usable > 0
            ? (factoryDefaults ? "Factory values loaded. Apply to write them."
                               : "Read from the custom profile. The firmware can't report them back, so check under load.")
            : "The firmware lists no adjustable limits (Ananke needs to run as administrator).");
    }

    void ApplyTuning()
    {
        if (Firmware.WireProfile() != Firmware.WIRE_CUSTOM)
        {
            if (Firmware.NeedsMains(Firmware.UI_CUSTOM) && !Firmware.OnMains())
            {
                MessageBox.Show("These limits belong to the Custom profile, which the firmware refuses on battery.",
                                "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult r = MessageBox.Show(
                "These limits only apply in the Custom profile.\n\nSwitch to Custom and apply them?",
                "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (r != DialogResult.OK) return;
            SetProfile(Firmware.UI_CUSTOM);
            System.Threading.Thread.Sleep(800);
        }

        int sent = 0, refused = 0;
        Action<bool, uint, int> write = delegate(bool enabled, uint baseId, int v)
        {
            if (!enabled) return;
            if (Firmware.SetCustomBudget(baseId, v)) sent++; else refused++;
        };
        write(sliderCpuPpt.Enabled, Firmware.BASE_CPU_LONG_TERM, sliderCpuPpt.Value);
        write(sliderCpuFpl.Enabled, Firmware.BASE_CPU_SHORT_TERM, sliderCpuFpl.Value);
        write(sliderCpuTemp.Enabled, Firmware.BASE_CPU_TEMP_LIMIT, sliderCpuTemp.Value);
        write(sliderGpuTemp.Enabled, Firmware.BASE_GPU_TEMP_LIMIT, sliderGpuTemp.Value);
        if (selGpuCtgp.Selected >= 0 && selGpuCtgp.Selected < ctgpChoices.Length)
            write(true, Firmware.BASE_GPU_CTGP, ctgpChoices[selGpuCtgp.Selected]);
        if (selGpuPpab.Selected >= 0 && selGpuPpab.Selected < ppabChoices.Length)
            write(true, Firmware.BASE_GPU_PPAB, ppabChoices[selGpuPpab.Selected]);

        // "Sent", not "applied": the firmware gives no read-back for these.
        notePerf.Say(refused == 0
            ? string.Format("{0} limits sent to the firmware. They can't be read back: check under load.", sent)
            : string.Format("{0} sent, {1} refused by the firmware.", sent, refused));
        Osd(refused == 0 ? "Custom limits sent" : "Some limits were refused");
        Sample();
    }

    // ------------------------------- tray, shortcuts and the quick panel

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);


    NotifyIcon tray;
    ToolStripMenuItem startupItem;
    QuickPanel quickPanel;
    string statusLine = "", rpmLine = "";
    string quickCpu = "--", quickGpu = "--", quickFans = "--", quickBattery = "--";
    // A slow alarm that hands the working set back while the window is away:
    // one trim on the way out is not enough, WinForms keeps allocating for a
    // few seconds after it hides.
    Timer thrift;

    void BuildTray()
    {
        tray = new NotifyIcon { Text = "Project Ananke", Visible = true };
        // Without an icon the tray would show a clickable blank.
        tray.Icon = Assets.Icon();
        if (tray.Icon == null) tray.Icon = SystemIcons.Application;

        ContextMenuStrip menu = new ContextMenuStrip
        {
            Renderer = new ModernMenu(),
            BackColor = Theme.Card,
            ForeColor = Theme.Text,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 10f),
            Padding = new Padding(4)
        };
        // Rounded corners: the stock menu is a hard edge, and next to the
        // Windows 11 windows it shows.
        menu.Opened += delegate
        {
            try
            {
                using (System.Drawing.Drawing2D.GraphicsPath path =
                           Theme.Rounded(new Rectangle(0, 0, menu.Width, menu.Height), 8))
                    menu.Region = new Region(path);
            }
            catch { }
        };
        menu.Items.Add("Open Project Ananke", null, delegate { ShowWindow2(); });
        menu.Items.Add("Quick panel", null, delegate { OpenQuickPanel(); });
        ToolStripMenuItem hudItem = new ToolStripMenuItem("In-game overlay");
        hudItem.Click += delegate { ToggleOverlay(); };
        menu.Items.Add(hudItem);
        menu.Opening += delegate { hudItem.Checked = HudOverlay.Instance != null && HudOverlay.Instance.Visible; };
        menu.Items.Add(new ToolStripSeparator());
        for (int i = 0; i < PROFILE_NAMES.Length; i++)
        {
            int p = i;
            ToolStripMenuItem item = new ToolStripMenuItem(PROFILE_NAMES[i], null,
                                                           delegate { SetProfile(p); });
            item.Padding = new Padding(6, 3, 6, 3);
            menu.Items.Add(item);
        }
        menu.Items.Add(new ToolStripSeparator());
        // Starting with Windows stays a choice, not a fait accompli: the entry
        // shows how it is now and it is ticked or unticked from here.
        startupItem = new ToolStripMenuItem("Start with Windows");
        startupItem.Click += delegate { ToggleStartup(); };
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("About this machine", null, delegate { ShowAbout(); });
        menu.Opening += delegate { RefreshStartupItem(); };
        RefreshStartupItem();
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, delegate
        {
            tray.Visible = false;
            // A cleaning cycle left running would keep the fans at full
            // speed after the program that started it is gone.
            Firmware.Dust.Stop();
            Application.Exit();
        });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += delegate { ShowWindow2(); };
    }

    protected override void WndProc(ref Message m)
    {
        // This is how Windows announces a theme or accent change: without it
        // the program stayed dark on a system switched to light until it was
        // restarted.
        if (m.Msg == 0x001A           // WM_SETTINGCHANGE: light/dark
            || m.Msg == 0x0320)       // WM_DWMCOLORIZATIONCOLORCHANGED: accent
        {
            SystemTheme.Reread();
            ApplyTheme();
        }
        base.WndProc(ref m);
    }

    void SetProfile(int index)
    {
        if (index < 0 || index >= PROFILE_NAMES.Length) return;

        // Performance, Extreme and Custom are refused on battery. Saying so
        // beats letting the selector sit on a profile the machine is not in.
        if (Firmware.NeedsMains(index) && !Firmware.OnMains())
        {
            MessageBox.Show(PROFILE_NAMES[index] + " needs mains power. The firmware refuses it "
                            + "on battery.", "Project Ananke",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
            int back = Firmware.Profile();
            if (back >= 0) { selProfile.Selected = back; selProfile.Invalidate(); }
            return;
        }

        Firmware.SetProfile(index);
        if (rules.SyncWindowsPowerMode) SyncWindowsMode(index);
        if (selProfile.Selected != index) { selProfile.Selected = index; selProfile.Invalidate(); }
        if (quickPanel != null)
            quickPanel.Refresh(index, rpmLine, quickCpu, quickGpu, quickFans, quickBattery);
        // Leaving or entering the custom profile decides whether the curve
        // editor is live, so it is told immediately rather than a second
        // later when the timer comes round.
        if (curve != null) UpdateCurveButtons();
        Sample();
    }

    // The next profile the machine takes right now. On battery the firmware
    // refuses some, and a model may lack Extreme; stepping onto one of those
    // would stop the cycle there, at the same message every tap.
    void CycleProfile()
    {
        int i = selProfile.Selected;
        if (i < 0) i = 1;
        bool mains = Firmware.OnMains();
        for (int step = 1; step < PROFILE_NAMES.Length; step++)
        {
            int next = (i + step) % PROFILE_NAMES.Length;
            if (!Firmware.SupportsProfile(next) || (Firmware.NeedsMains(next) && !mains)) continue;
            SetProfile(next);
            return;
        }
    }

    // Asking schtasks takes a moment and changing the task runs PowerShell,
    // up to half a minute, so neither runs on the UI thread: the menu opens
    // with the last known state and corrects itself when the answer comes.
    bool startupBusy;

    void RefreshStartupItem()
    {
        if (startupBusy || startupItem == null) return;
        System.Threading.SynchronizationContext ui = System.Threading.SynchronizationContext.Current;
        if (ui == null) { startupItem.Checked = Startup.Enabled(); return; }
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            bool on = Startup.Enabled();
            ui.Post(delegate { if (!startupBusy) startupItem.Checked = on; }, null);
        });
    }

    void ToggleStartup()
    {
        if (startupBusy) return;
        System.Threading.SynchronizationContext ui = System.Threading.SynchronizationContext.Current;
        bool want = !startupItem.Checked;
        if (ui == null)
        {
            if (!Startup.Enabled(want))
                MessageBox.Show("Could not update startup.\n\n" + Startup.LastError,
                                "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            startupItem.Checked = Startup.Enabled();
            return;
        }
        startupBusy = true;
        startupItem.Checked = want;
        startupItem.Enabled = false;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = Startup.Enabled(want);
            string error = Startup.LastError;
            bool now = Startup.Enabled();
            ui.Post(delegate
            {
                startupBusy = false;
                startupItem.Enabled = true;
                startupItem.Checked = now;
                if (!ok)
                    MessageBox.Show("Could not update startup.\n\n" + error,
                                    "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }, null);
        });
    }

    void OpenQuickPanel()
    {
        BuildQuickPanel();
        StartVisiblePolling();
        quickPanel.Badge(DisplayAdapter.Current());
        quickPanel.Open(selProfile.Selected < 0 ? 1 : selProfile.Selected, rpmLine);
        quickPanel.Show(quick);
    }

    // The panel for a moment, without the focus, to show what a key just
    // changed. Not over a full-screen game when quiet is on, like the popups.
    void FlashQuickPanel()
    {
        if (Quiet()) return;
        BuildQuickPanel();
        StartVisiblePolling();
        quickPanel.Flash();
        quickPanel.Show(quick);
    }

    void BuildQuickPanel()
    {
        if (quickPanel == null)
        {
            quickPanel = new QuickPanel();
            quickPanel.Command += delegate(object s, string c) { QuickCommand(c); };
            quickPanel.KeyboardLevel += delegate(object s, int v) { SetKeyboardBrightness(v); };
            // With the panel closed and the window away the dashboard sampling
            // stops; the lightweight thermal watchdog stays active.
            quickPanel.VisibleChanged += delegate
            {
                if (!quickPanel.Visible && !Visible) { StartSafetyPolling(); Thrift(); }
            };
        }
    }

    // What the panel shows, refreshed on every reading.
    QuickState quick = new QuickState();

    void QuickCommand(string command)
    {
        switch (command)
        {
            case "cycle": CycleProfile(); break;
            case "full": SetFanFullSpeed(!quick.FullSpeed); break;
            case "dust": ToggleDustCleaning(); break;
            case "hz": SwitchRefreshRate(!quick.HzHigh); break;
            case "od": SwitchOverdrive(!quick.Overdrive); break;
            case "win": SetWinKeyLock(!quick.WinLocked); break;
            case "mic": ToggleMic(); break;
            case "pad":
                Firmware.TouchpadLocked(!quick.TouchpadLocked);
                ShowTouchpad();
                Sample();
                break;
            case "open": quickPanel.Hide(); ShowWindow2(); break;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool BringWindowToTop(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr h);

    // Actually bringing the window to the front.
    //
    // Windows does not let a process put itself in the foreground: only the
    // one that has just received user input has that right. A laptop function
    // key is NOT a key - it is a firmware event - so as far as Windows is
    // concerned we touched nothing and Activate() was ignored: the window
    // opened BEHIND the active one, and it looked as though the key had not
    // worked. The accepted remedy is to attach for a moment to the input
    // queue of the thread that holds the foreground: for that moment we share
    // its right, and the call goes through.
    void BringToFront2()
    {
        try
        {
            IntPtr front = GetForegroundWindow();
            uint mine = GetCurrentThreadId();
            uint theirs = GetWindowThreadProcessId(front, IntPtr.Zero);
            bool attached = (theirs != 0 && theirs != mine && AttachThreadInput(theirs, mine, true));
            BringWindowToTop(Handle);
            SetForegroundWindow(Handle);
            if (attached) AttachThreadInput(theirs, mine, false);
        }
        catch { }
        Activate();
    }

    // Open when it is away or behind something; away when it is the window
    // in front. Fn+F9 drives it.
    void ToggleWindow()
    {
        if (Visible && WindowState != FormWindowState.Minimized && Form.ActiveForm == this) HideToTray();
        else ShowWindow2();
    }

    void ShowWindow2()
    {
        if (thrift != null) thrift.Stop();
        // The window is coming back from a spell hidden, and Windows reopened
        // it where it was last time: now and then with the left edge off the
        // screen, and the sidebar clipped away. It is given valid coordinates
        // WHILE STILL HIDDEN - so no jump is visible - and only then
        // maximised.
        if (!Visible)
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            WindowState = FormWindowState.Normal;
            int w = Math.Max(MinimumSize.Width, area.Width * 3 / 4);
            int h = Math.Max(MinimumSize.Height, area.Height * 3 / 4);
            Bounds = new Rectangle(area.X + (area.Width - w) / 2,
                                   area.Y + (area.Height - h) / 2, w, h);
        }
        WindowState = FormWindowState.Maximized;
        Show();
        BringToFront2();
        Arrange();
        StartVisiblePolling();
    }

    void HideToTray()
    {
        Hide();
        if (quickPanel == null || !quickPanel.Visible) StartSafetyPolling();
        Thrift();
    }

    // With the window closed the working pages are not needed: they go back
    // to the system and the working set collapses. They come back by
    // themselves when it reopens, and what counts is what it weighs while
    // nobody is looking at it.
    void Thrift()
    {
        if (thrift == null)
        {
            thrift = new Timer { Interval = 15000 };
            thrift.Tick += delegate
            {
                if (Visible || (quickPanel != null && quickPanel.Visible)) { thrift.Stop(); return; }
                Trim();
            };
        }
        thrift.Start();
        // AMD's library keeps threads and a line to the driver open; nothing
        // needs it until the Radeon page is opened again, and reopening it
        // costs about 40 ms.
        Radeon.Close();
        Trim();
    }

    void Trim()
    {
        try
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle,
                                     (IntPtr)(-1), (IntPtr)(-1));
        }
        catch { }
    }

    bool startHidden;

    protected override void SetVisibleCore(bool value)
    {
        if (startHidden)
        {
            startHidden = false;
            // The handle has to be created anyway: the theme changes and the
            // laptop keys are delivered to a window, hidden or not.
            if (!IsHandleCreated) CreateHandle();
            base.SetVisibleCore(false);
            Thrift();
            return;
        }
        base.SetVisibleCore(value);
    }

    // ------------------------------------------------------- laptop keys
    //
    // The Legion's function keys send no scancode either: like the OMEN key
    // before them they raise a WMI event, and on this chassis the events live
    // under root\WMI as LENOVO_* classes rather than hpqBEvnt.
    //
    // Which event carries which key is not documented and differs between
    // models, so this does not pretend to know. It subscribes to the classes
    // that exist, writes everything it receives to events.log, and acts only
    // on the one meaning it can establish from the hardware itself: the
    // thermal mode changed, whoever changed it. Pressing Fn+Q therefore
    // raises the quick panel showing the profile the firmware just moved to.
    //
    // Reading that log after pressing a key is how the rest gets identified,
    // exactly the way the OMEN's 27 and 29 were found.

    ManagementEventWatcher[] watchers = new ManagementEventWatcher[0];

    void ListenForKeys()
    {
        string[] classes =
        {
            "LENOVO_GAMEZONE_THERMAL_MODE_EVENT",
            "LENOVO_GAMEZONE_SMART_FAN_MODE_EVENT",
            "LENOVO_GAMEZONE_KEYLOCK_STATUS_EVENT",
            "LENOVO_UTILITY_EVENT"
        };

        System.Collections.Generic.List<ManagementEventWatcher> started =
            new System.Collections.Generic.List<ManagementEventWatcher>();

        foreach (string name in classes)
        {
            string className = name;
            try
            {
                ManagementEventWatcher w = new ManagementEventWatcher(
                    new ManagementScope(@"root\WMI"),
                    new WqlEventQuery("SELECT * FROM " + className));
                w.EventArrived += delegate(object s, EventArrivedEventArgs e)
                {
                    string detail = "";
                    try
                    {
                        foreach (PropertyData pd in e.NewEvent.Properties)
                            detail += pd.Name + "=" + pd.Value + " ";
                    }
                    catch { }
                    string line = detail;
                    // The event arrives on a WMI thread: touching the window
                    // from there is forbidden, so it bounces to the drawing
                    // thread.
                    try { BeginInvoke((MethodInvoker)delegate { LaptopKey(className, line); }); }
                    catch { }
                };
                w.Start();
                started.Add(w);
            }
            catch { }
        }
        watchers = started.ToArray();
    }

    void LaptopKey(string className, string detail)
    {
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"ananke\events.log"),
                string.Format("{0:HH:mm:ss}  {1}  {2}{3}",
                              DateTime.Now, className, detail, Environment.NewLine));
        }
        catch { }

        if (className.IndexOf("THERMAL_MODE", StringComparison.OrdinalIgnoreCase) >= 0 ||
            className.IndexOf("SMART_FAN_MODE", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            // The firmware moved the profile - Fn+Q, most likely, or an
            // automation rule. Show what it moved to rather than changing it
            // again on top, and without taking the focus: a game in front
            // would lose it, or be minimised.
            Sample();
            if (quickPanel == null || !quickPanel.Visible)
                FlashQuickPanel();
            else
                quickPanel.Rearm();
            return;
        }

        if (className.IndexOf("KEYLOCK", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            if (toggleWinKey != null) toggleWinKey.Set(toggleWinKey.Subtitle, Firmware.WindowsKeyLocked(), "");
            return;
        }

        if (className.IndexOf("UTILITY", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            int key = LaptopKeys.FromEvent(detail);
            long at = LaptopKeys.CreatedAt(detail);
            if (at < 0) at = DateTime.UtcNow.ToFileTimeUtc();
            if (keyDebounce.Accept(key, at)) SpecialKey(key);
        }
    }

    KeyDebounce keyDebounce = new KeyDebounce();

    // The keys the laptop reports through LENOVO_UTILITY_EVENT. With Lenovo
    // Vantage not installed nothing else answers them, so Ananke does.
    void SpecialKey(int key)
    {
        switch (key)
        {
            case LaptopKeys.FN_F9:
                // The key Vantage used to own opens Ananke, and closes it.
                ToggleWindow();
                break;
            case LaptopKeys.FN_R:
            case LaptopKeys.FN_R2:
                SwitchRefreshRate(DisplaySettings.CurrentRefreshRate() < DisplaySettings.Choice(refreshRates, true));
                break;
            case LaptopKeys.FN_LOCK_ON:
                Popup("lock", "Fn lock", "On · F1-F12 without Fn", true);
                break;
            case LaptopKeys.FN_LOCK_OFF:
                Popup("lock", "Fn lock", "Off · media keys without Fn", false);
                break;
            default:
                // Lenovo's service answers these while it runs; with the keys
                // handed to Ananke they would otherwise pass without a word.
                if (!DriverKeys.Listening) break;
                if (key == LaptopKeys.SWITCH_DISPLAY) DisplaySwitch.Open();
                else if (key == LaptopKeys.CAMERA_ON) Popup("camera", "Camera", "On", true);
                else if (key == LaptopKeys.CAMERA_OFF) Popup("camera", "Camera", "Off", false);
                else if (LaptopKeys.IsBacklight(key)) { After(150, ShowKeyboardLight); Sample(); }
                else if (LaptopKeys.IsLightingSlot(key)) { Popup("keyboard", "Lighting", "Slot " + (key - LaptopKeys.SLOT_FIRST + 1), true); Sample(); }
                break;
        }
    }

    // ------------------------------------------------------ Fn keys

    int micState = Microphone.UNKNOWN;
    bool capsOn, numOn;
    int lockTicks;
    Timer lockClock;

    void ShowFnKeysRow()
    {
        if (rowFnKeys == null) return;
        bool installed = LenovoHotkeys.Installed();
        bool replaced = LenovoHotkeys.Replaced();
        rowFnKeys.Enabled = installed;
        rowFnKeys.Set(!installed ? "Lenovo's hotkey service is not installed"
                      : replaced ? "On: Lenovo's hotkey service is off"
                      : "Off: Lenovo's service has them",
                      replaced, "");
    }

    // Takes Lenovo's keys or hands them back. Ananke runs elevated, which
    // is what switching a service needs.
    void SetFnKeysReplaced(bool replace)
    {
        if (replace == LenovoHotkeys.Replaced()) { ShowFnKeysRow(); return; }
        if (replace)
        {
            DialogResult r = MessageBox.Show(
                "Ananke will switch off Lenovo's hotkey service (Lenovo Fn and function keys) and answer "
                + "the keys itself: Fn+F4 mutes the microphone with Ananke's panel, Fn+F9 opens Ananke without "
                + "the browser, and Caps Lock, camera and touchpad get Ananke's notices.\n\n"
                + "Turning this off later switches Lenovo's service back on.",
                "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (r != DialogResult.OK) { ShowFnKeysRow(); return; }
        }
        else StopFnKeys();

        rowFnKeys.Enabled = false;
        rowFnKeys.Invalidate();
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            bool ok = LenovoHotkeys.Replace(replace);
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (replace && ok) StartFnKeys();
                    Osd(!ok ? "Lenovo's hotkey service did not respond"
                        : replace ? "Fn keys: Ananke" : "Fn keys: Lenovo");
                    ShowFnKeysRow();
                });
            }
            catch { }
        });
    }

    void StartFnKeys()
    {
        bool started = DriverKeys.Start(delegate(int value)
        {
            try { BeginInvoke((MethodInvoker)delegate { DriverKey(value); }); } catch { }
        });
        if (!started) { Osd("Fn keys: the energy driver did not answer"); return; }

        // Lenovo's Caps Lock and Num Lock notices go with its service, and
        // the microphone can be muted from elsewhere too (a call's own
        // button): both are watched while the keys are Ananke's.
        capsOn = Control.IsKeyLocked(Keys.CapsLock);
        numOn = Control.IsKeyLocked(Keys.NumLock);
        micState = Microphone.State();
        if (lockClock == null)
        {
            lockClock = new Timer { Interval = 250 };
            lockClock.Tick += delegate { WatchLocks(); };
        }
        lockClock.Start();
    }

    void StopFnKeys()
    {
        DriverKeys.Stop();
        if (lockClock != null) lockClock.Stop();
    }

    void WatchLocks()
    {
        bool caps = Control.IsKeyLocked(Keys.CapsLock), num = Control.IsKeyLocked(Keys.NumLock);
        if (caps != capsOn) { capsOn = caps; Popup("caps", "Caps Lock", caps ? "On" : "Off", caps); }
        if (num != numOn) { numOn = num; Popup("num", "Num Lock", num ? "On" : "Off", num); }

        // The microphone once a second: half a millisecond a reading.
        if (++lockTicks % 4 != 0) return;
        int mic = Microphone.State();
        if (mic != Microphone.UNKNOWN && micState != Microphone.UNKNOWN && mic != micState)
        {
            micState = mic;
            ShowMic();
        }
        else if (mic != Microphone.UNKNOWN) micState = mic;
    }

    void DriverKey(int value)
    {
        if (DriverKeys.Has(value, DriverKeys.FN_F4)) ToggleMic();
        if (DriverKeys.Has(value, DriverKeys.FN_F8)) ToggleAirplane();
        // The firmware moves the touchpad and the backlight by itself; the
        // popup shows where they went.
        if (DriverKeys.Has(value, DriverKeys.FN_F10)) { After(150, ShowTouchpad); Sample(); }
        if (DriverKeys.Has(value, DriverKeys.FN_SPACE)) { After(150, ShowKeyboardLight); Sample(); }
    }

    void ToggleMic()
    {
        int now = Microphone.State();
        if (now == Microphone.UNKNOWN) { Osd("No microphone found"); return; }
        bool mute = now == Microphone.LIVE;
        if (!Microphone.Set(mute)) { Osd("Windows did not change the microphone"); }
        micState = Microphone.State();
        ShowMic();
    }

    void ShowMic()
    {
        quick.Mic = micState;
        if (rowMic != null) rowMic.Set(micState == Microphone.MUTED ? "Muted · Fn+F4" : "On · Fn+F4", micState == Microphone.LIVE, "");
        FlashQuickPanel();
    }

    // ------------------------------------------------------------- theme

    void ApplyTheme()
    {
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        if (navPanel != null) navPanel.BackColor = Theme.Background;
        ApplyNavColours();
        if (quickPanel != null) quickPanel.ApplyTheme();
        // The title bar too, which Windows draws rather than this program.
        try
        {
            if (IsHandleCreated)
            {
                int dark = SystemTheme.Light ? 0 : 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
                SystemTheme.StyleWindow(Handle);
            }
        }
        catch { }
        Invalidate(true);
    }
}

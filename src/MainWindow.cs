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
using System.Drawing;
using System.Management;
using System.Windows.Forms;

class MainWindow : Form
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern uint GetDpiForWindow(IntPtr h);

    Panel sidebar, content, pageHome, pagePerf, pageCool, pageKeys, pageGpu;
    HeroTelemetryWidget widgetHero;
    PowerModesWidget widgetPower;
    CoolingDustWidget widgetCooling;
    DisplayGpuWidget widgetDisplay;
    BatteryCareWidget widgetBattery;
    FullSpeedWidget widgetFullSpeed;
    QuickRgbWidget widgetRgb;
    Segmented selProfile, selFans;
    Label pageTitle, labProfile, labFans;
    StatusPill pill;
    NavIcon[] nav;
    NavIcon logo, aboutIcon;
    ToolTip tips;
    Timer clock, safetyClock;

#pragma warning disable 0169, 0649
    Card cardSystem, cardPower, cardCoolStatus, cardBacklight, cardLocks;
    MetricCard metricCpu, metricGpu, metricFans, metricBattery;
    DataRow rowMemory, rowStorage, rowCtgp, rowPpab, rowCpuWatts;
    Segmented selSensor, selPreset, selKeyboardEffects, selBacklight;
    Label labPreset, labCurve, noteCurve, safetyState, noteLibrary, labBacklight, noteKeyboard;
    DataRow rowCurveFans, rowCurveProfile, rowCurveCeiling, rowEffect, rowEffectDetail;
    KeyboardPreview effectPreview;
    PillButton btnApplyLighting;
    AdapterCard adapterDisplay, adapterRendering;
#pragma warning restore 0169, 0649

    // Performance page: the limits of the custom profile, and only the ones
    // the firmware lists. Ranges and choices come from its capability table.
    Card cardCpuTuning, cardGpuTuning;
    FluentSlider sliderCpuPpt, sliderCpuFpl, sliderCpuTemp, sliderGpuTemp;
    Segmented selGpuCtgp, selGpuPpab;
    Label labGpuCtgp, labGpuPpab, notePerf;
    PillButton btnResetPerf, btnApplyPerf;
    int[] ctgpChoices = new int[0], ppabChoices = new int[0];

    // Cooling page.
    Card cardCurve, cardPresets, cardDust, cardFull;
    FanCurveEditor curve;
    PillButton buttonApply, btnDustCleanCool;
    Segmented selPresetCool;
    Toggle toggleFullSpeedCool;

    // Keyboard page.
    VisualKeyboardMap visualKeyboard;
    Card cardMap, cardSlots, cardFx;
    Segmented selKeyboardSlots;
    FluentSlider sliderKeyBrightness;
    Segmented selGroup;
    Card cardLibrary;
    ProfileList profileList;
    PillButton buttonExport, buttonImport, buttonWrite;
    Toggle toggleWinKey, toggleTouchpad;

    // Graphics & Display page.
    Card cardMode, cardDiscrete, cardDisplaySet, cardBatterySet;
    Segmented selGraphics;
    Label noteGraphics;
    DataRow rowGpuTemp, rowGpuLoad, rowGpuClock;
    Toggle toggleRefreshRate, toggleOverdrive;
    DataRow rowBatteryCharge, rowBatteryPower;
    Label noteBattery;
    int[] refreshRates = new int[0];

    // Reference canvas in LOGICAL pixels, not physical ones. The sketch was
    // 1000 px, but spreading it over 2560 physical pixels blew everything up
    // two and a half times: a native application draws at a fixed size and
    // leaves the rest as margin, it does not stretch to fill the screen.
    const float REF_W = 1000f, REF_H = 640f;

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
        MinimumSize = new Size(940, 640);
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
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            int corners = 2;
            DwmSetWindowAttribute(Handle, 33, ref corners, sizeof(int));
            RegisterShortcuts();
        };

        // 1/2/3/4 change page, with or without Ctrl. Without a modifier
        // because the only way to drive the program from outside is
        // PostMessage, which delivers the key but not the state of Ctrl; and
        // there is not one text field in here, so a digit has no other job.
        KeyPreview = true;
        KeyDown += delegate(object s, KeyEventArgs e)
        {
            if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D5)
            { ShowPage(e.KeyCode - Keys.D1); e.Handled = true; }
        };

        try { HudOverlay.Initialize(Handle); } catch { }

        BuildSidebar();
        // Neither of these is docked, and that is the fix for the sidebar
        // being clipped mid-resize.
        //
        // With Dock, WinForms decides the two rectangles in its own order and
        // Arrange changes the sidebar's width from inside a layout pass, so
        // the content panel was sized against a sidebar width that no longer
        // held. Being added first it also sits ON TOP in the z-order, so when
        // the two overlapped it was the sidebar that vanished - the strip was
        // still there, painted over.
        //
        // Placed by hand there is one arithmetic, in one place, and no order
        // to get wrong.
        content = new Panel { BackColor = Theme.Background };
        Controls.Add(content);
        Controls.Add(sidebar);
        sidebar.BringToFront();

        pageTitle = new Label
        {
            Text = "Dashboard", ForeColor = Theme.Text, AutoSize = true,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold)
        };
        pill = new StatusPill();
        content.Controls.Add(pageTitle);
        content.Controls.Add(pill);

        pageHome = BuildHome();
        pagePerf = BuildPerformance();
        pageCool = BuildCooling();
        pageKeys = BuildKeyboard();
        pageGpu  = BuildGraphics();
        foreach (Panel p in new Panel[] { pageHome, pagePerf, pageCool, pageKeys, pageGpu }) content.Controls.Add(p);
        // The pages fill the content panel, so the title and the status pill
        // have to sit above them or they are painted over and never seen.
        pageTitle.BringToFront();
        pill.BringToFront();
        ShowPage(0);

        // The FORM, not the content panel. With nothing docked, resizing the
        // window no longer moves the panel by itself - and the panel is only
        // resized from inside Arrange, so listening to it would be listening
        // to an echo of this program rather than to the user.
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

        clock = new Timer { Interval = 1000 };
        clock.Tick += delegate { Sample(); };
        safetyClock = new Timer { Interval = 1000 };
        safetyClock.Tick += delegate { SafetySample(); };
        if (hidden) StartSafetyPolling();
        else StartVisiblePolling();
    }

    void BuildSidebar()
    {
        sidebar = new Panel { Width = 64, BackColor = Theme.Sidebar };
        string[] icons = { null, "performance", null, "keyboard", null };
        Glyph[] glyphs = { Glyph.Home, Glyph.None, Glyph.Fan, Glyph.None, Glyph.Display };
        string[] names = { "Dashboard (Home)", "Prestazioni & Tuning (CPU/GPU)", "Raffreddamento & Ventole (Curva, Pulizia, Full Speed)", "Tastiera RGB Studio & Blocchi Sistema", "Display, MUX Switch & Batteria" };
        tips = new ToolTip { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 4000 };
        nav = new NavIcon[icons.Length];
        for (int i = 0; i < icons.Length; i++)
        {
            int index = i;
            NavIcon b = new NavIcon();
            b.Symbol = glyphs[i];
            if (icons[i] != null)
                try { b.Img = Image.FromFile(Assets.File("icons", icons[i] + ".png")); } catch { }
            b.Click += delegate { ShowPage(index); };
            tips.SetToolTip(b, names[i]);
            nav[i] = b;
            sidebar.Controls.Add(b);
        }
        // The mark at the top sits in a tile like the entries: the same
        // rounded square, only always lit.
        logo = new NavIcon { Active = true, Cursor = Cursors.Default, Tint = false };
        try { logo.Img = Image.FromFile(Assets.File("logo.png")); } catch { }
        sidebar.Controls.Add(logo);

        // At the bottom, set apart: what this machine is.
        aboutIcon = new NavIcon();
        aboutIcon.Click += delegate { ShowAbout(); };
        tips.SetToolTip(aboutIcon, "Informazioni su questa macchina");
        sidebar.Controls.Add(aboutIcon);
    }

    void ShowPage(int index)
    {
        Panel[] pages = { pageHome, pagePerf, pageCool, pageKeys, pageGpu };
        if (index < 0 || index >= pages.Length) return;
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] != null) pages[i].Visible = (i == index);
            nav[i].Active = (i == index);
            nav[i].Invalidate();
        }
        if (pageTitle != null)
            pageTitle.Text = new string[] { "Dashboard", "Prestazioni & Hardware Tuning", "Raffreddamento & Curva Ventole", "Keyboard RGB Studio", "Display, MUX Switch & Batteria" }[index];
        // Entering a page reads its values straight away rather than waiting
        // for the timer: that would be a second of empty boxes.
        if (clock != null) Sample();
        if (index == 1) LoadTuning(false);
        if (index == 2) LoadCurve();
        if (index == 3)
        {
            LoadLibrary();
            if (selKeyboardSlots != null)
            {
                int now = SpectrumKeyboard.Profile();
                if (now >= 1 && now <= SpectrumKeyboard.PROFILE_COUNT)
                {
                    selKeyboardSlots.Selected = now - 1;
                    selKeyboardSlots.Invalidate();
                    DescribeProfile(now);
                }
            }
        }
    }

    // ------------------------------------------------------------ page zero: dashboard

    Panel BuildHome()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = true };

        widgetHero = new HeroTelemetryWidget();
        widgetPower = new PowerModesWidget();
        widgetCooling = new CoolingDustWidget();
        widgetDisplay = new DisplayGpuWidget();
        widgetBattery = new BatteryCareWidget();
        widgetFullSpeed = new FullSpeedWidget();
        widgetRgb = new QuickRgbWidget();

        widgetPower.ProfileSelected += delegate(object s, int prof)
        {
            SetProfile(prof);
        };

        widgetCooling.DustCleanTriggered += delegate { ToggleDustCleaning(); };

        widgetFullSpeed.FullSpeedChanged += delegate(object s, bool on) { SetFanFullSpeed(on); };

        widgetDisplay.RefreshRateChanged += delegate(object s, bool high) { SwitchRefreshRate(high); };
        widgetDisplay.OverdriveChanged += delegate(object s, bool on) { SwitchOverdrive(on); };
        widgetDisplay.GraphicsPageRequested += delegate { ShowPage(4); };

        widgetRgb.BrightnessChanged += delegate(object s, int level)
        {
            if (!SpectrumKeyboard.SetBrightness(level)) Osd("Luminosità tastiera non impostata");
            Sample();
        };

        widgetRgb.SlotChanged += delegate(object s, int sl)
        {
            if (SpectrumKeyboard.SetProfile(sl)) Osd(string.Format("Tastiera: slot {0}", sl));
            else Osd("Slot tastiera non cambiato");
            Sample();
        };

        foreach (Control c in new Control[] { widgetHero, widgetPower, widgetCooling, widgetDisplay, widgetBattery, widgetFullSpeed, widgetRgb })
            p.Controls.Add(c);

        return p;
    }

    // ------------------------------------------------------------ page one: performance

    Panel BuildPerformance()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        labProfile = new Label
        { Text = "PERFORMANCE MODE", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        selProfile = new Segmented { Items = PROFILE_NAMES, Selected = -1 };
        selProfile.Chosen += delegate(object s, int i) { SetProfile(i); };

        labFans = new Label
        { Text = "FANS", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        selFans = new Segmented { Items = new string[] { "Auto", "Max" }, Selected = 0 };
        selFans.Chosen += delegate(object s, int i) { SetFanFullSpeed(i == 1); };
        foreach (Control c in new Control[] { labProfile, selProfile, labFans, selFans }) p.Controls.Add(c);

        // The custom profile's limits. Every range and every choice is read
        // from the firmware's capability table when the page opens; nothing
        // here is a number for a particular chip. Undervolt, PBO and GPU
        // clock offsets are not offered: the undervolt is read and not
        // written by design (docs/hardware-83M0.md), and the rest have no
        // firmware path on this machine.
        cardCpuTuning = new Card { Title = "CPU · LIMITI DEL PROFILO CUSTOM" };
        sliderCpuPpt = new FluentSlider { Caption = "Potenza sostenuta", Unit = "W", Accent = Theme.Purple };
        sliderCpuFpl = new FluentSlider { Caption = "Potenza di picco breve", Unit = "W", Accent = Theme.Purple };
        sliderCpuTemp = new FluentSlider { Caption = "Temperatura massima", Unit = "°C", Accent = Theme.Purple };
        foreach (Control c in new Control[] { sliderCpuPpt, sliderCpuFpl, sliderCpuTemp })
            cardCpuTuning.Controls.Add(c);

        // cTGP and PPAB are short lists, not ranges, so they are choices
        // rather than sliders that would land between two allowed values.
        cardGpuTuning = new Card { Title = "GPU · LIMITI DEL PROFILO CUSTOM" };
        labGpuCtgp = new Label { Text = "Potenza GPU (cTGP)", ForeColor = Theme.RowName, AutoSize = true, BackColor = Color.Transparent };
        selGpuCtgp = new Segmented { TextScale = 0.8f };
        labGpuPpab = new Label { Text = "Boost dinamico (PPAB)", ForeColor = Theme.RowName, AutoSize = true, BackColor = Color.Transparent };
        selGpuPpab = new Segmented { TextScale = 0.8f };
        sliderGpuTemp = new FluentSlider { Caption = "Temperatura massima", Unit = "°C", Accent = Theme.Magenta };
        foreach (Control c in new Control[] { labGpuCtgp, selGpuCtgp, labGpuPpab, selGpuPpab, sliderGpuTemp })
            cardGpuTuning.Controls.Add(c);

        notePerf = new Label { ForeColor = Theme.Faint, AutoSize = false, BackColor = Color.Transparent };

        btnResetPerf = new PillButton { Caption = "Valori di fabbrica" };
        btnResetPerf.Click += delegate { LoadTuning(true); };

        btnApplyPerf = new PillButton { Caption = "Applica al Custom", Primary = true };
        btnApplyPerf.Click += delegate { ApplyTuning(); };

        p.Controls.Add(notePerf);
        p.Controls.Add(cardCpuTuning);
        p.Controls.Add(cardGpuTuning);
        p.Controls.Add(btnResetPerf);
        p.Controls.Add(btnApplyPerf);

        return p;
    }

    // ------------------------------------------------------------ page two: cooling

    Panel BuildCooling()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        cardCurve = new Card { Title = "2D FAN CURVE GRAPH" };
        curve = new FanCurveEditor();
        curve.Edited += delegate { UpdateCurveButtons(); };
        cardCurve.Controls.Add(curve);
        p.Controls.Add(cardCurve);

        // RPM Presets card
        // The names come from PRESETS itself: a separate list here once said
        // "Aggressive" over the Cooler curve and left the real one out.
        cardPresets = new Card { Title = "PRESET CURVA" };
        string[] presetNames = new string[PRESETS.Length];
        for (int i = 0; i < PRESETS.Length; i++) presetNames[i] = PRESETS[i].Name;
        selPresetCool = new Segmented { Items = presetNames, Selected = -1, TextScale = 0.72f };
        selPresetCool.Chosen += delegate(object s, int i)
        {
            if (i >= 0 && i < PRESETS.Length)
            {
                editedCurve = (ushort[])PRESETS[i].Levels.Clone();
                curve.Load(Steps(), ladder, editedCurve, Firmware.CurveCeiling());
                UpdateCurveButtons();
            }
        };
        cardPresets.Controls.Add(selPresetCool);
        p.Controls.Add(cardPresets);

        // Dust Cleaning Card
        cardDust = new Card { Title = "PULIZIA POLVERE VENTOLE" };
        btnDustCleanCool = new PillButton { Caption = "Pulizia ventole (30s)" };
        btnDustCleanCool.Click += delegate { ToggleDustCleaning(); };
        cardDust.Controls.Add(btnDustCleanCool);
        p.Controls.Add(cardDust);

        // Fan Full Speed Card
        cardFull = new Card { Title = "VENTOLE AL MASSIMO" };
        toggleFullSpeedCool = new Toggle { Caption = "Attiva Full Speed", Divider = false };
        toggleFullSpeedCool.Changed += delegate(object s, bool v) { SetFanFullSpeed(v); };
        cardFull.Controls.Add(toggleFullSpeedCool);
        p.Controls.Add(cardFull);

        buttonApply = new PillButton { Caption = "Applica Curva", Primary = true };
        buttonApply.Click += delegate { ApplyCurve(); };
        p.Controls.Add(buttonApply);

        return p;
    }

    // The temperature steps to draw the curve against: whichever sensor the
    // view selector is on.
    ushort[] Steps()
    {
        int i = SensorIndex();
        return (i >= 0 && i < pairs.Length) ? pairs[i].Steps : new ushort[] { 30, 40, 50, 60, 70, 75, 80, 85, 90, 95 };
    }

    // --------------------------------------------------------- page three: keyboard

    Panel BuildKeyboard()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        // 1: Vector Keyboard Map (Matching keyboard-rgb.jpg)
        cardMap = new Card { Title = "KEYBOARD RGB MAP (LEGION SPECTRUM)" };
        visualKeyboard = new VisualKeyboardMap();
        cardMap.Controls.Add(visualKeyboard);
        p.Controls.Add(cardMap);

        // 2: Slots selector (Slot 1 to Slot 6)
        cardSlots = new Card { Title = "PROFILI SALVATI (SLOT 1-6)" };
        string[] slotNames = { "Slot 1", "Slot 2", "Slot 3", "Slot 4", "Slot 5", "Slot 6" };
        selKeyboardSlots = new Segmented { Items = slotNames, Selected = 0 };
        selKeyboardSlots.Chosen += delegate(object s, int i)
        {
            Osd(SpectrumKeyboard.SetProfile(i + 1)
                ? string.Format("Tastiera: slot {0}", i + 1) : "Slot tastiera non cambiato");
            DescribeProfile(i + 1);
            UpdateWriteButton();
        };
        buttonExport = new PillButton { Caption = "Esporta Slot" };
        buttonExport.Click += delegate { ExportLighting(); };
        buttonImport = new PillButton { Caption = "Importa Slot" };
        buttonImport.Click += delegate { ImportLighting(); };
        cardSlots.Controls.Add(selKeyboardSlots);
        cardSlots.Controls.Add(buttonExport);
        cardSlots.Controls.Add(buttonImport);
        p.Controls.Add(cardSlots);

        // 3: Library & Effects
        cardLibrary = new Card { Title = "LIBRERIA EFFETTI & ANIMAZIONI" };
        string[] groups = LightingLibrary.Groups();
        selGroup = new Segmented { Items = groups, Selected = 0, TextScale = 0.82f };
        selGroup.Chosen += delegate { LoadLibrary(); };
        cardLibrary.Controls.Add(selGroup);

        profileList = new ProfileList();
        profileList.Chosen += delegate { UpdateWriteButton(); UpdateEffectPreview(); };
        cardLibrary.Controls.Add(profileList);

        buttonWrite = new PillButton { Caption = "Scrivi nello Slot", Primary = true, Enabled = false };
        buttonWrite.Click += delegate { ApplySelectedLibraryProfile(); };
        cardLibrary.Controls.Add(buttonWrite);
        p.Controls.Add(cardLibrary);

        // 4: Adjustments & Locks
        cardFx = new Card { Title = "ILLUMINAZIONE & BLOCCHI DI SISTEMA" };
        // The firmware's own ten levels, not a percentage that rounds onto
        // them. The speed of an effect belongs to the effect in the library,
        // so there is no separate speed slider that would move nothing.
        sliderKeyBrightness = new FluentSlider
        { Caption = "Luminosità tastiera", Min = 0, Max = SpectrumKeyboard.BRIGHTNESS_MAX, Value = 0, Unit = "" };
        sliderKeyBrightness.ValueChanged += delegate(object s, int v)
        {
            if (!SpectrumKeyboard.SetBrightness(v)) Osd("Luminosità tastiera non impostata");
        };
        toggleWinKey = new Toggle { Caption = "Blocco Tasto Windows", Divider = true };
        toggleWinKey.Changed += delegate(object s, bool v)
        { Firmware.WindowsKeyLocked(v); Osd(v ? "Tasto Windows BLOCCATO" : "Tasto Windows SBLOCCATO"); };
        toggleTouchpad = new Toggle { Caption = "Blocco Touchpad", Divider = false };
        toggleTouchpad.Changed += delegate(object s, bool v)
        { Firmware.TouchpadLocked(v); Osd(v ? "Touchpad BLOCCATO" : "Touchpad SBLOCCATO"); };

        cardFx.Controls.Add(sliderKeyBrightness);
        cardFx.Controls.Add(toggleWinKey);
        cardFx.Controls.Add(toggleTouchpad);
        p.Controls.Add(cardFx);

        return p;
    }

    // ---------------------------------------------------------- page four: display & battery

    Panel BuildGraphics()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        // Graphics MUX Card
        cardMode = new Card { Title = "MODALITÀ GRAFICA (SWITCH MUX)" };
        selGraphics = new Segmented
        { Items = new string[] { "Ibrida (Optimus)", "Solo iGPU", "Auto" }, Selected = -1 };
        selGraphics.Chosen += delegate(object s, int i) { ChangeGraphicsMode(i); };
        noteGraphics = new Label
        {
            ForeColor = Theme.Amber, AutoSize = false,
            Text = "↻ È necessario un riavvio del PC dopo aver cambiato la modalità grafica."
        };
        cardMode.Controls.Add(selGraphics); cardMode.Controls.Add(noteGraphics);
        p.Controls.Add(cardMode);

        // Display Settings Card. The rates are the ones Windows lists for the
        // panel, read once here; the switch goes between the lowest and the
        // highest of them.
        refreshRates = DisplaySettings.SupportedRefreshRates();
        cardDisplaySet = new Card { Title = "SCHERMO" };
        toggleRefreshRate = new Toggle { Caption = RefreshCaption() };
        toggleRefreshRate.ReadOnly = DisplaySettings.Choice(refreshRates, true) == 0;
        toggleRefreshRate.Changed += delegate(object s, bool on) { SwitchRefreshRate(on); };
        toggleOverdrive = new Toggle { Caption = "Overdrive del pannello", Divider = false };
        toggleOverdrive.Changed += delegate(object s, bool on) { SwitchOverdrive(on); };
        cardDisplaySet.Controls.Add(toggleRefreshRate);
        cardDisplaySet.Controls.Add(toggleOverdrive);
        p.Controls.Add(cardDisplaySet);

        // Battery Card: what the machine reports, and why it stops there.
        cardBatterySet = new Card { Title = "BATTERIA" };
        rowBatteryCharge = new DataRow { Caption = "Carica" };
        rowBatteryPower = new DataRow { Caption = "Alimentazione", Divider = false };
        noteBattery = new Label
        {
            ForeColor = Theme.Faint, AutoSize = false, BackColor = Color.Transparent,
            Text = "Modalità conservazione e ricarica rapida non sono ancora supportate: "
                 + "su questa macchina il comando del firmware non è stato verificato."
        };
        cardBatterySet.Controls.Add(rowBatteryCharge);
        cardBatterySet.Controls.Add(rowBatteryPower);
        cardBatterySet.Controls.Add(noteBattery);
        p.Controls.Add(cardBatterySet);

        // Discrete GPU Telemetry Card
        cardDiscrete = new Card { Title = "NVIDIA GEFORCE RTX 5060 LAPTOP GPU" };
        rowGpuTemp  = new DataRow { Caption = "Temperature" };
        rowGpuLoad  = new DataRow { Caption = "Load" };
        rowGpuClock = new DataRow { Caption = "Core clock", Divider = false };
        cardDiscrete.Controls.Add(rowGpuTemp);
        cardDiscrete.Controls.Add(rowGpuLoad);
        cardDiscrete.Controls.Add(rowGpuClock);
        p.Controls.Add(cardDiscrete);

        return p;
    }

    // ------------------------------------------------------------- layout

    // Laying out must not lay out again while it is still going.
    //
    // Arrange changes the sidebar's width, and the sidebar is docked, so that
    // change resizes the content panel, and the content panel's Resize calls
    // Arrange. Dragging the window edge fed that loop continuously: each pass
    // read a size the previous pass had just invalidated, and the layout was
    // computed against numbers that were already stale - which is how the
    // sidebar ended up clipped halfway through a drag.
    //
    // Two fixes, and both are needed. This guard stops the recursion, and the
    // content width below is computed rather than read, so a pass never
    // depends on whether the docking has caught up yet.
    bool arranging, arrangeAgain;

    void Arrange()
    {
        // A pass asked for while one is running is REMEMBERED, not dropped.
        // Dropping it was the first attempt and it was worse than the loop it
        // replaced: the window resized, the nested request was thrown away,
        // and the layout stayed at the size before last - everything drawn
        // too large for the window it was in.
        if (arranging) { arrangeAgain = true; return; }

        arranging = true;
        try
        {
            // Bounded, because a layout that will not settle in four passes
            // is a layout with a bug in it and spinning would only hide it.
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
        // Two distinct factors: positions are in physical pixels and scale
        // with s, but fonts are in pixels here too - see Px - so one number
        // governs. The real DPI is asked of the window: WinForms' DeviceDpi
        // reports 96 even when drawing at 192.
        float dpi = 1f;
        try { if (IsHandleCreated) dpi = Math.Max(1f, GetDpiForWindow(Handle) / 96f); } catch { }
        // The canvas does not sit at a fixed size in the middle of nothing: it
        // grows to fill the window keeping the sketch's proportions.
        // NO floor tied to the DPI: with one, a small window kept a canvas
        // larger than itself and the content ran off the edges - clipped,
        // exactly what must not happen. Legibility is guaranteed by the
        // minimum size below, not by a scale that ignores the room available.
        float s = Math.Min(ClientSize.Width / REF_W, ClientSize.Height / REF_H);
        if (s < 0.5f) s = 0.5f;

        // 0.8 of the canvas, not 0.58: at 0.58 the smallest captions came out
        // near five pixels tall and labels ran into their own switches.
        Size smallest = new Size((int)(REF_W * dpi * 0.8f), (int)(REF_H * dpi * 0.8f));
        if (MinimumSize != smallest) MinimumSize = smallest;
        float sf = s;
        Func<float, int> S = delegate(float v) { return (int)Math.Round(v * s); };

        ArrangeSidebar(S, sf);

        // Worked out, not asked for. content.ClientSize is whatever the last
        // docking pass left behind, and inside this method the sidebar's
        // width has just changed - so reading it here is reading the past.
        int W = Math.Max(1, ClientSize.Width - sidebar.Width);
        int H = Math.Max(1, ClientSize.Height);
        content.SetBounds(sidebar.Width, 0, W, H);
        int dx = Math.Max(0, (W - S(REF_W - 64)) / 2);
        int dy = Math.Max(0, (H - S(REF_H)) / 2);
        Func<float, int> X = delegate(float v) { return dx + S(v - 64); };
        Func<float, int> Y = delegate(float v) { return dy + S(v); };

        foreach (Panel p in new Panel[] { pageHome, pagePerf, pageCool, pageKeys, pageGpu })
            if (p != null) p.SetBounds(0, 0, W, H);

        pageTitle.Font = Px.B(21f * sf);
        pageTitle.Location = new Point(X(92), Y(28));
        pill.Zoom = sf;
        pill.SetBounds(X(806), Y(24), S(166), S(30));

        ArrangeHome(S, X, Y, sf);
        ArrangePerformance(S, X, Y, sf);
        ArrangeCooling(S, X, Y, sf);
        ArrangeKeyboard(S, X, Y, sf);
        ArrangeGraphics(S, X, Y, sf);
    }

    void ArrangeHome(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (pageHome == null || widgetHero == null) return;

        int totalW = S(880);
        int gap = S(14);
        int startX = X(92);

        // Row 1: Telemetry (wide 2-col) + Power Modes (1-col)
        int r1H = S(148);
        int heroW = S(500);
        int powerW = totalW - heroW - gap;
        int r1Y = Y(72);

        widgetHero.SetBounds(startX, r1Y, heroW, r1H);
        widgetHero.Zoom = sf;

        widgetPower.SetBounds(startX + heroW + gap, r1Y, powerW, r1H);
        widgetPower.Zoom = sf;

        // Row 2: 3 Columns -> Cooling (1 col) + Display (1 col) + Battery (1 col)
        int r2H = S(154);
        int col3W = (totalW - 2 * gap) / 3;
        int r2Y = r1Y + r1H + gap;

        widgetCooling.SetBounds(startX, r2Y, col3W, r2H);
        widgetCooling.Zoom = sf;

        widgetDisplay.SetBounds(startX + col3W + gap, r2Y, col3W, r2H);
        widgetDisplay.Zoom = sf;

        widgetBattery.SetBounds(startX + 2 * (col3W + gap), r2Y, totalW - 2 * (col3W + gap), r2H);
        widgetBattery.Zoom = sf;

        // Row 3: Full Speed (1 col) + Quick RGB strip (2 cols)
        int r3H = S(126);
        int r3Y = r2Y + r2H + gap;

        widgetFullSpeed.SetBounds(startX, r3Y, col3W, r3H);
        widgetFullSpeed.Zoom = sf;

        widgetRgb.SetBounds(startX + col3W + gap, r3Y, totalW - col3W - gap, r3H);
        widgetRgb.Zoom = sf;
    }

    void ArrangeSidebar(Func<float, int> S, float sf)
    {
        int w = S(64);
        sidebar.SetBounds(0, 0, w, ClientSize.Height);
        int tile = S(32);
        logo.SetBounds(S(16), S(18), tile, tile);
        logo.Zoom = sf;
        for (int i = 0; i < nav.Length; i++)
        {
            nav[i].SetBounds(S(16), S(88) + i * S(48), tile, tile);
            nav[i].Zoom = sf;
        }
        aboutIcon.SetBounds(S(16), Math.Max(S(120), sidebar.Height - S(56)), tile, tile);
        aboutIcon.Zoom = sf;
    }

    void ArrangePerformance(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (pagePerf == null || cardCpuTuning == null) return;

        labProfile.Font = labFans.Font = Px.R(11f * sf);
        labProfile.Location = new Point(X(92), Y(70));
        selProfile.SetBounds(X(92), Y(92), S(660), S(42));
        selProfile.Radius = S(21); selProfile.Zoom = sf;

        labFans.Location = new Point(X(772), Y(70));
        selFans.SetBounds(X(772), Y(92), S(200), S(42));
        selFans.Radius = S(21); selFans.Zoom = sf;

        int totalW = S(880);
        int gap = S(16);
        int halfW = (totalW - gap) / 2;
        int startX = X(92);
        int startY = Y(150);
        int cardH = S(290);

        cardCpuTuning.SetBounds(startX, startY, halfW, cardH);
        cardCpuTuning.Zoom = sf;
        cardGpuTuning.SetBounds(startX + halfW + gap, startY, halfW, cardH);
        cardGpuTuning.Zoom = sf;

        FluentSlider[] cpuSliders = { sliderCpuPpt, sliderCpuFpl, sliderCpuTemp };
        int sH = S(54), sGap = S(22), sTop = S(56);
        int innerW = halfW - S(36);
        for (int i = 0; i < cpuSliders.Length; i++)
        {
            cpuSliders[i].SetBounds(S(18), sTop + i * (sH + sGap), innerW, sH);
            cpuSliders[i].Zoom = sf;
        }

        // Two lists and a slider, on the same rows as the CPU card.
        labGpuCtgp.Font = labGpuPpab.Font = Px.R(13f * sf);
        labGpuCtgp.Location = new Point(S(24), sTop);
        selGpuCtgp.SetBounds(S(18), sTop + S(24), innerW, S(32));
        selGpuCtgp.Radius = S(16); selGpuCtgp.Zoom = sf;
        labGpuPpab.Location = new Point(S(24), sTop + sH + sGap);
        selGpuPpab.SetBounds(S(18), sTop + sH + sGap + S(24), innerW, S(32));
        selGpuPpab.Radius = S(16); selGpuPpab.Zoom = sf;
        sliderGpuTemp.SetBounds(S(18), sTop + 2 * (sH + sGap), innerW, sH);
        sliderGpuTemp.Zoom = sf;

        notePerf.Font = Px.R(11f * sf);
        int btnW = S(180), btnH = S(40);
        int btnY = startY + cardH + S(16);
        btnResetPerf.SetBounds(startX, btnY, btnW, btnH);
        btnResetPerf.Zoom = sf;
        notePerf.SetBounds(startX + btnW + S(16), btnY, totalW - 2 * btnW - S(32), btnH);
        btnApplyPerf.SetBounds(startX + totalW - btnW, btnY, btnW, btnH);
        btnApplyPerf.Zoom = sf;
    }

    void ArrangeCooling(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (pageCool == null || cardCurve == null) return;

        int totalW = S(880);
        int startX = X(92);

        int curveH = S(330);
        cardCurve.SetBounds(startX, Y(70), totalW, curveH);
        cardCurve.Zoom = sf;
        curve.SetBounds(S(18), S(40), totalW - S(36), curveH - S(52));
        curve.Zoom = sf;

        int gap = S(14);
        int card3W = (totalW - 2 * gap) / 3;
        int rowY = Y(70) + curveH + S(14);
        int cardH = S(126);

        cardPresets.SetBounds(startX, rowY, card3W, cardH);
        cardPresets.Zoom = sf;
        selPresetCool.SetBounds(S(14), S(48), card3W - S(28), S(38));
        selPresetCool.Radius = S(19); selPresetCool.Zoom = sf;

        cardDust.SetBounds(startX + card3W + gap, rowY, card3W, cardH);
        cardDust.Zoom = sf;
        btnDustCleanCool.SetBounds(S(14), S(48), card3W - S(28), S(38));
        btnDustCleanCool.Zoom = sf;

        cardFull.SetBounds(startX + 2 * (card3W + gap), rowY, totalW - 2 * (card3W + gap), cardH);
        cardFull.Zoom = sf;
        toggleFullSpeedCool.SetBounds(S(14), S(48), totalW - 2 * (card3W + gap) - S(28), S(38));
        toggleFullSpeedCool.Zoom = sf;

        int btnW = S(180), btnH = S(38);
        buttonApply.SetBounds(startX + totalW - btnW, rowY + cardH + S(14), btnW, btnH);
        buttonApply.Zoom = sf;
    }

    void ArrangeKeyboard(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (pageKeys == null || cardMap == null) return;

        int totalW = S(880);
        int startX = X(92);

        int mapH = S(224);
        cardMap.SetBounds(startX, Y(70), totalW, mapH);
        cardMap.Zoom = sf;
        visualKeyboard.SetBounds(S(16), S(34), totalW - S(32), mapH - S(44));
        visualKeyboard.Zoom = sf;

        int slotH = S(54);
        int slotY = Y(70) + mapH + S(8);
        cardSlots.SetBounds(startX, slotY, totalW, slotH);
        cardSlots.Zoom = sf;
        selKeyboardSlots.SetBounds(S(16), S(11), S(580), S(32));
        selKeyboardSlots.Radius = S(16); selKeyboardSlots.Zoom = sf;
        buttonExport.SetBounds(S(608), S(11), S(122), S(32));
        buttonExport.Zoom = sf;
        buttonImport.SetBounds(S(742), S(11), S(122), S(32));
        buttonImport.Zoom = sf;

        int gap = S(14);
        int libW = S(470);
        int fxW = totalW - libW - gap;
        int botY = slotY + slotH + S(8);
        int botH = S(244);

        cardLibrary.SetBounds(startX, botY, libW, botH);
        cardLibrary.Zoom = sf;
        selGroup.SetBounds(S(16), S(32), libW - S(32), S(32));
        selGroup.Radius = S(16); selGroup.Zoom = sf;
        profileList.SetBounds(S(16), S(72), S(260), S(138));
        profileList.Zoom = sf;
        buttonWrite.SetBounds(S(286), S(114), S(170), S(42));
        buttonWrite.Zoom = sf;

        cardFx.SetBounds(startX + libW + gap, botY, fxW, botH);
        cardFx.Zoom = sf;
        sliderKeyBrightness.SetBounds(S(16), S(32), fxW - S(32), S(44));
        sliderKeyBrightness.Zoom = sf;
        toggleWinKey.SetBounds(S(16), S(100), fxW - S(32), S(34));
        toggleWinKey.Zoom = sf;
        toggleTouchpad.SetBounds(S(16), S(148), fxW - S(32), S(34));
        toggleTouchpad.Zoom = sf;
    }

    void ArrangeGraphics(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (pageGpu == null || cardMode == null) return;

        int totalW = S(880);
        int gap = S(16);
        int halfW = (totalW - gap) / 2;
        int startX = X(92);
        int startY = Y(70);
        int cardH = S(240);

        cardMode.SetBounds(startX, startY, halfW, cardH);
        cardMode.Zoom = sf;
        selGraphics.SetBounds(S(20), S(54), halfW - S(40), S(44));
        selGraphics.Radius = S(22); selGraphics.Zoom = sf;
        noteGraphics.Font = Px.R(11f * sf);
        noteGraphics.SetBounds(S(20), S(120), halfW - S(40), S(60));

        cardDisplaySet.SetBounds(startX + halfW + gap, startY, halfW, cardH);
        cardDisplaySet.Zoom = sf;
        toggleRefreshRate.SetBounds(S(20), S(54), halfW - S(40), S(44));
        toggleRefreshRate.Zoom = sf;
        toggleOverdrive.SetBounds(S(20), S(110), halfW - S(40), S(44));
        toggleOverdrive.Zoom = sf;

        int r2Y = startY + cardH + gap;
        cardBatterySet.SetBounds(startX, r2Y, halfW, cardH);
        cardBatterySet.Zoom = sf;
        rowBatteryCharge.SetBounds(S(20), S(54), halfW - S(40), S(44));
        rowBatteryCharge.Zoom = sf;
        rowBatteryPower.SetBounds(S(20), S(102), halfW - S(40), S(44));
        rowBatteryPower.Zoom = sf;
        noteBattery.Font = Px.R(11f * sf);
        noteBattery.SetBounds(S(20), S(156), halfW - S(40), S(60));

        cardDiscrete.SetBounds(startX + halfW + gap, r2Y, halfW, cardH);
        cardDiscrete.Zoom = sf;
        rowGpuTemp.SetBounds(S(20), S(54), halfW - S(40), S(44));
        rowGpuTemp.Zoom = sf;
        rowGpuLoad.SetBounds(S(20), S(102), halfW - S(40), S(44));
        rowGpuLoad.Zoom = sf;
        rowGpuClock.SetBounds(S(20), S(150), halfW - S(40), S(44));
        rowGpuClock.Zoom = sf;
    }

    // ------------------------------------------------------------- library

    LightingProfile[] shown = new LightingProfile[0];

    void LoadLibrary()
    {
        if (profileList == null) return;
        string[] groups = LightingLibrary.Groups();
        int g = selGroup.Selected;
        if (g < 0 || g >= groups.Length) g = 0;

        shown = LightingLibrary.InGroup(groups[g]);
        string[] names = new string[shown.Length];
        string[] details = new string[shown.Length];
        int[][] swatches = new int[shown.Length][];
        for (int i = 0; i < shown.Length; i++)
        {
            names[i] = shown[i].Name;
            details[i] = shown[i].Summary();
            swatches[i] = shown[i].Colours;
        }
        profileList.Load(names, details, swatches);
        UpdateWriteButton();
        UpdateEffectPreview();
    }

    void UpdateEffectPreview()
    {
        if (profileList == null) return;
        if (visualKeyboard != null)
        {
            int chosen = profileList.Selected;
            if (chosen >= 0 && chosen < shown.Length)
            {
                LightingProfile lp = shown[chosen];
                visualKeyboard.Show(lp.ColourMode == SpectrumKeyboard.COLOUR_RANDOM
                                    || lp.Effect == SpectrumKeyboard.EFFECT_RAINBOW_WAVE
                                    || lp.Effect == SpectrumKeyboard.EFFECT_SCREW_RAINBOW,
                                    lp.Effect == SpectrumKeyboard.EFFECT_OFF, lp.Colours);
            }
        }
        if (effectPreview == null) return;
        int index = profileList.Selected;
        if (index >= 0 && index < shown.Length)
        {
            LightingProfile profile = shown[index];
            string arrow = profile.Speed <= 0 ? ""
                         : profile.Direction == SpectrumKeyboard.DIR_RIGHT_TO_LEFT ? "←"
                         : profile.Direction == SpectrumKeyboard.DIR_BOTTOM_TO_TOP ? "↑"
                         : profile.Direction == SpectrumKeyboard.DIR_TOP_TO_BOTTOM ? "↓" : "→";
            bool spectrum = profile.ColourMode == SpectrumKeyboard.COLOUR_RANDOM
                         || profile.Effect == SpectrumKeyboard.EFFECT_RAINBOW_WAVE
                         || profile.Effect == SpectrumKeyboard.EFFECT_SCREW_RAINBOW;
            effectPreview.Update(profile.Name, profile.Summary(), arrow, spectrum,
                                 profile.Effect == SpectrumKeyboard.EFFECT_OFF, profile.Colours);
        }
        else effectPreview.Update(null, null, "", false, false, null);
    }

    void UpdateWriteButton()
    {
        if (buttonWrite == null || profileList == null) return;
        int slot = selKeyboardSlots == null ? 1 : selKeyboardSlots.Selected + 1;
        if (slot < 1 || slot > SpectrumKeyboard.PROFILE_COUNT) slot = 1;
        bool chosen = profileList.Selected >= 0 && profileList.Selected < shown.Length;
        buttonWrite.Enabled = chosen;
        buttonWrite.Caption = chosen ? "Write to slot " + slot : "Choose an effect";
        buttonWrite.Invalidate();
    }

    void ApplySelectedLibraryProfile()
    {
        if (profileList == null) return;
        ApplyLibraryProfile(profileList.Selected);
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

            int written = 0;
            for (int i = 0; i < profiles.Length && i < SpectrumKeyboard.PROFILE_COUNT; i++)
                if (LightingLibrary.Apply(profiles[i], i + 1)) written++;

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
    void Osd(string text)
    {
        try
        {
            if (toast == null) toast = new Toast();
            toast.Say(text);
        }
        catch { }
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
        public bool WantKeyboard, WantGraphics, WantCooling;
        public bool Overdrive, OverdriveSupported, DustCleaning;
        public bool[] ProfileSupported;
        public int RefreshRate, DustCleanRemaining;
    }

    bool sampling;

    void Sample()
    {
        if (sampling) return;
        sampling = true;

        // What is needed is decided by the drawing thread, before it starts:
        // reading Visible from another thread is not done.
        bool home = pageHome != null && pageHome.Visible;
        bool keyboard = (pageKeys != null && pageKeys.Visible) || home;
        bool graphics = (pageGpu != null && pageGpu.Visible) || home;
        bool cooling = (pageCool != null && pageCool.Visible) || home;

        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            Readings d = new Readings
            { WantKeyboard = keyboard, WantGraphics = graphics, WantCooling = cooling };
            try
            {
                d.Temperatures = Firmware.Temperatures();
                d.Fans = Firmware.FanSpeeds();
                d.FanFullSpeed = Firmware.FanFullSpeed();
                d.WireProfile = Firmware.WireProfile();
                d.CpuBudget = Firmware.CpuPowerBudget();
                d.GpuBudget = Firmware.GpuPowerBudget();
                d.Gpu = Nvml.Read();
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

                if (keyboard)
                {
                    d.BacklightLevel = Firmware.BacklightLevel();
                    d.SpectrumProfile = SpectrumKeyboard.Profile();
                    d.SpectrumBrightness = SpectrumKeyboard.Brightness();
                    d.WinKeyLocked = Firmware.WindowsKeyLocked();
                    d.TouchpadLocked = Firmware.TouchpadLocked();
                }
                if (graphics)
                {
                    d.GraphicsMode = Firmware.GraphicsMode();
                    d.RefreshRate = DisplaySettings.CurrentRefreshRate();
                    int od = Firmware.FeatureValue(Firmware.ID_OVERDRIVE);
                    d.OverdriveSupported = od >= 0;
                    d.Overdrive = od > 0;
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
            if (metricCpu != null) metricCpu.Update((int)Math.Round(cpuLoad) + "%", cpuDetail, cpuLoad / 100.0);
            if (metricGpu != null) metricGpu.Update((int)Math.Round(gpuLoad) + "%", gpuDetail, gpuLoad / 100.0);

            // The total is the RAM INSTALLED, not what the system can see:
            // a round 32 GB instead of 31.3, because the hardware keeps the
            // rest and watching it vanish from the total looks like a bug.
            double ramTotal = d.RamInstalled > 0 ? d.RamInstalled : d.Ram[1];
            double ramUsed = dampRam.Next(d.Ram[0] / 1073741824.0);
            if (rowMemory != null) rowMemory.Update(string.Format("{0:N1} / {1:N0} GB", ramUsed,
                                           ramTotal / 1073741824.0), Theme.Text);
            if (rowStorage != null) rowStorage.Update(string.Format("{0:N0} / {1:N0} GB",
                                            d.Disk[0] / 1073741824.0,
                                            d.Disk[1] / 1073741824.0), Theme.Text);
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

            if (metricFans != null)
            {
                if (fans == null)
                    metricFans.Update("--", "no reading", 0);
                else if (cpuFanShown == 0 && gpuFan == 0)
                    metricFans.Update("0 RPM", "Fans Off  ·  < 36°C", 0);
                else
                    metricFans.Update(cpuFanShown + " / " + gpuFan,
                                      "CPU / GPU  ·  rpm",
                                      Math.Min(1, Math.Max(cpuFanShown, gpuFan) / 4600.0));
            }

            string batteryValue = d.Battery[0] >= 0 ? string.Format("{0:N0}%", d.Battery[0]) : "--";
            if (metricBattery != null)
            {
                metricBattery.Update(batteryValue,
                    d.Battery[1] == 1 ? "plugged in" : "on battery",
                    d.Battery[0] >= 0 ? d.Battery[0] / 100.0 : 0);
            }

            quickCpu = (cpuTemp > 0 ? (int)Math.Round(cpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(cpuLoad) + "%";
            quickGpu = (gpuTemp > 0 ? (int)Math.Round(gpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(gpuLoad) + "%";
            quickFans = (fans == null) ? "--" : (cpuFanShown == 0 && gpuFan == 0) ? "0 RPM" : fanText;
            quickBattery = batteryValue
                         + (d.Battery[0] >= 0 ? (d.Battery[1] == 1 ? "  ·  AC" : "  ·  battery") : "");

            if (rowCpuWatts != null) rowCpuWatts.Update(d.CpuBudget != null && d.CpuBudget[0] > 0 ? d.CpuBudget[0] + " W" : "--",
                               Theme.Text);
            if (rowCtgp != null) rowCtgp.Update(d.GpuBudget != null && d.GpuBudget[0] > 0 ? d.GpuBudget[0] + " W" : "--",
                           d.GpuBudget != null && d.GpuBudget[0] > 0 ? Theme.Green : Theme.Faint);
            if (rowPpab != null) rowPpab.Update(d.GpuBudget != null && d.GpuBudget[1] > 0
                           ? "+" + d.GpuBudget[1] + " W" : "off",
                           d.GpuBudget != null && d.GpuBudget[1] > 0 ? Theme.Green : Theme.Faint);

            Watchdog(cpuTemp, d.WireProfile);

            int profile = ProfileFromWire(d.WireProfile);
            string profileName = profile >= 0 ? PROFILE_NAMES[profile] : "Unknown";
            rpmLine = (fans == null) ? "" : (cpuFanShown == 0 && gpuFan == 0) ? "0 RPM" : Math.Max(cpuFanShown, gpuFan) + " rpm";
            statusLine = profileName + (rpmLine.Length > 0 ? " · " + rpmLine : "");
            // In the quick panel the three buttons already say the profile:
            // the pill there carries the rpm alone, or the text wraps.
            pill.Update(statusLine);
            if (tray != null) tray.Text = "Ananke · " + statusLine;
            if (quickPanel != null)
                quickPanel.Refresh(profile, rpmLine, quickCpu, quickGpu, quickFans, quickBattery);

            if (profile >= 0 && selProfile.Selected != profile)
            { selProfile.Selected = profile; selProfile.Invalidate(); }
            int fanChoice = d.FanFullSpeed ? 1 : 0;
            if (selFans.Selected != fanChoice) { selFans.Selected = fanChoice; selFans.Invalidate(); }

            if (widgetHero != null)
            {
                int cpuW = d.CpuBudget != null ? d.CpuBudget[0] : 0;
                int gpuW = d.GpuBudget != null ? d.GpuBudget[0] : 0;
                widgetHero.UpdateData(cpuTemp, cpuMhz, cpuW, gpuTemp, gpuMhz, gpuW);
            }

            if (widgetPower != null)
            {
                if (d.ProfileSupported != null) widgetPower.Supported = d.ProfileSupported;
                widgetPower.SetProfile(profile);
            }

            if (widgetCooling != null)
                widgetCooling.UpdateData(fans != null ? cpuFanShown : -1, fans != null ? gpuFan : -1,
                                         d.DustCleaning, d.DustCleanRemaining);

            if (widgetFullSpeed != null) widgetFullSpeed.UpdateState(d.FanFullSpeed);

            if (btnDustCleanCool != null)
            {
                btnDustCleanCool.Caption = d.DustCleaning
                    ? string.Format("Pulizia in corso... {0}s (ferma)", d.DustCleanRemaining)
                    : "Pulizia ventole (30s)";
                btnDustCleanCool.Invalidate();
            }

            if (toggleFullSpeedCool != null) toggleFullSpeedCool.Set(d.FanFullSpeed);

            int highRate = DisplaySettings.Choice(refreshRates, true);
            if (widgetDisplay != null && d.WantGraphics)
                widgetDisplay.UpdateData(d.GraphicsMode, d.RefreshRate, highRate > 0,
                                         highRate > 0 && d.RefreshRate >= highRate,
                                         d.OverdriveSupported, d.Overdrive);

            bool onMains = d.Battery[1] == 1;
            if (widgetBattery != null) widgetBattery.UpdateData(d.Battery[0], onMains);
            if (rowBatteryCharge != null)
                rowBatteryCharge.Update(d.Battery[0] >= 0 ? string.Format("{0:N0}%", d.Battery[0]) : "--", Theme.Text);
            if (rowBatteryPower != null)
                rowBatteryPower.Update(d.Battery[0] < 0 ? "--" : onMains ? "Alimentatore" : "Batteria", Theme.Text);

            if (widgetRgb != null && d.WantKeyboard)
                widgetRgb.UpdateData(d.SpectrumProfile, d.SpectrumBrightness);
            if (sliderKeyBrightness != null && d.WantKeyboard)
            {
                sliderKeyBrightness.Enabled = d.SpectrumBrightness >= 0;
                if (d.SpectrumBrightness >= 0 && !sliderKeyBrightness.Dragging)
                    sliderKeyBrightness.SetValue(d.SpectrumBrightness);
            }

            if (d.WantCooling)
            {
                UpdateCurveButtons();
            }

            if (d.WantKeyboard)
            {
                if (toggleWinKey != null) toggleWinKey.Set(d.WinKeyLocked);
                if (toggleTouchpad != null) toggleTouchpad.Set(d.TouchpadLocked);

                // Pressing Fn+Space moves the keyboard, not this program, so
                // the selector follows what the device says rather than what
                // was last clicked.
                if (selKeyboardSlots != null && d.SpectrumProfile >= 1
                    && d.SpectrumProfile <= SpectrumKeyboard.PROFILE_COUNT
                    && selKeyboardSlots.Selected != d.SpectrumProfile - 1)
                {
                    selKeyboardSlots.Selected = d.SpectrumProfile - 1;
                    selKeyboardSlots.Invalidate();
                    DescribeProfile(d.SpectrumProfile);
                    UpdateWriteButton();
                }
            }

            if (d.WantGraphics)
            {
                int m = d.GraphicsMode;
                if (m >= 0 && selGraphics != null && selGraphics.Selected != m) { selGraphics.Selected = m; selGraphics.Invalidate(); }

                if (rowGpuTemp != null)
                {
                    rowGpuTemp.Update(gpu != null ? (int)Math.Round(gpu[0]) + "°C" : "--",
                                      TemperatureColour(gpu != null ? gpu[0] : 0));
                }
                if (rowGpuLoad != null)
                {
                    rowGpuLoad.Update(gpu != null ? (int)Math.Round(gpu[1]) + "%" : "--", Theme.Text);
                }
                if (rowGpuClock != null)
                {
                    rowGpuClock.Update(gpu != null && gpu[2] > 0 ? Ghz(gpu[2]) : "--",
                                       Theme.Text);
                }
                if (toggleRefreshRate != null && d.RefreshRate > 0)
                    toggleRefreshRate.Set(highRate > 0 && d.RefreshRate >= highRate);
                if (toggleOverdrive != null)
                {
                    toggleOverdrive.ReadOnly = !d.OverdriveSupported;
                    toggleOverdrive.Set(d.Overdrive);
                }
            }
        }
        catch (Exception e) { Program.Record(e); }
        finally { sampling = false; }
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
        if (safetyClock != null) safetyClock.Stop();
        if (clock != null) clock.Start();
        Sample();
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
            Osd("Ventole: curva automatica");
            Sample();
            return;
        }

        if (Firmware.WireProfile() != Firmware.WIRE_CUSTOM)
        {
            DialogResult r = MessageBox.Show(
                "Full speed is a setting of the Custom profile. From any other profile the "
                + "firmware accepts the flag and ignores it.\n\nSwitch to Custom and turn it on?",
                "Project Ananke", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
            if (r != DialogResult.OK)
            {
                selFans.Selected = 0;
                selFans.Invalidate();
                return;
            }
            Firmware.SetProfile(Firmware.UI_CUSTOM);
            System.Threading.Thread.Sleep(800);
        }

        Firmware.FanFullSpeed(true);
        Osd(Firmware.FanFullSpeed() ? "Ventole al massimo" : "Full Speed non accettato dal firmware");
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
            Osd("Pulizia ventole interrotta");
            Sample();
            return;
        }

        int wireBefore = Firmware.WireProfile();
        if (wireBefore < 0) { Osd("Firmware non raggiungibile: serve l'avvio come amministratore"); return; }
        bool fullBefore = Firmware.FanFullSpeed();

        if (wireBefore != Firmware.WIRE_CUSTOM)
        {
            if (Firmware.NeedsMains(Firmware.UI_CUSTOM) && !Firmware.OnMains())
            {
                MessageBox.Show("La pulizia usa il profilo Custom, che il firmware rifiuta a batteria. "
                                + "Collega l'alimentatore e riprova.", "Project Ananke",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult r = MessageBox.Show(
                "La pulizia porta le ventole al massimo per 30 secondi, e il firmware lo fa solo "
                + "nel profilo Custom.\n\nPassare a Custom per la pulizia? Alla fine torna il profilo attuale.",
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
        Osd("Pulizia ventole: 30 secondi");
        Sample();
    }

    string RefreshCaption()
    {
        int hi = DisplaySettings.Choice(refreshRates, true);
        int lo = DisplaySettings.Choice(refreshRates, false);
        return hi > 0 ? string.Format("Frequenza alta ({0} Hz, altrimenti {1} Hz)", hi, lo)
                      : "Frequenza schermo (una sola disponibile)";
    }

    void SwitchRefreshRate(bool high)
    {
        int hz = DisplaySettings.Choice(refreshRates, high);
        if (hz <= 0) { Osd("Lo schermo ha una sola frequenza"); return; }
        Osd(DisplaySettings.SetRefreshRate(hz)
            ? string.Format("Schermo a {0} Hz", hz) : "Cambio frequenza non riuscito");
        Sample();
    }

    void SwitchOverdrive(bool on)
    {
        if (!Firmware.SupportsOverdrive()) { Osd("Overdrive non disponibile"); Sample(); return; }
        Osd(Firmware.SetOverdrive(on)
            ? (on ? "Overdrive attivo" : "Overdrive spento")
            : "Overdrive: il firmware non ha accettato il cambio");
        Sample();
    }

    // ------------------------------------------------ custom profile limits

    // One slider per range the firmware lists for the custom profile. When
    // it lists none - the program is not elevated, or another model - the
    // slider is switched off rather than left on a made-up range.
    static bool Configure(FluentSlider slider, Capabilities.Limit l, int value)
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

    static int[] Configure(Segmented list, Capabilities.Limit l, int value)
    {
        int[] choices = l.Choices != null && l.Choices.Length > 1 ? l.Choices : new int[0];
        string[] items = new string[choices.Length];
        for (int i = 0; i < choices.Length; i++) items[i] = choices[i] + " W";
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
        notePerf.Text = usable > 0
            ? (factoryDefaults ? "Valori di fabbrica caricati: premi Applica per scriverli."
                               : "Valori letti dal profilo Custom. Valgono solo in Custom.")
            : "Il firmware non elenca limiti modificabili (serve l'avvio come amministratore).";
    }

    void ApplyTuning()
    {
        if (Firmware.WireProfile() != Firmware.WIRE_CUSTOM)
        {
            if (Firmware.NeedsMains(Firmware.UI_CUSTOM) && !Firmware.OnMains())
            {
                MessageBox.Show("Questi limiti sono del profilo Custom, che il firmware rifiuta a batteria.",
                                "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            DialogResult r = MessageBox.Show(
                "Questi limiti valgono solo nel profilo Custom.\n\nPassare a Custom e applicarli?",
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
        notePerf.Text = refused == 0
            ? string.Format("{0} limiti inviati al firmware. Non sono rileggibili: verifica sotto carico.", sent)
            : string.Format("{0} inviati, {1} rifiutati dal firmware.", sent, refused);
        Osd(refused == 0 ? "Limiti Custom inviati" : "Alcuni limiti rifiutati");
        Sample();
    }

    // ------------------------------- tray, shortcuts and the quick panel

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);

    const int HOTKEY_PROFILE = 1, HOTKEY_WINDOW = 2;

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
        startupItem.Click += delegate
        {
            if (!Startup.Enabled(!startupItem.Checked))
                MessageBox.Show("Could not update startup.\n\n" + Startup.LastError,
                                "Project Ananke", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            startupItem.Checked = Startup.Enabled();
        };
        menu.Items.Add(startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("About this machine", null, delegate { ShowAbout(); });
        menu.Opening += delegate { startupItem.Checked = Startup.Enabled(); };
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

    void RegisterShortcuts()
    {
        // MOD_ALT|MOD_CONTROL|MOD_NOREPEAT. The Fn key cannot be part of a
        // shortcut: the laptop's embedded controller handles it and Windows
        // never sees it as a modifier, so Fn+Q arrives here as nothing at
        // all. What it really does is raise a WMI event, which is what
        // ListenForKeys is for; these two are the reliable fallback.
        try
        {
            RegisterHotKey(Handle, HOTKEY_PROFILE, 0x0001 | 0x0002 | 0x4000, 0x70);   // Ctrl+Alt+F1
            RegisterHotKey(Handle, HOTKEY_WINDOW,  0x0001 | 0x0002 | 0x4000, 0x71);   // Ctrl+Alt+F2
        }
        catch { }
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
        if (m.Msg == 0x0312)          // WM_HOTKEY
        {
            int id = m.WParam.ToInt32();
            // First press: the panel appears showing the current profile,
            // without changing it - looking must not mean touching. From the
            // second on, while it is on screen, each press moves to the next.
            if (id == HOTKEY_PROFILE)
            {
                if (quickPanel == null || !quickPanel.Visible) OpenQuickPanel();
                else CycleProfile();
                if (quickPanel != null) quickPanel.Rearm();
            }
            else if (id == HOTKEY_WINDOW) ShowWindow2();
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
        if (selProfile.Selected != index) { selProfile.Selected = index; selProfile.Invalidate(); }
        if (quickPanel != null)
            quickPanel.Refresh(index, rpmLine, quickCpu, quickGpu, quickFans, quickBattery);
        // Leaving or entering the custom profile decides whether the curve
        // editor is live, so it is told immediately rather than a second
        // later when the timer comes round.
        if (curve != null) UpdateCurveButtons();
        Sample();
    }

    void CycleProfile()
    {
        int i = selProfile.Selected;
        if (i < 0) i = 1;
        SetProfile((i + 1) % PROFILE_NAMES.Length);
    }

    void OpenQuickPanel()
    {
        if (quickPanel == null)
        {
            quickPanel = new QuickPanel();
            quickPanel.Chosen += delegate(object s, int i) { SetProfile(i); };
            // With the panel closed and the window away the dashboard sampling
            // stops; the lightweight thermal watchdog stays active.
            quickPanel.VisibleChanged += delegate
            {
                if (!quickPanel.Visible && !Visible) { StartSafetyPolling(); Thrift(); }
            };
        }
        StartVisiblePolling();
        quickPanel.Badge(DisplayAdapter.Current());
        quickPanel.Open(selProfile.Selected < 0 ? 1 : selProfile.Selected, rpmLine);
        quickPanel.Refresh(selProfile.Selected < 0 ? 1 : selProfile.Selected,
                           rpmLine, quickCpu, quickGpu, quickFans, quickBattery);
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
            // The handle has to be created anyway: with no window
            // RegisterHotKey has nowhere to send WM_HOTKEY and the shortcuts
            // would not work.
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
            // The firmware moved the profile - Fn+Q, most likely. Show what it
            // moved to rather than changing it again on top.
            Sample();
            if (quickPanel == null || !quickPanel.Visible)
                OpenQuickPanel();
            else
                quickPanel.Rearm();
            return;
        }

        if (className.IndexOf("KEYLOCK", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            if (toggleWinKey != null) toggleWinKey.Set(Firmware.WindowsKeyLocked());
        }
    }

    // ------------------------------------------------------------- theme

    // The drawn controls have no ground of their own: they inherit it from
    // their parent, and the parent took the colour of whichever theme was in
    // force when it was built. In dark it went unnoticed because background
    // and card are almost the same black; switching to light left black boxes
    // in the middle of white cards. Everything is reassigned here: cards take
    // the page ground (they need the rounded corners), what sits inside them
    // takes the card surface.
    void Repaint(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c == sidebar) continue;
            if (c is Card)
            {
                c.BackColor = Theme.Background;
                foreach (Control inner in c.Controls) inner.BackColor = Theme.Card;
                continue;
            }
            c.BackColor = Theme.Background;
            Repaint(c);
        }
    }

    void ApplyTheme()
    {
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        if (content != null) content.BackColor = Theme.Background;
        foreach (Panel p in new Panel[] { pageHome, pagePerf, pageCool, pageKeys, pageGpu })
            if (p != null) p.BackColor = Theme.Background;
        if (pageTitle != null) pageTitle.ForeColor = Theme.Text;
        foreach (Label note in new Label[] { noteKeyboard, noteLibrary, noteCurve, labPreset, notePerf, noteBattery })
            if (note != null) note.ForeColor = Theme.Faint;
        foreach (Label label in new Label[] { labGpuCtgp, labGpuPpab })
            if (label != null) label.ForeColor = Theme.RowName;
        // The sliders keep the accent they were built with, which is the one
        // from before the Windows theme was read.
        foreach (FluentSlider slider in new FluentSlider[] { sliderCpuPpt, sliderCpuFpl, sliderCpuTemp, sliderKeyBrightness })
            if (slider != null) slider.Accent = Theme.Purple;
        if (sliderGpuTemp != null) sliderGpuTemp.Accent = Theme.Magenta;
        if (noteGraphics != null) noteGraphics.ForeColor = Theme.Amber;
        if (safetyState != null) safetyState.ForeColor = Theme.Green;
        if (metricCpu != null) metricCpu.Colour = Theme.Purple;
        if (metricGpu != null) metricGpu.Colour = Theme.AccentStrong;
        if (metricFans != null) metricFans.Colour = Theme.AccentSoft;
        if (metricBattery != null) metricBattery.Colour = Theme.Green;
        if (quickPanel != null) quickPanel.ApplyTheme();
        // The title bar too, which Windows draws rather than this program.
        try
        {
            if (IsHandleCreated)
            {
                int dark = SystemTheme.Light ? 0 : 1;
                DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            }
        }
        catch { }
        // The sidebar is made of controls with a ground of their own: on a
        // theme change it has to be repainted by hand, or it stays a dark
        // stripe down a light window.
        if (sidebar != null)
        {
            sidebar.BackColor = Theme.Sidebar;
            foreach (Control c in sidebar.Controls) c.BackColor = Theme.Sidebar;
        }
        foreach (Label label in new Label[] { labProfile, labFans })
            if (label != null) label.ForeColor = Theme.Faint;
        if (content != null) Repaint(content);
        Invalidate(true);
    }
}

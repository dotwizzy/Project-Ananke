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

    Panel sidebar, content, pagePerf, pageCool, pageKeys, pageGpu;
    Card cardSystem, cardPower;
    MetricCard metricCpu, metricGpu, metricFans, metricBattery;
    Segmented selProfile, selFans;
    DataRow rowMemory, rowStorage, rowCtgp, rowPpab, rowCpuWatts;
    Label pageTitle, labProfile, labFans;
    StatusPill pill;
    NavIcon[] nav;
    NavIcon logo, aboutIcon;
    ToolTip tips;
    Timer clock, safetyClock;

    // Cooling page.
    Card cardCurve, cardCoolStatus;
    Segmented selSensor;
    FanCurveEditor curve;
    PillButton buttonApply;
    Segmented selPreset;
    Label labPreset;
    Label labCurve, noteCurve, safetyState;
    DataRow rowCurveFans, rowCurveProfile, rowCurveCeiling;

    // Keyboard page.
    Card cardBacklight, cardLocks;
    Segmented selBacklight, selSpectrum, selGroup;
    DataRow rowEffect, rowEffectDetail;
    Card cardLibrary;
    ProfileList profileList;
    KeyboardPreview effectPreview;
    PillButton buttonExport, buttonImport, buttonWrite;
    Label noteLibrary;
    Toggle toggleWinKey, toggleTouchpad;
    Label labBacklight, noteKeyboard;

    // Graphics page.
    Card cardMode, cardDiscrete;
    AdapterCard adapterDisplay, adapterRendering;
    Segmented selGraphics;
    Label noteGraphics;
    DataRow rowGpuTemp, rowGpuLoad, rowGpuClock;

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
            if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D4)
            { ShowPage(e.KeyCode - Keys.D1); e.Handled = true; }
        };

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
            Text = "Performance", ForeColor = Theme.Text, AutoSize = true,
            Font = new Font("Segoe UI", 15f, FontStyle.Bold)
        };
        pill = new StatusPill();
        content.Controls.Add(pageTitle);
        content.Controls.Add(pill);

        pagePerf = BuildPerformance();
        pageCool = BuildCooling();
        pageKeys = BuildKeyboard();
        pageGpu  = BuildGraphics();
        foreach (Panel p in new Panel[] { pagePerf, pageCool, pageKeys, pageGpu }) content.Controls.Add(p);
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
        string[] icons = { "performance", null, "keyboard", "gpu" };
        string[] names = { "Performance", "Cooling", "Keyboard", "Graphics" };
        tips = new ToolTip { InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 4000 };
        nav = new NavIcon[icons.Length];
        for (int i = 0; i < icons.Length; i++)
        {
            int index = i;
            NavIcon b = new NavIcon();
            if (icons[i] == null) b.Symbol = Glyph.Fan;
            else try { b.Img = Image.FromFile(Assets.File("icons", icons[i] + ".png")); } catch { }
            b.Click += delegate { ShowPage(index); };
            tips.SetToolTip(b, names[i]);
            nav[i] = b;
            sidebar.Controls.Add(b);
        }
        // The mark at the top sits in a tile like the entries: the same
        // rounded square, only always lit.
        logo = new NavIcon { Active = true, Cursor = Cursors.Default };
        try { logo.Img = Image.FromFile(Assets.File("logo.png")); } catch { }
        sidebar.Controls.Add(logo);

        // At the bottom, set apart: what this machine is.
        aboutIcon = new NavIcon();
        aboutIcon.Click += delegate { ShowAbout(); };
        tips.SetToolTip(aboutIcon, "About this machine");
        sidebar.Controls.Add(aboutIcon);
    }

    void ShowPage(int index)
    {
        Panel[] pages = { pagePerf, pageCool, pageKeys, pageGpu };
        if (index < 0 || index >= pages.Length) return;
        for (int i = 0; i < pages.Length; i++)
        {
            if (pages[i] != null) pages[i].Visible = (i == index);
            nav[i].Active = (i == index);
            nav[i].Invalidate();
        }
        if (pageTitle != null)
            pageTitle.Text = new string[] { "Performance", "Cooling", "Keyboard", "Graphics" }[index];
        // Entering a page reads its values straight away rather than waiting
        // for the timer: that would be a second of empty boxes.
        if (index != 0 && clock != null) Sample();
        if (index == 1) LoadCurve();
        if (index == 2)
        {
            LoadLibrary();
        }
        if (index == 2 && selSpectrum != null)
        {
            int now = SpectrumKeyboard.Profile();
            if (now >= 1 && now <= SpectrumKeyboard.PROFILE_COUNT)
            {
                selSpectrum.Selected = now - 1;
                selSpectrum.Invalidate();
                DescribeProfile(now);
            }
        }
    }

    // ------------------------------------------------------------ page one

    Panel BuildPerformance()
    {
        Panel p = new Panel { BackColor = Theme.Background };

        labProfile = new Label
        { Text = "PERFORMANCE MODE", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        selProfile = new Segmented { Items = PROFILE_NAMES, Selected = 1 };
        selProfile.Chosen += delegate(object s, int i) { SetProfile(i); };

        labFans = new Label
        { Text = "FANS", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        // Two entries, not three. On the OMEN the middle one existed because
        // the fan mode was a separate BIOS setting; here the profile already
        // carries it, and a third button would be the same thing twice.
        selFans = new Segmented { Items = new string[] { "Auto", "Max" }, Selected = 0 };
        selFans.Chosen += delegate(object s, int i) { SetFanFullSpeed(i == 1); };
        foreach (Control c in new Control[] { labProfile, selProfile, labFans, selFans }) p.Controls.Add(c);

        metricCpu = new MetricCard { Label = "CPU", Colour = Theme.Purple };
        metricGpu = new MetricCard { Label = "GPU", Colour = Theme.Magenta };
        metricFans = new MetricCard { Label = "Fans", Colour = Theme.Purple };
        metricBattery = new MetricCard { Label = "Battery", Colour = Theme.Green };
        foreach (Control c in new Control[] { metricCpu, metricGpu, metricFans, metricBattery })
            p.Controls.Add(c);

        cardSystem = new Card { Title = "SYSTEM" };
        rowMemory = new DataRow { Caption = "Memory" };
        rowStorage = new DataRow { Caption = "Storage", Divider = false };
        cardSystem.Controls.Add(rowMemory); cardSystem.Controls.Add(rowStorage);

        // Watts, per profile, straight from the firmware's own capability
        // table. The OMEN could only say whether the boost was on.
        cardPower = new Card { Title = "POWER BUDGET" };
        rowCpuWatts = new DataRow { Caption = "CPU sustained" };
        rowCtgp     = new DataRow { Caption = "GPU cTGP" };
        rowPpab     = new DataRow { Caption = "GPU dynamic boost", Divider = false };
        foreach (Control c in new Control[] { rowCpuWatts, rowCtgp, rowPpab }) cardPower.Controls.Add(c);

        p.Controls.Add(cardSystem); p.Controls.Add(cardPower);
        return p;
    }

    // ------------------------------------------------------------ page two

    Panel BuildCooling()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        labCurve = new Label
        {
            Text = "SHOW AGAINST", ForeColor = Theme.Faint, AutoSize = true,
            Font = Theme.Heading(8f)
        };

        // A view selector, not three curves. Each sensor crosses the ten
        // steps at its own temperatures, and which of them you care about
        // depends on what you are doing - but there is one table underneath.
        string[] names = new string[Math.Max(1, pairs.Length)];
        if (pairs.Length == 0) names[0] = "No curve";
        else for (int i = 0; i < pairs.Length; i++) names[i] = pairs[i].Name + " sensor";
        selSensor = new Segmented { Items = names, Selected = 0 };
        selSensor.Chosen += delegate { LoadCurve(); };
        p.Controls.Add(labCurve); p.Controls.Add(selSensor);

        cardCurve = new Card { Title = "FAN CURVE" };
        curve = new FanCurveEditor { Note = "Switch to the Custom profile to edit the curve" };
        curve.Edited += delegate { UpdateCurveButtons(); };
        cardCurve.Controls.Add(curve);

        labPreset = new Label
        { Text = "PRESET", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        string[] presetNames = new string[PRESETS.Length];
        for (int i = 0; i < PRESETS.Length; i++) presetNames[i] = PRESETS[i].Name;
        selPreset = new Segmented { Items = presetNames, Selected = -1 };
        selPreset.Chosen += delegate(object s, int i)
        {
            if (i < 0 || i >= PRESETS.Length) return;
            editedCurve = (ushort[])PRESETS[i].Levels.Clone();
            curve.Load(Steps(), ladder, editedCurve, Firmware.CurveCeiling());
            UpdateCurveButtons();
        };
        cardCurve.Controls.Add(labPreset); cardCurve.Controls.Add(selPreset);

        buttonApply = new PillButton { Caption = "Apply curve", Primary = true };
        buttonApply.Click += delegate { ApplyCurve(); };
        cardCurve.Controls.Add(buttonApply);
        p.Controls.Add(cardCurve);

        cardCoolStatus = new Card { Title = "COOLING STATUS" };
        rowCurveFans = new DataRow { Caption = "Fans now" };
        rowCurveCeiling = new DataRow { Caption = "Ceiling" };
        rowCurveProfile = new DataRow { Caption = "Profile", Divider = false };
        cardCoolStatus.Controls.Add(rowCurveFans);
        cardCoolStatus.Controls.Add(rowCurveCeiling);
        cardCoolStatus.Controls.Add(rowCurveProfile);
        noteCurve = new Label
        {
            ForeColor = Theme.Faint, AutoSize = false,
            Text = "Firmware safety limits remain active and can always spin the fans faster."
        };
        safetyState = new Label
        {
            ForeColor = Theme.Green, AutoSize = false,
            Text = "●  Safety watchdog active"
        };
        cardCoolStatus.Controls.Add(safetyState);
        cardCoolStatus.Controls.Add(noteCurve);
        p.Controls.Add(cardCoolStatus);
        return p;
    }

    // The temperature steps to draw the curve against: whichever sensor the
    // view selector is on.
    ushort[] Steps()
    {
        int i = SensorIndex();
        return i < 0 ? new ushort[0] : pairs[i].Steps;
    }

    // --------------------------------------------------------- page three

    Panel BuildKeyboard()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        labBacklight = new Label
        { Text = "BACKLIGHT", ForeColor = Theme.Faint, AutoSize = true, Font = Theme.Heading(8f) };
        // Four steps off a ten-step scale. The keyboard counts brightness 0
        // to 9 and the BIOS interface counts 0 to 2 and is ignored by the
        // hardware, so this drives the keyboard and only falls back to the
        // BIOS on a machine with no Spectrum device.
        selBacklight = new Segmented
        { Items = new string[] { "Off", "Low", "Medium", "High" }, Selected = -1 };
        selBacklight.Chosen += delegate(object s, int i) { SetBacklight(i); };
        p.Controls.Add(labBacklight); p.Controls.Add(selBacklight);

        // The six hardware profiles, straight from the keyboard.
        //
        // Not the WMI "state types": those are a different thing that looks
        // like the right one from a distance. These are the profiles the
        // keyboard itself holds, the numbered row the Lenovo display draws on
        // Fn+Space, and selecting one here is the same message the key sends.
        cardBacklight = new Card { Title = "1  ·  CHOOSE A HARDWARE SLOT" };
        if (SpectrumKeyboard.Available())
        {
            string[] names = new string[SpectrumKeyboard.PROFILE_COUNT];
            for (int i = 0; i < names.Length; i++) names[i] = (i + 1).ToString();
            selSpectrum = new Segmented { Items = names, Selected = -1 };
            selSpectrum.Chosen += delegate(object s, int i)
            {
                SpectrumKeyboard.SetProfile(i + 1);
                DescribeProfile(i + 1);
                UpdateWriteButton();
                Osd("Lighting profile " + (i + 1) + " · " + rowEffect.Value);
                Sample();
            };
            cardBacklight.Controls.Add(selSpectrum);

            rowEffect = new DataRow { Caption = "Effect" };
            rowEffectDetail = new DataRow { Caption = "Colours and zones", Divider = false };
            cardBacklight.Controls.Add(rowEffect);
            cardBacklight.Controls.Add(rowEffectDetail);
        }
        noteKeyboard = new Label
        {
            ForeColor = Theme.Faint, AutoSize = false,
            Text = "Fn+Space cycles these six slots stored inside the keyboard."
        };
        cardBacklight.Controls.Add(noteKeyboard);
        p.Controls.Add(cardBacklight);

        // The library. Six slots is a hardware limit; a library above them is
        // not, and picking one here writes it into whichever slot is selected
        // above - so all six can be anything.
        cardLibrary = new Card { Title = "2  ·  CHOOSE AND PREVIEW AN EFFECT" };
        string[] groups = LightingLibrary.Groups();
        selGroup = new Segmented { Items = groups, Selected = 0, TextScale = 0.82f };
        selGroup.Chosen += delegate { LoadLibrary(); };
        cardLibrary.Controls.Add(selGroup);

        profileList = new ProfileList();
        profileList.Chosen += delegate { UpdateWriteButton(); UpdateEffectPreview(); };
        cardLibrary.Controls.Add(profileList);

        effectPreview = new KeyboardPreview();
        cardLibrary.Controls.Add(effectPreview);

        buttonWrite = new PillButton { Caption = "Choose an effect", Primary = true, Enabled = false };
        buttonWrite.Click += delegate { ApplySelectedLibraryProfile(); };
        cardLibrary.Controls.Add(buttonWrite);

        buttonExport = new PillButton { Caption = "Export slots" };
        buttonExport.Click += delegate { ExportLighting(); };
        buttonImport = new PillButton { Caption = "Import" };
        buttonImport.Click += delegate { ImportLighting(); };
        cardBacklight.Controls.Add(buttonExport);
        cardBacklight.Controls.Add(buttonImport);

        noteLibrary = new Label
        {
            ForeColor = Theme.Faint, AutoSize = false,
            Text = "Preview only  ·  write to apply"
        };
        cardLibrary.Controls.Add(noteLibrary);
        p.Controls.Add(cardLibrary);

        // These two belong with the keyboard, not with the performance page:
        // they are what the keyboard does, not what the machine costs.
        cardLocks = new Card { Title = "INPUT LOCKS" };
        toggleWinKey = new Toggle { Caption = "Windows key lock" };
        toggleWinKey.Changed += delegate(object s, bool v)
        { Firmware.WindowsKeyLocked(v); Osd(v ? "Windows key locked" : "Windows key unlocked"); };
        toggleTouchpad = new Toggle { Caption = "Touchpad lock", Divider = false };
        toggleTouchpad.Changed += delegate(object s, bool v)
        { Firmware.TouchpadLocked(v); Osd(v ? "Touchpad locked" : "Touchpad unlocked"); };
        cardLocks.Controls.Add(toggleWinKey); cardLocks.Controls.Add(toggleTouchpad);
        p.Controls.Add(cardLocks);
        return p;
    }

    // ---------------------------------------------------------- page four

    Panel BuildGraphics()
    {
        Panel p = new Panel { BackColor = Theme.Background, Visible = false };

        cardMode = new Card { Title = "GRAPHICS MODE" };
        selGraphics = new Segmented
        { Items = new string[] { "Hybrid", "iGPU only", "Auto" }, Selected = -1 };
        selGraphics.Chosen += delegate(object s, int i) { ChangeGraphicsMode(i); };
        noteGraphics = new Label
        {
            ForeColor = Theme.Amber, AutoSize = false,
            Text = "↻  A restart may be required after changing graphics mode."
        };
        cardMode.Controls.Add(selGraphics); cardMode.Controls.Add(noteGraphics);
        p.Controls.Add(cardMode);

        adapterDisplay = new AdapterCard
        { Header = "DISPLAY OUTPUT", Adapter = "Radeon 780M", Status = "Reading…" };
        adapterRendering = new AdapterCard
        { Header = "RENDERING", Adapter = "RTX 5060 Laptop", Status = "Reading…" };
        try { adapterDisplay.Badge = Image.FromFile(Assets.File("gpu-amd.png")); } catch { }
        try { adapterRendering.Badge = Image.FromFile(Assets.File("gpu-nvidia.png")); } catch { }
        p.Controls.Add(adapterDisplay); p.Controls.Add(adapterRendering);

        cardDiscrete = new Card { Title = "DISCRETE GPU" };
        rowGpuTemp  = new DataRow { Caption = "Temperature" };
        rowGpuLoad  = new DataRow { Caption = "Load" };
        rowGpuClock = new DataRow { Caption = "Core clock", Divider = false };
        foreach (Control c in new Control[] { rowGpuTemp, rowGpuLoad, rowGpuClock })
            cardDiscrete.Controls.Add(c);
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

        Size smallest = new Size((int)(REF_W * dpi * 0.58f), (int)(REF_H * dpi * 0.58f));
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

        foreach (Panel p in new Panel[] { pagePerf, pageCool, pageKeys, pageGpu })
            if (p != null) p.SetBounds(0, 0, W, H);

        pageTitle.Font = Px.B(21f * sf);
        pageTitle.Location = new Point(X(92), Y(28));
        pill.Zoom = sf;
        pill.SetBounds(X(806), Y(24), S(166), S(30));

        if (metricCpu == null) return;

        labProfile.Font = labFans.Font = Px.R(11f * sf);
        labProfile.Location = new Point(X(92), Y(72));
        selProfile.SetBounds(X(92), Y(94), S(660), S(44));
        selProfile.Radius = S(22); selProfile.Zoom = sf;
        labFans.Location = new Point(X(772), Y(72));
        selFans.SetBounds(X(772), Y(94), S(200), S(44));
        selFans.Radius = S(22); selFans.Zoom = sf;

        MetricCard[] metrics = { metricCpu, metricGpu, metricFans, metricBattery };
        int metricW = S(205), metricH = S(174), metricGap = S(20);
        for (int i = 0; i < metrics.Length; i++)
        {
            metrics[i].SetBounds(X(92) + i * (metricW + metricGap), Y(158), metricW, metricH);
            metrics[i].Zoom = sf;
        }

        int cardW = S(430), cardH = S(248), rowW = cardW - S(40), rowH = S(52);
        cardPower.SetBounds(X(92), Y(352), cardW, cardH);
        cardSystem.SetBounds(X(542), Y(352), cardW, cardH);
        DataRow[] power = { rowCpuWatts, rowCtgp, rowPpab };
        for (int i = 0; i < power.Length; i++)
        {
            power[i].SetBounds(S(20), S(54) + i * rowH, rowW, rowH);
            power[i].Zoom = sf;
        }
        rowMemory.SetBounds(S(20), S(62), rowW, rowH);
        rowStorage.SetBounds(S(20), S(126), rowW, rowH);
        rowMemory.Zoom = rowStorage.Zoom = sf;
        cardPower.Zoom = cardSystem.Zoom = sf;

        ArrangeCooling(S, X, Y, sf);
        ArrangeKeyboard(S, X, Y, sf);
        ArrangeGraphics(S, X, Y, sf);
    }

    void ArrangeSidebar(Func<float, int> S, float sf)
    {
        int w = S(64);
        // The strip is given its whole rectangle, not just a width: nothing
        // else is deciding its height any more.
        sidebar.SetBounds(0, 0, w, ClientSize.Height);
        int tile = S(32);
        logo.SetBounds(S(16), S(18), tile, tile);
        logo.Zoom = sf;
        for (int i = 0; i < nav.Length; i++)
        {
            nav[i].SetBounds(S(16), S(88) + i * S(48), tile, tile);
            nav[i].Zoom = sf;
        }
        // The bottom entry is anchored to the bottom, not 584 px from the
        // ceiling: the window is taller than the canvas and it used to sit
        // halfway up.
        aboutIcon.SetBounds(S(16), Math.Max(S(120), sidebar.Height - S(56)), tile, tile);
        aboutIcon.Zoom = sf;
    }

    void ArrangeCooling(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (cardCurve == null) return;

        labCurve.Font = Px.R(11f * sf);
        labCurve.Location = new Point(X(92), Y(72));
        selSensor.SetBounds(X(92), Y(94), S(880), S(44));
        selSensor.Radius = S(22); selSensor.Zoom = sf;

        cardCurve.SetBounds(X(92), Y(158), S(650), S(442));
        curve.SetBounds(S(24), S(42), S(602), S(300));
        curve.Zoom = sf;
        labPreset.Font = Px.R(11f * sf);
        labPreset.Location = new Point(S(26), S(354));
        selPreset.SetBounds(S(24), S(372), S(420), S(42));
        selPreset.Radius = S(19); selPreset.Zoom = sf;
        buttonApply.SetBounds(S(460), S(372), S(166), S(42));
        buttonApply.Zoom = sf;

        cardCoolStatus.SetBounds(X(762), Y(158), S(210), S(442));
        rowCurveFans.SetBounds(S(18), S(48), S(174), S(54));
        rowCurveCeiling.SetBounds(S(18), S(102), S(174), S(54));
        rowCurveProfile.SetBounds(S(18), S(156), S(174), S(54));
        rowCurveFans.Zoom = rowCurveCeiling.Zoom = rowCurveProfile.Zoom = sf;
        safetyState.Font = Px.R(12f * sf);
        safetyState.SetBounds(S(18), S(246), S(174), S(44));
        noteCurve.Font = Px.R(11f * sf);
        noteCurve.SetBounds(S(18), S(304), S(174), S(88));
        cardCurve.Zoom = cardCoolStatus.Zoom = sf;
    }

    void ArrangeKeyboard(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (cardBacklight == null) return;

        labBacklight.Font = Px.R(11f * sf);
        labBacklight.Location = new Point(X(92), Y(72));
        selBacklight.SetBounds(X(92), Y(94), S(880), S(44));
        selBacklight.Radius = S(20); selBacklight.Zoom = sf;

        cardBacklight.SetBounds(X(92), Y(158), S(300), S(326));
        if (selSpectrum != null)
        {
            selSpectrum.SetBounds(S(24), S(48), S(252), S(54));
            selSpectrum.Radius = S(20); selSpectrum.Zoom = sf;
            rowEffect.SetBounds(S(24), S(122), S(252), S(44));
            rowEffectDetail.SetBounds(S(24), S(166), S(252), S(44));
            rowEffect.Zoom = rowEffectDetail.Zoom = sf;
        }
        noteKeyboard.Font = Px.R(11f * sf);
        noteKeyboard.SetBounds(S(24), S(220), S(252), S(38));
        buttonExport.SetBounds(S(24), S(270), S(118), S(38));
        buttonImport.SetBounds(S(158), S(270), S(118), S(38));
        buttonExport.Zoom = buttonImport.Zoom = sf;

        cardLibrary.SetBounds(X(412), Y(158), S(560), S(326));
        selGroup.SetBounds(S(24), S(48), S(512), S(38));
        selGroup.Radius = S(19); selGroup.Zoom = sf;
        profileList.SetBounds(S(24), S(96), S(244), S(204));
        profileList.Zoom = sf;
        effectPreview.SetBounds(S(284), S(96), S(252), S(154));
        effectPreview.Zoom = sf;
        noteLibrary.Font = Px.R(10.5f * sf);
        noteLibrary.SetBounds(S(284), S(302), S(252), S(20));
        buttonWrite.SetBounds(S(284), S(258), S(252), S(36));
        buttonWrite.Zoom = sf;

        cardLocks.SetBounds(X(92), Y(504), S(880), S(96));
        toggleWinKey.SetBounds(S(24), S(38), S(400), S(42));
        toggleTouchpad.SetBounds(S(456), S(38), S(400), S(42));
        toggleWinKey.Zoom = toggleTouchpad.Zoom = sf;
        cardBacklight.Zoom = cardLocks.Zoom = cardLibrary.Zoom = sf;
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
        if (effectPreview == null || profileList == null) return;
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
        int slot = selSpectrum == null ? 1 : selSpectrum.Selected + 1;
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
        int slot = selSpectrum == null ? 1 : selSpectrum.Selected + 1;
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

            int active = selSpectrum == null ? 1 : selSpectrum.Selected + 1;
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

    void ArrangeGraphics(Func<float, int> S, Func<float, int> X, Func<float, int> Y, float sf)
    {
        if (cardMode == null) return;

        cardMode.SetBounds(X(92), Y(72), S(880), S(116));
        selGraphics.SetBounds(S(24), S(34), S(832), S(44));
        selGraphics.Radius = S(22); selGraphics.Zoom = sf;
        noteGraphics.Font = Px.R(11f * sf);
        noteGraphics.SetBounds(S(26), S(82), S(820), S(24));

        adapterDisplay.SetBounds(X(92), Y(208), S(430), S(176));
        adapterRendering.SetBounds(X(542), Y(208), S(430), S(176));
        adapterDisplay.Zoom = adapterRendering.Zoom = sf;

        cardDiscrete.SetBounds(X(92), Y(404), S(880), S(196));
        int rowW = S(840), rowH = S(42);
        DataRow[] rows = { rowGpuTemp, rowGpuLoad, rowGpuClock };
        for (int i = 0; i < rows.Length; i++)
        {
            rows[i].SetBounds(S(20), S(48) + i * rowH, rowW, rowH);
            rows[i].Zoom = sf;
        }
        cardMode.Zoom = cardDiscrete.Zoom = sf;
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
            curve.Load(new ushort[0], ladder, new ushort[0], 10);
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
        bool custom = Firmware.WireProfile() == Firmware.WIRE_CUSTOM;
        curve.Enabled = custom && SensorIndex() >= 0;
        buttonApply.Enabled = curve.Enabled;
        buttonApply.Invalidate(); curve.Invalidate();
        if (selPreset != null) selPreset.Enabled = curve.Enabled;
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
    }

    bool sampling;

    void Sample()
    {
        if (sampling) return;
        sampling = true;

        // What is needed is decided by the drawing thread, before it starts:
        // reading Visible from another thread is not done.
        bool keyboard = pageKeys != null && pageKeys.Visible;
        bool graphics = pageGpu != null && pageGpu.Visible;
        bool cooling = pageCool != null && pageCool.Visible;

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
                if (keyboard)
                {
                    d.BacklightLevel = Firmware.BacklightLevel();
                    d.SpectrumProfile = SpectrumKeyboard.Profile();
                    d.SpectrumBrightness = SpectrumKeyboard.Brightness();
                    d.WinKeyLocked = Firmware.WindowsKeyLocked();
                    d.TouchpadLocked = Firmware.TouchpadLocked();
                }
                if (graphics) d.GraphicsMode = Firmware.GraphicsMode();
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
            metricCpu.Update((int)Math.Round(cpuLoad) + "%", cpuDetail, cpuLoad / 100.0);
            metricGpu.Update((int)Math.Round(gpuLoad) + "%", gpuDetail, gpuLoad / 100.0);

            // The total is the RAM INSTALLED, not what the system can see:
            // a round 32 GB instead of 31.3, because the hardware keeps the
            // rest and watching it vanish from the total looks like a bug.
            double ramTotal = d.RamInstalled > 0 ? d.RamInstalled : d.Ram[1];
            double ramUsed = dampRam.Next(d.Ram[0] / 1073741824.0);
            rowMemory.Update(string.Format("{0:N1} / {1:N0} GB", ramUsed,
                                           ramTotal / 1073741824.0), Theme.Text);
            rowStorage.Update(string.Format("{0:N0} / {1:N0} GB",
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

            if (fans == null)
            {
                metricFans.Update("--", "no reading", 0);
            }
            else if (cpuFanShown == 0 && gpuFan == 0)
            {
                metricFans.Update("0 RPM", "Fans Off  ·  < 36°C", 0);
            }
            else
            {
                metricFans.Update(cpuFanShown + " / " + gpuFan,
                                  "CPU / GPU  ·  rpm",
                                  Math.Min(1, Math.Max(cpuFanShown, gpuFan) / 4600.0));
            }

            string batteryValue = d.Battery[0] >= 0 ? string.Format("{0:N0}%", d.Battery[0]) : "--";
            metricBattery.Update(batteryValue,
                d.Battery[1] == 1 ? "plugged in" : "on battery",
                d.Battery[0] >= 0 ? d.Battery[0] / 100.0 : 0);

            quickCpu = (cpuTemp > 0 ? (int)Math.Round(cpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(cpuLoad) + "%";
            quickGpu = (gpuTemp > 0 ? (int)Math.Round(gpuTemp) + "°C" : "--")
                     + "  ·  " + (int)Math.Round(gpuLoad) + "%";
            quickFans = (fans == null) ? "--" : (cpuFanShown == 0 && gpuFan == 0) ? "0 RPM" : fanText;
            quickBattery = batteryValue
                         + (d.Battery[0] >= 0 ? (d.Battery[1] == 1 ? "  ·  AC" : "  ·  battery") : "");

            rowCpuWatts.Update(d.CpuBudget != null && d.CpuBudget[0] > 0 ? d.CpuBudget[0] + " W" : "--",
                               Theme.Text);
            rowCtgp.Update(d.GpuBudget != null && d.GpuBudget[0] > 0 ? d.GpuBudget[0] + " W" : "--",
                           d.GpuBudget != null && d.GpuBudget[0] > 0 ? Theme.Green : Theme.Faint);
            rowPpab.Update(d.GpuBudget != null && d.GpuBudget[1] > 0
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

            if (d.WantCooling)
            {
                rowCurveFans.Update(fanText, Theme.Text);
                int ceiling = FanCurveShape.CeilingRpm(d.WireProfile, 1, 1);
                rowCurveCeiling.Update(ceiling > 0 ? ceiling + " rpm" : "--", Theme.Text);
                rowCurveProfile.Update(profileName,
                                       profile == Firmware.UI_CUSTOM ? Theme.Green : Theme.Amber);
                UpdateCurveButtons();
            }

            if (d.WantKeyboard)
            {
                // The keyboard is the authority when it is there; the BIOS
                // level is only consulted on a machine without one.
                int rung = d.SpectrumBrightness >= 0
                           ? BacklightIndex(d.SpectrumBrightness)
                           : (d.BacklightLevel >= 0 ? Math.Min(3, d.BacklightLevel) : -1);
                if (rung >= 0 && selBacklight.Selected != rung)
                { selBacklight.Selected = rung; selBacklight.Invalidate(); }
                toggleWinKey.Set(d.WinKeyLocked);
                toggleTouchpad.Set(d.TouchpadLocked);

                // Pressing Fn+Space moves the keyboard, not this program, so
                // the selector follows what the device says rather than what
                // was last clicked.
                if (selSpectrum != null && d.SpectrumProfile >= 1
                    && d.SpectrumProfile <= SpectrumKeyboard.PROFILE_COUNT
                    && selSpectrum.Selected != d.SpectrumProfile - 1)
                {
                    selSpectrum.Selected = d.SpectrumProfile - 1;
                    selSpectrum.Invalidate();
                    DescribeProfile(d.SpectrumProfile);
                    UpdateWriteButton();
                }
            }

            if (d.WantGraphics)
            {
                int m = d.GraphicsMode;
                if (m >= 0 && selGraphics.Selected != m) { selGraphics.Selected = m; selGraphics.Invalidate(); }
                int driving = DisplayAdapter.Current();

                // Awake, not merely present. The discrete card idles at zero
                // load and no clock at all in hybrid mode, so either one
                // moving means something is running on it.
                bool discreteBusy = gpu != null && (gpu[1] >= 3 || gpu[2] > 200);
                adapterDisplay.Update(
                    driving == 1 ? "RTX 5060 Laptop" : driving == 0 ? "Radeon 780M" : "Unknown",
                    driving >= 0 ? "Driving the internal display" : "Display path unavailable",
                    "The adapter physically connected to the panel.",
                    driving >= 0 ? Theme.Green : Theme.Faint);
                adapterRendering.Update(
                    "RTX 5060 Laptop",
                    gpu == null ? "Unavailable" : discreteBusy
                        ? "Rendering · " + (int)Math.Round(gpu[1]) + "%" : "Asleep",
                    discreteBusy ? "Active application workload"
                                 : "Wakes automatically when an application needs it.",
                    discreteBusy ? Theme.Green : Theme.Faint);
                rowGpuTemp.Update(gpu != null ? (int)Math.Round(gpu[0]) + "°C" : "--",
                                  TemperatureColour(gpu != null ? gpu[0] : 0));
                rowGpuLoad.Update(gpu != null ? (int)Math.Round(gpu[1]) + "%" : "--", Theme.Text);
                rowGpuClock.Update(gpu != null && gpu[2] > 0 ? Ghz(gpu[2]) : "--",
                                   Theme.Text);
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
        if (!on) { Firmware.FanFullSpeed(false); Sample(); return; }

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
        foreach (Panel p in new Panel[] { pagePerf, pageCool, pageKeys, pageGpu })
            if (p != null) p.BackColor = Theme.Background;
        if (pageTitle != null) pageTitle.ForeColor = Theme.Text;
        foreach (Label note in new Label[] { noteKeyboard, noteLibrary, noteCurve, labPreset })
            if (note != null) note.ForeColor = Theme.Faint;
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
        foreach (Label label in new Label[] { labProfile, labFans, labCurve, labBacklight })
            if (label != null) label.ForeColor = Theme.Faint;
        if (content != null) Repaint(content);
        Invalidate(true);
    }
}

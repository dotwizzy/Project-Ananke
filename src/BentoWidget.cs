// BentoWidget.cs - the cards of the Home dashboard.
//
// Each card draws itself and raises an event when something on it is
// clicked; the window decides what that means for the hardware. Two rules
// hold for every card here:
//
//   - a reading that is missing is drawn as "--". A plausible number in its
//     place (a 68°C, an 1800 rpm) makes a machine whose sensors stopped
//     answering look healthy, which is worse than an empty box;
//   - colours come from Theme, so the cards turn over with the Windows theme
//     like the rest of the program instead of staying dark on a light page.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Base class for all dashboard cards.
class BentoCard : Control
{
    public string Title = "";
    public float Zoom = 1f;

    public BentoCard()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // The corners outside the rounded card belong to the page.
        g.Clear(Theme.Background);
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Theme.Rounded(r, (int)Math.Round(14 * Zoom)))
        using (SolidBrush b = new SolidBrush(Theme.Card))
        using (Pen pen = new Pen(Theme.Edge, 1.2f))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }

        if (!string.IsNullOrEmpty(Title))
        {
            using (Font f = Px.R(11.5f * Zoom))
            using (SolidBrush b = new SolidBrush(Theme.Faint))
                g.DrawString(Title, f, b, 18f * Zoom, 14f * Zoom);
        }
    }

    protected void DrawToggle(Graphics g, Rectangle rect, bool on, bool enabled)
    {
        Color track = !enabled ? Theme.Divider : on ? Theme.Purple : Theme.Track;
        using (GraphicsPath p = Theme.Rounded(rect, rect.Height / 2))
        using (SolidBrush bg = new SolidBrush(track))
        using (Pen pen = new Pen(on && enabled ? Theme.Purple : Theme.Edge))
        {
            g.FillPath(bg, p);
            g.DrawPath(pen, p);
        }

        int d = rect.Height - (int)(6 * Zoom);
        int cx = on ? rect.Right - d - (int)(3 * Zoom) : rect.X + (int)(3 * Zoom);
        Color knob = !enabled ? Theme.Faint : on ? Color.White : Theme.Faint;
        using (SolidBrush dot = new SolidBrush(knob))
            g.FillEllipse(dot, cx, rect.Y + (rect.Height - d) / 2, d, d);
    }

    // A caption on the left of a row and, optionally, a value on the right.
    protected void DrawLine(Graphics g, float y, string caption, string value, float valueRight)
    {
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
            g.DrawString(caption, f, b, 18f * Zoom, y);
        if (string.IsNullOrEmpty(value)) return;
        using (Font f = Px.B(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            SizeF sz = g.MeasureString(value, f);
            g.DrawString(value, f, b, valueRight - sz.Width, y);
        }
    }
}

// -------------------------------------------------------------------------
// 1. Live telemetry: CPU and GPU temperature, clock and profile limit.
// -------------------------------------------------------------------------
class HeroTelemetryWidget : BentoCard
{
    public double CpuTemp, CpuClock, GpuTemp, GpuClock;
    public int CpuLimit, GpuLimit;

    public HeroTelemetryWidget()
    {
        Title = "Telemetria in tempo reale";
    }

    // Zero means "not read" for every argument.
    public void UpdateData(double cpuTemp, double cpuMhz, int cpuLimitW,
                           double gpuTemp, double gpuMhz, int gpuLimitW)
    {
        CpuTemp = cpuTemp; CpuClock = cpuMhz; CpuLimit = cpuLimitW;
        GpuTemp = gpuTemp; GpuClock = gpuMhz; GpuLimit = gpuLimitW;
        Invalidate();
    }

    static string Clock(double mhz)
    {
        return mhz > 0 ? string.Format("{0:0.00} GHz", mhz / 1000.0) : "--";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float top = 40f * Zoom;
        float col1X = 22f * Zoom;
        float halfW = (Width - 44f * Zoom) / 2f;
        float col2X = col1X + halfW + 10f * Zoom;

        DrawChip(g, col1X, top, halfW, "CPU", "Ryzen", CpuTemp, Clock(CpuClock), CpuLimit);
        DrawChip(g, col2X, top, halfW, "GPU", "RTX", GpuTemp, Clock(GpuClock), GpuLimit);
    }

    void DrawChip(Graphics g, float x, float y, float w, string prefix, string model,
                  double temp, string clock, int limit)
    {
        float curX = x;
        using (Font fb = Px.B(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            g.DrawString(prefix, fb, b, curX, y);
            curX += g.MeasureString(prefix, fb).Width + 4f * Zoom;
        }
        using (Font fr = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
        {
            g.DrawString(model, fr, b, curX, y);
            curX += g.MeasureString(model, fr).Width + 10f * Zoom;
        }

        // Green when the sensor answered, grey when it did not.
        using (SolidBrush gb = new SolidBrush(temp > 0 ? Theme.Green : Theme.Faint))
            g.FillEllipse(gb, curX, y + 4f * Zoom, 7f * Zoom, 7f * Zoom);

        string big = temp > 0 ? (int)Math.Round(temp) + "°C" : "--";
        using (Font tf = Px.B(42f * Zoom))
        using (SolidBrush tb = new SolidBrush(Theme.Text))
            g.DrawString(big, tf, tb, x - 2f * Zoom, y + 22f * Zoom);

        // The watts are the profile's limit, not a measured draw.
        float bottomY = y + 84f * Zoom;
        string limitText = limit > 0 ? "limite " + limit + " W" : "limite --";
        using (Font sf = Px.R(12f * Zoom))
        using (SolidBrush sb = new SolidBrush(Theme.Faint))
        {
            g.DrawString(clock, sf, sb, x, bottomY);
            SizeF rsz = g.MeasureString(limitText, sf);
            g.DrawString(limitText, sf, sb, x + w - rsz.Width - 16f * Zoom, bottomY);
        }
    }
}

// -------------------------------------------------------------------------
// 2. Performance profiles.
// -------------------------------------------------------------------------
class PowerModesWidget : BentoCard
{
    public int ActiveProfile = -1;
    public bool[] Supported = { true, true, true, true, true };
    public event EventHandler<int> ProfileSelected;

    static readonly string[] PROFILES = { "Quiet", "Balanced", "Performance", "Extreme", "Custom" };
    static readonly float[] WEIGHTS = { 0.16f, 0.22f, 0.28f, 0.18f, 0.16f };
    int hoveredIdx = -1;

    public PowerModesWidget()
    {
        Title = "Profilo prestazioni";
    }

    Rectangle GetItemRect(int index)
    {
        float barY = 54f * Zoom;
        float barH = 42f * Zoom;
        float barW = Width - 36f * Zoom;
        float curX = 18f * Zoom;
        for (int i = 0; i < index && i < PROFILES.Length; i++)
            curX += barW * WEIGHTS[i];
        float segW = barW * WEIGHTS[index];
        return new Rectangle((int)curX, (int)barY, (int)segW, (int)barH);
    }

    public void SetProfile(int p)
    {
        if (ActiveProfile != p) { ActiveProfile = p; Invalidate(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int prev = hoveredIdx;
        hoveredIdx = -1;
        for (int i = 0; i < PROFILES.Length; i++)
            if (Supported[i] && GetItemRect(i).Contains(e.Location)) { hoveredIdx = i; break; }
        if (prev != hoveredIdx) Invalidate();
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hoveredIdx != -1) { hoveredIdx = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    // The selection moves when the firmware says so, on the next reading:
    // moving it here would show a profile the machine may have refused.
    protected override void OnMouseClick(MouseEventArgs e)
    {
        for (int i = 0; i < PROFILES.Length; i++)
        {
            if (Supported[i] && GetItemRect(i).Contains(e.Location))
            {
                if (ProfileSelected != null) ProfileSelected(this, i);
                return;
            }
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float barH = 42f * Zoom;
        RectangleF barRect = new RectangleF(18f * Zoom, 54f * Zoom, Width - 36f * Zoom, barH);
        using (GraphicsPath bp = Theme.Rounded(Rectangle.Round(barRect), (int)(barH / 2f)))
        using (SolidBrush bb = new SolidBrush(Theme.Tile))
        using (Pen pen = new Pen(Theme.Edge, 1.2f))
        {
            g.FillPath(bb, bp);
            g.DrawPath(pen, bp);
        }

        for (int i = 0; i < PROFILES.Length; i++)
        {
            Rectangle r = GetItemRect(i);
            bool isSel = i == ActiveProfile;
            bool isHov = i == hoveredIdx;

            if (isSel || isHov)
            {
                Rectangle pill = r;
                pill.Inflate(isSel ? -2 : -4, isSel ? -3 : -5);
                using (GraphicsPath pp = Theme.Rounded(pill, pill.Height / 2))
                using (SolidBrush pb = new SolidBrush(isSel ? Theme.Selected : Theme.Divider))
                    g.FillPath(pb, pp);
            }

            Color textColor = !Supported[i] ? Theme.Divider : (isSel || isHov) ? Theme.Text : Theme.Faint;
            using (Font f = isSel ? Px.B(10.5f * Zoom) : Px.R(10.5f * Zoom))
            using (SolidBrush tb = new SolidBrush(textColor))
            {
                StringFormat sf = new StringFormat
                {
                    Alignment = StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    FormatFlags = StringFormatFlags.NoWrap
                };
                g.DrawString(PROFILES[i], f, tb, r, sf);
            }
        }
    }
}

// -------------------------------------------------------------------------
// 3. Fans and the cleaning cycle.
// -------------------------------------------------------------------------
class CoolingDustWidget : BentoCard
{
    public int CpuFanRpm = -1, GpuFanRpm = -1;   // -1: not read
    public bool DustCleaningActive;
    public int DustCleaningRemaining;

    public event EventHandler DustCleanTriggered;

    Rectangle btnDustRect = Rectangle.Empty;
    bool dustHovered;

    public CoolingDustWidget()
    {
        Title = "Ventole";
    }

    public void UpdateData(int cpuFan, int gpuFan, bool dustCleaning, int remaining)
    {
        CpuFanRpm = cpuFan;
        GpuFanRpm = gpuFan;
        DustCleaningActive = dustCleaning;
        DustCleaningRemaining = remaining;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool dh = btnDustRect.Contains(e.Location);
        if (dh != dustHovered) { dustHovered = dh; Cursor = dh ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (dustHovered) { dustHovered = false; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (btnDustRect.Contains(e.Location))
        {
            if (DustCleanTriggered != null) DustCleanTriggered(this, EventArgs.Empty);
            return;
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float top = 40f * Zoom;
        float colW = (Width - 44f * Zoom) / 2f;
        float x1 = 20f * Zoom;
        float x2 = x1 + colW + 8f * Zoom;

        DrawFan(g, x1, top, CpuFanRpm, "Ventola CPU");
        DrawFan(g, x2, top, GpuFanRpm, "Ventola GPU");

        float btnY = top + 64f * Zoom;
        btnDustRect = new Rectangle((int)x1, (int)btnY, (int)(Width - 40f * Zoom), (int)(32f * Zoom));

        Color btnBg = dustHovered ? Theme.Divider : Theme.Tile;
        Color btnBorder = DustCleaningActive ? Theme.Purple : Theme.Edge;
        using (GraphicsPath bp = Theme.Rounded(btnDustRect, (int)(6 * Zoom)))
        using (SolidBrush bb = new SolidBrush(btnBg))
        using (Pen pen = new Pen(btnBorder, DustCleaningActive ? 1.6f : 1.2f))
        {
            g.FillPath(bb, bp);
            g.DrawPath(pen, bp);
        }

        string btnText = DustCleaningActive
            ? string.Format("Pulizia in corso... {0}s (ferma)", DustCleaningRemaining)
            : "Pulizia ventole (30s)";
        using (Font f = Px.B(11f * Zoom))
        using (SolidBrush tb = new SolidBrush(DustCleaningActive ? Theme.Purple : Theme.Text))
        {
            StringFormat sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter
            };
            g.DrawString(btnText, f, tb, btnDustRect, sf);
        }
    }

    void DrawFan(Graphics g, float x, float y, int rpm, string label)
    {
        using (Font bf = Px.B(26f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            string valStr = rpm >= 0 ? rpm.ToString() : "--";
            g.DrawString(valStr, bf, b, x, y);
            SizeF sz = g.MeasureString(valStr, bf);
            using (Font rf = Px.R(11f * Zoom))
            using (SolidBrush rb = new SolidBrush(Theme.Faint))
                g.DrawString("RPM", rf, rb, x + sz.Width + 4f * Zoom, y + 10f * Zoom);
        }
        using (Font lf = Px.R(12f * Zoom))
        using (SolidBrush lb = new SolidBrush(Theme.Faint))
            g.DrawString(label, lf, lb, x, y + 36f * Zoom);
    }
}

// -------------------------------------------------------------------------
// 4. Display and graphics mode.
//
// The graphics mode has three states and needs a restart, so it is shown
// here and changed on its own page: a two-way switch cannot say "Auto", and
// the one that was here sent "off" to iGPU-only while its label promised the
// dedicated GPU.
// -------------------------------------------------------------------------
class DisplayGpuWidget : BentoCard
{
    public int GraphicsMode = -1;        // 0 hybrid, 1 iGPU only, 2 auto, -1 unknown
    public int RefreshRate;              // Hz, 0 unknown
    public bool CanSwitchRate;
    public bool HighRate;
    public bool OverdriveOn, OverdriveSupported;

    public event EventHandler GraphicsPageRequested;
    public event EventHandler<bool> RefreshRateChanged;   // true: the highest rate
    public event EventHandler<bool> OverdriveChanged;

    Rectangle rowGpuRect, switchHzRect, switchOdRect;

    public DisplayGpuWidget()
    {
        Title = "Display & grafica";
    }

    public void UpdateData(int graphicsMode, int rateHz, bool canSwitchRate, bool highRate,
                           bool overdriveSupported, bool overdrive)
    {
        GraphicsMode = graphicsMode;
        RefreshRate = rateHz;
        CanSwitchRate = canSwitchRate;
        HighRate = highRate;
        OverdriveSupported = overdriveSupported;
        OverdriveOn = overdrive;
        Invalidate();
    }

    public static string ModeName(int mode)
    {
        switch (mode)
        {
            case 0: return "Ibrida";
            case 1: return "Solo iGPU";
            case 2: return "Auto";
            default: return "--";
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hot = rowGpuRect.Contains(e.Location)
                || (CanSwitchRate && switchHzRect.Contains(e.Location))
                || (OverdriveSupported && switchOdRect.Contains(e.Location));
        Cursor = hot ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (rowGpuRect.Contains(e.Location))
        {
            if (GraphicsPageRequested != null) GraphicsPageRequested(this, EventArgs.Empty);
            return;
        }
        if (CanSwitchRate && switchHzRect.Contains(e.Location))
        {
            if (RefreshRateChanged != null) RefreshRateChanged(this, !HighRate);
            return;
        }
        if (OverdriveSupported && switchOdRect.Contains(e.Location))
        {
            if (OverdriveChanged != null) OverdriveChanged(this, !OverdriveOn);
            return;
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float startY = 46f * Zoom;
        float rowH = 34f * Zoom;
        float swW = 44f * Zoom;
        float swH = 22f * Zoom;
        float right = Width - 18f * Zoom;
        float swX = right - swW;

        DrawLine(g, startY + 4f * Zoom, "Modalità grafica", ModeName(GraphicsMode) + "  ›", right);
        rowGpuRect = new Rectangle(0, (int)startY, Width, (int)rowH);

        float r2Y = startY + rowH;
        string hz = RefreshRate > 0 ? RefreshRate + " Hz" : "--";
        DrawLine(g, r2Y + 4f * Zoom, "Schermo " + hz, null, 0);
        switchHzRect = new Rectangle((int)swX, (int)(r2Y + 2f * Zoom), (int)swW, (int)swH);
        DrawToggle(g, switchHzRect, HighRate, CanSwitchRate);

        float r3Y = r2Y + rowH;
        DrawLine(g, r3Y + 4f * Zoom, "Overdrive", null, 0);
        switchOdRect = new Rectangle((int)swX, (int)(r3Y + 2f * Zoom), (int)swW, (int)swH);
        DrawToggle(g, switchOdRect, OverdriveOn, OverdriveSupported);
    }
}

// -------------------------------------------------------------------------
// 5. Battery: charge and power source. It reports and does not steer: see
//    the note on battery care in Hardware.cs.
// -------------------------------------------------------------------------
class BatteryCareWidget : BentoCard
{
    public int Percent = -1;     // -1: not read
    public bool OnMains;

    public BatteryCareWidget()
    {
        Title = "Batteria";
    }

    public void UpdateData(double percent, bool onMains)
    {
        Percent = percent >= 0 ? (int)Math.Round(percent) : -1;
        OnMains = onMains;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float top = 38f * Zoom;
        using (Font f = Px.B(38f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(Percent >= 0 ? Percent + "%" : "--", f, b, 18f * Zoom, top);

        float rowY = top + 52f * Zoom;
        DrawLine(g, rowY + 3f * Zoom, Percent < 0 ? "--" : OnMains ? "Alimentatore collegato" : "A batteria", null, 0);

        using (Font f = Px.R(10.5f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString("Cura batteria: non ancora supportata", f, b, 18f * Zoom, rowY + 32f * Zoom);
    }
}

// -------------------------------------------------------------------------
// 6. Fans at full speed.
// -------------------------------------------------------------------------
class FullSpeedWidget : BentoCard
{
    public bool FullSpeedOn;
    public event EventHandler<bool> FullSpeedChanged;

    Rectangle switchRect;

    public FullSpeedWidget()
    {
        Title = "Ventole al massimo";
    }

    public void UpdateState(bool fullSpeed)
    {
        if (FullSpeedOn != fullSpeed) { FullSpeedOn = fullSpeed; Invalidate(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = switchRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    // Only the switch: a click anywhere on the card used to spin the fans up.
    // The state follows the firmware on the next reading, because the window
    // may still ask to move to Custom first, and the answer may be no.
    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (switchRect.Contains(e.Location))
        {
            if (FullSpeedChanged != null) FullSpeedChanged(this, !FullSpeedOn);
            return;
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float y = 46f * Zoom;
        float swW = 46f * Zoom;
        float swH = 22f * Zoom;
        switchRect = new Rectangle((int)(Width - swW - 18f * Zoom), (int)y, (int)swW, (int)swH);

        // Trimmed to the room left by the switch, never drawn under it.
        RectangleF text = new RectangleF(18f * Zoom, y, switchRect.X - 26f * Zoom, swH + 4f * Zoom);
        using (Font f = Px.B(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            StringFormat sf = new StringFormat
            { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString("Full Speed", f, b, text, sf);
        }
        DrawToggle(g, switchRect, FullSpeedOn, true);

        using (Font f = Px.R(10.5f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString("Solo nel profilo Custom", f, b, 18f * Zoom, y + 34f * Zoom);
    }
}

// -------------------------------------------------------------------------
// 7. Keyboard: which slot is lit and how bright.
// -------------------------------------------------------------------------
class QuickRgbWidget : BentoCard
{
    public int ActiveSlot = -1;   // 1..6, -1 unknown
    public int Level = -1;        // 0..SpectrumKeyboard.BRIGHTNESS_MAX, -1 unknown

    public event EventHandler<int> SlotChanged;        // the next slot
    public event EventHandler<int> BrightnessChanged;  // a firmware level

    Rectangle slotRect, sliderRect;
    bool dragging;

    public QuickRgbWidget()
    {
        Title = "Tastiera";
    }

    // Readings arriving while the slider is held are ignored, or the thumb
    // would jump back under the pointer every second.
    public void UpdateData(int slot, int level)
    {
        if (dragging) return;
        ActiveSlot = slot;
        Level = level;
        Invalidate();
    }

    int Max { get { return SpectrumKeyboard.BRIGHTNESS_MAX; } }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging) { LevelFromMouse(e.X); return; }
        bool hot = slotRect.Contains(e.Location) || (Level >= 0 && sliderRect.Contains(e.Location));
        Cursor = hot ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Rectangle grab = sliderRect;
        grab.Inflate(0, (int)(10 * Zoom));
        if (Level >= 0 && grab.Contains(e.Location))
        {
            dragging = true;
            LevelFromMouse(e.X);
        }
        else if (ActiveSlot >= 1 && slotRect.Contains(e.Location))
        {
            if (SlotChanged != null) SlotChanged(this, ActiveSlot % SpectrumKeyboard.PROFILE_COUNT + 1);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            if (BrightnessChanged != null) BrightnessChanged(this, Level);
        }
        base.OnMouseUp(e);
    }

    void LevelFromMouse(int mouseX)
    {
        float frac = Math.Max(0f, Math.Min(1f, (mouseX - sliderRect.X) / (float)Math.Max(1, sliderRect.Width)));
        int level = (int)Math.Round(frac * Max);
        if (level != Level) { Level = level; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;

        float padX = 20f * Zoom;
        float stripY = 40f * Zoom;
        float stripH = 14f * Zoom;
        RectangleF stripRect = new RectangleF(padX, stripY, Width - padX * 2, stripH);
        using (GraphicsPath sp = Theme.Rounded(Rectangle.Round(stripRect), (int)(stripH / 2f)))
        using (LinearGradientBrush lgb = new LinearGradientBrush(stripRect, Color.Red, Color.Blue, 0f))
        {
            ColorBlend cb = new ColorBlend(6);
            cb.Colors = new Color[] {
                Color.FromArgb(255, 110, 110), Color.FromArgb(255, 220, 110), Color.FromArgb(110, 240, 160),
                Color.FromArgb(110, 210, 255), Color.FromArgb(180, 140, 255), Color.FromArgb(255, 140, 190)
            };
            cb.Positions = new float[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
            lgb.InterpolationColors = cb;
            g.FillPath(lgb, sp);
        }

        float rowY = stripY + stripH + 18f * Zoom;
        string slot = ActiveSlot >= 1 ? "Slot " + ActiveSlot + "  ›" : "Slot --";
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
        {
            SizeF sz = g.MeasureString(slot, f);
            slotRect = new Rectangle((int)padX, (int)rowY, (int)sz.Width, (int)sz.Height);
            g.DrawString(slot, f, b, padX, rowY);
        }

        float sliderX = padX + 90f * Zoom;
        float sliderW = Width - sliderX - padX;
        float sliderH = 4f * Zoom;
        float trackY = rowY + 8f * Zoom;
        sliderRect = new Rectangle((int)sliderX, (int)trackY, (int)sliderW, (int)Math.Max(1, sliderH));

        using (GraphicsPath tp = Theme.Rounded(sliderRect, (int)(sliderH / 2f)))
        using (SolidBrush tb = new SolidBrush(Theme.Track))
            g.FillPath(tb, tp);

        if (Level < 0) return;

        float frac = Math.Max(0f, Math.Min(1f, Level / (float)Max));
        float fillW = sliderW * frac;
        if (fillW > 2f)
        {
            Rectangle fillR = new Rectangle((int)sliderX, (int)trackY, (int)fillW, (int)Math.Max(1, sliderH));
            using (GraphicsPath fp = Theme.Rounded(fillR, (int)(sliderH / 2f)))
            using (SolidBrush fb = new SolidBrush(Theme.Purple))
                g.FillPath(fb, fp);
        }

        float thumbX = sliderX + fillW;
        float thumbY = trackY + sliderH / 2f;
        float thumbR = 7f * Zoom;
        using (SolidBrush wb = new SolidBrush(Theme.Card))
        using (Pen pen = new Pen(Theme.Purple, 2f * Zoom))
        {
            g.FillEllipse(wb, thumbX - thumbR, thumbY - thumbR, thumbR * 2, thumbR * 2);
            g.DrawEllipse(pen, thumbX - thumbR, thumbY - thumbR, thumbR * 2, thumbR * 2);
        }
    }
}

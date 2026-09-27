// Controls.cs - the drawn controls.
//
// All of them have ResizeRedraw on: they draw as a function of their own
// size, and without that line WinForms only repaints the newly exposed part
// after a resize. Shrinking the window used to leave slivers of the previous,
// larger sidebar icons behind, clipped into leaf shapes.
//
// Ring: a large percentage in the middle, with clock and temperature on one
// line underneath. In the older drawing the temperature sat outside the
// circle because there was empty space to fill; here everything is read in
// one place.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

class Ring : Control
{
    public string Label = "CPU";
    public double Percent, Temperature;
    public string Clock = "";
    public Color Accent = Theme.Purple;
    public float Zoom = 1f;

    public Ring() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(double percent, double temperature, string clock)
    { Percent = percent; Temperature = temperature; Clock = clock; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

        int side = Math.Min(Width, Height) - (int)Math.Round(26 * Zoom);
        int cx = Width / 2, cy = Height / 2;
        Rectangle circle = new Rectangle(cx - side / 2, cy - side / 2, side, side);
        // The track is a thin FULL circle and the value arc starts from the
        // left: not a 270-degree speedometer.
        float thickness = Math.Max(6f, side * 0.088f);

        using (Pen pen = new Pen(Theme.Track, thickness))
            g.DrawEllipse(pen, circle);

        double fraction = Math.Max(0, Math.Min(100, Percent)) / 100.0;
        if (fraction > 0.004)
            using (Pen pen = new Pen(Accent, thickness))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                g.DrawArc(pen, circle, 150, (float)(240 * fraction));
            }

        StringFormat centre = new StringFormat
        { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        Color faintAccent = Color.FromArgb(190, Accent);

        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(faintAccent))
            g.DrawString(Label, f, b, new RectangleF(cx - side / 2, cy - side * 0.30f, side, side * 0.14f), centre);

        using (Font f = Px.B(41f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(((int)Math.Round(Percent)) + "%", f, b,
                         new RectangleF(cx - side / 2, cy - side * 0.16f, side, side * 0.30f), centre);

        string below = Clock;
        if (Temperature > 0)
            below += (below.Length > 0 ? "  ·  " : "") + (int)Math.Round(Temperature) + "°C";
        using (Font f = Px.R(12f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString(below, f, b, new RectangleF(cx - side / 2, cy + side * 0.15f, side, side * 0.12f), centre);
    }
}

// Stat tile: small label, readable value, a short bar on the right.
class StatTile : Control
{
    public string Label = "", Value = "";
    public double Fraction;
    public Color Colour = Theme.Cyan;
    public float Zoom = 1f;

    public StatTile() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(string value, double fraction)
    { Value = value; Fraction = fraction; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = Theme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 10))
        using (SolidBrush b = new SolidBrush(Theme.Tile))
            g.FillPath(b, path);

        using (Font f = Px.R(11f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString(Label.ToUpper(), f, b, 18 * Zoom, Height * 0.20f);

        using (Font f = Px.R(15f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(Value, f, b, 18 * Zoom, Height * 0.50f);

        int barWidth = (int)(Width * 0.40f), x = Width - barWidth - (int)(18 * Zoom), y = Height / 2 - 3;
        using (GraphicsPath path = Theme.Rounded(new Rectangle(x, y, barWidth, 6), 3))
        using (SolidBrush b = new SolidBrush(Theme.Track))
            g.FillPath(b, path);
        int filled = (int)(barWidth * Math.Max(0, Math.Min(1, Fraction)));
        if (filled > 4)
            using (GraphicsPath path = Theme.Rounded(new Rectangle(x, y, filled, 6), 3))
            using (SolidBrush b = new SolidBrush(Colour))
                g.FillPath(b, path);
    }
}

// A dashboard number with enough context to stand on its own. Unlike the old
// rings it spends its space on the value, not on a decorative circumference.
class MetricCard : Control
{
    public string Label = "", Value = "--", Detail = "";
    public double Fraction;
    public Color Colour = Theme.Purple;
    public float Zoom = 1f;

    public MetricCard() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(string value, string detail, double fraction)
    {
        Value = value; Detail = detail; Fraction = fraction; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawCard(g, new Rectangle(0, 0, Width - 1, Height - 1), "", Zoom);

        using (Font f = Px.R(11f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString(Label.ToUpperInvariant(), f, b, 18 * Zoom, 18 * Zoom);

        float fontSize = 30f;
        float maxWidth = Width - (36 * Zoom);
        using (Font testF = Px.B(fontSize * Zoom))
        {
            SizeF size = g.MeasureString(Value, testF);
            if (size.Width > maxWidth && maxWidth > 20)
            {
                float ratio = maxWidth / size.Width;
                fontSize = Math.Max(16f, (float)Math.Floor(fontSize * ratio * 0.95f));
            }
        }

        using (Font f = Px.B(fontSize * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            float yPos = fontSize < 25f ? (52f * Zoom) : (47f * Zoom);
            g.DrawString(Value, f, b, 18 * Zoom, yPos);
        }

        using (Font f = Px.R(12f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
            g.DrawString(Detail, f, b, 18 * Zoom, 94 * Zoom);

        int x = (int)(18 * Zoom), y = Height - (int)(22 * Zoom);
        int w = Math.Max(10, Width - (int)(36 * Zoom)), h = Math.Max(3, (int)(5 * Zoom));
        using (GraphicsPath path = Theme.Rounded(new Rectangle(x, y, w, h), h / 2))
        using (SolidBrush b = new SolidBrush(Theme.Track)) g.FillPath(b, path);
        int filled = (int)(w * Math.Max(0, Math.Min(1, Fraction)));
        if (filled > h)
            using (GraphicsPath path = Theme.Rounded(new Rectangle(x, y, filled, h), h / 2))
            using (SolidBrush b = new SolidBrush(Colour)) g.FillPath(b, path);
    }
}

// Makes the distinction on the Graphics page visible: one adapter drives the
// panel, another may render the application. A row of text made those two
// answers look like competing versions of the same fact.
class AdapterCard : Control
{
    public string Header = "", Adapter = "--", Status = "--", Detail = "";
    public Color StatusColour = Theme.Faint;
    public Image Badge = null;
    public float Zoom = 1f;

    public AdapterCard() { DoubleBuffered = true; ResizeRedraw = true; }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Badge != null)
        {
            Badge.Dispose();
            Badge = null;
        }
        base.Dispose(disposing);
    }

    public void Update(string adapter, string status, string detail, Color colour)
    {
        Adapter = adapter; Status = status; Detail = detail; StatusColour = colour; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.DrawCard(g, new Rectangle(0, 0, Width - 1, Height - 1), Header, Zoom);

        float left = 24 * Zoom;
        if (Badge != null)
        {
            int d = (int)(54 * Zoom);
            g.DrawImage(Badge, new Rectangle((int)left, (int)(52 * Zoom), d, d));
            left += 72 * Zoom;
        }

        using (Font f = Px.B(21f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.DrawString(Adapter, f, b, left, 48 * Zoom);

        using (SolidBrush b = new SolidBrush(StatusColour))
            g.FillEllipse(b, left, 88 * Zoom, 8 * Zoom, 8 * Zoom);
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(StatusColour))
            g.DrawString(Status, f, b, left + 15 * Zoom, 82 * Zoom);

        using (Font f = Px.R(11f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
            g.DrawString(Detail, f, b, new RectangleF(left, 112 * Zoom,
                         Width - left - 20 * Zoom, 38 * Zoom));
    }
}

// A row of a card: name on the left, value on the right, thin divider.
class DataRow : Control
{
    public string Caption = "", Value = "";
    public Color ValueColour = Theme.Text;
    public bool Divider = true;
    public float Zoom = 1f;

    public DataRow() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(string value, Color colour)
    { Value = value; ValueColour = colour; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // The value is right-aligned into whatever the caption left behind,
        // and trimmed with an ellipsis if it still will not fit.
        //
        // It used to be drawn across the full width, on top of the caption.
        // With short values - a temperature, a wattage - that was invisible.
        // Give it a row like "NVIDIA GeForce RTX 5060 Laptop GPU · AMD Radeon
        // 780M" and it walks straight over the word Graphics and off the
        // right-hand edge. Nothing here can overlap anything now.
        float gap = 16f * Zoom;
        float captionWidth = 0;
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
        {
            if (!string.IsNullOrEmpty(Caption))
            {
                captionWidth = g.MeasureString(Caption, f).Width;
                g.DrawString(Caption, f, b, 0, Height * 0.22f);
            }
        }

        float left = captionWidth > 0 ? captionWidth + gap : 0;
        using (Font f = Px.B(15f * Zoom))
        using (SolidBrush b = new SolidBrush(ValueColour))
        {
            StringFormat sf = new StringFormat
            {
                Alignment = StringAlignment.Far,
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter
            };
            g.DrawString(Value, f, b,
                         new RectangleF(left, Height * 0.20f,
                                        Math.Max(10f, Width - left), Height * 0.6f), sf);
        }
        if (Divider)
            using (Pen pen = new Pen(Theme.Divider))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

// A toggle, like the ones in Windows Settings. A button reading "on/off"
// makes you read to know the state; a toggle is understood at a glance.
class Toggle : Control
{
    public string Caption = "";
    public bool On;
    public bool Divider = true;
    // Some toggles only report. On the OMEN the Windows key lock was one of
    // them, because the embedded controller owned it and there was no way to
    // write it. On this machine there is, so nothing uses this any more - it
    // stays because the next unfamiliar chassis will need it again.
    public bool ReadOnly = false;
    public float Zoom = 1f;
    public event EventHandler<bool> Changed;

    public Toggle() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    // Changes the state shown without raising the event: this is what the
    // periodic refresh uses when it finds the hardware moved on its own.
    public void Set(bool v) { if (On != v) { On = v; Invalidate(); } }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (ReadOnly) return;
        On = !On;
        Invalidate();
        if (Changed != null) Changed(this, On);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
            g.DrawString(Caption, f, b, 0, Height * 0.22f);

        int w = (int)(44 * Zoom), h = (int)(24 * Zoom);
        Rectangle lever = new Rectangle(Width - w, (Height - h) / 2, w, h);
        using (GraphicsPath path = Theme.Rounded(lever, h / 2))
        using (SolidBrush b = new SolidBrush(On ? Theme.Purple : Theme.Track))
        using (Pen pen = new Pen(On ? Theme.Purple : Theme.Edge))
        { g.FillPath(b, path); g.DrawPath(pen, path); }

        int d = h - (int)(8 * Zoom);
        int cx = On ? lever.Right - d - (int)(4 * Zoom) : lever.X + (int)(4 * Zoom);
        using (SolidBrush b = new SolidBrush(On ? Theme.OnPrimary : Theme.Faint))
            g.FillEllipse(b, cx, lever.Y + (h - d) / 2, d, d);

        if (Divider)
            using (Pen pen = new Pen(Theme.Divider))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

// A reading that stops twitching.
//
// Every number on the Performance page comes from a sensor read once a
// second, and sensors are noisy: a CPU at rest reports 3%, then 11%, then 5%,
// and the ring redraws every time. Nothing is wrong with any of those
// readings, but a figure that never holds still for a second cannot be read
// at a glance, and watching it flicker is worse than useless - it looks
// broken.
//
// Two things happen here. The value is smoothed, each new reading counting
// for a fraction of what is shown, so a single odd sample cannot yank the
// display anywhere. And there is a deadband: once smoothed, a change smaller
// than a threshold is not published at all, so a temperature sitting between
// 54 and 55 shows one of them instead of alternating.
//
// Load moves fast and should look like it, so it takes more of each reading.
// Temperature genuinely moves slowly and takes less.
class Damped
{
    readonly double weight;     // how much of each new reading to take
    readonly double deadband;   // below this, the shown value does not move
    double shown;
    bool started;

    public Damped(double weight, double deadband)
    {
        this.weight = weight;
        this.deadband = deadband;
    }

    public double Next(double reading)
    {
        // A first reading is taken whole: starting from zero and easing
        // towards the truth would show a machine warming up from absolute
        // zero every time the window opens.
        if (!started) { started = true; shown = reading; return shown; }

        double smoothed = shown + (reading - shown) * weight;
        if (Math.Abs(smoothed - shown) >= deadband) shown = smoothed;
        return shown;
    }

    public double Value { get { return shown; } }
}

// A real preview of a Spectrum profile. It is deliberately schematic rather
// than a photograph: the important things are the colour flow, direction and
// whether the keys are lit at all. Those can be understood before anything
// is written to the keyboard.
class KeyboardPreview : Control
{
    public float Zoom = 1f;
    string profileName, profileDetail;
    string directionArrow;
    bool useSpectrum, switchedOff;
    int[] colours;
    static readonly Color[] Spectrum =
    {
        Color.FromArgb(255, 62, 94), Color.FromArgb(255, 154, 45),
        Color.FromArgb(250, 219, 70), Color.FromArgb(64, 220, 130),
        Color.FromArgb(45, 190, 245), Color.FromArgb(112, 94, 245),
        Color.FromArgb(220, 70, 220)
    };

    public KeyboardPreview() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(string name, string detail, string arrow,
                       bool spectrum, bool off, int[] effectColours)
    {
        profileName = name; profileDetail = detail;
        directionArrow = arrow; useSpectrum = spectrum; switchedOff = off;
        colours = effectColours;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle all = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Theme.Rounded(all, (int)(11 * Zoom)))
        using (SolidBrush b = new SolidBrush(Theme.Tile))
        using (Pen pen = new Pen(Theme.Edge))
        { g.FillPath(b, path); g.DrawPath(pen, path); }

        bool selected = profileName != null;
        string name = selected ? profileName : "Select an effect";
        string detail = selected ? profileDetail : "Preview before writing";
        using (Font f = Px.B(12f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Text))
        {
            StringFormat sf = new StringFormat
            { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(name, f, b, new RectangleF(14 * Zoom, 11 * Zoom,
                         Width - 48 * Zoom, 20 * Zoom), sf);
        }
        using (Font f = Px.R(9f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
        {
            StringFormat sf = new StringFormat
            { FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
            g.DrawString(detail, f, b, new RectangleF(14 * Zoom, 34 * Zoom,
                         Width - 28 * Zoom, 18 * Zoom), sf);
        }

        if (selected && !string.IsNullOrEmpty(directionArrow))
        {
            using (Font f = Px.B(15f * Zoom))
            using (SolidBrush b = new SolidBrush(Theme.Purple))
                g.DrawString(directionArrow, f, b, Width - 34 * Zoom, 8 * Zoom);
        }

        int columns = 14, rows = 5;
        float left = 14 * Zoom, top = 61 * Zoom, gap = 2.2f * Zoom;
        float keyWidth = (Width - 28 * Zoom - gap * (columns - 1)) / columns;
        float keyHeight = Math.Max(5f, (Height - top - 11 * Zoom - gap * (rows - 1)) / rows);
        bool off = selected && switchedOff;

        for (int row = 0; row < rows; row++)
        {
            float offset = row == 1 ? keyWidth * 0.18f : row == 2 ? keyWidth * 0.34f
                         : row == 3 ? keyWidth * 0.52f : row == 4 ? keyWidth * 0.78f : 0;
            int rowColumns = row == 4 ? columns - 1 : columns;
            for (int column = 0; column < rowColumns; column++)
            {
                Color colour = Theme.Purple;
                if (!selected || off) colour = Theme.Track;
                else if (colours != null && colours.Length > 0)
                {
                    int raw = colours[(column + row) % colours.Length];
                    colour = Color.FromArgb((raw >> 16) & 255, (raw >> 8) & 255, raw & 255);
                }
                else if (useSpectrum)
                    colour = Spectrum[(column + row * 2) % Spectrum.Length];
                else colour = (column + row) % 3 == 0 ? Theme.AccentSoft : Theme.Purple;

                RectangleF key = new RectangleF(left + offset + column * (keyWidth + gap),
                                                 top + row * (keyHeight + gap), keyWidth, keyHeight);
                using (GraphicsPath path = Theme.Rounded(Rectangle.Round(key), Math.Max(2, (int)(3 * Zoom))))
                using (SolidBrush b = new SolidBrush(colour))
                using (Pen pen = new Pen(off || !selected ? Theme.Edge
                                                                 : Color.FromArgb(210, colour)))
                { g.FillPath(b, path); g.DrawPath(pen, path); }
            }
        }
    }
}

// A list of lighting profiles: name, what it does, and the colours it uses
// drawn as dots rather than written as hex.
//
// The segmented control is the right shape for four choices and the wrong one
// for forty, so this exists. It scrolls with the wheel and draws only the
// rows that are on screen, which is why it costs nothing at forty entries or
// four hundred.
class ProfileList : Control
{
    public string[] Names = new string[0];
    public string[] Details = new string[0];
    public int[][] Swatches = new int[0][];
    public int Selected = -1;
    public float Zoom = 1f;

    public event EventHandler<int> Chosen;

    int scroll;
    int hover = -1;

    public ProfileList()
    {
        DoubleBuffered = true; ResizeRedraw = true;
        Cursor = Cursors.Hand;
        // Without this the wheel goes to whatever is behind, and a list that
        // cannot be scrolled where the pointer is looks broken.
        SetStyle(ControlStyles.Selectable, true);
    }

    int RowHeight { get { return (int)(58 * Zoom); } }

    public void Load(string[] names, string[] details, int[][] swatches)
    {
        Names = names ?? new string[0];
        Details = details ?? new string[0];
        Swatches = swatches ?? new int[0][];
        Selected = -1;
        scroll = 0;
        Invalidate();
    }

    int MaxScroll()
    {
        int total = Names.Length * RowHeight;
        return Math.Max(0, total - Height);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scroll = Math.Max(0, Math.Min(MaxScroll(), scroll - e.Delta / 2));
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = Row(e.Y);
        if (i != hover) { hover = i; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hover != -1) { hover = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = Row(e.Y);
        if (i < 0) return;
        Selected = i;
        Invalidate();
        if (Chosen != null) Chosen(this, i);
    }

    int Row(int y)
    {
        int i = (y + scroll) / Math.Max(1, RowHeight);
        return (i < 0 || i >= Names.Length) ? -1 : i;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(PixelUi.GroundOf(Parent));
        g.SetClip(ClientRectangle);

        int rowHeight = RowHeight;
        int first = Math.Max(0, scroll / rowHeight);
        int last = Math.Min(Names.Length - 1, (scroll + Height) / rowHeight);

        for (int i = first; i <= last; i++)
        {
            int y = i * rowHeight - scroll;
            Rectangle row = new Rectangle(0, y, Width - (int)(10 * Zoom), rowHeight - 2);

            // The Pixel list: the chosen row becomes a tonal block with a
            // check, the others only light up under the pointer.
            bool chosen = i == Selected;
            if (chosen || i == hover)
                using (GraphicsPath path = Theme.Rounded(row, (int)(16 * Zoom)))
                using (SolidBrush b = new SolidBrush(chosen ? Theme.PrimaryContainer : Theme.Tile))
                    g.FillPath(b, path);

            Color ink = chosen ? Theme.OnPrimaryContainer : Theme.Text;
            using (Font f = PFont.Text(15f * Zoom))
            using (SolidBrush b = new SolidBrush(ink))
                g.DrawString(Names[i], f, b, row.X + 16 * Zoom, y + 7 * Zoom);

            if (i < Details.Length)
                using (Font f = PFont.Text(12f * Zoom))
                using (SolidBrush b = new SolidBrush(chosen ? Color.FromArgb(210, ink) : Theme.Faint))
                    g.DrawString(Details[i], f, b, row.X + 16 * Zoom, y + rowHeight * 0.54f);

            // The colours as dots on the right. A hex triplet is a fact; a
            // dot is the colour.
            if (i < Swatches.Length && Swatches[i] != null)
            {
                int d = (int)(14 * Zoom);
                int x = row.Right - (int)(16 * Zoom) - d;
                for (int c = Swatches[i].Length - 1; c >= 0; c--)
                {
                    Color colour = Color.FromArgb((Swatches[i][c] >> 16) & 255,
                                                  (Swatches[i][c] >> 8) & 255,
                                                  Swatches[i][c] & 255);
                    using (SolidBrush b = new SolidBrush(colour))
                    using (Pen pen = new Pen(Color.FromArgb(90, 0, 0, 0)))
                    {
                        g.FillEllipse(b, x, y + (rowHeight - d) / 2, d, d);
                        g.DrawEllipse(pen, x, y + (rowHeight - d) / 2, d, d);
                    }
                    x -= d + (int)(6 * Zoom);
                }
            }
        }

        // A hint that there is more, rather than a scrollbar: the list is
        // short and a bar would be more chrome than content.
        if (MaxScroll() > 0)
        {
            int barHeight = Math.Max((int)(24 * Zoom), Height * Height / Math.Max(1, Names.Length * rowHeight));
            int barY = (Height - barHeight) * scroll / Math.Max(1, MaxScroll());
            using (GraphicsPath path = Theme.Rounded(
                       new Rectangle(Width - (int)(5 * Zoom), barY, (int)(4 * Zoom), barHeight), 2))
            using (SolidBrush b = new SolidBrush(Theme.Track))
                g.FillPath(b, path);
        }
    }
}

// A pill-shaped button. The segmented control covers choices; this covers
// actions, which are a different thing and should not look like a choice that
// happens to stay selected.
class PillButton : Control
{
    public string Caption = "";
    public bool Primary = false;
    public float Zoom = 1f;
    bool hovering;

    public PillButton() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovering = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);

        Color fill = Primary ? Theme.Purple : Theme.Card;
        if (!Enabled) fill = Theme.Track;
        else if (hovering) fill = Primary ? Color.FromArgb(230, Theme.Purple) : Theme.Selected;

        using (GraphicsPath path = Theme.Rounded(r, r.Height / 2))
        using (SolidBrush b = new SolidBrush(fill))
        using (Pen pen = new Pen(Theme.Edge))
        { g.FillPath(b, path); g.DrawPath(pen, path); }

        Color ink = !Enabled ? Theme.Faint : (Primary ? Theme.OnPrimary : Theme.Text);
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(ink))
            g.DrawString(Caption, f, b, r, new StringFormat
            { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
    }
}

// The status pill at the top right: green dot, profile, rpm. The dot is the
// only piece of colour in that area, and it says at a glance that the reading
// is alive.
class StatusPill : Control
{
    public string Line = "";
    public Color Dot = Theme.Green;
    public float Zoom = 1f;

    public StatusPill() { DoubleBuffered = true; ResizeRedraw = true; }

    public void Update(string t) { if (Line != t) { Line = t; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Theme.Rounded(r, r.Height / 2))
        using (SolidBrush b = new SolidBrush(Theme.Tile))
        using (Pen pen = new Pen(Theme.Edge))
        { g.FillPath(b, path); g.DrawPath(pen, path); }

        int d = (int)(8 * Zoom), x = (int)(14 * Zoom);
        using (SolidBrush b = new SolidBrush(Dot))
            g.FillEllipse(b, x, (Height - d) / 2, d, d);

        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
        {
            StringFormat sf = new StringFormat
            {
                Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap
            };
            g.DrawString(Line, f, b, new RectangleF(x + d, 0, Width - x - d - (int)(6 * Zoom), Height), sf);
        }
    }
}

// A sidebar icon. A Button will not do: the active background has to be a
// ROUNDED square with a ring around it, and the image has to be redrawn at
// the right size for every scale rather than at a fixed 22 px.
//
// Glyph is the way in for a page that has no png of its own. The cooling page
// is one: it arrived with this port, and drawing its mark in a few lines
// beats carrying another file that has to be found next to the executable.
//
// The fan is drawn with THREE blades inside a round housing, and the blade
// count is the whole point. Four curved blades around a bare hub - the first
// thing anyone draws for a fan - comes out at sidebar size looking like a
// swastika, which is not something to ship and explain afterwards. Three
// blades cannot: the symmetry is odd, so no rotation of it lands on that
// shape. The housing circle helps too, by reading as a fan straight away
// rather than as loose blades.
enum Glyph { None, Fan, Home, Display }

class NavIcon : Control
{
    public Image Img = null;
    // Monochrome glyphs take the theme's ink; the logo keeps its colours.
    public bool Tint = true;
    public Glyph Symbol = Glyph.None;
    public bool Active = false;
    public float Zoom = 1f;

    public NavIcon() { DoubleBuffered = true; ResizeRedraw = true; Cursor = Cursors.Hand; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
        if (Active)
        {
            // Radius from the tile's real side, not a fixed number times the
            // scale: that way it stays in proportion at any size.
            using (GraphicsPath path = Theme.Rounded(r, Math.Max(4, Math.Min(r.Width, r.Height) / 3)))
            using (SolidBrush b = new SolidBrush(Theme.SidebarOn))
            using (Pen pen = new Pen(Theme.Ring))
            { g.FillPath(b, path); g.DrawPath(pen, path); }
        }

        Color ink = Active ? Theme.Text : Color.FromArgb(115, Theme.Text);

        if (Symbol == Glyph.Fan) { DrawFan(g, ink); return; }
        if (Symbol == Glyph.Home) { DrawHome(g, ink); return; }
        if (Symbol == Glyph.Display) { DrawDisplay(g, ink); return; }


        if (Img != null)
        {
            int d = (int)(17 * Zoom);
            Rectangle where = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            // The png is recoloured to the same ink as the drawn glyphs: left
            // white, it vanished into the light theme's sidebar. Inactive
            // icons are damped, or solid glyphs weigh more than the page.
            using (ImageAttributes attributes = new ImageAttributes())
            {
                ColorMatrix m = new ColorMatrix();
                if (Tint)
                {
                    m.Matrix00 = m.Matrix11 = m.Matrix22 = 0f;
                    m.Matrix40 = Theme.Text.R / 255f;
                    m.Matrix41 = Theme.Text.G / 255f;
                    m.Matrix42 = Theme.Text.B / 255f;
                }
                m.Matrix33 = Active ? 1f : 0.45f;
                attributes.SetColorMatrix(m);
                g.DrawImage(Img, where, 0, 0, Img.Width, Img.Height, GraphicsUnit.Pixel, attributes);
            }
        }
        else
        {
            // Fallback when the png is missing: a circle.
            int d = (int)(15 * Zoom);
            using (Pen pen = new Pen(ink, Math.Max(1.4f, 1.6f * Zoom)))
                g.DrawEllipse(pen, (Width - d) / 2, (Height - d) / 2, d, d);
        }
    }

    // A three-bladed fan in its housing, drawn rather than shipped, at
    // whatever size the sidebar happens to be. The blades are filled: at
    // seventeen pixels an outlined blade is two hairlines with a gap, and the
    // gap wins.
    void DrawFan(Graphics g, Color ink)
    {
        float d = 17f * Zoom;
        float cx = Width / 2f, cy = Height / 2f, r = d / 2f;

        using (Pen pen = new Pen(ink, Math.Max(1.2f, 1.4f * Zoom)))
            g.DrawEllipse(pen, cx - r, cy - r, r * 2, r * 2);

        using (SolidBrush brush = new SolidBrush(ink))
        {
            for (int i = 0; i < 3; i++)
            {
                double a = i * 2 * Math.PI / 3 - Math.PI / 2;
                using (GraphicsPath blade = new GraphicsPath())
                {
                    // Root at the hub, swept leading edge out to the tip, and
                    // a shorter trailing edge back - the ordinary teardrop
                    // every fan blade is.
                    blade.AddCurve(new PointF[]
                    {
                        Polar(cx, cy, a - 0.30, r * 0.20f),
                        Polar(cx, cy, a + 0.10, r * 0.52f),
                        Polar(cx, cy, a + 0.44, r * 0.80f)
                    });
                    blade.AddCurve(new PointF[]
                    {
                        Polar(cx, cy, a + 0.44, r * 0.80f),
                        Polar(cx, cy, a + 0.46, r * 0.44f),
                        Polar(cx, cy, a + 0.22, r * 0.18f)
                    });
                    blade.CloseFigure();
                    g.FillPath(brush, blade);
                }
            }
            // The hub, tying the three roots together.
            g.FillEllipse(brush, cx - r * 0.19f, cy - r * 0.19f, r * 0.38f, r * 0.38f);
        }
    }

    static PointF Polar(float cx, float cy, double angle, float radius)
    {
        return new PointF(cx + (float)Math.Cos(angle) * radius,
                          cy + (float)Math.Sin(angle) * radius);
    }

    void DrawHome(Graphics g, Color ink)
    {
        float d = 16f * Zoom;
        float cx = Width / 2f, cy = Height / 2f;
        float hw = d / 2f, hh = d / 2f;
        using (Pen pen = new Pen(ink, Math.Max(1.4f, 1.6f * Zoom)))
        {
            PointF[] roof = new PointF[]
            {
                new PointF(cx - hw, cy + 1f * Zoom),
                new PointF(cx, cy - hh),
                new PointF(cx + hw, cy + 1f * Zoom)
            };
            g.DrawLines(pen, roof);
            g.DrawRectangle(pen, cx - hw * 0.7f, cy + 1f * Zoom, hw * 1.4f, hh * 0.85f);
        }
    }

    void DrawDisplay(Graphics g, Color ink)
    {
        float d = 16f * Zoom;
        float cx = Width / 2f, cy = Height / 2f;
        float hw = d / 2f, hh = d * 0.35f;
        using (Pen pen = new Pen(ink, Math.Max(1.4f, 1.6f * Zoom)))
        {
            g.DrawRectangle(pen, cx - hw, cy - hh - 2f * Zoom, hw * 2f, hh * 2f);
            g.DrawLine(pen, cx, cy + hh - 2f * Zoom, cx, cy + hh + 3f * Zoom);
            g.DrawLine(pen, cx - 4f * Zoom, cy + hh + 3f * Zoom, cx + 4f * Zoom, cy + hh + 3f * Zoom);
        }
    }
}

// -------------------------------------------------------------------------
// FluentSlider: smooth modern slider with live value pill, track and thumb
// -------------------------------------------------------------------------
class FluentSlider : Control
{
    public string Caption = "";
    public string Unit = "";
    public int Min = 0;
    public int Max = 100;
    public int Value = 50;
    public int Step = 1;
    public Color Accent = Theme.Purple;
    public float Zoom = 1f;
    public bool ShowValuePill = true;
    public event EventHandler<int> ValueChanged;

    bool dragging = false;
    bool hovering = false;

    // The periodic refresh leaves a slider alone while it is being dragged.
    public bool Dragging { get { return dragging; } }

    public FluentSlider()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Cursor = Cursors.Hand;
        Height = 48;
    }

    public void SetValue(int v)
    {
        int clamped = Math.Max(Min, Math.Min(Max, v));
        if (Step > 1) clamped = Min + (int)Math.Round((double)(clamped - Min) / Step) * Step;
        if (Value != clamped)
        {
            Value = clamped;
            Invalidate();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            dragging = true;
            UpdateFromMouse(e.X);
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        hovering = true;
        if (dragging) UpdateFromMouse(e.X);
        else Invalidate();
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging)
        {
            dragging = false;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, Value);
        }
        base.OnMouseUp(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovering = false;
        dragging = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    void UpdateFromMouse(int mouseX)
    {
        float pad = 12f * Zoom;
        float trackW = Math.Max(10f, Width - pad * 2);
        float relX = Math.Max(0f, Math.Min(trackW, mouseX - pad));
        float frac = relX / trackW;
        int newVal = Min + (int)Math.Round(frac * (Max - Min));
        if (Step > 1) newVal = Min + (int)Math.Round((double)(newVal - Min) / Step) * Step;
        newVal = Math.Max(Min, Math.Min(Max, newVal));
        if (newVal != Value)
        {
            Value = newVal;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, Value);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Caption on top left
        using (Font f = Px.R(12f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
        {
            g.DrawString(Caption, f, b, 4f * Zoom, 2f * Zoom);
        }

        // Value pill on top right
        if (ShowValuePill)
        {
            string valStr = Value.ToString() + (string.IsNullOrEmpty(Unit) ? "" : " " + Unit);
            using (Font f = Px.B(11f * Zoom))
            {
                SizeF sz = g.MeasureString(valStr, f);
                int pillW = (int)Math.Max(38f * Zoom, sz.Width + 14f * Zoom);
                int pillH = (int)(20f * Zoom);
                Rectangle pillR = new Rectangle(Width - pillW - (int)(4f * Zoom), (int)(1f * Zoom), pillW, pillH);
                using (GraphicsPath pp = Theme.Rounded(pillR, 6))
                using (SolidBrush pb = new SolidBrush(Theme.Tile))
                using (Pen pen = new Pen(Theme.Edge))
                {
                    g.FillPath(pb, pp);
                    g.DrawPath(pen, pp);
                }
                using (SolidBrush tb = new SolidBrush(Theme.Text))
                {
                    StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    g.DrawString(valStr, f, tb, pillR, sf);
                }
            }
        }

        // Track and thumb
        float pad = 12f * Zoom;
        float trackY = 32f * Zoom;
        float trackH = 5f * Zoom;
        float trackW = Math.Max(10f, Width - pad * 2);

        RectangleF trackRect = new RectangleF(pad, trackY - trackH / 2f, trackW, trackH);
        using (GraphicsPath tp = Theme.Rounded(Rectangle.Round(trackRect), (int)(trackH / 2f)))
        using (SolidBrush tb = new SolidBrush(Theme.Track))
        {
            g.FillPath(tb, tp);
        }

        float frac = (Max > Min) ? (float)(Value - Min) / (Max - Min) : 0f;
        frac = Math.Max(0f, Math.Min(1f, frac));
        float fillW = trackW * frac;

        if (fillW > 2f)
        {
            RectangleF fillRect = new RectangleF(pad, trackY - trackH / 2f, fillW, trackH);
            using (GraphicsPath fp = Theme.Rounded(Rectangle.Round(fillRect), (int)(trackH / 2f)))
            using (SolidBrush fb = new SolidBrush(Accent))
            {
                g.FillPath(fb, fp);
            }
        }

        // Thumb
        float thumbX = pad + fillW;
        float thumbR = (dragging || hovering) ? 8f * Zoom : 6.5f * Zoom;
        RectangleF thumbRect = new RectangleF(thumbX - thumbR, trackY - thumbR, thumbR * 2, thumbR * 2);

        if (dragging || hovering)
        {
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(60, Accent)))
                g.FillEllipse(glow, thumbX - thumbR * 1.5f, trackY - thumbR * 1.5f, thumbR * 3, thumbR * 3);
        }

        using (SolidBrush wb = new SolidBrush(Color.White))
        using (Pen pen = new Pen(Accent, 2f * Zoom))
        {
            g.FillEllipse(wb, thumbRect);
            g.DrawEllipse(pen, thumbRect);
        }
    }
}

// -------------------------------------------------------------------------
// VisualKeyboardMap: realistic 1:1 vector keyboard rendering (matching keyboard-rgb.jpg)
// -------------------------------------------------------------------------
class VisualKeyboardMap : Control
{
    public float Zoom = 1f;
    public Color[] KeyColors = null;
    public int ActiveEffect = 0; // 0 spectrum, 1 colours, 5 off
    public Color SelectedColor = Color.FromArgb(186, 225, 255); // Pastel Blue #BAE1FF

    // The effect chosen in the library, shown before it is written - the
    // preview the keyboard page has promised since 2.1. Spectrum effects draw
    // the rainbow, Off draws dark keys, anything else spreads its own colours
    // across the keyboard from left to right.
    public void Show(bool spectrum, bool off, int[] colours)
    {
        ActiveEffect = off ? 5 : spectrum ? 0 : 1;
        KeyColors = null;
        if (ActiveEffect == 1 && colours != null && colours.Length > 0)
        {
            KeyColors = new Color[colours.Length];
            for (int i = 0; i < colours.Length; i++)
                KeyColors[i] = Color.FromArgb(255, Color.FromArgb(colours[i]));
        }
        Invalidate();
    }

    static readonly Color[] PastelRainbow =
    {
        Color.FromArgb(255, 179, 186), // Pastel Pink
        Color.FromArgb(255, 223, 186), // Pastel Peach
        Color.FromArgb(255, 255, 186), // Pastel Yellow
        Color.FromArgb(186, 255, 201), // Pastel Mint
        Color.FromArgb(186, 225, 255), // Pastel Blue
        Color.FromArgb(218, 186, 255), // Pastel Lavender
        Color.FromArgb(255, 186, 243)  // Pastel Rose
    };

    struct KeyDef
    {
        public string Label;
        public float WidthUnits;
        public KeyDef(string l, float w) { Label = l; WidthUnits = w; }
    }

    static readonly KeyDef[][] KeyMatrix = new KeyDef[][]
    {
        new KeyDef[] {
            new KeyDef("Esc", 1f), new KeyDef("F1", 1f), new KeyDef("F2", 1f), new KeyDef("F3", 1f),
            new KeyDef("F4", 1f), new KeyDef("F5", 1f), new KeyDef("F6", 1f), new KeyDef("F7", 1f),
            new KeyDef("F8", 1f), new KeyDef("F9", 1f), new KeyDef("F10", 1f), new KeyDef("F11", 1f),
            new KeyDef("F12", 1f), new KeyDef("Ins", 1f), new KeyDef("Del", 1f), new KeyDef("Home", 1f),
            new KeyDef("End", 1f), new KeyDef("PgUp", 1f), new KeyDef("PgDn", 1f)
        },
        new KeyDef[] {
            new KeyDef("~", 1f), new KeyDef("1", 1f), new KeyDef("2", 1f), new KeyDef("3", 1f),
            new KeyDef("4", 1f), new KeyDef("5", 1f), new KeyDef("6", 1f), new KeyDef("7", 1f),
            new KeyDef("8", 1f), new KeyDef("9", 1f), new KeyDef("0", 1f), new KeyDef("-", 1f),
            new KeyDef("=", 1f), new KeyDef("Backspace", 2f), new KeyDef("Num", 1f), new KeyDef("/", 1f),
            new KeyDef("*", 1f), new KeyDef("-", 1f)
        },
        new KeyDef[] {
            new KeyDef("Tab", 1.5f), new KeyDef("Q", 1f), new KeyDef("W", 1f), new KeyDef("E", 1f),
            new KeyDef("R", 1f), new KeyDef("T", 1f), new KeyDef("Y", 1f), new KeyDef("U", 1f),
            new KeyDef("I", 1f), new KeyDef("O", 1f), new KeyDef("P", 1f), new KeyDef("[", 1f),
            new KeyDef("]", 1f), new KeyDef("\\", 1.5f), new KeyDef("7", 1f), new KeyDef("8", 1f),
            new KeyDef("9", 1f), new KeyDef("+", 1f)
        },
        new KeyDef[] {
            new KeyDef("Caps", 1.75f), new KeyDef("A", 1f), new KeyDef("S", 1f), new KeyDef("D", 1f),
            new KeyDef("F", 1f), new KeyDef("G", 1f), new KeyDef("H", 1f), new KeyDef("J", 1f),
            new KeyDef("K", 1f), new KeyDef("L", 1f), new KeyDef(";", 1f), new KeyDef("'", 1f),
            new KeyDef("Enter", 2.25f), new KeyDef("4", 1f), new KeyDef("5", 1f), new KeyDef("6", 1f)
        },
        new KeyDef[] {
            new KeyDef("Shift", 2.25f), new KeyDef("Z", 1f), new KeyDef("X", 1f), new KeyDef("C", 1f),
            new KeyDef("V", 1f), new KeyDef("B", 1f), new KeyDef("N", 1f), new KeyDef("M", 1f),
            new KeyDef(",", 1f), new KeyDef(".", 1f), new KeyDef("/", 1f), new KeyDef("Shift", 1.75f),
            new KeyDef("▲", 1f), new KeyDef("1", 1f), new KeyDef("2", 1f), new KeyDef("3", 1f),
            new KeyDef("Enter", 1f)
        },
        new KeyDef[] {
            new KeyDef("Ctrl", 1.25f), new KeyDef("Fn", 1.25f), new KeyDef("Win", 1.25f), new KeyDef("Alt", 1.25f),
            new KeyDef("Space", 5.5f), new KeyDef("Alt", 1.25f), new KeyDef("Ctrl", 1.25f),
            new KeyDef("◄", 1f), new KeyDef("▼", 1f), new KeyDef("►", 1f), new KeyDef("0", 2f), new KeyDef(".", 1f)
        }
    };

    public VisualKeyboardMap()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Theme.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Theme.Card);

        // Rounded keyboard chassis frame
        Rectangle chassis = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath cp = Theme.Rounded(chassis, 14))
        using (SolidBrush cb = new SolidBrush(Color.FromArgb(18, 19, 26)))
        using (Pen pen = new Pen(Color.FromArgb(42, 45, 60), 1.5f))
        {
            g.FillPath(cb, cp);
            g.DrawPath(pen, cp);
        }

        float padX = 14f * Zoom;
        float padY = 12f * Zoom;
        float gap = 3.5f * Zoom;
        float rowH = (Height - padY * 2 - gap * 5) / 6f;

        float maxUnits = 19.5f;
        float unitW = (Width - padX * 2 - gap * (maxUnits - 1)) / maxUnits;

        for (int r = 0; r < KeyMatrix.Length; r++)
        {
            float curX = padX;
            float curY = padY + r * (rowH + gap);

            for (int k = 0; k < KeyMatrix[r].Length; k++)
            {
                KeyDef kd = KeyMatrix[r][k];
                float kw = kd.WidthUnits * unitW + (kd.WidthUnits - 1) * gap;
                RectangleF kr = new RectangleF(curX, curY, kw, rowH);

                // Compute key lighting color based on effect & position
                Color keyColor = SelectedColor;
                if (ActiveEffect == 0) // Rainbow Wave
                {
                    int cIdx = (int)((curX / (float)Width) * PastelRainbow.Length + r) % PastelRainbow.Length;
                    keyColor = PastelRainbow[Math.Abs(cIdx)];
                }
                else if (ActiveEffect == 1) // the effect's colours, left to right
                {
                    if (KeyColors != null && KeyColors.Length > 0)
                    {
                        int band = (int)(curX / Math.Max(1f, Width) * KeyColors.Length);
                        keyColor = KeyColors[Math.Max(0, Math.Min(KeyColors.Length - 1, band))];
                    }
                    else keyColor = SelectedColor;
                }
                else if (ActiveEffect == 5) // Off
                {
                    keyColor = Color.FromArgb(28, 30, 40);
                }

                // Draw Keycap
                using (GraphicsPath kp = Theme.Rounded(Rectangle.Round(kr), Math.Max(3, (int)(4 * Zoom))))
                using (SolidBrush kb = new SolidBrush(keyColor))
                using (Pen kpPen = new Pen(Color.FromArgb(40, 0, 0, 0), 1f))
                {
                    g.FillPath(kb, kp);
                    g.DrawPath(kpPen, kp);
                }

                // The legend is dark on a light key and light on a dark one,
                // whatever colour the effect paints.
                double lum = keyColor.R * 0.299 + keyColor.G * 0.587 + keyColor.B * 0.114;
                Color ink = lum > 140 ? Color.FromArgb(25, 25, 35) : Color.FromArgb(235, 235, 242);
                if (ActiveEffect == 5) ink = Theme.Faint;

                if (!DrawArrow(g, kd.Label, kr, ink))
                {
                    // Shrunk to the key rather than cut: at small sizes "Home"
                    // came out as "Hom".
                    float size = Math.Max(5f, rowH * 0.36f);
                    Font kf = Px.B(size);
                    float room = kw - 4f * Zoom;
                    float need = g.MeasureString(kd.Label, kf).Width;
                    if (need > room && need > 0)
                    {
                        kf.Dispose();
                        kf = Px.B(Math.Max(4f, size * room / need));
                    }
                    using (kf)
                    using (SolidBrush textBrush = new SolidBrush(ink))
                    {
                        StringFormat sf = new StringFormat
                        {
                            Alignment = StringAlignment.Center,
                            LineAlignment = StringAlignment.Center,
                            FormatFlags = StringFormatFlags.NoWrap
                        };
                        g.DrawString(kd.Label, kf, textBrush, kr, sf);
                    }
                }

                curX += kw + gap;
            }
        }
    }

    // The arrow keys as drawn triangles. As characters they depend on the
    // font: Segoe UI drew the left-pointing one as an arrow to the right.
    static bool DrawArrow(Graphics g, string label, RectangleF r, Color ink)
    {
        int dir = label == "▲" ? 0 : label == "▼" ? 1 : label == "◄" ? 2 : label == "►" ? 3 : -1;
        if (dir < 0) return false;
        float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        float h = Math.Min(r.Width, r.Height) * 0.2f;
        PointF[] p;
        switch (dir)
        {
            case 0: p = new PointF[] { new PointF(cx, cy - h), new PointF(cx + h, cy + h * 0.7f), new PointF(cx - h, cy + h * 0.7f) }; break;
            case 1: p = new PointF[] { new PointF(cx, cy + h), new PointF(cx + h, cy - h * 0.7f), new PointF(cx - h, cy - h * 0.7f) }; break;
            case 2: p = new PointF[] { new PointF(cx - h, cy), new PointF(cx + h * 0.7f, cy - h), new PointF(cx + h * 0.7f, cy + h) }; break;
            default: p = new PointF[] { new PointF(cx + h, cy), new PointF(cx - h * 0.7f, cy - h), new PointF(cx - h * 0.7f, cy + h) }; break;
        }
        using (SolidBrush b = new SolidBrush(ink)) g.FillPolygon(b, p);
        return true;
    }
}


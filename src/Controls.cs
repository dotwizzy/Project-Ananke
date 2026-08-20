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
        using (Font f = Px.R(13f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.RowName))
            g.DrawString(Caption, f, b, 0, Height * 0.22f);
        using (Font f = Px.B(15f * Zoom))
        using (SolidBrush b = new SolidBrush(ValueColour))
        {
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Far };
            g.DrawString(Value, f, b, new RectangleF(0, Height * 0.20f, Width, Height * 0.6f), sf);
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
    public bool ReadOnly;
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
        using (SolidBrush b = new SolidBrush(On ? Color.White : Theme.Faint))
            g.FillEllipse(b, cx, lever.Y + (h - d) / 2, d, d);

        if (Divider)
            using (Pen pen = new Pen(Theme.Divider))
                g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
    }
}

// A pill-shaped button. The segmented control covers choices; this covers
// actions, which are a different thing and should not look like a choice that
// happens to stay selected.
class PillButton : Control
{
    public string Caption = "";
    public bool Primary;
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

        Color ink = !Enabled ? Theme.Faint : (Primary ? Color.White : Theme.Text);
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
enum Glyph { None, Fan }

class NavIcon : Control
{
    public Image Img;
    public Glyph Symbol = Glyph.None;
    public bool Active;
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

        if (Img != null)
        {
            int d = (int)(17 * Zoom);
            Rectangle where = new Rectangle((Width - d) / 2, (Height - d) / 2, d, d);
            // Inactive icons are damped, or three solid white glyphs weigh
            // more than the content of the page.
            using (ImageAttributes attributes = new ImageAttributes())
            {
                ColorMatrix m = new ColorMatrix();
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
}


// Pixel.cs - the controls of the Pixel-style interface (design "I").
//
// Everything is drawn with GDI+, like the rest of the program, from the roles
// in Theme: nothing here names a colour of its own. Each control knows the
// surface it sits on (GroundOf) and clears to it, so rounded corners blend
// into whatever card or pane holds them without WinForms transparency.
//
// Sizes are in the design's pixels and multiplied by Zoom, which the window
// sets from its scale on every layout pass.

// The installer compiles this file for its buttons and leaves most of the
// switches below untouched; the compiler's "never assigned" warnings there
// are about the installer, not about these controls.
#pragma warning disable 0649

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

// Windows 11's own typeface in the two optical sizes it ships: Display for
// the large figures and titles, Text for everything else. Plain Segoe UI
// stands in on a system without them.
static class PFont
{
    static bool? variable;

    static bool Variable
    {
        get
        {
            if (variable == null)
            {
                variable = false;
                try
                {
                    foreach (FontFamily f in new InstalledFontCollection().Families)
                        if (f.Name == "Segoe UI Variable Text") { variable = true; break; }
                }
                catch { }
            }
            return variable.Value;
        }
    }

    public static Font Display(float px) { return Make("Segoe UI Variable Display", "Segoe UI", px, FontStyle.Regular); }
    public static Font DisplayLight(float px) { return Make("Segoe UI Variable Display Light", "Segoe UI Light", px, FontStyle.Regular); }
    public static Font DisplaySemibold(float px) { return Make("Segoe UI Variable Display Semib", "Segoe UI Semibold", px, FontStyle.Regular); }
    public static Font Text(float px) { return Make("Segoe UI Variable Text", "Segoe UI", px, FontStyle.Regular); }
    public static Font TextSemibold(float px) { return Make("Segoe UI Variable Text Semibold", "Segoe UI Semibold", px, FontStyle.Regular); }

    static Font Make(string modern, string fallback, float px, FontStyle style)
    {
        return new Font(Variable ? modern : fallback, Math.Max(1f, px), style, GraphicsUnit.Pixel);
    }
}

static class PixelUi
{
    // The colour a control is drawn on: its surface's fill, or the parent's
    // background for anything placed straight on a page.
    public static Color GroundOf(Control parent)
    {
        Surface s = parent as Surface;
        if (s != null) return s.Fill();
        return parent != null ? parent.BackColor : Theme.Background;
    }

    public static Graphics Prepare(PaintEventArgs e, Control c)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(GroundOf(c.Parent));
        return g;
    }

    // A rectangle with each corner's own radius - the grouped lists round
    // only the outer corners of a group.
    public static GraphicsPath Rounded(RectangleF r, float tl, float tr, float br, float bl)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        float max = Math.Min(r.Width, r.Height) / 2f;
        tl = Math.Min(tl, max); tr = Math.Min(tr, max); br = Math.Min(br, max); bl = Math.Min(bl, max);
        if (tl > 0) p.AddArc(r.X, r.Y, tl * 2, tl * 2, 180, 90); else p.AddLine(r.X, r.Y, r.X, r.Y);
        if (tr > 0) p.AddArc(r.Right - tr * 2, r.Y, tr * 2, tr * 2, 270, 90); else p.AddLine(r.Right, r.Y, r.Right, r.Y);
        if (br > 0) p.AddArc(r.Right - br * 2, r.Bottom - br * 2, br * 2, br * 2, 0, 90); else p.AddLine(r.Right, r.Bottom, r.Right, r.Bottom);
        if (bl > 0) p.AddArc(r.X, r.Bottom - bl * 2, bl * 2, bl * 2, 90, 90); else p.AddLine(r.X, r.Bottom, r.X, r.Bottom);
        p.CloseFigure();
        return p;
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        return Rounded(r, radius, radius, radius, radius);
    }

    public static void Fill(Graphics g, RectangleF r, float radius, Color c)
    {
        using (GraphicsPath p = Rounded(r, radius))
        using (SolidBrush b = new SolidBrush(c))
            g.FillPath(b, p);
    }

    public static StringFormat Left(bool vcenter)
    {
        StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
        f.Trimming = StringTrimming.EllipsisCharacter;
        if (vcenter) f.LineAlignment = StringAlignment.Center;
        return f;
    }

    public static StringFormat Center()
    {
        StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
        f.Alignment = StringAlignment.Center;
        f.LineAlignment = StringAlignment.Center;
        f.Trimming = StringTrimming.EllipsisCharacter;
        return f;
    }

    public static StringFormat Right(bool vcenter)
    {
        StringFormat f = new StringFormat(StringFormatFlags.NoWrap);
        f.Alignment = StringAlignment.Far;
        if (vcenter) f.LineAlignment = StringAlignment.Center;
        return f;
    }

    // Text goes through GDI, not GDI+. DrawString can only smooth in grey
    // levels, and next to the ClearType of every other window its strokes
    // looked thin and grainy. GDI draws with the system's own ClearType.
    //
    // DrawString leaves a sixth of the em free on each side; GDI does not,
    // so the box is narrowed by the same amount and nothing on the pages
    // moves. GDI has no transparency: a translucent ink falls back to GDI+,
    // and the controls mix their dimmed inks with Mix instead.
    public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat sf)
    {
        if (string.IsNullOrEmpty(s)) return;
        if (c.A < 255)
        {
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
            return;
        }
        float pad = EmPixels(g, f) / 6f;
        Rectangle box = Rectangle.Round(new RectangleF(r.X + pad, r.Y, Math.Max(0, r.Width - 2 * pad), r.Height));
        TextRenderer.DrawText(g, s, f, box, c, Flags(sf));
    }

    // The DrawString(text, font, brush, x, y) form: one line from a point,
    // never wrapped or cut.
    public static void Text(Graphics g, string s, Font f, Color c, float x, float y)
    {
        if (string.IsNullOrEmpty(s)) return;
        if (c.A < 255)
        {
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
            return;
        }
        Point at = Point.Round(new PointF(x + EmPixels(g, f) / 6f, y));
        TextRenderer.DrawText(g, s, f, at, c, BaseFlags | TextFormatFlags.SingleLine | TextFormatFlags.NoClipping);
    }

    // A dimmed ink already laid on its ground, for GDI, which cannot blend.
    public static Color Mix(Color ink, Color ground, int alpha)
    {
        float a = alpha / 255f;
        return Color.FromArgb(
            (int)Math.Round(ink.R * a + ground.R * (1 - a)),
            (int)Math.Round(ink.G * a + ground.G * (1 - a)),
            (int)Math.Round(ink.B * a + ground.B * (1 - a)));
    }

    const TextFormatFlags BaseFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
        | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.PreserveGraphicsTranslateTransform;

    static float EmPixels(Graphics g, Font f)
    {
        return f.Unit == GraphicsUnit.Pixel ? f.Size : f.SizeInPoints * g.DpiY / 72f;
    }

    public static TextFormatFlags Flags(StringFormat sf)
    {
        TextFormatFlags t = BaseFlags;
        if (sf == null) return t | TextFormatFlags.WordBreak;
        if (sf.Alignment == StringAlignment.Center) t |= TextFormatFlags.HorizontalCenter;
        else if (sf.Alignment == StringAlignment.Far) t |= TextFormatFlags.Right;
        if (sf.LineAlignment == StringAlignment.Center) t |= TextFormatFlags.VerticalCenter;
        else if (sf.LineAlignment == StringAlignment.Far) t |= TextFormatFlags.Bottom;
        if ((sf.FormatFlags & StringFormatFlags.NoWrap) != 0) t |= TextFormatFlags.SingleLine;
        else t |= TextFormatFlags.WordBreak;
        if (sf.Trimming == StringTrimming.EllipsisCharacter || sf.Trimming == StringTrimming.EllipsisWord)
            t |= TextFormatFlags.EndEllipsis;
        return t;
    }
}

// Line icons on a 24-unit grid, the same drawings as the design boards.
static class Icons
{
    public static void Draw(Graphics g, string name, RectangleF r, Color ink)
    {
        float s = Math.Min(r.Width, r.Height) / 24f;
        GraphicsState state = g.Save();
        g.TranslateTransform(r.X + (r.Width - 24 * s) / 2, r.Y + (r.Height - 24 * s) / 2);
        g.ScaleTransform(s, s);
        using (Pen p = new Pen(ink, 2f))
        using (SolidBrush b = new SolidBrush(ink))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            switch (name)
            {
                case "home":
                    g.FillPolygon(b, new PointF[] { new PointF(3, 11), new PointF(12, 4), new PointF(21, 11), new PointF(21, 20), new PointF(15, 20), new PointF(15, 14), new PointF(9, 14), new PointF(9, 20), new PointF(3, 20) });
                    break;
                case "bolt":
                    g.DrawPolygon(p, new PointF[] { new PointF(13, 3), new PointF(5, 14), new PointF(11, 14), new PointF(10, 21), new PointF(18, 10), new PointF(12, 10) });
                    break;
                case "fan":
                    g.DrawEllipse(p, 10, 10, 4, 4);
                    for (int i = 0; i < 3; i++)
                    {
                        GraphicsState blade = g.Save();
                        g.TranslateTransform(12, 12);
                        g.RotateTransform(i * 120);
                        g.DrawBezier(p, 0, -2, 1, -8, 6, -9, 5, -4);
                        g.DrawLine(p, 5, -4, 2, -1);
                        g.Restore(blade);
                    }
                    break;
                case "keyboard":
                    using (GraphicsPath k = PixelUi.Rounded(new RectangleF(2, 6, 20, 12), 2)) g.DrawPath(p, k);
                    foreach (float x in new float[] { 6, 10, 14, 18 }) g.FillEllipse(b, x - 1, 9, 2, 2);
                    g.DrawLine(p, 7, 14, 17, 14);
                    break;
                case "monitor":
                    using (GraphicsPath m = PixelUi.Rounded(new RectangleF(3, 4, 18, 12), 2)) g.DrawPath(p, m);
                    g.DrawLine(p, 8, 20, 16, 20); g.DrawLine(p, 12, 16, 12, 20);
                    break;
                case "sound":
                    g.DrawLine(p, 4, 10, 4, 14); g.DrawLine(p, 8, 6, 8, 18); g.DrawLine(p, 12, 9, 12, 15);
                    g.DrawLine(p, 16, 4, 16, 20); g.DrawLine(p, 20, 8, 20, 16);
                    break;
                case "chip":
                    using (GraphicsPath c = PixelUi.Rounded(new RectangleF(6, 6, 12, 12), 2)) g.DrawPath(p, c);
                    foreach (float v in new float[] { 9, 12, 15 })
                    { g.DrawLine(p, v, 3, v, 6); g.DrawLine(p, v, 18, v, 21); g.DrawLine(p, 3, v, 6, v); g.DrawLine(p, 18, v, 21, v); }
                    break;
                case "battery":
                    using (GraphicsPath bt = PixelUi.Rounded(new RectangleF(3, 7, 16, 10), 2)) g.DrawPath(p, bt);
                    g.DrawLine(p, 21, 10, 21, 14);
                    g.FillRectangle(b, 5.5f, 9.5f, 9, 5);
                    break;
                case "lock":
                    using (GraphicsPath l = PixelUi.Rounded(new RectangleF(5, 11, 14, 10), 2)) g.DrawPath(p, l);
                    g.DrawArc(p, 8, 3, 8, 8, 180, 180); g.DrawLine(p, 8, 7, 8, 11); g.DrawLine(p, 16, 7, 16, 11);
                    break;
                case "refresh":
                    g.DrawArc(p, 3, 3, 18, 18, 200, 290);
                    g.DrawLine(p, 3, 4, 3, 9); g.DrawLine(p, 3, 9, 8, 9);
                    break;
                case "sun":
                    g.DrawEllipse(p, 8, 8, 8, 8);
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        g.DrawLine(p, (float)(12 + Math.Cos(a) * 9), (float)(12 + Math.Sin(a) * 9),
                                      (float)(12 + Math.Cos(a) * 10.5), (float)(12 + Math.Sin(a) * 10.5));
                    }
                    break;
                case "check":
                    p.Width = 2.6f;
                    g.DrawLines(p, new PointF[] { new PointF(5, 12), new PointF(10, 17), new PointF(19, 7) });
                    break;
                case "chevron":
                    g.DrawLines(p, new PointF[] { new PointF(9, 6), new PointF(15, 12), new PointF(9, 18) });
                    break;
                case "open":
                    g.DrawLines(p, new PointF[] { new PointF(14, 4), new PointF(20, 4), new PointF(20, 10) });
                    g.DrawLine(p, 20, 4, 12, 12);
                    g.DrawLines(p, new PointF[] { new PointF(18, 14), new PointF(18, 20), new PointF(4, 20), new PointF(4, 6), new PointF(10, 6) });
                    break;
                case "plus":
                    g.DrawLine(p, 4, 12, 20, 12); g.DrawLine(p, 12, 4, 12, 20);
                    break;
                case "cup":
                    using (GraphicsPath cp = PixelUi.Rounded(new RectangleF(4, 9, 12, 11), 3)) g.DrawPath(p, cp);
                    g.DrawArc(p, 14, 11, 6, 6, 270, 180);
                    g.DrawLine(p, 8, 3, 8, 6); g.DrawLine(p, 12, 3, 12, 6);
                    break;
                case "disk":
                    using (GraphicsPath dk = PixelUi.Rounded(new RectangleF(3, 5, 18, 14), 3)) g.DrawPath(p, dk);
                    g.DrawLine(p, 7, 15, 12, 15); g.FillEllipse(b, 16, 14, 2, 2);
                    break;
                case "power":
                    g.DrawArc(p, 4, 5, 16, 16, 300, 300); g.DrawLine(p, 12, 3, 12, 12);
                    break;
                case "gpu":
                    using (GraphicsPath gp = PixelUi.Rounded(new RectangleF(2, 6, 20, 12), 2)) g.DrawPath(p, gp);
                    g.DrawEllipse(p, 9, 9, 6, 6);
                    break;
                case "graph":
                    g.DrawLines(p, new PointF[] { new PointF(3, 17), new PointF(8, 11), new PointF(12, 15), new PointF(20, 6) });
                    break;
                case "list":
                    g.DrawLine(p, 4, 7, 20, 7); g.DrawLine(p, 4, 12, 14, 12); g.DrawLine(p, 4, 17, 10, 17);
                    break;
                case "auto":
                    g.DrawEllipse(p, 4, 4, 16, 16); g.DrawLines(p, new PointF[] { new PointF(12, 8), new PointF(12, 12), new PointF(15, 14) });
                    break;
                case "mic":
                case "micoff":
                    using (GraphicsPath mc = PixelUi.Rounded(new RectangleF(9, 3, 6, 11), 3)) g.DrawPath(p, mc);
                    g.DrawArc(p, 5, 6, 14, 12, 0, 180);
                    g.DrawLine(p, 12, 18, 12, 21);
                    if (name == "micoff") g.DrawLine(p, 4, 4, 20, 20);
                    break;
                case "caps":
                    g.DrawPolygon(p, new PointF[] { new PointF(12, 4), new PointF(20, 12), new PointF(16, 12), new PointF(16, 16), new PointF(8, 16), new PointF(8, 12), new PointF(4, 12) });
                    g.DrawLine(p, 8, 20, 16, 20);
                    break;
                case "num":
                    g.DrawLine(p, 9, 4, 7, 20); g.DrawLine(p, 17, 4, 15, 20);
                    g.DrawLine(p, 4, 9, 20, 9); g.DrawLine(p, 4, 15, 20, 15);
                    break;
                case "camera":
                    using (GraphicsPath cb = PixelUi.Rounded(new RectangleF(3, 7, 18, 13), 3)) g.DrawPath(p, cb);
                    g.DrawEllipse(p, 8.5f, 10, 7, 7);
                    g.DrawLine(p, 9, 7, 10, 4); g.DrawLine(p, 10, 4, 14, 4); g.DrawLine(p, 14, 4, 15, 7);
                    break;
                case "plane":
                    g.DrawPolygon(p, new PointF[] {
                        new PointF(12, 2), new PointF(13.5f, 4), new PointF(13.5f, 9), new PointF(21, 14), new PointF(21, 16),
                        new PointF(13.5f, 13.5f), new PointF(13.5f, 18), new PointF(16, 20), new PointF(16, 21.5f),
                        new PointF(12, 20.5f), new PointF(8, 21.5f), new PointF(8, 20), new PointF(10.5f, 18),
                        new PointF(10.5f, 13.5f), new PointF(3, 16), new PointF(3, 14), new PointF(10.5f, 9),
                        new PointF(10.5f, 4) });
                    break;
                case "touchpad":
                    using (GraphicsPath tp = PixelUi.Rounded(new RectangleF(4, 4, 16, 16), 3)) g.DrawPath(p, tp);
                    g.DrawLine(p, 4, 15, 20, 15); g.DrawLine(p, 12, 15, 12, 20);
                    break;
                default:
                    g.DrawEllipse(p, 5, 5, 14, 14);
                    break;
            }
        }
        g.Restore(state);
    }
}

// Everything below draws itself; this holds what they share.
class PixelControl : Control
{
    public float Zoom = 1f;
    protected bool hovering;

    public PixelControl()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.SupportsTransparentBackColor, true);
    }

    protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovering = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected float Z(float v) { return v * Zoom; }
}

// A rounded surface: the pane, a card, a highlighted block. Controls placed
// inside it clear to its fill. An optional title sits at its top left.
class Surface : Panel
{
    public Func<Color> Fill = delegate { return Theme.Card; };
    public float Radius = 28;
    public string Title = "";
    public float TitleSize = 18;
    public bool TitleLarge;        // a page heading rather than a card label
    public float Zoom = 1f;

    public Surface()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(PixelUi.GroundOf(Parent));
        PixelUi.Fill(g, new RectangleF(0, 0, Width, Height), Radius * Zoom, Fill());
        if (!string.IsNullOrEmpty(Title))
        {
            using (Font f = TitleLarge ? PFont.Display(TitleSize * Zoom) : PFont.TextSemibold(TitleSize * Zoom))
                PixelUi.Text(g, Title, f, Theme.Text,
                             new RectangleF(TitlePad * Zoom, TitleTop * Zoom, Width - 2 * TitlePad * Zoom, TitleSize * 1.6f * Zoom),
                             PixelUi.Left(false));
        }
    }

    public float TitlePad = 24, TitleTop = 20;
}

// A navigation entry: coloured circle with its icon, title, subtitle, and
// the tonal pill when it is the page on screen.
class NavItem : PixelControl
{
    public string Glyph = "", Title = "", Subtitle = "";
    public Color IconBack = Color.FromArgb(12, 42, 79), IconInk = Color.FromArgb(168, 199, 250);
    public bool Active;

    public NavItem() { Cursor = Cursors.Hand; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF r = new RectangleF(0, 0, Width, Height);
        if (Active) PixelUi.Fill(g, r, Height / 2f, Theme.PrimaryContainer);
        else if (hovering) PixelUi.Fill(g, r, Height / 2f, Theme.Tile);

        float d = Z(36), x = Z(14);
        RectangleF circle = new RectangleF(x, (Height - d) / 2, d, d);
        using (SolidBrush b = new SolidBrush(Active ? Theme.Purple : IconBack)) g.FillEllipse(b, circle);
        RectangleF icon = circle; icon.Inflate(-Z(9), -Z(9));
        Icons.Draw(g, Glyph, icon, Active ? Theme.OnPrimary : IconInk);

        Color ink = Active ? Theme.OnPrimaryContainer : Theme.Text;
        float tx = x + d + Z(14);
        bool two = !string.IsNullOrEmpty(Subtitle);
        using (Font f = Active ? PFont.TextSemibold(Z(16)) : PFont.Text(Z(16)))
            PixelUi.Text(g, Title, f, ink,
                         new RectangleF(tx, two ? Height / 2f - Z(20) : 0, Width - tx - Z(8), two ? Z(22) : Height),
                         PixelUi.Left(!two));
        if (two)
            using (Font f = PFont.Text(Z(13)))
                PixelUi.Text(g, Subtitle, f, Active ? PixelUi.Mix(ink, Theme.PrimaryContainer, 210) : Theme.Faint,
                             new RectangleF(tx, Height / 2f + Z(1), Width - tx - Z(8), Z(20)), PixelUi.Left(false));
    }
}

// A Quick Settings tile. On: filled with the primary and fully rounded.
// Off: the tile surface with softer corners.
class Tile : PixelControl
{
    public string Glyph = "", Title = "", Subtitle = "";
    public bool On;
    public bool Busy;      // an action running (the cleaning cycle)

    public Tile() { Cursor = Cursors.Hand; }

    public void Set(bool on, string subtitle)
    {
        if (On != on || Subtitle != subtitle) { On = on; Subtitle = subtitle; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF r = new RectangleF(0, 0, Width, Height);
        bool lit = On || Busy;
        Color fill = !Enabled ? Theme.Divider : lit ? Theme.Purple : Theme.Tile;
        if (hovering && Enabled) fill = lit ? Color.FromArgb(225, fill) : Theme.Track;
        PixelUi.Fill(g, r, lit ? Height / 2f : Z(22), fill);

        Color ink = !Enabled ? Theme.Faint : lit ? Theme.OnPrimary : Theme.Text;
        float x = Z(18);
        Icons.Draw(g, Glyph, new RectangleF(x, (Height - Z(22)) / 2, Z(22), Z(22)), ink);
        float tx = x + Z(34);
        using (Font f = PFont.TextSemibold(Z(15)))
            PixelUi.Text(g, Title, f, ink, new RectangleF(tx, Height / 2f - Z(20), Width - tx - Z(12), Z(21)), PixelUi.Left(false));
        using (Font f = PFont.Text(Z(13)))
            PixelUi.Text(g, Subtitle, f, lit ? ink : Theme.Faint,
                         new RectangleF(tx, Height / 2f + Z(1), Width - tx - Z(12), Z(19)), PixelUi.Left(false));
    }
}

// A row of separate pill buttons, one of them chosen: the chosen one filled
// with the accent and ticked, the others on the tile colour. Separate pills
// with a gap read as buttons; the old joined segments read as a bar.
class ButtonGroup : PixelControl
{
    public string[] Items = new string[0];
    public int Selected = -1;
    public float Gap = 8;
    public float FontSize = 15;
    public event EventHandler<int> Chosen;
    int hot = -1;

    public ButtonGroup() { Cursor = Cursors.Hand; }

    RectangleF[] Cells()
    {
        int n = Items.Length;
        RectangleF[] cells = new RectangleF[n];
        if (n == 0) return cells;
        float weightSum = 0;
        for (int i = 0; i < n; i++) weightSum += i == Selected ? 1.15f : 1f;
        float room = Width - Z(Gap) * (n - 1);
        float x = 0;
        for (int i = 0; i < n; i++)
        {
            float w = room * (i == Selected ? 1.15f : 1f) / weightSum;
            cells[i] = new RectangleF(x, 0, w, Height);
            x += w + Z(Gap);
        }
        return cells;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        RectangleF[] cells = Cells();
        int h = -1;
        for (int i = 0; i < cells.Length; i++) if (cells[i].Contains(e.Location)) h = i;
        if (h != hot) { hot = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (!Enabled) return;
        RectangleF[] cells = Cells();
        for (int i = 0; i < cells.Length; i++)
            if (cells[i].Contains(e.Location))
            {
                if (Chosen != null) Chosen(this, i);
                return;
            }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF[] cells = Cells();
        for (int i = 0; i < cells.Length; i++)
        {
            RectangleF c = cells[i];
            bool sel = i == Selected;
            Color fill = !Enabled ? Theme.Divider : sel ? Theme.Purple : i == hot ? Theme.Track : Theme.Tile;
            PixelUi.Fill(g, c, c.Height / 2f, fill);
            Color ink = !Enabled ? Theme.Faint : sel ? Theme.OnPrimary : Theme.Text;
            using (Font f = PFont.TextSemibold(Z(FontSize)))
            {
                float tw = g.MeasureString(Items[i], f).Width, iw = Z(16), gap = Z(6);
                bool tick = sel && tw + iw + gap + Z(20) < c.Width;
                if (tick)
                {
                    float x = c.X + (c.Width - tw - iw - gap) / 2;
                    Icons.Draw(g, "check", new RectangleF(x, c.Y + (c.Height - iw) / 2, iw, iw), ink);
                    PixelUi.Text(g, Items[i], f, ink, new RectangleF(x + iw + gap, c.Y, tw + Z(4), c.Height), PixelUi.Left(true));
                }
                else PixelUi.Text(g, Items[i], f, ink, c, PixelUi.Center());
            }
        }
    }
}

// Choice chips as filled pills: the chosen one in the accent with a tick,
// the others on the tile colour. The old outlined chips were thin lines on
// the card and hard to read at a glance.
class Chips : PixelControl
{
    public string[] Items = new string[0];
    public int Selected = -1;
    public float ChipHeight = 36;
    public event EventHandler<int> Chosen;
    int hot = -1;

    public Chips() { Cursor = Cursors.Hand; }

    List<RectangleF> Cells(Graphics g)
    {
        List<RectangleF> list = new List<RectangleF>();
        float x = 0, y = 0, h = Z(ChipHeight);
        using (Font f = PFont.TextSemibold(Z(14)))
            for (int i = 0; i < Items.Length; i++)
            {
                float w = g.MeasureString(Items[i], f).Width + Z(30) + (i == Selected ? Z(22) : 0);
                if (x > 0 && x + w > Width) { x = 0; y += h + Z(8); }
                list.Add(new RectangleF(x, y, w, h));
                x += w + Z(8);
            }
        return list;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = -1;
        using (Graphics g = CreateGraphics())
        {
            List<RectangleF> cells = Cells(g);
            for (int i = 0; i < cells.Count; i++) if (cells[i].Contains(e.Location)) h = i;
        }
        if (h != hot) { hot = h; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (!Enabled) return;
        using (Graphics g = CreateGraphics())
        {
            List<RectangleF> cells = Cells(g);
            for (int i = 0; i < cells.Count; i++)
                if (cells[i].Contains(e.Location)) { if (Chosen != null) Chosen(this, i); return; }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        List<RectangleF> cells = Cells(g);
        for (int i = 0; i < cells.Count; i++)
        {
            RectangleF c = cells[i];
            bool sel = i == Selected;
            Color fill = !Enabled ? Theme.Divider : sel ? Theme.Purple : i == hot ? Theme.Track : Theme.Tile;
            PixelUi.Fill(g, c, c.Height / 2f, fill);
            Color ink = !Enabled ? Theme.Faint : sel ? Theme.OnPrimary : Theme.Text;
            float tx = c.X + Z(15);
            if (sel)
            {
                Icons.Draw(g, "check", new RectangleF(tx - Z(2), c.Y + (c.Height - Z(16)) / 2, Z(16), Z(16)), ink);
                tx += Z(22);
            }
            using (Font f = PFont.TextSemibold(Z(14)))
                PixelUi.Text(g, Items[i], f, ink, new RectangleF(tx, c.Y, c.Right - tx - Z(8), c.Height), PixelUi.Left(true));
        }
    }
}

// The expressive slider: a thick track split by a thin handle bar, the
// value above on the right, the range under the ends.
class ESlider : PixelControl
{
    public string Caption = "", Unit = "";
    public int Min = 0, Max = 100, Step = 1, Value = 50;
    public bool ShowRange = true;
    public event EventHandler<int> ValueChanged;
    bool dragging;

    public bool Dragging { get { return dragging; } }

    public ESlider() { Cursor = Cursors.Hand; }

    public void SetValue(int v)
    {
        v = Snap(v);
        if (v != Value) { Value = v; Invalidate(); }
    }

    int Snap(int v)
    {
        v = Math.Max(Min, Math.Min(Max, v));
        if (Step > 1) v = Math.Min(Max, Min + (int)Math.Round((double)(v - Min) / Step) * Step);
        return v;
    }

    RectangleF Track() { return new RectangleF(0, Z(34), Width, Z(40)); }

    void FromMouse(int x)
    {
        float frac = Math.Max(0, Math.Min(1, x / (float)Math.Max(1, Width)));
        int v = Snap(Min + (int)Math.Round(frac * (Max - Min)));
        if (v != Value) { Value = v; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { dragging = true; FromMouse(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) FromMouse(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging) { dragging = false; if (ValueChanged != null) ValueChanged(this, Value); }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        using (Font f = PFont.Text(Z(15)))
            PixelUi.Text(g, Caption, f, Enabled ? Theme.Text : Theme.Faint, new RectangleF(0, 0, Width * 0.7f, Z(22)), PixelUi.Left(false));
        using (Font f = PFont.TextSemibold(Z(15)))
            PixelUi.Text(g, Enabled ? Value + (Unit.Length > 0 ? " " + Unit : "") : "--", f, Enabled ? Theme.Text : Theme.Faint,
                         new RectangleF(0, 0, Width, Z(22)), PixelUi.Right(false));

        RectangleF t = Track();
        float frac = Max > Min ? (Value - Min) / (float)(Max - Min) : 0;
        float bar = Z(4), gap = Z(6), h = Z(16);
        float hx = Math.Max(bar / 2, Math.Min(Width - bar / 2, frac * Width));
        float cy = t.Y + t.Height / 2;
        Color active = Enabled ? Theme.Purple : Theme.Outline;

        if (hx - bar / 2 - gap > 0)
            using (GraphicsPath p = PixelUi.Rounded(new RectangleF(0, cy - h / 2, hx - bar / 2 - gap, h), h / 2, Z(2), Z(2), h / 2))
            using (SolidBrush b = new SolidBrush(active)) g.FillPath(b, p);
        if (hx + bar / 2 + gap < Width)
            using (GraphicsPath p = PixelUi.Rounded(new RectangleF(hx + bar / 2 + gap, cy - h / 2, Width - (hx + bar / 2 + gap), h), Z(2), h / 2, h / 2, Z(2)))
            using (SolidBrush b = new SolidBrush(Theme.Track)) g.FillPath(b, p);
        PixelUi.Fill(g, new RectangleF(hx - bar / 2, t.Y, bar, t.Height), bar / 2, active);

        if (ShowRange)
            using (Font f = PFont.Text(Z(12)))
            {
                RectangleF under = new RectangleF(0, t.Bottom + Z(4), Width, Z(18));
                PixelUi.Text(g, Min + (Unit.Length > 0 ? " " + Unit : ""), f, Theme.Outline, under, PixelUi.Left(false));
                PixelUi.Text(g, Max + (Unit.Length > 0 ? " " + Unit : ""), f, Theme.Outline, under, PixelUi.Right(false));
            }
    }
}

// The Quick Settings brightness bar: a thick pill whose filled part carries
// an icon and the value.
class PillSlider : PixelControl
{
    public string Glyph = "sun";
    public int Min = 0, Max = 100, Value = 50;
    public Func<int, string> Label = delegate(int v) { return v.ToString(); };
    public event EventHandler<int> ValueChanged;
    bool dragging;

    public bool Dragging { get { return dragging; } }

    public PillSlider() { Cursor = Cursors.Hand; }

    public void SetValue(int v)
    {
        v = Math.Max(Min, Math.Min(Max, v));
        if (v != Value) { Value = v; Invalidate(); }
    }

    void FromMouse(int x)
    {
        float frac = Math.Max(0, Math.Min(1, x / (float)Math.Max(1, Width)));
        SetValue(Min + (int)Math.Round(frac * (Max - Min)));
    }

    protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { dragging = true; FromMouse(e.X); } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (dragging) FromMouse(e.X); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging) { dragging = false; if (ValueChanged != null) ValueChanged(this, Value); }
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF r = new RectangleF(0, 0, Width, Height);
        float radius = Height / 2f;
        PixelUi.Fill(g, r, radius, Theme.Tile);
        float frac = Max > Min ? (Value - Min) / (float)(Max - Min) : 0;
        float w = Math.Max(Height, frac * Width);
        Color fill = Enabled ? Theme.PrimaryContainer : Theme.Track;
        Color ink = Enabled ? Theme.OnPrimaryContainer : Theme.Faint;
        PixelUi.Fill(g, new RectangleF(0, 0, w, Height), radius, fill);
        Icons.Draw(g, Glyph, new RectangleF(Z(18), (Height - Z(22)) / 2, Z(22), Z(22)), ink);
        string label = Enabled ? Label(Value) : "--";
        using (Font f = PFont.Text(Z(15)))
        {
            float tw = g.MeasureString(label, f).Width;
            bool inside = w - Z(20) - tw > Z(52);
            RectangleF where = inside ? new RectangleF(0, 0, w - Z(20), Height) : new RectangleF(0, 0, Width - Z(20), Height);
            PixelUi.Text(g, label, f, inside ? ink : Theme.Text, where, PixelUi.Right(true));
        }
    }
}

// One row of a grouped list. Rows of a group touch with a thin gap and only
// the group's outer corners are fully rounded.
enum RowPosition { Single, First, Middle, Last }
enum RowTrailing { None, Chevron, Switch, Button, Value }

class ListRow : PixelControl
{
    public string Title = "", Subtitle = "", TrailingText = "";
    public string Glyph = "";
    public RowPosition Position = RowPosition.Single;
    public RowTrailing Trailing = RowTrailing.None;
    public bool On;
    public bool Destructive;
    public bool Raised;      // inside a card: one surface step up, so the rows still read as rows
    public event EventHandler Activated;       // the row, its chevron or its button
    public event EventHandler<bool> Toggled;   // the switch

    public ListRow() { }

    public void Set(string subtitle, bool on, string trailing)
    {
        if (Subtitle != subtitle || On != on || TrailingText != trailing)
        { Subtitle = subtitle; On = on; TrailingText = trailing; Invalidate(); }
    }

    bool Interactive { get { return Trailing != RowTrailing.None && Trailing != RowTrailing.Value; } }

    RectangleF ButtonRect(Graphics g)
    {
        using (Font f = PFont.TextSemibold(Z(14)))
        {
            float w = g.MeasureString(TrailingText, f).Width + Z(36);
            return new RectangleF(Width - Z(20) - w, (Height - Z(40)) / 2, w, Z(40));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = Interactive && Enabled ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (!Enabled) return;
        if (Trailing == RowTrailing.Switch)
        {
            On = !On; Invalidate();
            if (Toggled != null) Toggled(this, On);
        }
        else if (Trailing == RowTrailing.Button)
        {
            using (Graphics g = CreateGraphics())
                if (ButtonRect(g).Contains(e.Location) && Activated != null) Activated(this, EventArgs.Empty);
        }
        else if (Trailing == RowTrailing.Chevron && Activated != null) Activated(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        float big = Z(24), small = Z(4);
        float tl = Position == RowPosition.Single || Position == RowPosition.First ? big : small;
        float bl = Position == RowPosition.Single || Position == RowPosition.Last ? big : small;
        bool hot = hovering && Interactive && Enabled && Trailing != RowTrailing.Button;
        Color fill = Raised ? (hot ? Theme.Track : Theme.Tile) : (hot ? Theme.Tile : Theme.Card);
        using (GraphicsPath p = PixelUi.Rounded(new RectangleF(0, 0, Width, Height), tl, tl, bl, bl))
        using (SolidBrush b = new SolidBrush(fill))
            g.FillPath(b, p);

        float x = Z(20);
        if (Glyph.Length > 0)
        {
            Icons.Draw(g, Glyph, new RectangleF(x, (Height - Z(22)) / 2, Z(22), Z(22)), Theme.Faint);
            x += Z(38);
        }

        float right = Width - Z(20);
        if (Trailing == RowTrailing.Switch) right -= Z(64);
        else if (Trailing == RowTrailing.Chevron) right -= Z(28);
        else if (Trailing == RowTrailing.Button) right -= ButtonRect(g).Width + Z(12);
        else if (Trailing == RowTrailing.Value && TrailingText.Length > 0)
            using (Font f = PFont.Text(Z(16)))
                right -= Math.Min(Width * 0.5f, g.MeasureString(TrailingText, f).Width + Z(12));

        bool two = !string.IsNullOrEmpty(Subtitle);
        using (Font f = PFont.Text(Z(16)))
            PixelUi.Text(g, Title, f, Enabled ? Theme.Text : Theme.Faint,
                         new RectangleF(x, two ? Height / 2f - Z(21) : 0, right - x, two ? Z(22) : Height), PixelUi.Left(!two));
        if (two)
            using (Font f = PFont.Text(Z(13.5f)))
                PixelUi.Text(g, Subtitle, f, Theme.Faint, new RectangleF(x, Height / 2f + Z(1), right - x, Z(20)), PixelUi.Left(false));

        switch (Trailing)
        {
            case RowTrailing.Chevron:
                Icons.Draw(g, "chevron", new RectangleF(Width - Z(40), (Height - Z(20)) / 2, Z(20), Z(20)), Theme.Faint);
                break;
            case RowTrailing.Value:
                using (Font f = PFont.Text(Z(16)))
                    PixelUi.Text(g, TrailingText, f, Theme.Text, new RectangleF(x, 0, Width - Z(20) - x, Height), PixelUi.Right(true));
                break;
            case RowTrailing.Button:
                RectangleF br = ButtonRect(g);
                PixelUi.Fill(g, br, br.Height / 2, Destructive ? Theme.TertiaryContainer : Theme.SecondaryContainer);
                using (Font f = PFont.TextSemibold(Z(14)))
                    PixelUi.Text(g, TrailingText, f, Destructive ? Theme.OnTertiaryContainer : Theme.OnSecondaryContainer, br, PixelUi.Center());
                break;
            case RowTrailing.Switch:
                DrawSwitch(g, new RectangleF(Width - Z(20) - Z(52), (Height - Z(32)) / 2, Z(52), Z(32)), On, Enabled, Zoom);
                break;
        }
    }

    // The Material switch: an outlined track with a small thumb when off,
    // a filled track with a large thumb and a check when on.
    public static void DrawSwitch(Graphics g, RectangleF r, bool on, bool enabled, float zoom)
    {
        float radius = r.Height / 2;
        if (on && enabled)
        {
            PixelUi.Fill(g, r, radius, Theme.Purple);
            float d = 24 * zoom;
            RectangleF thumb = new RectangleF(r.Right - d - 4 * zoom, r.Y + (r.Height - d) / 2, d, d);
            using (SolidBrush b = new SolidBrush(Theme.OnPrimary)) g.FillEllipse(b, thumb);
            thumb.Inflate(-5 * zoom, -5 * zoom);
            Icons.Draw(g, "check", thumb, Theme.Purple);
        }
        else
        {
            PixelUi.Fill(g, r, radius, Theme.Track);
            using (GraphicsPath p = PixelUi.Rounded(new RectangleF(r.X + zoom, r.Y + zoom, r.Width - 2 * zoom, r.Height - 2 * zoom), radius - zoom))
            using (Pen pen = new Pen(enabled ? Theme.Outline : Theme.Divider, 2 * zoom))
                g.DrawPath(pen, p);
            float d = 16 * zoom;
            using (SolidBrush b = new SolidBrush(enabled ? Theme.Outline : Theme.Divider))
                g.FillEllipse(b, r.X + 8 * zoom, r.Y + (r.Height - d) / 2, d, d);
        }
    }
}

// A button in one of the Material kinds.
enum ButtonKind { Filled, Tonal, Outlined, Text }

class PButton : PixelControl
{
    public string Caption = "", Glyph = "";
    public ButtonKind Kind = ButtonKind.Filled;

    public PButton() { Cursor = Cursors.Hand; }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF r = new RectangleF(0, 0, Width, Height);
        float radius = Height / 2f;
        Color ink;
        switch (Kind)
        {
            case ButtonKind.Filled:
                PixelUi.Fill(g, r, radius, !Enabled ? Theme.Divider : hovering ? Color.FromArgb(225, Theme.Purple) : Theme.Purple);
                ink = Enabled ? Theme.OnPrimary : Theme.Faint;
                break;
            case ButtonKind.Tonal:
                PixelUi.Fill(g, r, radius, !Enabled ? Theme.Divider : hovering ? Theme.Track : Theme.SecondaryContainer);
                ink = Enabled ? Theme.OnSecondaryContainer : Theme.Faint;
                break;
            case ButtonKind.Outlined:
                if (hovering && Enabled) PixelUi.Fill(g, r, radius, Theme.Tile);
                using (GraphicsPath p = PixelUi.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), radius))
                using (Pen pen = new Pen(Theme.Outline)) g.DrawPath(pen, p);
                ink = Enabled ? Theme.Purple : Theme.Faint;
                break;
            default:
                if (hovering && Enabled) PixelUi.Fill(g, r, radius, Theme.Tile);
                ink = Enabled ? Theme.Purple : Theme.Faint;
                break;
        }
        using (Font f = PFont.TextSemibold(Z(15)))
        {
            if (Glyph.Length > 0)
            {
                float tw = g.MeasureString(Caption, f).Width, iw = Z(18), gap = Z(8);
                float x = (Width - tw - iw - gap) / 2;
                PixelUi.Text(g, Caption, f, ink, new RectangleF(x, 0, tw + Z(4), Height), PixelUi.Left(true));
                Icons.Draw(g, Glyph, new RectangleF(x + tw + gap, (Height - iw) / 2, iw, iw), ink);
            }
            else PixelUi.Text(g, Caption, f, ink, r, PixelUi.Center());
        }
    }
}

// Plain text on a surface: page notes, section labels, captions.
class PText : PixelControl
{
    public float TextSize = 14;
    public bool Semibold, Display, Wrap;
    public Func<Color> Ink = delegate { return Theme.Faint; };
    public StringAlignment Align = StringAlignment.Near;

    public PText() { }

    public void Say(string s) { if (Text != s) { Text = s; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        StringFormat f = Wrap ? new StringFormat() : PixelUi.Left(false);
        f.Alignment = Align;
        f.Trimming = StringTrimming.EllipsisWord;
        using (Font font = Display ? PFont.Display(Z(TextSize)) : Semibold ? PFont.TextSemibold(Z(TextSize)) : PFont.Text(Z(TextSize)))
            PixelUi.Text(g, Text, font, Ink(), new RectangleF(0, 0, Width, Height), f);
    }
}

// The glance at the top of a page: a caption, one large word in the
// primary colour, and figures on the right.
class Glance : PixelControl
{
    public string Caption = "", Headline = "--";
    public string[] Values = new string[0], Labels = new string[0];
    public float HeadlineSize = 72;
    public bool ShowLogo;

    public Glance() { }

    public void Set(string caption, string headline, string[] values, string[] labels)
    {
        Caption = caption; Headline = headline; Values = values; Labels = labels;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        float hs = Z(HeadlineSize);
        using (Font f = PFont.Text(Z(16)))
            PixelUi.Text(g, Caption, f, Theme.Faint, new RectangleF(0, 0, Width, Z(22)), PixelUi.Left(false));
        float right = Width;
        for (int i = Values.Length - 1; i >= 0; i--)
        {
            float w;
            using (Font f = PFont.Display(Z(40))) w = Math.Max(g.MeasureString(Values[i], f).Width, Z(56));
            RectangleF col = new RectangleF(right - w, Height - Z(64), w, Z(44));
            using (Font f = PFont.Display(Z(40))) PixelUi.Text(g, Values[i], f, Theme.Text, col, PixelUi.Right(false));
            using (Font f = PFont.Text(Z(14)))
                PixelUi.Text(g, i < Labels.Length ? Labels[i] : "", f, Theme.Faint,
                             new RectangleF(right - w, Height - Z(20), w, Z(20)), PixelUi.Right(false));
            right -= w + Z(28);
        }
        if (ShowLogo)
        {
            // In the room left of the readings, never under them.
            float d = Math.Min(Math.Min(Height - Z(30), Z(56)), right + Z(12));
            if (d >= Z(24)) AnankeLogo.Draw(g, new RectangleF(0, Height - d - Z(8), d, d));
            return;
        }
        using (Font f = PFont.Display(hs))
            PixelUi.Text(g, Headline, f, Theme.Purple, new RectangleF(-Z(4), Z(24), right, hs * 1.3f), PixelUi.Left(false));
    }
}

// The program's mark - three open rings round a point, as in logo.png -
// drawn rather than pasted, so it takes the theme's colours: the accent
// running into the tertiary tone, the way the picture runs violet to pink.
static class AnankeLogo
{
    public static void Draw(Graphics g, RectangleF r)
    {
        float s = Math.Min(r.Width, r.Height);
        float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        SmoothingMode before = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (LinearGradientBrush ink = new LinearGradientBrush(
                   new PointF(cx - s / 2, cy - s / 2), new PointF(cx + s / 2, cy + s / 2), Theme.Purple, Theme.Tertiary))
        using (Pen p = new Pen(ink, s * 0.065f))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            // Radius, where the ring starts and how far it goes (degrees,
            // clockwise from three o'clock), measured off the picture.
            Ring(g, p, cx, cy, s * 0.39f, 141, 260);
            Ring(g, p, cx, cy, s * 0.29f, 260, 262);
            Ring(g, p, cx, cy, s * 0.185f, 18, 260);
        }
        float dot = s * 0.07f;
        using (SolidBrush b = new SolidBrush(Theme.Text))
            g.FillEllipse(b, cx - dot / 2, cy - dot / 2, dot, dot);
        g.SmoothingMode = before;
    }

    static void Ring(Graphics g, Pen p, float cx, float cy, float radius, float start, float sweep)
    {
        g.DrawArc(p, cx - radius, cy - radius, radius * 2, radius * 2, start, sweep);
    }
}

// A live reading as the wavy progress bar of Material Expressive: the filled
// part undulates, the rest is a flat track.
class WavyBar : PixelControl
{
    public string Caption = "", Value = "--";
    public float Fraction = -1;

    public WavyBar() { }

    public void Set(string value, float fraction)
    {
        if (Value != value || Math.Abs(Fraction - fraction) > 0.002f) { Value = value; Fraction = fraction; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        using (Font f = PFont.Text(Z(14)))
            PixelUi.Text(g, Caption, f, Theme.Faint, new RectangleF(0, 0, Width, Z(20)), PixelUi.Left(false));
        using (Font f = PFont.TextSemibold(Z(14)))
            PixelUi.Text(g, Value, f, Theme.Text, new RectangleF(0, 0, Width, Z(20)), PixelUi.Right(false));

        float y = Z(34), amp = Z(3), wave = Z(9);
        float end = Fraction < 0 ? 0 : Math.Max(Z(6), Math.Min(1, Fraction) * Width);
        using (Pen track = new Pen(Theme.Track, Z(4)))
        {
            track.StartCap = track.EndCap = LineCap.Round;
            if (end + Z(8) < Width) g.DrawLine(track, end + Z(8), y, Width - Z(2), y);
        }
        if (end > 0)
        {
            List<PointF> pts = new List<PointF>();
            for (float x = Z(2); x <= end; x += Z(1.5f))
                pts.Add(new PointF(x, y + (float)Math.Sin(x / wave * Math.PI) * amp));
            if (pts.Count > 1)
                using (Pen p = new Pen(Theme.Purple, Z(4)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, pts.ToArray());
                }
        }
    }
}

// The battery as a tall rounded cell that fills from the bottom.
class BatteryGauge : PixelControl
{
    public int Percent = -1;
    public bool Charging;

    public BatteryGauge() { }

    public void Set(int percent, bool charging)
    {
        if (Percent != percent || Charging != charging) { Percent = percent; Charging = charging; Invalidate(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        RectangleF r = new RectangleF(0, 0, Width, Height);
        float radius = Z(16);
        PixelUi.Fill(g, r, radius, Theme.Tile);
        if (Percent >= 0)
        {
            float h = Math.Max(radius * 2, Height * Math.Min(100, Percent) / 100f);
            Color fill = Percent <= 15 && !Charging ? Theme.Red : Theme.Purple;
            PixelUi.Fill(g, new RectangleF(0, Height - h, Width, h), radius, fill);
        }
        if (Charging)
            Icons.Draw(g, "bolt", new RectangleF((Width - Z(24)) / 2, (Height - Z(24)) / 2, Z(24), Z(24)), Theme.OnPrimary);
    }
}

// Windows 11's flyout motion for the program's small windows: in from a
// little below with a fade and a strong deceleration, out quicker the other
// way. Off when Windows' "Animation effects" is off - the setting Windows
// itself obeys.
class Motion
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SystemParametersInfo(int action, int param, ref int value, int ini);

    const int SPI_GETCLIENTAREAANIMATION = 0x1042;

    public static bool Enabled
    {
        get
        {
            int on = 1;
            try { SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, ref on, 0); } catch { }
            return on != 0;
        }
    }

    // Windows' decelerate curve, close enough: fast at first, settling
    // gently. And its mirror for leaving.
    public static double EaseOut(double t) { t = Math.Max(0, Math.Min(1, t)); return 1 - Math.Pow(1 - t, 5); }
    public static double EaseIn(double t) { t = Math.Max(0, Math.Min(1, t)); return t * t * t; }

    public const int IN_MS = 260, OUT_MS = 150;

    readonly Form form;
    readonly Timer tick = new Timer { Interval = 10 };
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    int restY, rise;
    double fromOpacity;
    bool entering;
    Action finished;

    public Motion(Form form)
    {
        this.form = form;
        tick.Tick += delegate { Step(); };
    }

    public bool Running { get { return tick.Enabled; } }
    public bool Leaving { get { return tick.Enabled && !entering; } }

    // Shows the form where it already stands, coming up into that place.
    public void In(int risePx)
    {
        restY = form.Top;
        rise = risePx;
        finished = null;
        if (!Enabled)
        {
            tick.Stop();
            form.Opacity = 1;
            if (!form.Visible) form.Show();
            return;
        }
        // From where it is if it was on its way out; from nothing otherwise.
        fromOpacity = form.Visible ? form.Opacity : 0;
        if (fromOpacity >= 1 && !Leaving) { tick.Stop(); return; }
        entering = true;
        form.Opacity = fromOpacity;
        form.Top = restY + (int)Math.Round(rise * (1 - fromOpacity));
        if (!form.Visible) form.Show();
        clock.Restart();
        tick.Start();
    }

    // Hides the form after sinking it out of sight; done runs once hidden.
    public void Out(Action done)
    {
        if (!form.Visible) { if (done != null) done(); return; }
        if (Leaving) { finished = done; return; }
        if (!Enabled)
        {
            tick.Stop();
            form.Hide();
            if (done != null) done();
            return;
        }
        if (!Running) restY = form.Top;
        entering = false;
        finished = done;
        fromOpacity = form.Opacity;
        clock.Restart();
        tick.Start();
    }

    void Step()
    {
        if (entering)
        {
            double k = EaseOut(clock.Elapsed.TotalMilliseconds / IN_MS);
            form.Opacity = fromOpacity + (1 - fromOpacity) * k;
            form.Top = restY + (int)Math.Round(rise * (1 - fromOpacity) * (1 - k));
            if (k >= 1) { tick.Stop(); form.Opacity = 1; form.Top = restY; }
        }
        else
        {
            double k = EaseIn(clock.Elapsed.TotalMilliseconds / OUT_MS);
            form.Opacity = fromOpacity * (1 - k);
            form.Top = restY + (int)Math.Round(rise * 0.5 * k);
            if (k >= 1)
            {
                tick.Stop();
                form.Hide();
                form.Top = restY;
                Action done = finished;
                finished = null;
                if (done != null) done();
            }
        }
    }
}

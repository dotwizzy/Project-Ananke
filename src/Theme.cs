// Theme.cs - palette and hand-drawn chrome.
//
// WinForms has nothing resembling the look this project wants, so the pieces
// that matter - rings, pills, cards - are drawn with GDI+. What comes back is
// a native window that scales by itself and weighs a fraction.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

static class Theme
{
    // Not constants: the palette turns over with the Windows theme. Every
    // colour below is a role in a tonal scheme built from the Windows accent
    // (see Tonal) - the Material "dynamic colour" idea with Windows as the
    // wallpaper. Surfaces carry a trace of the accent's hue, containers a
    // little more, and each colour that text sits on has its own "on" colour
    // chosen for contrast rather than a white that fails on pale accents.
    public static Color Seed       = Color.FromArgb(0, 120, 212);
    public static Color Background = Color.FromArgb(18, 19, 22);
    public static Color Card       = Color.FromArgb(30, 31, 35);
    public static Color Edge       = Color.FromArgb(68, 71, 79);
    public static Color Text       = Color.FromArgb(227, 226, 230);
    public static Color Faint      = Color.FromArgb(196, 198, 208);
    public static Color Purple     = Color.FromArgb(168, 199, 250);   // the primary; the name is kept for its callers
    public static Color AccentSoft = Color.FromArgb(211, 227, 253);
    public static Color AccentStrong = Color.FromArgb(124, 172, 248);

    public static Color OnPrimary          = Color.FromArgb(6, 46, 111);
    public static Color PrimaryContainer   = Color.FromArgb(8, 66, 160);
    public static Color OnPrimaryContainer = Color.FromArgb(211, 227, 253);
    public static Color SecondaryContainer   = Color.FromArgb(62, 71, 89);
    public static Color OnSecondaryContainer = Color.FromArgb(218, 226, 249);
    public static Color Tertiary             = Color.FromArgb(214, 186, 255);
    public static Color TertiaryContainer    = Color.FromArgb(88, 62, 91);
    public static Color OnTertiaryContainer  = Color.FromArgb(255, 214, 250);
    public static Color Outline    = Color.FromArgb(142, 144, 153);
    public static Color Pane       = Color.FromArgb(26, 27, 31);    // the page behind the cards

    // Tints derived from the theme rather than numbers scattered through the
    // controls: these are the same surfaces - tracks, rows, selections, the
    // sidebar - and they all have to flip together when Windows goes light.
    public static Color Tile      = Color.FromArgb(40, 42, 47);   // surface container high
    public static Color Track     = Color.FromArgb(51, 53, 58);   // empty rings and bars
    public static Color RowName   = Color.FromArgb(227, 226, 230);
    public static Color Divider   = Color.FromArgb(40, 42, 47);
    public static Color Selected  = Color.FromArgb(62, 71, 89);   // chosen pill
    public static Color Sidebar   = Color.FromArgb(18, 19, 22);
    public static Color SidebarOn = Color.FromArgb(8, 66, 160);   // active icon
    public static Color Ring      = Color.FromArgb(168, 199, 250);

    public static void Apply(bool light, Color accent)
    {
        Seed = accent;
        Tonal.Scheme s = Tonal.Build(accent, !light);

        Background = s.Surface;
        Pane       = s.SurfaceContainerLow;
        Sidebar    = s.Surface;
        Card       = s.SurfaceContainer;
        Tile       = s.SurfaceContainerHigh;
        Track      = s.SurfaceContainerHighest;
        Divider    = s.SurfaceContainerHigh;
        Edge       = s.OutlineVariant;
        Outline    = s.Outline;
        Text       = s.OnSurface;
        RowName    = s.OnSurface;
        Faint      = s.OnSurfaceVariant;

        Purple             = s.Primary;
        OnPrimary          = s.OnPrimary;
        PrimaryContainer   = s.PrimaryContainer;
        OnPrimaryContainer = s.OnPrimaryContainer;
        SecondaryContainer   = s.SecondaryContainer;
        OnSecondaryContainer = s.OnSecondaryContainer;
        Tertiary             = s.Tertiary;
        TertiaryContainer    = s.TertiaryContainer;
        OnTertiaryContainer  = s.OnTertiaryContainer;

        // The older names, now roles: a soft and a strong companion to the
        // primary, the selection pill and the active sidebar tile.
        AccentSoft   = s.Tertiary;
        AccentStrong = s.PrimaryStrong;
        Cyan         = AccentSoft;
        Magenta      = AccentStrong;
        Selected     = s.SecondaryContainer;
        SidebarOn    = s.PrimaryContainer;
        Ring         = s.Primary;
    }

    // The Windows high-contrast colours, role by role.
    public static void ApplyHighContrast()
    {
        Background = Sidebar = Card = Tile = Pane = SystemColors.Window;
        Track = Divider = SystemColors.Control;
        Edge = Outline = SystemColors.WindowText;
        Text = RowName = SystemColors.WindowText;
        Faint = SystemColors.GrayText;
        Purple = Ring = AccentSoft = AccentStrong = Cyan = Magenta = SystemColors.Highlight;
        OnPrimary = SystemColors.HighlightText;
        PrimaryContainer = SidebarOn = Selected = SecondaryContainer = TertiaryContainer = SystemColors.Highlight;
        OnPrimaryContainer = OnSecondaryContainer = OnTertiaryContainer = SystemColors.HighlightText;
        Tertiary = SystemColors.Highlight;
    }

    // Mixes two colours: 0 keeps all of the first, 1 all of the second.
    static Color Blend(Color a, Color b, double amount)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * amount),
                              (int)(a.G + (b.G - a.G) * amount),
                              (int)(a.B + (b.B - a.B) * amount));
    }

    // Legacy names retained for controls already using them; they are now
    // tonal variants of the Windows accent instead of unrelated colours.
    public static Color Magenta = AccentStrong;
    public static Color Cyan    = AccentSoft;
    public static readonly Color Amber   = Color.FromArgb(251, 146, 60);
    public static readonly Color Green   = Color.FromArgb(74, 222, 128);
    public static readonly Color Red     = Color.FromArgb(248, 113, 113);

    public static Font Heading(float p) { return new Font("Segoe UI Semibold", p); }
    public static Font Regular(float p) { return new Font("Segoe UI", p); }

    public static GraphicsPath Rounded(Rectangle r, int radius)
    {
        // Winding, not the default fill mode: when the radius passes half the
        // side the four arcs cross, and under the Alternate rule GDI+ treats
        // the shared part as empty. The sidebar icons came out as a leaf
        // instead of a rounded square.
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        int d = radius * 2;
        if (d > r.Width) d = r.Width;
        if (d > r.Height) d = r.Height;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void DrawCard(Graphics g, Rectangle r, string title, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (GraphicsPath path = Rounded(r, (int)Math.Round(12 * scale)))
        using (SolidBrush b = new SolidBrush(Card))
        using (Pen pen = new Pen(Edge))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        if (!string.IsNullOrEmpty(title))
            using (Font f = Px.R(11f * scale))
            using (SolidBrush b = new SolidBrush(Faint))
                g.DrawString(title.ToUpper(), f, b, r.X + 14 * scale, r.Y + 10 * scale);
    }
}

// Pill buttons, the segmented selectors of the original.
class Segmented : Control
{
    public string[] Items = new string[0];
    public int Radius = 19;
    public float Zoom = 1f;
    public float TextScale = 1f;
    public int Selected = -1;
    public event EventHandler<int> Chosen;

    public Segmented()
    {
        DoubleBuffered = true; ResizeRedraw = true;
        Height = 38;
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Items.Length == 0) return;
        int i = e.X * Items.Length / Math.Max(1, Width);
        if (i < 0) i = 0;
        if (i >= Items.Length) i = Items.Length - 1;
        Selected = i;
        Invalidate();
        if (Chosen != null) Chosen(this, i);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Rectangle whole = new Rectangle(0, 0, Width - 1, Height - 1);
        using (GraphicsPath path = Theme.Rounded(whole, Radius))
        using (SolidBrush b = new SolidBrush(Theme.Card))
        using (Pen pen = new Pen(Theme.Edge))
        {
            g.FillPath(b, path);
            g.DrawPath(pen, path);
        }
        if (Items.Length == 0) return;
        int width = Width / Items.Length;
        for (int i = 0; i < Items.Length; i++)
        {
            Rectangle cell = new Rectangle(i * width, 0, width, Height - 1);
            if (i == Selected)
            {
                Rectangle inner = cell; inner.Inflate(-3, -3);
                using (GraphicsPath path = Theme.Rounded(inner, inner.Height / 2))
                using (SolidBrush b2 = new SolidBrush(Theme.Selected))
                    g.FillPath(b2, path);
            }
            using (Font f = Px.R(14f * Zoom * TextScale))
            using (SolidBrush b = new SolidBrush(i == Selected ? Theme.Text : Theme.Faint))
            {
                StringFormat sf = new StringFormat
                { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(Items[i], f, b, cell, sf);
            }
        }
    }
}

// A titled card, the dark panel the pages are built from.
class Card : Panel
{
    public string Title = "";
    public float Zoom = 1f;
    public Card() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Background; }

    // A control dropped into a card inherits the PAGE background, not the
    // card's: a black rectangle showed up around every ring and every row.
    // It is corrected the moment the control arrives.
    protected override void OnControlAdded(ControlEventArgs e)
    {
        e.Control.BackColor = Theme.Card;
        base.OnControlAdded(e);
    }

    public void ReapplyBackground()
    {
        BackColor = Theme.Background;
        foreach (Control c in Controls) c.BackColor = Theme.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        // No rule under the title: the reference has none, and without the
        // line the card breathes.
        Theme.DrawCard(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Title, Zoom);
        base.OnPaint(e);
    }
}

// Fonts in PIXELS, not points.
//
// Points are converted using the DPI of the surface: in a DPI-aware process
// 15pt becomes 40px while the geometry, which this program computes itself,
// stayed at 1x. The result was text overflowing its own cards. With pixels a
// single number is in charge - the scale factor.
static class Px
{
    public static Font R(float px) { return new Font("Segoe UI", px, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Font B(float px) { return new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel); }
}

// Tonal palettes from one colour, in CIELAB.
//
// Material 3 builds its schemes in HCT; CIELAB's L* is close enough to its
// tone for this purpose and is a page of arithmetic instead of a colour
// appearance model. A palette keeps the seed's hue and a fixed chroma and
// varies only the lightness, so "tone 80" is the same pale version of the
// accent whatever the accent is. Where a tone cannot carry the chroma inside
// sRGB, the chroma is reduced until it fits rather than the hue drifting.
static class Tonal
{
    public struct Scheme
    {
        public Color Primary, OnPrimary, PrimaryContainer, OnPrimaryContainer, PrimaryStrong;
        public Color SecondaryContainer, OnSecondaryContainer;
        public Color Tertiary, TertiaryContainer, OnTertiaryContainer;
        public Color Surface, SurfaceContainerLow, SurfaceContainer, SurfaceContainerHigh, SurfaceContainerHighest;
        public Color OnSurface, OnSurfaceVariant, Outline, OutlineVariant;
    }

    public static Scheme Build(Color seed, bool dark)
    {
        double L, C, H;
        ToLch(seed, out L, out C, out H);
        // A grey accent has no hue worth keeping; the Windows default blue
        // stands in for it.
        if (C < 8) { ToLch(Color.FromArgb(0, 120, 212), out L, out C, out H); C = 8; }

        double primaryC = Math.Max(C, 36);
        double tertiaryH = (H + 60) % 360;

        Scheme s = new Scheme();
        if (dark)
        {
            s.Primary = Tone(H, primaryC, 80);
            s.OnPrimary = Tone(H, primaryC, 20);
            s.PrimaryContainer = Tone(H, primaryC, 30);
            s.OnPrimaryContainer = Tone(H, primaryC, 90);
            s.PrimaryStrong = Tone(H, primaryC, 70);
            s.SecondaryContainer = Tone(H, 16, 30);
            s.OnSecondaryContainer = Tone(H, 16, 90);
            s.Tertiary = Tone(tertiaryH, 28, 80);
            s.TertiaryContainer = Tone(tertiaryH, 28, 30);
            s.OnTertiaryContainer = Tone(tertiaryH, 28, 90);
            s.Surface = Tone(H, 4, 6);
            s.SurfaceContainerLow = Tone(H, 4, 10);
            s.SurfaceContainer = Tone(H, 4, 12);
            s.SurfaceContainerHigh = Tone(H, 4, 17);
            s.SurfaceContainerHighest = Tone(H, 4, 22);
            s.OnSurface = Tone(H, 4, 90);
            s.OnSurfaceVariant = Tone(H, 8, 80);
            s.Outline = Tone(H, 8, 60);
            s.OutlineVariant = Tone(H, 8, 30);
        }
        else
        {
            s.Primary = Tone(H, primaryC, 40);
            s.OnPrimary = Tone(H, primaryC, 100);
            s.PrimaryContainer = Tone(H, primaryC, 90);
            s.OnPrimaryContainer = Tone(H, primaryC, 10);
            s.PrimaryStrong = Tone(H, primaryC, 30);
            s.SecondaryContainer = Tone(H, 16, 90);
            s.OnSecondaryContainer = Tone(H, 16, 10);
            s.Tertiary = Tone(tertiaryH, 28, 40);
            s.TertiaryContainer = Tone(tertiaryH, 28, 90);
            s.OnTertiaryContainer = Tone(tertiaryH, 28, 10);
            s.Surface = Tone(H, 4, 98);
            s.SurfaceContainerLow = Tone(H, 4, 96);
            s.SurfaceContainer = Tone(H, 4, 94);
            s.SurfaceContainerHigh = Tone(H, 4, 92);
            s.SurfaceContainerHighest = Tone(H, 4, 90);
            s.OnSurface = Tone(H, 4, 10);
            s.OnSurfaceVariant = Tone(H, 8, 30);
            s.Outline = Tone(H, 8, 50);
            s.OutlineVariant = Tone(H, 8, 80);
        }
        return s;
    }

    // The colour at this lightness, hue and chroma, with the chroma lowered
    // until it is a real sRGB colour.
    public static Color Tone(double hue, double chroma, double tone)
    {
        if (tone <= 0) return Color.Black;
        if (tone >= 100) return Color.White;
        double c = chroma;
        for (int i = 0; i < 40; i++)
        {
            double r, g, b;
            FromLch(tone, c, hue, out r, out g, out b);
            if (r >= -0.001 && r <= 1.001 && g >= -0.001 && g <= 1.001 && b >= -0.001 && b <= 1.001)
                return Color.FromArgb(To8(r), To8(g), To8(b));
            c *= 0.9;
        }
        double gr, gg, gb;
        FromLch(tone, 0, hue, out gr, out gg, out gb);
        return Color.FromArgb(To8(gr), To8(gg), To8(gb));
    }

    // WCAG contrast ratio, 1 to 21.
    public static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    public static double Hue(Color c)
    {
        double l, ch, h;
        ToLch(c, out l, out ch, out h);
        return h;
    }

    static int To8(double v) { return Math.Max(0, Math.Min(255, (int)Math.Round(v * 255))); }

    static double Linear(double c) { return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
    static double Gamma(double c) { return c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055; }

    static double Luminance(Color c)
    {
        return 0.2126 * Linear(c.R / 255.0) + 0.7152 * Linear(c.G / 255.0) + 0.0722 * Linear(c.B / 255.0);
    }

    const double Xn = 0.95047, Yn = 1.0, Zn = 1.08883;

    static double F(double t) { return t > 216.0 / 24389 ? Math.Pow(t, 1.0 / 3) : (24389.0 / 27 * t + 16) / 116; }
    static double FInv(double t) { double t3 = t * t * t; return t3 > 216.0 / 24389 ? t3 : (116 * t - 16) / (24389.0 / 27); }

    public static void ToLch(Color c, out double L, out double C, out double H)
    {
        double r = Linear(c.R / 255.0), g = Linear(c.G / 255.0), b = Linear(c.B / 255.0);
        double x = 0.4124564 * r + 0.3575761 * g + 0.1804375 * b;
        double y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * b;
        double z = 0.0193339 * r + 0.1191920 * g + 0.9503041 * b;
        double fx = F(x / Xn), fy = F(y / Yn), fz = F(z / Zn);
        L = 116 * fy - 16;
        double A = 500 * (fx - fy), B = 200 * (fy - fz);
        C = Math.Sqrt(A * A + B * B);
        H = Math.Atan2(B, A) * 180 / Math.PI;
        if (H < 0) H += 360;
    }

    static void FromLch(double L, double C, double H, out double r, out double g, out double b)
    {
        double hr = H * Math.PI / 180;
        double A = C * Math.Cos(hr), B = C * Math.Sin(hr);
        double fy = (L + 16) / 116, fx = fy + A / 500, fz = fy - B / 200;
        double x = Xn * FInv(fx), y = Yn * FInv(fy), z = Zn * FInv(fz);
        double lr = 3.2404542 * x - 1.5371385 * y - 0.4985314 * z;
        double lg = -0.9692660 * x + 1.8760108 * y + 0.0415560 * z;
        double lb = 0.0556434 * x - 0.2040259 * y + 1.0572252 * z;
        r = lr < 0 ? lr : Gamma(lr);
        g = lg < 0 ? lg : Gamma(lg);
        b = lb < 0 ? lb : Gamma(lb);
    }
}

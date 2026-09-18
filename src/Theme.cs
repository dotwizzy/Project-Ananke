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
    // Not constants: the palette turns over with the Windows theme.
    public static Color Background = Color.FromArgb(13, 12, 17);
    public static Color Card       = Color.FromArgb(24, 22, 31);
    public static Color Edge       = Color.FromArgb(45, 42, 58);
    public static Color Text       = Color.FromArgb(236, 236, 242);
    public static Color Faint      = Color.FromArgb(140, 140, 158);
    public static Color Purple     = Color.FromArgb(168, 85, 247);
    public static Color AccentSoft = Color.FromArgb(196, 135, 250);
    public static Color AccentStrong = Color.FromArgb(139, 52, 220);

    // Tints derived from the theme rather than numbers scattered through the
    // controls: these are the same surfaces - tracks, rows, selections, the
    // sidebar - and they all have to flip together when Windows goes light.
    // While they were written by hand inside OnPaint they stayed black in the
    // light theme.
    public static Color Tile      = Color.FromArgb(25, 23, 39);   // stat tile ground
    public static Color Track     = Color.FromArgb(38, 36, 56);   // empty rings and bars
    public static Color RowName   = Color.FromArgb(201, 199, 214);
    public static Color Divider   = Color.FromArgb(34, 31, 51);
    public static Color Selected  = Color.FromArgb(64, 46, 106);  // chosen pill
    public static Color Sidebar   = Color.FromArgb(20, 18, 32);
    public static Color SidebarOn = Color.FromArgb(59, 42, 99);   // active icon
    public static Color Ring      = Color.FromArgb(96, 72, 154);  // and its outline

    public static void Apply(bool light, Color accent)
    {
        if (light)
        {
            Background = Color.FromArgb(243, 243, 247);
            Card       = Color.FromArgb(255, 255, 255);
            Edge       = Color.FromArgb(220, 219, 228);
            Text       = Color.FromArgb(26, 25, 33);
            Faint      = Color.FromArgb(104, 103, 120);
        }
        else
        {
            Background = Color.FromArgb(13, 12, 17);
            Card       = Color.FromArgb(24, 22, 31);
            Edge       = Color.FromArgb(45, 42, 58);
            Text       = Color.FromArgb(236, 236, 242);
            Faint      = Color.FromArgb(140, 140, 158);
        }
        // Very dark accents disappear on the dark theme and very light ones
        // disappear on white. Keep the user's hue, correcting only enough
        // luminance to remain readable.
        double luminance = accent.R * 0.299 + accent.G * 0.587 + accent.B * 0.114;
        if (!light && luminance < 82) accent = Blend(accent, Color.White, 0.30);
        if (light && luminance > 190) accent = Blend(accent, Color.Black, 0.22);
        Purple = accent;
        AccentSoft = Blend(accent, Color.White, light ? 0.24 : 0.30);
        AccentStrong = Blend(accent, Color.Black, light ? 0.18 : 0.14);
        Cyan = AccentSoft;
        Magenta = AccentStrong;
        // The derived tints: light means quiet surfaces on white, dark keeps
        // what was there before. Selection and sidebar take a wash of the
        // accent, so they follow it too.
        if (light)
        {
            Tile      = Color.FromArgb(247, 247, 251);
            Track     = Color.FromArgb(223, 222, 233);
            RowName   = Color.FromArgb(58, 56, 72);
            Divider   = Color.FromArgb(231, 230, 239);
            Selected  = Blend(accent, Color.White, 0.78);
            Sidebar   = Color.FromArgb(234, 233, 242);
            SidebarOn = Blend(accent, Color.White, 0.68);
            Ring      = Blend(accent, Color.White, 0.35);
        }
        else
        {
            Tile      = Color.FromArgb(25, 23, 39);
            Track     = Color.FromArgb(38, 36, 56);
            RowName   = Color.FromArgb(201, 199, 214);
            Divider   = Color.FromArgb(34, 31, 51);
            Selected  = Blend(accent, Color.FromArgb(13, 12, 17), 0.62);
            Sidebar   = Color.FromArgb(20, 18, 32);
            SidebarOn = Blend(accent, Color.FromArgb(13, 12, 17), 0.45);
            Ring      = Blend(accent, Color.FromArgb(13, 12, 17), 0.25);
        }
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

// EffectGrid.cs - the keyboard page's effect tiles and colour dots.
//
// Apart from Controls.cs because they draw lighting profiles, and the
// installer builds Controls.cs without the lighting library.

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// What an effect looks like, one key at a time, for the small keyboards on
// the effect tiles. A sketch of the firmware's effects, not a copy: enough to
// tell a wave from a pulse and to see the colours and the direction.
static class EffectLook
{
    static readonly int[] RAINBOW = { 0xFF2D2D, 0xFFC400, 0x2DFF6A, 0x22E1FF, 0x8A2DFF, 0xFF2DC4 };

    // Seconds per loop at each speed.
    public static float Loop(LightingProfile p)
    {
        return p.Speed == 1 ? 4f : p.Speed == 3 ? 1.6f : 2.6f;
    }

    // Nothing moves in these, so there is nothing to play.
    public static bool Still(LightingProfile p)
    {
        return p.Effect == SpectrumKeyboard.EFFECT_ALWAYS_ON || p.Effect == SpectrumKeyboard.EFFECT_OFF;
    }

    public static int[] Palette(LightingProfile p)
    {
        return p.Colours != null && p.Colours.Length > 0 ? p.Colours : RAINBOW;
    }

    static float Frac(float v) { return v - (float)Math.Floor(v); }
    static float Hash(float a, float b) { return Frac((float)Math.Sin(a * 127.1f + b * 311.7f) * 43758.547f); }
    static float[] Rgb(int c) { return new float[] { (c >> 16) & 255, (c >> 8) & 255, c & 255 }; }
    static float[] Pick(int[] palette, int k) { int n = palette.Length; return Rgb(palette[((k % n) + n) % n]); }

    static float[] Hue(float degrees)
    {
        float[] c = new float[3];
        int[] at = { 5, 3, 1 };
        for (int i = 0; i < 3; i++)
        {
            float k = (at[i] + degrees / 60f) % 6f;
            c[i] = 255f * (1f - Math.Max(0f, Math.Min(Math.Min(k, 4f - k), 1f)));
        }
        return c;
    }

    // The colour of the key at (x, y), both 0..1, t loops into the effect.
    // i and j are the key's column and row, aspect the width over the height.
    public static Color Led(LightingProfile p, float x, float y, float t, int i, int j, float aspect)
    {
        int[] palette = Palette(p);
        float pos = p.Direction == SpectrumKeyboard.DIR_RIGHT_TO_LEFT ? 1 - x
                  : p.Direction == SpectrumKeyboard.DIR_BOTTOM_TO_TOP ? 1 - y
                  : p.Direction == SpectrumKeyboard.DIR_TOP_TO_BOTTOM ? y : x;
        float[] c;
        float b = 1f;
        switch (p.Effect)
        {
            case SpectrumKeyboard.EFFECT_RAINBOW_WAVE:
                c = Hue(Frac(pos * 0.9f - t) * 360f); break;
            case SpectrumKeyboard.EFFECT_SCREW_RAINBOW:
                c = Hue(Frac((float)Math.Atan2(y - 0.5f, (x - 0.5f) * aspect) / 6.2832f + t) * 360f); break;
            case SpectrumKeyboard.EFFECT_COLOUR_WAVE:
            {
                float ph = pos * 1.4f - t;
                b = 0.12f + 0.88f * (float)Math.Pow(0.5 + 0.5 * Math.Cos(6.2832 * ph), 2);
                c = Pick(palette, (int)Math.Round(ph)); break;
            }
            case SpectrumKeyboard.EFFECT_COLOUR_PULSE:
                b = 0.08f + 0.92f * (0.5f - 0.5f * (float)Math.Cos(6.2832 * t));
                c = Pick(palette, (int)Math.Floor(t)); break;
            case SpectrumKeyboard.EFFECT_SMOOTH:
                c = p.Colours != null && p.Colours.Length > 0 ? Blend(palette, t * 0.5f) : Hue(Frac(t * 0.5f) * 360f); break;
            case SpectrumKeyboard.EFFECT_COLOUR_CHANGE:
                c = Blend(palette, t); break;
            case SpectrumKeyboard.EFFECT_ALWAYS_ON:
                c = Rgb(palette[0]); break;
            case SpectrumKeyboard.EFFECT_RIPPLE:
            {
                int k = (int)Math.Floor(t);
                float cx = 0.2f + 0.6f * Hash(k, 1), cy = 0.2f + 0.6f * Hash(k, 2);
                float d = (float)Math.Sqrt((x - cx) * aspect * (x - cx) * aspect + (y - cy) * (y - cy));
                float r = Frac(t) * aspect * 0.9f;
                b = Math.Max(0.06f, (1 - Math.Min(1f, Math.Abs(d - r) * 3.5f)) * (1 - Frac(t) * 0.5f));
                c = Rgb(palette[0]); break;
            }
            case SpectrumKeyboard.EFFECT_RAIN:
            {
                float drop = Frac(t * 1.2f + Hash(i, 7)) * 1.6f - 0.3f;
                b = y <= drop ? Math.Max(0.05f, 1 - (drop - y) * 3) : 0.05f;
                c = Rgb(palette[0]); break;
            }
            case SpectrumKeyboard.EFFECT_TYPE_LIGHTING:
            {
                float h = Hash(i, j);
                b = h < 0.4f ? Math.Max(0.05f, 1 - Frac(t * 1.5f + h * 3) * 2.5f) : 0.05f;
                c = Rgb(palette[0]); break;
            }
            case SpectrumKeyboard.EFFECT_AUDIO_BOUNCE:
            {
                double level = 0.5 + 0.45 * Math.Sin(t * 12.6 + i * 0.7) * Math.Sin(t * 8.2 + i * 0.31);
                b = 1 - y < level ? 1f : 0.05f;
                c = Hue(x * 300f); break;
            }
            case SpectrumKeyboard.EFFECT_AUDIO_RIPPLE:
            {
                float d = (float)Math.Sqrt((x - 0.5f) * aspect * (x - 0.5f) * aspect + (y - 0.5f) * (y - 0.5f));
                c = Hue(Frac(d * 0.5f - t) * 360f);
                b = 0.3f + 0.7f * (float)Math.Max(0, Math.Cos(6.2832 * (d * 1.5f - t * 2)));
                break;
            }
            default:
                c = new float[] { 40, 36, 33 }; break;
        }
        return Color.FromArgb((int)(c[0] * b + 16 * (1 - b)), (int)(c[1] * b + 16 * (1 - b)), (int)(c[2] * b + 16 * (1 - b)));
    }

    static float[] Blend(int[] palette, float t)
    {
        int k = (int)Math.Floor(t);
        float m = Frac(t);
        float[] a = Pick(palette, k), z = Pick(palette, k + 1);
        for (int n = 0; n < 3; n++) a[n] += (z[n] - a[n]) * m;
        return a;
    }

    // A small keyboard: cols x rows keys on a dark deck.
    public static void Draw(Graphics g, RectangleF r, LightingProfile p, float t, int cols, int rows, float zoom)
    {
        PixelUi.Fill(g, r, 6 * zoom, Color.FromArgb(17, 14, 12));
        float pad = 3 * zoom, gap = 1.5f * zoom;
        float kw = (r.Width - 2 * pad - gap * (cols - 1)) / cols, kh = (r.Height - 2 * pad - gap * (rows - 1)) / rows;
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
                using (SolidBrush b = new SolidBrush(Led(p, (i + 0.5f) / cols, (j + 0.5f) / rows, t, i, j, r.Width / r.Height)))
                    g.FillRectangle(b, r.X + pad + i * (kw + gap), r.Y + pad + j * (kh + gap), kw, kh);
    }
}

// The effects as tiles, two to a row, each with a small keyboard showing its
// colours. The tile under the pointer plays twice and stops, even with the
// pointer still on it: enough to see what the effect does, without a timer
// running for as long as the page is open. Leaving and coming back plays it
// again.
class EffectGrid : PixelControl
{
    public LightingProfile[] Items = new LightingProfile[0];
    public int Selected = -1;

    public event EventHandler<int> Chosen;

    const float REST = 0.3f, LOOPS = 2f;
    int scroll, hover = -1, playing = -1;
    readonly Timer clock = new Timer { Interval = 33 };
    readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

    public EffectGrid()
    {
        Cursor = Cursors.Hand;
        // Without this the wheel goes to whatever is behind.
        SetStyle(ControlStyles.Selectable, true);
        clock.Tick += delegate { Tick(); };
    }

    public void Load(LightingProfile[] items)
    {
        Items = items ?? new LightingProfile[0];
        scroll = Math.Min(scroll, MaxScroll());
        Invalidate();
    }

    // Plays one tile from its resting frame, twice. Asked for by the page
    // when the chosen effect's settings change.
    public void Play(int i)
    {
        Halt();
        if (i < 0 || i >= Items.Length || EffectLook.Still(Items[i])) return;
        playing = i;
        watch.Reset(); watch.Start();
        clock.Start();
    }

    void Halt()
    {
        if (playing < 0) return;
        Invalidate(Rectangle.Ceiling(Tile(playing)));
        playing = -1;
        clock.Stop();
        watch.Stop();
    }

    void Tick()
    {
        // A page that was hidden mid-play does not keep the timer going.
        if (playing < 0 || !Visible || watch.Elapsed.TotalSeconds / EffectLook.Loop(Items[playing]) >= LOOPS) { Halt(); return; }
        Invalidate(Rectangle.Ceiling(Tile(playing)));
    }

    float TileHeight { get { return Z(52); } }
    float Gap { get { return Z(8); } }

    RectangleF Tile(int i)
    {
        float w = (Width - Z(10) - Gap) / 2;
        return new RectangleF((i % 2) * (w + Gap), (i / 2) * (TileHeight + Gap) - scroll, w, TileHeight);
    }

    int At(Point p)
    {
        for (int i = 0; i < Items.Length; i++) if (Tile(i).Contains(p)) return i;
        return -1;
    }

    int MaxScroll()
    {
        int rows = (Items.Length + 1) / 2;
        return Math.Max(0, (int)(rows * (TileHeight + Gap) - Gap) - Height);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        scroll = Math.Max(0, Math.Min(MaxScroll(), scroll - e.Delta / 2));
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = At(e.Location);
        if (i != hover)
        {
            hover = i;
            Play(i);
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hover = -1;
        Halt();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = At(e.Location);
        if (i < 0) return;
        Selected = i;
        Invalidate();
        if (Chosen != null) Chosen(this, i);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        if (!Visible) { hover = -1; Halt(); }
        base.OnVisibleChanged(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) clock.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        g.SetClip(ClientRectangle);
        for (int i = 0; i < Items.Length; i++)
        {
            RectangleF r = Tile(i);
            if (r.Bottom < 0 || r.Top > Height || !r.IntersectsWith(e.ClipRectangle)) continue;

            bool chosen = i == Selected;
            if (chosen || i == hover) PixelUi.Fill(g, r, Z(14), chosen ? Theme.PrimaryContainer : Theme.Tile);
            using (GraphicsPath path = PixelUi.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Z(14)))
            using (Pen pen = new Pen(chosen ? Theme.Purple : Theme.Divider, chosen ? Z(1.5f) : 1f))
                g.DrawPath(pen, path);

            float t = REST;
            if (i == playing) t += (float)(watch.Elapsed.TotalSeconds / EffectLook.Loop(Items[i]));
            EffectLook.Draw(g, new RectangleF(r.X + Z(7), r.Y + Z(8), Z(60), r.Height - Z(16)), Items[i], t, 9, 3, Zoom);

            using (Font f = PFont.TextSemibold(Z(14)))
                PixelUi.Text(g, Items[i].Name, f, chosen ? Theme.OnPrimaryContainer : Theme.Text,
                             new RectangleF(r.X + Z(80), r.Y, r.Width - Z(88), r.Height), PixelUi.Left(true));
        }

        // A hint that there is more, rather than a scrollbar.
        if (MaxScroll() > 0)
        {
            int content = MaxScroll() + Height;
            int barHeight = Math.Max((int)Z(24), Height * Height / Math.Max(1, content));
            int barY = (Height - barHeight) * scroll / Math.Max(1, MaxScroll());
            PixelUi.Fill(g, new RectangleF(Width - Z(5), barY, Z(4), barHeight), Z(2), Theme.Track);
        }
    }
}

// Colour presets as dots: one colour, or a pie of the colours the preset
// goes through. A preset with no colours is the keyboard's random choice and
// shows as a pie of the rainbow.
class SwatchRow : PixelControl
{
    public int[][] Items = new int[0][];
    public string[] Names = new string[0];
    public int Selected = -1;

    public event EventHandler<int> Chosen;

    static readonly int[] RAINBOW = { 0xFF2D2D, 0xFFC400, 0x2DFF6A, 0x22E1FF, 0x8A2DFF, 0xFF2DC4 };
    readonly ToolTip tip = new ToolTip();
    int hot = -1;

    public SwatchRow() { Cursor = Cursors.Hand; }

    RectangleF Dot(int i)
    {
        float d = Z(22), gap = Z(6);
        return new RectangleF(Z(4) + i * (d + gap), (Height - d) / 2, d, d);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = -1;
        for (int i = 0; i < Items.Length; i++) if (Dot(i).Contains(e.Location)) h = i;
        if (h != hot)
        {
            hot = h;
            tip.SetToolTip(this, h >= 0 && h < Names.Length ? Names[h] : null);
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (!Enabled) return;
        for (int i = 0; i < Items.Length; i++)
            if (Dot(i).Contains(e.Location))
            {
                if (Chosen != null) Chosen(this, i);
                return;
            }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = PixelUi.Prepare(e, this);
        int alpha = Enabled ? 255 : 70;
        for (int i = 0; i < Items.Length; i++)
        {
            RectangleF d = Dot(i);
            int[] colours = Items[i] != null && Items[i].Length > 0 ? Items[i] : RAINBOW;
            float slice = 360f / colours.Length;
            for (int c = 0; c < colours.Length; c++)
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, Color.FromArgb(colours[c]))))
                {
                    if (colours.Length == 1) g.FillEllipse(b, d);
                    else g.FillPie(b, d.X, d.Y, d.Width, d.Height, -90 + c * slice, slice);
                }
            using (Pen edge = new Pen(Color.FromArgb(alpha / 3, 0, 0, 0)))
                g.DrawEllipse(edge, d);

            if (Enabled && (i == Selected || i == hot))
            {
                RectangleF ring = RectangleF.Inflate(d, Z(3.5f), Z(3.5f));
                using (Pen pen = new Pen(i == Selected ? Theme.Purple : Theme.Faint, i == Selected ? Z(2.2f) : Z(1.2f)))
                    g.DrawEllipse(pen, ring);
            }
        }
    }
}

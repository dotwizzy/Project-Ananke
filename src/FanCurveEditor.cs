// FanCurveEditor.cs - the fan curve editor.
//
// Kept apart from the other drawn controls for a plain build reason: the
// installer compiles Controls.cs for its card and its toggle, and has no
// business dragging the hardware layer in behind them. This one knows about
// FanCurveShape; the rest do not.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// The fan curve editor.
//
// This control is the reason the Legion port exists. On the OMEN a custom
// curve meant writing to the embedded controller, which on Windows means
// shipping a kernel driver, and that was a line the project would not cross.
// Lenovo puts the same thing behind a BIOS call, so the curve arrives with no
// driver at all.
//
// What is being edited is not a temperature and not an rpm: it is ten fan
// LEVELS, one per temperature step. Both the steps and the rpm each level
// corresponds to are fixed by the firmware and read from it - so the axes are
// the machine's own, and no number here is invented.
//
// The curve is kept non-decreasing on purpose. A fan that slows down as the
// chip gets hotter is not a preference, it is a mistake, and the control
// refuses to draw one.
class FanCurveEditor : Control
{
    public ushort[] Steps = new ushort[0];    // temperature of each step
    public ushort[] Ladder = new ushort[0];   // rpm of each level
    public ushort[] Levels = new ushort[0];   // what is being edited
    public float Zoom = 1f;
    public string Note = "";

    // The floor the firmware will not go below. Not a house rule invented
    // here: it is the minimum table the Lenovo tooling itself refuses to
    // undercut, and the last two points rise because a chip at the top of its
    // temperature range with the fan at idle is how hardware gets hurt.
    public static readonly ushort[] Floor = FanCurveShape.Floor;

    // What the firmware treats as the stock curve for the custom profile.
    public static readonly ushort[] Default = FanCurveShape.Default;

    public event EventHandler Edited;

    int dragging = -1;
    int hover = -1;

    public FanCurveEditor() { DoubleBuffered = true; ResizeRedraw = true; }

    // The highest level the active profile will honour. Measured on this
    // chassis: the custom profile stops at 8, so 4000 and 4600 rpm are
    // Performance and Extreme territory and a curve cannot reach them.
    // Writing a 10 anyway is not refused, it is silently clamped - which is
    // worse than a refusal - so the editor never draws a rung the machine
    // will not give.
    public int Ceiling = 10;

    public void Load(ushort[] steps, ushort[] ladder, ushort[] levels, int ceiling)
    {
        Steps = steps ?? new ushort[0];
        Ladder = ladder ?? new ushort[0];
        Levels = levels ?? new ushort[0];
        Ceiling = ceiling > 1 ? ceiling : 10;
        Clamp();
        Invalidate();
    }

    // Levels are 1-based: level 1 is the slowest the fan is allowed to turn,
    // not a stopped fan. Off is not on the menu, which is the correct answer
    // for a cooling fan.
    int MinLevel { get { return 1; } }
    int MaxLevel
    {
        get
        {
            int top = Ladder.Length > 0 ? Ladder.Length : 10;
            if (Ceiling > 1 && Ceiling < top) top = Ceiling;
            return Math.Max(2, top);
        }
    }

    // Nothing leaves this control below the floor or above the ceiling,
    // whoever asked - a curve read back from the firmware included.
    //
    // The first step is also held down, and that is the safety rule rather
    // than a preference: a table that starts at the top and never rises is
    // accepted by the firmware, reads back correctly, and leaves the fans
    // nearly stopped. See FanCurveShape for the measurements. A curve here is
    // always a ramp.
    public void Clamp()
    {
        for (int i = 0; i < Levels.Length; i++)
        {
            int floor = i < Floor.Length ? Floor[i] : MinLevel;
            if (Levels[i] < floor) Levels[i] = (ushort)floor;
            if (Levels[i] > MaxLevel) Levels[i] = (ushort)MaxLevel;
        }
        if (Levels.Length > 0 && Levels[0] > FanCurveShape.MAX_FIRST_LEVEL)
            Levels[0] = FanCurveShape.MAX_FIRST_LEVEL;
        // Re-flatten upwards after that, so lowering the first point cannot
        // leave the rest below it.
        for (int i = 1; i < Levels.Length; i++)
            if (Levels[i] < Levels[i - 1]) Levels[i] = Levels[i - 1];
        // And make sure it climbs at all: a curve that never rises is the
        // shape that stops the fans.
        if (Levels.Length > 1 && Levels[Levels.Length - 1] <= Levels[0])
            Levels[Levels.Length - 1] = (ushort)Math.Min(MaxLevel, Levels[0] + 1);
    }


    Rectangle Plot()
    {
        int left = (int)(54 * Zoom), right = (int)(16 * Zoom);
        int top = (int)(16 * Zoom), bottom = (int)(30 * Zoom);
        return new Rectangle(left, top,
                             Math.Max(10, Width - left - right),
                             Math.Max(10, Height - top - bottom));
    }

    PointF At(int i)
    {
        Rectangle p = Plot();
        int n = Math.Max(1, Levels.Length - 1);
        float x = p.Left + p.Width * (float)i / n;
        float span = MaxLevel - MinLevel;
        float y = p.Bottom - p.Height * (Levels[i] - MinLevel) / Math.Max(1f, span);
        return new PointF(x, y);
    }

    // rpm of one level, or zero when the ladder has not been read.
    int Rpm(int level)
    {
        int index = level - 1;
        if (Ladder.Length == 0) return 0;
        return Ladder[Math.Max(0, Math.Min(Ladder.Length - 1, index))];
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (Levels.Length == 0) return;
        dragging = Nearest(e.Location);
        Apply(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging >= 0) { Apply(e.Location); return; }
        int h = Levels.Length == 0 ? -1 : Nearest(e.Location);
        if (h != hover) { hover = h; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (dragging < 0) return;
        dragging = -1;
        if (Edited != null) Edited(this, EventArgs.Empty);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (hover != -1) { hover = -1; Invalidate(); }
        base.OnMouseLeave(e);
    }

    int Nearest(Point where)
    {
        Rectangle p = Plot();
        int n = Math.Max(1, Levels.Length - 1);
        int i = (int)Math.Round((where.X - p.Left) * (double)n / Math.Max(1, p.Width));
        return Math.Max(0, Math.Min(Levels.Length - 1, i));
    }

    void Apply(Point where)
    {
        if (dragging < 0 || dragging >= Levels.Length) return;
        Rectangle p = Plot();
        double f = (p.Bottom - where.Y) / (double)Math.Max(1, p.Height);
        int level = MinLevel + (int)Math.Round(f * (MaxLevel - MinLevel));
        int floor = dragging < Floor.Length ? Floor[dragging] : MinLevel;
        int roof = MaxLevel;
        if (dragging == 0) roof = Math.Min(roof, FanCurveShape.MAX_FIRST_LEVEL);
        level = Math.Max(floor, Math.Min(roof, level));
        Levels[dragging] = (ushort)level;
        Monotonic(dragging);
        Clamp();
        Invalidate();
    }

    // Push the neighbours out of the way rather than refusing the edit: the
    // point being dragged is what the user means, the rest has to make room.
    void Monotonic(int pivot)
    {
        for (int i = pivot + 1; i < Levels.Length; i++)
            if (Levels[i] < Levels[i - 1]) Levels[i] = Levels[i - 1];
        for (int i = pivot - 1; i >= 0; i--)
            if (Levels[i] > Levels[i + 1]) Levels[i] = Levels[i + 1];
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(PixelUi.GroundOf(Parent));
        Rectangle p = Plot();

        // The accent, like every other control: a fixed teal ignored the
        // Windows colour the rest of the window follows.
        Color line = Enabled ? Theme.Purple : Theme.Faint;

        // Horizontal rules with the rpm they stand for. Four of them: one per
        // level would be a cage, none would leave the curve floating.
        using (Pen pen = new Pen(Theme.Divider))
        using (Font f = Px.R(10f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
        {
            for (int k = 0; k <= 3; k++)
            {
                float y = p.Bottom - p.Height * k / 3f;
                g.DrawLine(pen, p.Left, y, p.Right, y);
                if (Ladder.Length > 0)
                {
                    int level = MinLevel + (int)Math.Round((MaxLevel - MinLevel) * k / 3.0);
                    PixelUi.Text(g, Rpm(level).ToString(), f, b.Color,
                                 new RectangleF(0, y - 8 * Zoom, p.Left - 8 * Zoom, 16 * Zoom),
                                 new StringFormat { Alignment = StringAlignment.Far });
                }
            }
        }

        if (Levels.Length == 0)
        {
            using (Font f = Px.R(13f * Zoom))
            using (SolidBrush b = new SolidBrush(Theme.Faint))
                PixelUi.Text(g, string.IsNullOrEmpty(Note) ? "No curve available" : Note, f, b.Color,
                             new RectangleF(p.Left, p.Top + p.Height / 2 - 10 * Zoom, p.Width, 22 * Zoom),
                             new StringFormat { Alignment = StringAlignment.Center });
            return;
        }

        // The temperature of each step, under its own point. Steps the
        // firmware has parked at 127 C are unreachable by design: they are
        // drawn faint and labelled with a dash rather than a number that
        // would look like a real threshold.
        using (Font f = Px.R(10f * Zoom))
        using (SolidBrush b = new SolidBrush(Theme.Faint))
        {
            for (int i = 0; i < Levels.Length; i++)
            {
                string label = "--";
                if (i < Steps.Length && Steps[i] < 120) label = Steps[i] + "°";
                PointF at = At(i);
                PixelUi.Text(g, label, f, b.Color,
                             new RectangleF(at.X - 20 * Zoom, p.Bottom + 6 * Zoom, 40 * Zoom, 16 * Zoom),
                             new StringFormat { Alignment = StringAlignment.Center });
            }
        }

        // The area under the curve, then the curve, then the handles.
        PointF[] points = new PointF[Levels.Length];
        for (int i = 0; i < Levels.Length; i++) points[i] = At(i);

        if (points.Length > 1)
        {
            List<PointF> area = new List<PointF>(points);
            area.Add(new PointF(points[points.Length - 1].X, p.Bottom));
            area.Add(new PointF(points[0].X, p.Bottom));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(Enabled ? 35 : 15, line)))
                g.FillPolygon(b, area.ToArray());

            using (Pen pen = new Pen(line, Math.Max(2f, 2.5f * Zoom)))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, points);
            }
        }

        for (int i = 0; i < points.Length; i++)
        {
            float d = (i == hover || i == dragging) ? 12f * Zoom : 8.5f * Zoom;
            using (SolidBrush b = new SolidBrush(line))
            using (Pen pen = new Pen(Theme.Card, 1.5f * Zoom))
            {
                g.FillEllipse(b, points[i].X - d / 2, points[i].Y - d / 2, d, d);
                g.DrawEllipse(pen, points[i].X - d / 2, points[i].Y - d / 2, d, d);
            }
        }

        // The rpm of the point under the pointer, next to it. A curve of
        // levels is only meaningful once you can see what a level costs.
        if (hover >= 0 && hover < points.Length && Ladder.Length > 0)
        {
            // Kept inside the control: at the top of the ladder the label
            // used to sit above the first pixel row and was cut in half, and
            // at the last point it ran off the right edge.
            float w = 80 * Zoom, h = 18 * Zoom;
            float x = Math.Max(0, Math.Min(Width - w, points[hover].X - w / 2));
            float y = points[hover].Y - 24 * Zoom;
            if (y < 0) y = points[hover].Y + 8 * Zoom;
            using (Font f = Px.B(12f * Zoom))
            using (SolidBrush b = new SolidBrush(Theme.Text))
                PixelUi.Text(g, Rpm(Levels[hover]) + " rpm", f, b.Color, new RectangleF(x, y, w, h),
                             new StringFormat { Alignment = StringAlignment.Center });
        }
    }
}

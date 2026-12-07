using System.Drawing.Drawing2D;

namespace TempMonitor;

/// <summary>Line chart of temperature history, drawn by hand so the app needs no charting library.</summary>
public sealed class TempChart : Control
{
    Point? _hover;

    public TempChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<TempSensor> Sensors { get; set; } = Array.Empty<TempSensor>();
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(5);
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string EmptyText { get; set; } = "In attesa dei sensori…";

    float S => DeviceDpi / 96f;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _hover = e.Location;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = null;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using var font = Theme.UiFont(8.5f);
        using var dimBrush = new SolidBrush(Theme.TextDim);
        using var textBrush = new SolidBrush(Theme.Text);

        var plot = Rectangle.FromLTRB((int)(52 * S), (int)(16 * S), Width - (int)(16 * S), Height - (int)(30 * S));
        if (plot.Width < 50 || plot.Height < 50) return;

        DateTime now = DateTime.Now;
        DateTime start = now - Window;
        var visible = Sensors.Where(s => s.Visible && s.History.Count > 0).ToList();

        float min = float.MaxValue, max = float.MinValue;
        foreach (var s in visible)
            foreach (var p in s.History)
                if (p.Time >= start)
                {
                    min = Math.Min(min, p.Value);
                    max = Math.Max(max, p.Value);
                }

        if (min > max)
        {
            var size = g.MeasureString(EmptyText, font);
            g.DrawString(EmptyText, font, dimBrush, (Width - size.Width) / 2, (Height - size.Height) / 2);
            return;
        }

        // Y axis: round to a "nice" step so the grid lands on readable numbers.
        float lo = min - 2, hi = max + 2;
        if (hi - lo < 10) { float mid = (hi + lo) / 2; lo = mid - 5; hi = mid + 5; }
        float step = new[] { 1f, 2f, 5f, 10f, 20f, 25f, 50f }.First(st => (hi - lo) / st <= 7);
        lo = MathF.Floor(lo / step) * step;
        hi = MathF.Ceiling(hi / step) * step;

        float X(DateTime t) => plot.Left + (float)((t - start).TotalSeconds / Window.TotalSeconds) * plot.Width;
        float Y(float v) => plot.Bottom - (v - lo) / (hi - lo) * plot.Height;

        using (var gridPen = new Pen(Theme.Grid, 1))
        {
            for (float v = lo; v <= hi + 0.01f; v += step)
            {
                float y = Y(v);
                g.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                string label = $"{v:0}°";
                var sz = g.MeasureString(label, font);
                g.DrawString(label, font, dimBrush, plot.Left - sz.Width - 4 * S, y - sz.Height / 2);
            }

            const int xTicks = 5;
            for (int i = 0; i <= xTicks; i++)
            {
                float x = plot.Left + plot.Width * i / (float)xTicks;
                var ago = TimeSpan.FromSeconds(Window.TotalSeconds * (xTicks - i) / xTicks);
                string label = i == xTicks ? "ora" : ago.TotalMinutes >= 1 ? $"-{ago.TotalMinutes:0.#} min" : $"-{ago.TotalSeconds:0} s";
                var sz = g.MeasureString(label, font);
                float lx = Math.Clamp(x - sz.Width / 2, 0, Width - sz.Width);
                g.DrawString(label, font, dimBrush, lx, plot.Bottom + 6 * S);
            }
        }

        g.SetClip(plot);

        // Shade the warning / critical zones of the hottest visible component.
        var hottest = visible.Where(v => v.Current is not null).MaxBy(v => v.Current);
        if (hottest is not null)
        {
            var (warn, crit) = Theme.Limits(hottest.Type);
            using var cautionBrush = new SolidBrush(Color.FromArgb(22, Theme.Caution));
            using var criticalBrush = new SolidBrush(Color.FromArgb(28, Theme.Critical));
            if (hi > warn) g.FillRectangle(cautionBrush, plot.Left, Y(Math.Min(crit, hi)), plot.Width, Y(warn) - Y(Math.Min(crit, hi)));
            if (hi > crit) g.FillRectangle(criticalBrush, plot.Left, Y(hi), plot.Width, Y(crit) - Y(hi));
        }

        foreach (var s in visible)
        {
            var pts = s.History.Where(p => p.Time >= start - TimeSpan.FromSeconds(2))
                               .Select(p => new PointF(X(p.Time), Y(p.Value))).ToArray();
            using var pen = new Pen(s.Color, 2 * S) { LineJoin = LineJoin.Round };
            if (pts.Length >= 2) g.DrawLines(pen, pts);
            else if (pts.Length == 1)
            {
                using var dot = new SolidBrush(s.Color);
                g.FillEllipse(dot, pts[0].X - 2 * S, pts[0].Y - 2 * S, 4 * S, 4 * S);
            }
        }
        g.ResetClip();

        if (_hover is Point h && plot.Contains(h))
            DrawHover(g, font, textBrush, plot, start, h.X, visible, X, Y);
    }

    void DrawHover(Graphics g, Font font, Brush textBrush, Rectangle plot, DateTime start, int hx,
                   List<TempSensor> visible, Func<DateTime, float> X, Func<float, float> Y)
    {
        DateTime t = start + TimeSpan.FromSeconds((hx - plot.Left) / (double)plot.Width * Window.TotalSeconds);

        using (var linePen = new Pen(Theme.TextDim, 1) { DashStyle = DashStyle.Dash })
            g.DrawLine(linePen, hx, plot.Top, hx, plot.Bottom);

        var rows = new List<(TempSensor S, float V)>();
        foreach (var s in visible)
        {
            DataPoint? best = null;
            foreach (var p in s.History)
                if (best is null || Math.Abs((p.Time - t).Ticks) < Math.Abs((best.Value.Time - t).Ticks))
                    best = p;
            if (best is DataPoint bp && Math.Abs((bp.Time - t).TotalSeconds) < 3)
            {
                rows.Add((s, bp.Value));
                using var b = new SolidBrush(s.Color);
                g.FillEllipse(b, X(bp.Time) - 3.5f * S, Y(bp.Value) - 3.5f * S, 7 * S, 7 * S);
            }
        }
        if (rows.Count == 0) return;
        rows.Sort((a, b) => b.V.CompareTo(a.V));

        string header = t.ToString("HH:mm:ss");
        var lines = rows.Select(r => $"{r.V,5:0.0} °C   {r.S.Hardware} · {r.S.Name}").ToList();
        float lineH = g.MeasureString("Xg", font).Height;
        float w = Math.Max(g.MeasureString(header, font).Width, lines.Max(l => g.MeasureString(l, font).Width)) + 26 * S;
        float hgt = lineH * (lines.Count + 1) + 10 * S;
        float bx = hx + 12 * S;
        if (bx + w > plot.Right) bx = hx - 12 * S - w;
        float by = plot.Top + 4 * S;

        using (var bg = new SolidBrush(Color.FromArgb(245, Theme.Control)))
        using (var border = new Pen(Theme.CardBorder))
        {
            g.FillRectangle(bg, bx, by, w, hgt);
            g.DrawRectangle(border, bx, by, w, hgt);
        }
        g.DrawString(header, font, textBrush, bx + 8 * S, by + 5 * S);
        for (int i = 0; i < lines.Count; i++)
        {
            float y = by + 5 * S + lineH * (i + 1);
            using var b = new SolidBrush(rows[i].S.Color);
            g.FillRectangle(b, bx + 8 * S, y + lineH / 2 - 3 * S, 6 * S, 6 * S);
            g.DrawString(lines[i], font, textBrush, bx + 18 * S, y);
        }
    }
}

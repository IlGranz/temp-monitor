using System.ComponentModel;
using System.Drawing.Drawing2D;
using LibreHardwareMonitor.Hardware;

namespace TempMonitor;

/// <summary>Rounded "card" surface that hosts other controls.</summary>
sealed class CardPanel : Panel
{
    public CardPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Background;
    }

    protected override void OnPaint(PaintEventArgs e) =>
        Theme.FillCard(e.Graphics, ClientRectangle, 8 * DeviceDpi / 96f, Theme.Card, Theme.CardBorder);
}

/// <summary>Summary tile for one component: hottest current temperature and its status, plus how busy it is.</summary>
sealed class KpiCard : Control
{
    public KpiCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Background;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string Title { get; set; } = "";
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float? Value { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public HardwareType Type { get; set; }
    /// <summary>Usage in percent (0–100), or null when the component doesn't report one.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public float? Usage { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float s = DeviceDpi / 96f;
        Theme.FillCard(g, ClientRectangle, 8 * s, Theme.Card, Theme.CardBorder);

        var status = Theme.StatusColor(Type, Value);
        int pad = (int)(14 * s);
        using var titleFont = Theme.UiFont(9.5f);
        using var valueFont = Theme.UiFont(20f, FontStyle.Bold);
        using var usageFont = Theme.UiFont(13f, FontStyle.Bold);
        using var smallFont = Theme.UiFont(8.5f);
        const TextFormatFlags NoPad = TextFormatFlags.NoPadding;

        TextRenderer.DrawText(g, Title, titleFont, new Point(pad, (int)(10 * s)), Theme.TextDim);

        // Status badge, top right: dot + word.
        string word = Theme.StatusText(Type, Value);
        var wordSize = TextRenderer.MeasureText(word, smallFont);
        int wx = Width - pad - wordSize.Width;
        TextRenderer.DrawText(g, word, smallFont, new Point(wx, (int)(11 * s)), status);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var dot = new SolidBrush(status))
            g.FillEllipse(dot, wx - 9 * s, 11 * s + wordSize.Height / 2f - 3.5f * s, 7 * s, 7 * s);

        // Temperature on the left; percentage on the right, on the same baseline.
        int valueTop = (int)(30 * s);
        string value = Value is float v ? $"{v:0.0}°" : "–";
        TextRenderer.DrawText(g, value, valueFont, new Point(pad, valueTop), status, NoPad);
        if (Usage is not float u) return;

        string pct = $"{u:0}%";
        int pctW = TextRenderer.MeasureText(g, pct, usageFont, Size.Empty, NoPad).Width;
        int pctTop = valueTop + (int)Math.Round(Ascent(valueFont) - Ascent(usageFont));
        TextRenderer.DrawText(g, pct, usageFont, new Point(Width - pad - pctW, pctTop), Theme.Text, NoPad);

        // Usage bar along the bottom of the card.
        var track = new RectangleF(pad, Height - 18 * s, Width - 2 * pad, 4 * s);
        using (var trackPath = Theme.RoundRect(track, 2 * s))
        using (var trackBrush = new SolidBrush(Theme.CardBorder))
            g.FillPath(trackBrush, trackPath);
        float w = track.Width * Math.Clamp(u, 0, 100) / 100f;
        if (w >= 4 * s)
        {
            using var fillPath = Theme.RoundRect(new RectangleF(track.X, track.Y, w, track.Height), 2 * s);
            using var fillBrush = new SolidBrush(Theme.Accent);
            g.FillPath(fillBrush, fillPath);
        }
    }

    /// <summary>Distance in pixels from the top of a line of text to its baseline.</summary>
    float Ascent(Font f) =>
        f.SizeInPoints * DeviceDpi / 72f * f.FontFamily.GetCellAscent(f.Style) / f.FontFamily.GetEmHeight(f.Style);
}

/// <summary>Fluent-style segmented selector (used for the chart time range).</summary>
sealed class SegmentedControl : Control
{
    int _selected;
    int _hover = -1;

    public SegmentedControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Bar;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public string[] Items { get; set; } = Array.Empty<string>();

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set { _selected = value; Invalidate(); SelectedIndexChanged?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? SelectedIndexChanged;

    int SegmentAt(int x) => Items.Length == 0 ? -1 : Math.Clamp(x * Items.Length / Math.Max(1, Width), 0, Items.Length - 1);

    protected override void OnMouseMove(MouseEventArgs e) { int h = SegmentAt(e.X); if (h != _hover) { _hover = h; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); }
    protected override void OnMouseClick(MouseEventArgs e) { int i = SegmentAt(e.X); if (i >= 0 && i != _selected) SelectedIndex = i; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        float s = DeviceDpi / 96f;
        Theme.FillCard(g, ClientRectangle, 6 * s, Theme.Control, Theme.CardBorder);
        if (Items.Length == 0) return;

        using var font = Theme.UiFont(9f);
        float segW = Width / (float)Items.Length;
        for (int i = 0; i < Items.Length; i++)
        {
            var r = new RectangleF(i * segW + 3 * s, 3 * s, segW - 6 * s, Height - 6 * s);
            if (i == _selected || i == _hover)
            {
                using var path = Theme.RoundRect(r, 4 * s);
                using var b = new SolidBrush(i == _selected ? Theme.ControlSelected : Color.FromArgb(0x38, 0x38, 0x38));
                g.FillPath(b, path);
            }
            if (i == _selected)
            {
                using var accent = new SolidBrush(Theme.Accent);
                float w = 16 * s;
                using var bar = Theme.RoundRect(new RectangleF(r.X + (r.Width - w) / 2, r.Bottom - 3 * s, w, 3 * s), 1.5f * s);
                g.FillPath(accent, bar);
            }
            TextRenderer.DrawText(g, Items[i], font, Rectangle.Round(r), i == _selected ? Theme.Text : Theme.TextDim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>Rounded button; accent-filled or subtle.</summary>
sealed class FluentButton : Control
{
    bool _hover, _down;

    public FluentButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        BackColor = Theme.Bar;
        Cursor = Cursors.Hand;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public bool IsAccent { get; set; }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        float s = DeviceDpi / 96f;
        Color fill, text;
        if (IsAccent)
        {
            fill = _down ? Color.FromArgb(0x42, 0x9C, 0xE3) : _hover ? Color.FromArgb(0x5A, 0xBA, 0xEB) : Theme.Accent;
            text = Theme.OnAccent;
        }
        else
        {
            fill = _down ? Color.FromArgb(0x27, 0x27, 0x27) : _hover ? Color.FromArgb(0x32, 0x32, 0x32) : Theme.Control;
            text = Theme.Text;
        }
        Theme.FillCard(e.Graphics, ClientRectangle, 4 * s, fill, IsAccent ? fill : Theme.CardBorder);
        using var font = Theme.UiFont(9f);
        TextRenderer.DrawText(e.Graphics, Text, font, ClientRectangle, text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Dark, flicker-free ListView: checkboxes, groups, status-colored readings, no selection highlight.</summary>
sealed class SensorListView : ListView
{
    const int LVM_GETHEADER = 0x101F;

    public SensorListView()
    {
        Dock = DockStyle.Fill;
        View = View.Details;
        CheckBoxes = true;
        FullRowSelect = true;
        HeaderStyle = ColumnHeaderStyle.Nonclickable;
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        OwnerDraw = true;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.SetWindowTheme(Handle, "DarkMode_ItemsView", null);
        var header = Native.SendMessage(Handle, LVM_GETHEADER, IntPtr.Zero, IntPtr.Zero);
        if (header != IntPtr.Zero) Native.SetWindowTheme(header, "DarkMode_ItemsView", null);
    }

    // The dark theme draws column dividers in the empty area below the last row; paint over them.
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_PAINT = 0x000F, WM_PRINT = 0x0317, WM_PRINTCLIENT = 0x0318;
        if (m.Msg is not (WM_PAINT or WM_PRINT or WM_PRINTCLIENT) || View != View.Details) return;
        int top = Items.Count > 0 ? Items[Items.Count - 1].Bounds.Bottom : 0;
        if (top >= ClientSize.Height) return;
        using var g = m.Msg == WM_PAINT ? Graphics.FromHwnd(Handle) : Graphics.FromHdc(m.WParam);
        using var bg = new SolidBrush(BackColor);
        g.FillRectangle(bg, 0, Math.Max(top, 0), ClientSize.Width, ClientSize.Height - Math.Max(top, 0));
    }

    // Rows are toggled with their checkbox; a selection highlight would only add noise.
    protected override void OnItemSelectionChanged(ListViewItemSelectionChangedEventArgs e)
    {
        if (e.IsSelected) e.Item!.Selected = false;
        base.OnItemSelectionChanged(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        FitFirstColumn();
    }

    /// <summary>Stretch the name column so the columns always fill the width.</summary>
    public void FitFirstColumn()
    {
        if (Columns.Count < 2) return;
        int others = 0;
        for (int i = 1; i < Columns.Count; i++) others += Columns[i].Width;
        int w = ClientSize.Width - others - 2;
        if (w > 60 && Columns[0].Width != w) Columns[0].Width = w;
    }

    protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e)
    {
        using var bg = new SolidBrush(Theme.Card);
        e.Graphics.FillRectangle(bg, e.Bounds);
        using var line = new Pen(Theme.CardBorder);
        e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    (e.Header?.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(e.Graphics, e.Header?.Text, Font, Rectangle.Inflate(e.Bounds, -8, 0), Theme.TextMuted, flags);
    }

    protected override void OnDrawItem(DrawListViewItemEventArgs e)
    {
        if (View != View.Details) e.DrawDefault = true;
    }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        if (e.SubItem is null || e.Item is null) return;
        var g = e.Graphics;
        float s = DeviceDpi / 96f;
        var sensor = e.Item.Tag as TempSensor;
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, e.Bounds);
        using (var sep = new Pen(Color.FromArgb(0x33, 0x33, 0x33)))
            g.DrawLine(sep, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (e.ColumnIndex == 0)
        {
            // Fluent checkbox, drawn where the native (invisible) checkbox takes clicks.
            float box = 16 * s;
            var cb = new RectangleF(e.Bounds.X + 4 * s, e.Bounds.Y + (e.Bounds.Height - box) / 2, box, box);
            using (var path = Theme.RoundRect(cb, 3 * s))
            {
                if (e.Item.Checked)
                {
                    using var fill = new SolidBrush(Theme.Accent);
                    g.FillPath(fill, path);
                    using var tick = new Pen(Theme.OnAccent, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(tick, new[]
                    {
                        new PointF(cb.X + box * 0.25f, cb.Y + box * 0.52f),
                        new PointF(cb.X + box * 0.43f, cb.Y + box * 0.70f),
                        new PointF(cb.X + box * 0.76f, cb.Y + box * 0.32f),
                    });
                }
                else
                {
                    using var border = new Pen(Theme.TextMuted, 1 * s);
                    g.DrawPath(border, path);
                }
            }

            // Line-color swatch.
            float sx = cb.Right + 12 * s;
            if (sensor is not null)
            {
                using var sw = new SolidBrush(sensor.Color);
                using var swPath = Theme.RoundRect(new RectangleF(sx, e.Bounds.Y + e.Bounds.Height * 0.25f, 3 * s, e.Bounds.Height * 0.5f), 1.5f * s);
                g.FillPath(sw, swPath);
            }

            // Sensor name, component name underneath.
            int tx = (int)(sx + 12 * s);
            int width = e.Bounds.Right - tx - 4;
            int mid = e.Bounds.Y + e.Bounds.Height / 2;
            using var small = Theme.UiFont(8f);
            TextRenderer.DrawText(g, e.Item.Text, Font, new Rectangle(tx, mid - (int)(19 * s), width, (int)(19 * s)), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, sensor?.Hardware ?? "", small, new Rectangle(tx, mid + (int)(1 * s), width, (int)(16 * s)), Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            return;
        }

        var rect = new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
        TextRenderer.DrawText(g, e.SubItem.Text, Font, rect, e.SubItem.ForeColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

        // Status dot before the current reading.
        if (e.ColumnIndex == 1 && sensor?.Current is not null)
        {
            int textW = TextRenderer.MeasureText(e.SubItem.Text, Font).Width;
            float d = 7 * s;
            using var dot = new SolidBrush(Theme.StatusColor(sensor.Type, sensor.Current));
            g.FillEllipse(dot, rect.Right - textW - d - 2 * s, e.Bounds.Y + (e.Bounds.Height - d) / 2f, d, d);
        }
    }
}

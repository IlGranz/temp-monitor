using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;

namespace TempMonitor;

/// <summary>Fluent 2 (Windows 11 dark) palette with Real-Time Monitoring status colors.</summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(0x20, 0x20, 0x20);
    public static readonly Color Bar = Color.FromArgb(0x1C, 0x1C, 0x1C);
    public static readonly Color Card = Color.FromArgb(0x2B, 0x2B, 0x2B);
    public static readonly Color CardBorder = Color.FromArgb(0x3A, 0x3A, 0x3A);
    public static readonly Color Control = Color.FromArgb(0x2D, 0x2D, 0x2D);
    public static readonly Color ControlSelected = Color.FromArgb(0x45, 0x45, 0x45);
    public static readonly Color Grid = Color.FromArgb(0x3A, 0x3A, 0x3A);
    public static readonly Color Text = Color.FromArgb(0xFF, 0xFF, 0xFF);
    public static readonly Color TextDim = Color.FromArgb(0xC5, 0xC5, 0xC5);
    public static readonly Color TextMuted = Color.FromArgb(0x9D, 0x9D, 0x9D);
    public static readonly Color Accent = Color.FromArgb(0x60, 0xCD, 0xFF);
    public static readonly Color OnAccent = Color.FromArgb(0x00, 0x00, 0x00);

    public static readonly Color Normal = Color.FromArgb(0x6C, 0xCB, 0x5F);
    public static readonly Color Caution = Color.FromArgb(0xFC, 0xE1, 0x00);
    public static readonly Color Critical = Color.FromArgb(0xFF, 0x99, 0xA4);

    public const string FontFamily = "Segoe UI Variable Text";

    public static Font UiFont(float size, FontStyle style = FontStyle.Regular)
    {
        var f = new Font(FontFamily, size, style);
        return f.Name == FontFamily ? f : new Font("Segoe UI", size, style);
    }

    /// <summary>Warning and critical thresholds (°C), per component type.</summary>
    public static (float Warn, float Crit) Limits(HardwareType type) => type switch
    {
        HardwareType.Cpu => (80, 90),
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => (80, 90),
        HardwareType.Storage => (55, 70),
        HardwareType.Memory => (55, 75),
        HardwareType.Motherboard => (65, 80),
        _ => (70, 85),
    };

    public static Color StatusColor(HardwareType type, float? value)
    {
        if (value is not float v) return TextMuted;
        var (warn, crit) = Limits(type);
        return v >= crit ? Critical : v >= warn ? Caution : Normal;
    }

    public static string StatusText(HardwareType type, float? value)
    {
        if (value is not float v) return "–";
        var (warn, crit) = Limits(type);
        return v >= crit ? "Critico" : v >= warn ? "Caldo" : "Normale";
    }

    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillCard(Graphics g, Rectangle bounds, float radius, Color fill, Color border)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1.5f, bounds.Height - 1.5f);
        using var path = RoundRect(r, radius);
        using var b = new SolidBrush(fill);
        using var pen = new Pen(border);
        g.FillPath(b, path);
        g.DrawPath(pen, path);
    }
}

static class Native
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    public static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);

    /// <summary>Dark title bar in the same gray as the window (Windows 11).</summary>
    public static void DarkTitleBar(IntPtr hwnd, Color caption)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        int colorRef = caption.R | caption.G << 8 | caption.B << 16;
        DwmSetWindowAttribute(hwnd, 35, ref colorRef, sizeof(int)); // DWMWA_CAPTION_COLOR
    }
}

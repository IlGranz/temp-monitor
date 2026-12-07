namespace TempMonitor;

/// <summary>The app icon (app.ico, embedded): a thermometer in front of a monitor. Drawn by tools\make-icon.ps1.</summary>
static class AppIcon
{
    static Icon Load(Size size)
    {
        using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("TempMonitor.app.ico")!;
        return new Icon(stream, size);
    }

    public static Icon Window() => Load(new Size(256, 256));

    public static Icon Tray() => Load(SystemInformation.SmallIconSize);
}

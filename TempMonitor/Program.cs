namespace TempMonitor;

static class Program
{
    // One copy at a time: opening Temp Monitor again just shows the window of the copy already running
    // (for example the one started with Windows, sitting in the tray).
    const string MutexName = @"Local\TempMonitor.SingleInstance";
    public const string ShowEventName = @"Local\TempMonitor.Show";
    static Mutex? _instance;

    [STAThread]
    static void Main(string[] args)
    {
        // Diagnostic mode: TempMonitor.exe --dump <file>  writes every temperature sensor found to a text file.
        if (args.Length >= 2 && args[0] == "--dump")
        {
            SensorService.Dump(args[1]);
            return;
        }

        ApplicationConfiguration.Initialize();

        // Preview mode: TempMonitor.exe --screenshot <file.png>  renders the window with demo data, off screen.
        if (args.Length >= 2 && args[0] == "--screenshot")
        {
            var form = new MainForm { Demo = true, StartPosition = FormStartPosition.Manual, Location = new Point(-10000, -10000), ShowInTaskbar = false };
            form.Shown += async (_, _) =>
            {
                await Task.Delay(1500);
                using var bmp = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                bmp.Save(args[1]);
                form.Close();
            };
            Application.Run(form);
            return;
        }

        _instance = new Mutex(true, MutexName, out bool first);
        if (!first)
        {
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch (WaitHandleCannotBeOpenedException) { }
            return;
        }

        Application.Run(new MainForm { StartHidden = args.Contains(StartupTask.TrayArgument) });
        ReleaseSingleInstance();
    }

    /// <summary>Lets another copy start (used before restarting the app).</summary>
    public static void ReleaseSingleInstance()
    {
        if (_instance is null) return;
        try { _instance.ReleaseMutex(); } catch (ApplicationException) { }
        _instance.Dispose();
        _instance = null;
    }
}

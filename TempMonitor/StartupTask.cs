using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace TempMonitor;

/// <summary>
/// "Avvia con Windows": a Task Scheduler task that starts Temp Monitor at logon, minimized to the tray.
/// A task (rather than the Startup folder) because the app needs administrator rights: the task starts it
/// elevated without the UAC prompt. Creating or deleting the task needs administrator rights too.
/// </summary>
static class StartupTask
{
    const string TaskName = "Temp Monitor";
    public const string TrayArgument = "--tray";

    public static bool IsEnabled()
    {
        var (code, output) = Schtasks($"/Query /TN \"{TaskName}\" /XML");
        // Enabled only if it starts this copy of the program (not an older one elsewhere).
        return code == 0 && output.Contains(SecurityElement.Escape(Environment.ProcessPath!), StringComparison.OrdinalIgnoreCase);
    }

    public static void Enable()
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = SecurityElement.Escape(Environment.ProcessPath!);
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Avvia Temp Monitor all'accesso, ridotto a icona vicino all'orologio.</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT10S</Delay></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{exe}</Command><Arguments>{TrayArgument}</Arguments></Exec>
              </Actions>
            </Task>
            """;
        string file = Path.Combine(Path.GetTempPath(), "TempMonitor-task.xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try
        {
            var (code, output) = Schtasks($"/Create /TN \"{TaskName}\" /XML \"{file}\" /F");
            if (code != 0) throw new InvalidOperationException(output.Trim());
        }
        finally
        {
            File.Delete(file);
        }
    }

    public static void Disable()
    {
        var (code, output) = Schtasks($"/Delete /TN \"{TaskName}\" /F");
        if (code != 0) throw new InvalidOperationException(output.Trim());
    }

    static (int Code, string Output) Schtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks.exe", args)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(10000);
        return (p.ExitCode, output);
    }
}

using System.Diagnostics;

namespace NvidiaPowerSlider;

/// <summary>
/// Manages a Task Scheduler logon task. A scheduled task with highest run level
/// is used instead of a registry Run key so the app can start elevated at logon
/// without a UAC prompt (elevation is required to change the power limit).
/// </summary>
internal static class StartupManager
{
    private const string TaskName = "NvidiaPowerSlider";

    public static bool IsEnabled()
    {
        return RunSchtasks(new[] { "/Query", "/TN", TaskName }) == 0;
    }

    public static bool Enable()
    {
        var exePath = Application.ExecutablePath;
        return RunSchtasks(new[]
        {
            "/Create", "/F",
            "/TN", TaskName,
            "/SC", "ONLOGON",
            "/RL", "HIGHEST",
            "/TR", $"\"{exePath}\" --tray"
        }) == 0;
    }

    public static bool Disable()
    {
        return RunSchtasks(new[] { "/Delete", "/F", "/TN", TaskName }) == 0;
    }

    private static int RunSchtasks(string[] arguments)
    {
        try
        {
            var startInfo = new ProcessStartInfo("schtasks.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var argument in arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            if (process == null)
                return -1;
            process.WaitForExit(10_000);
            return process.HasExited ? process.ExitCode : -1;
        }
        catch
        {
            return -1;
        }
    }
}

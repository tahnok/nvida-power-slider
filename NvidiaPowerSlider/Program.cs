namespace NvidiaPowerSlider;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool startInTray = args.Any(a =>
            a.Equals("--tray", StringComparison.OrdinalIgnoreCase) ||
            a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));

        // Only one instance at a time (the startup task may race a manual launch).
        using var mutex = new Mutex(true, @"Local\NvidiaPowerSlider", out bool isFirstInstance);
        if (!isFirstInstance)
            return;

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(startInTray));
    }
}

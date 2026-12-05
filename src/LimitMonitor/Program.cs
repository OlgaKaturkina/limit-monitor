namespace LimitMonitor;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var instance = new Mutex(true, @"Local\LimitMonitor.Windows", out var firstInstance);
        if (!firstInstance)
        {
            MessageBox.Show("Монитор уже работает. Откройте его значок в трее Windows.",
                "Монитор лимитов и сети", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var monitor = new MonitorContext(openOnStart: !args.Contains("--tray", StringComparer.Ordinal));
        Application.Run(monitor);
    }
}

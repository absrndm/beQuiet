internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            MessageBox.Show("beQuiet is already running. Look for its icon in the system tray, next to the clock.",
                "beQuiet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var app = new TrayApp();
        Application.Run(app);
    }
}

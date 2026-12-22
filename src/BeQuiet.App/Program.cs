internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            MessageBox.Show("beQuiet is already running. Look for its icon in the system tray, next to the clock.",
                "beQuiet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var path = Environment.ProcessPath!;
        if (args is ["--updated", var key] && Guid.TryParseExact(key, "N", out var id))
            _ = RemoveBackup($"{path}.{id:N}.old");

        using var app = new TrayApp(args is ["--preview"]);
        Application.Run(app);
        if (app.Installation is { } install)
        {
            instance.Dispose();
            try
            {
                install.Release.Replace(path, install.Bytes, token =>
                {
                    using var child = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path)
                    {
                        ArgumentList = { "--updated", token }, UseShellExecute = false
                    }) ?? throw new IOException();
                    if (child.WaitForExit(1500))
                        throw new IOException();
                });
            }
            catch (Exception)
            {
                MessageBox.Show("The update failed. Check the app folder and reopen beQuiet.", "beQuiet",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    private static async Task RemoveBackup(string backup)
    {
        // Give the previous process time to exit and release its image.
        await Task.Delay(3000).ConfigureAwait(false);
        try { File.Delete(backup); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

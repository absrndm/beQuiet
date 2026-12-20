using System.Runtime.InteropServices;

// Shows what Windows media controls report, the active Core Audio playback sessions and the
// one session that matches the only playing app. Read-only.
internal static class PlaybackDiagnostic
{
    public static int Run(bool check)
    {
        using var stop = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };
        using var media = new MediaControls();
        var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
        string? previous = null;
        bool failed = false;
        try
        {
            do
            {
                string current;
                try
                {
                    var players = media.Snapshot();
                    var sessions = PlaybackSessions.Active(devices);
                    var (selected, reason) = PlaybackSessions.Select(players, sessions);
                    current = string.Join(Environment.NewLine,
                    [
                        .. Lines("Player", players),
                        .. Lines("Active audio", sessions),
                        $"  Selected: {selected?.ToString() ?? $"none, {reason}"}"
                    ]);
                    failed = false;
                }
                catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidCastException)
                {
                    current = $"  Selected: none, error 0x{error.HResult:X8}";
                    failed = true;
                }
                if (current != previous)
                    Console.WriteLine($"{DateTimeOffset.Now:HH:mm:ss.fff}{Environment.NewLine}{current}{Environment.NewLine}");
                previous = current;
            } while (!check && !stop.Wait(250));
        }
        finally
        {
            Marshal.ReleaseComObject(devices);
        }
        return failed ? 1 : 0;
    }

    private static IEnumerable<string> Lines<T>(string label, List<T> items) =>
        items.Select(item => $"{item}").DefaultIfEmpty("none")
            .Order(StringComparer.Ordinal).Select(line => $"  {label}: {line}");
}

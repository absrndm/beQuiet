using System.Runtime.InteropServices;

// Lowers the selected playback session once, waits and restores it.
internal static class VolumeTest
{
    private static readonly TimeSpan Hold = TimeSpan.FromSeconds(5);

    public static int Run(bool dryRun)
    {
        using var media = new MediaControls();
        var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
        Player? player = null;
        try
        {
            (player, var reason) = PlaybackSessions.OpenSelected(devices, media);
            if (player is null)
            {
                Console.WriteLine($"Nothing changed: {reason}.");
                return 0;
            }

            Console.WriteLine($"Selected: {player.Description}");
            var volume = new SessionVolume(player.Volume);
            if (volume.Original <= volume.Target)
                Console.WriteLine($"Nothing changed: already at {volume.Original:P0}.");
            else if (dryRun)
                Console.WriteLine($"Dry run: would go from {volume.Original:P0} to {volume.Target:P0} and back to {volume.Original:P0}.");
            else
                LowerAndRestore(volume);
            return 0;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            Console.Error.WriteLine($"Audio error (0x{error.HResult:X8}). Check the app's volume in the mixer.");
            return 1;
        }
        finally
        {
            if (player is not null)
                Marshal.ReleaseComObject(player.Volume);
            Marshal.ReleaseComObject(devices);
        }
    }

    private static void LowerAndRestore(SessionVolume volume)
    {
        using var exit = new SafeExit();
        // A manual change is kept during the hold. The original volume returns afterwards.
        Console.WriteLine(volume.Lower()
            ? $"Lowered to {volume.Target:P0}. Holding for {Hold.TotalSeconds:0} seconds."
            : $"You changed the volume. Keeping it for {Hold.TotalSeconds:0} seconds.");
        if (exit.Wait(Hold))
            Console.WriteLine("Interrupted. Restoring before exit.");
        Console.WriteLine(volume.Restore()
            ? $"Restored to {volume.Original:P0}."
            : "You changed the volume during the restore. Leaving it as it is.");
    }
}

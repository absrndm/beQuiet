using System.Runtime.InteropServices;

internal sealed record AudioSession(string Id, string? Process, uint Pid, string? AppId, float Volume, int Output)
{
    public override string ToString() =>
        $"{(Process is null ? "ambiguous identity" : $"{Process} ({Pid})")} | volume {Volume:P0} | output {Output}";
}

// Reads active Core Audio playback sessions and selects the one that belongs to the only playing app.
internal static class PlaybackSessions
{
    private const int Render = 0;

    public static List<AudioSession> Active(IMMDeviceEnumerator devices) => Enumerate(devices, false);

    // A paused player can still have a volume control before it produces audio.
    internal static List<AudioSession> Enumerate(IMMDeviceEnumerator devices, bool includeInactive)
    {
        const int sessionInactive = 0, sessionActive = 1;
        var result = new List<AudioSession>();
        CoreAudio.Visit(devices, Render, (session, output) =>
        {
            // S_OK identifies the system sounds session, which is never a player.
            var state = session.GetState();
            if ((state != sessionActive && !(includeInactive && state == sessionInactive)) || session.IsSystemSoundsSession() == 0)
                return;

            var status = session.GetProcessId(out var pid);
            Marshal.ThrowExceptionForHR(status);
            // A positive success code can indicate a shared session.
            var name = status == 0 && pid != 0 ? AudioProcess.Name(pid) : null;
            result.Add(new(session.GetSessionInstanceIdentifier(), name, pid,
                name is null ? null : AudioProcess.AppId(pid),
                ((ISimpleAudioVolume)session).GetMasterVolume(), output));
        });
        return result;
    }

    // Each app needs exactly one match and no two apps may claim the same session.
    public static Dictionary<string, AudioSession> SelectAll(List<MediaPlayer> players, List<AudioSession> sessions)
    {
        var ids = players.Where(p => p.IsPlaying).Select(p => p.AppId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var result = new Dictionary<string, AudioSession>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            var matches = sessions.Where(s => Matches(id, s)).ToList();
            if (matches.Count == 1 && ids.Count(other => Matches(other, matches[0])) == 1)
                result.Add(id, matches[0]);
        }
        return result;
    }

    // Returns the only safe session to control, or null and the reason to skip.
    public static (AudioSession? Session, string Reason) Select(List<MediaPlayer> players, List<AudioSession> sessions)
    {
        var playing = players.Where(player => player.IsPlaying).Select(player => player.AppId)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (playing.Count == 0)
            return (null, "nothing is playing");
        if (playing.Count > 1)
            return (null, "more than one app is playing");

        var matches = sessions.Where(session => Matches(playing[0], session)).ToList();
        return matches.Count switch
        {
            0 => (null, $"{playing[0]} has no recognizable audio session"),
            1 => (matches[0], ""),
            _ => (null, $"{playing[0]} has more than one audio session")
        };
    }

    // Opens the selected session, or returns null and the reason to skip. The caller owns the
    // returned volume object and must release it.
    public static (Player? Player, string Reason) OpenSelected(IMMDeviceEnumerator devices, MediaControls media)
    {
        var players = media.Snapshot();
        var playing = players.Find(player => player.IsPlaying);
        var (session, reason) = Select(players, playing is null ? [] : Active(devices));
        if (playing is null || session is null)
            return (null, reason);
        var volume = OpenVolume(devices, session.Id);
        return volume is null ? (null, "the audio session no longer exists")
            : (new(playing.AppId, volume, session.ToString()), "");
    }

    internal static ISimpleAudioVolume? OpenVolume(IMMDeviceEnumerator devices, string id)
    {
        ISimpleAudioVolume? result = null;
        CoreAudio.Visit(devices, Render, (session, _) =>
        {
            if (result is not null || session.GetSessionInstanceIdentifier() != id)
                return;
            // A separate wrapper outlives the ones released after the visit.
            var pointer = Marshal.GetIUnknownForObject(session);
            try
            {
                result = (ISimpleAudioVolume)Marshal.GetUniqueObjectForIUnknown(pointer);
            }
            finally
            {
                Marshal.Release(pointer);
            }
        });
        return result;
    }

    // The shape of the app ID decides the comparison. Unknown shapes never match.
    private static bool Matches(string appId, AudioSession session)
    {
        // Packaged apps expose the same ID on both sides.
        if (appId.Contains('!'))
            return appId.Equals(session.AppId, StringComparison.OrdinalIgnoreCase);
        // Chrome and Edge can append a profile or web app to their base ID. Firefox reports a hash
        // of its install path, so only the default location is recognized.
        var executable = appId.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(appId)[..^4]
            : appId.Split('.')[0].ToUpperInvariant() switch
            {
                "CHROME" => "chrome",
                "MSEDGE" => "msedge",
                "308046B0AF4A39CB" => "firefox",
                _ => null
            };
        return executable is not null && executable.Equals(session.Process, StringComparison.OrdinalIgnoreCase);
    }
}

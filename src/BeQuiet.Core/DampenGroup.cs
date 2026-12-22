using System.Runtime.InteropServices;

// Share one media snapshot across independent per-app fades. Enumerate audio outputs
// only when a new player needs a volume handle.
internal sealed class DampenGroup(Func<List<MediaPlayer>> snapshot, Func<bool, List<AudioSession>> audio,
    Func<string, ISimpleAudioVolume?> open, Func<DictationSettings> settings, Action<string> log,
    Action<DuckingState>? report, PendingVolumes pending)
{
    private readonly Dictionary<string, DictationDucker> channels = new(StringComparer.OrdinalIgnoreCase);
    private List<MediaPlayer> players = [];
    private Dictionary<string, AudioSession>? matches;
    public TimeSpan PlayerInterval => TimeSpan.FromMilliseconds(settings().PlaybackPollMs);
    private TimeSpan nextScan, resumeDeadline;
    private bool active;
    private DuckingState state;

    public bool HasPlayers => channels.Values.Any(c => c.HasPlayer);
    public bool IsLowering => channels.Values.Any(c => c.IsLowering);
    public bool IsRestoring => channels.Values.Any(c => c.IsRestoring);
    public TimeSpan UntilNextScan(TimeSpan now) => active ? nextScan - now : TimeSpan.MaxValue;

    public void Adopt(Player player, float original)
    {
        active = true;
        nextScan = TimeSpan.Zero;
        Run(() => Channel(player.AppId).Adopt(player, original));
    }

    // Prepare only the transports Pause is about to resume. This does not send Play.
    public void Prepare(List<string> ids, TimeSpan now)
    {
        if (ids.Count == 0)
            return;
        active = true;
        nextScan = now;
        resumeDeadline = now + TimeSpan.FromSeconds(1);
        Run(() =>
        {
            players = [.. snapshot()];
            // Include the pending sessions in the match even if Windows still reports Paused.
            players.AddRange(ids.Select(id => new MediaPlayer(id, 4)));
            matches = PlaybackSessions.SelectAll(players, audio(true));
            foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (matches.ContainsKey(id))
                    Run(() => Channel(id).Update(true, now, lateStart: true));
            }
        });
    }

    private DictationDucker Channel(string id)
    {
        if (!channels.TryGetValue(id, out var channel))
        {
            channel = new DictationDucker(() => Open(id), StateOf, settings, log, pending: pending);
            channels.Add(id, channel);
        }
        return channel;
    }

    public void Update(bool microphone, TimeSpan now)
    {
        if ((microphone || (channels.Count == 0 && pending.Any)) && (!active && microphone || now >= nextScan))
        {
            nextScan = now + (microphone ? PlayerInterval : TimeSpan.FromSeconds(1));
            players = snapshot();
            matches = null;
            if (now >= resumeDeadline)
                resumeDeadline = TimeSpan.Zero;
            foreach (var player in players.Where(p => p.IsPlaying))
                Channel(player.AppId);
        }
        var late = active;
        active = microphone;
        foreach (var (id, channel) in channels)
        {
            Run(() => channel.Update(microphone, now, late));
            if (!channel.HasPlayer && (!microphone || !Playing(id)))
                channels.Remove(id);
        }
        Report();
    }

    private bool Playing(string id) => players.Any(p => p.IsPlaying && p.AppId.Equals(id, StringComparison.OrdinalIgnoreCase));

    private PlayerState StateOf(string id) =>
        players.Any(p => !p.IsPaused && p.AppId.Equals(id, StringComparison.OrdinalIgnoreCase)) ? PlayerState.Playing
        : resumeDeadline == TimeSpan.Zero && players.Any(p => p.IsPlaying) ? PlayerState.Replaced : PlayerState.Paused;

    private (Player?, string) Open(string id)
    {
        if (!Playing(id))
            return (null, "not playing");
        matches ??= PlaybackSessions.SelectAll(players, audio(false));
        if (!matches.TryGetValue(id, out var session))
            return (null, "no unique audio match");
        var volume = open(session.Id);
        return volume == null ? (null, "audio session closed") : (new Player(id, volume, session.ToString()), "");
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            log($"Audio error (0x{e.HResult:X8}).");
        }
    }

    public void Finish(bool atOnce)
    {
        foreach (var channel in channels.Values)
            Run(() => channel.Finish(atOnce));
        channels.Clear();
        active = false;
        nextScan = resumeDeadline = TimeSpan.Zero;
        Report();
    }

    private void Report()
    {
        var next = channels.Values.Any(c => c.State == DuckingState.Lowered) ? DuckingState.Lowered
            : channels.Values.Any(c => c.State == DuckingState.Raising) ? DuckingState.Raising : DuckingState.Idle;
        if (next == state)
            return;
        state = next;
        report?.Invoke(state);
    }
}

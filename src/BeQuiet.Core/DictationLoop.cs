using System.Diagnostics;
using System.Runtime.InteropServices;

// TurnOff restores the player with a quick fade. Exit restores it in one step, so nothing is left
// pending when the process ends.
internal enum LoopCommand { Continue, TurnOff, Exit }

// Lowers the selected player while an eligible app holds the microphone.
internal static class DictationLoop
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan PlayerInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan FadeInterval = TimeSpan.FromMilliseconds(20);
    // Lowering is usually much shorter, so it needs finer steps.
    private static readonly TimeSpan LowerInterval = TimeSpan.FromMilliseconds(10);

    // Blocks until wait returns something other than Continue, then restores the player. Call it from
    // an MTA thread. The given wait pauses for up to the requested time.
    public static void Run(Func<DictationSettings> getSettings, Func<TimeSpan, LoopCommand> wait,
        Action<string> log, Action<DuckingState>? onStateChanged = null)
    {
        using var media = new MediaControls();
        var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
        var pending = new PendingVolumes(PendingVolumes.DefaultPath);
        var pause = new DictationPause(media.Playing, () => PlaybackSessions.OpenSelected(devices, media).Player,
            onStateChanged, pending);
        bool pausing = false;
        var ducker = new DictationDucker(
            () => PlaybackSessions.OpenSelected(devices, media),
            appId => GetState(media.Snapshot(), appId), getSettings, log, onStateChanged,
            pending);
        var captures = new Dictionary<string, MicrophoneSession>();
        var clock = Stopwatch.StartNew();
        var nextPoll = TimeSpan.Zero;
        bool active = false;
        var users = "";
        int microphoneError = 0, playerError = 0;
        // An unexpected error also restores in one step.
        var command = LoopCommand.Exit;

        try
        {
            do
            {
                var settings = getSettings();
                if (pausing != settings.Pause)
                {
                    if (pausing)
                        pause.Finish();
                    else
                        Try(() => ducker.Finish(true), ref playerError, log);
                    pausing = settings.Pause;
                    nextPoll = TimeSpan.Zero;
                }
                if (clock.Elapsed >= nextPoll)
                {
                    var previous = captures;
                    // Without a reading, assume silence so the player is restored.
                    if (!Try(() => captures = MicrophoneSessions.Active(devices, getSettings(), captures), ref microphoneError, log))
                        captures = [];
                    active = captures.Values.Any(session => session.Excluded == false);
                    var current = string.Join(", ", captures.Values.Select(session => $"{session}").Order(StringComparer.Ordinal));
                    if (current != users)
                        log($"Microphone: {(current.Length == 0 ? "free" : current)}.");
                    users = current;
                    // The user corrected a rule, so there is no end of dictation to wait for or fade from.
                    if (MicrophoneSessions.ExcludedInUse(previous, captures))
                    {
                        if (pausing) pause.Finish();
                        else Try(() => ducker.Finish(true), ref playerError, log);
                    }
                    nextPoll = clock.Elapsed + PollInterval;
                }
                if (pausing)
                    Try(() => pause.Update(active, clock.Elapsed, settings), ref playerError, log);
                else
                    Try(() => ducker.Update(active, clock.Elapsed), ref playerError, log);
            } while ((command = wait(pause.Fast || ducker.IsLowering ? LowerInterval
                : ducker.IsRestoring ? FadeInterval
                : ducker.IsWaitingForPlayer ? PlayerInterval : PollInterval)) == LoopCommand.Continue);
        }
        finally
        {
            pause.Finish();
            Try(() => ducker.Finish(atOnce: command != LoopCommand.TurnOff), ref playerError, log);
            Marshal.ReleaseComObject(devices);
        }
    }

    private static PlayerState GetState(List<MediaPlayer> players, string appId) =>
        players.Any(player => player.AppId == appId && !player.IsPaused) ? PlayerState.Playing
        : players.Any(player => player.IsPlaying) ? PlayerState.Replaced : PlayerState.Paused;

    // Reports an error only when it differs from the previous one.
    private static bool Try(Action action, ref int lastError, Action<string> log)
    {
        try
        {
            action();
            lastError = 0;
            return true;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            if (error.HResult != lastError)
                log($"Audio error (0x{error.HResult:X8}).");
            lastError = error.HResult;
            return false;
        }
    }
}

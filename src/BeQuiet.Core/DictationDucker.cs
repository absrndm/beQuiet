using System.Runtime.InteropServices;

// Replaced means that the player is paused and another one is playing.
internal enum PlayerState { Playing, Paused, Replaced }

// What the tray icon shows about the player. It follows the dictation more than the volume: Lowered
// starts before the drop, Raising starts before the wait, and resuming goes straight back to Lowered.
internal enum DuckingState { Idle, Lowered, Raising }

// Decides when to lower and restore the player. A dictation lasts from the first capture until
// the volume is back. It handles one player at a time and lets go of it when playback pauses.
// Every fade advances one step per update, so a long one never delays a stop or an exit.
internal sealed class DictationDucker
{
    // Ignores the brief pauses some players report between tracks.
    private static readonly TimeSpan PauseConfirmation = TimeSpan.FromSeconds(1);
    // A session never recovers once its output is gone, so a lasting failure lets go of the player.
    private static readonly TimeSpan FailureLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RecoveryInterval = TimeSpan.FromSeconds(1);
    private readonly Func<(Player? Player, string Reason)> openPlayer;
    private readonly Func<string, PlayerState> getState;
    private readonly Func<DictationSettings> getSettings;
    private readonly Action<string> log;
    private readonly Action<DuckingState>? onStateChanged;
    private readonly PendingVolumes pending;
    private TimeSpan nextRecovery;
    private DuckingState reported;
    // Interrupted means that dictation ended before the volume reached the floor.
    private bool inDictation, rising, interrupted;
    private TimeSpan? loweringSince, endedAt, pausedAt, failingSince;
    private TimeSpan fadeDown, wait, fadeUp;
    private string? skipReason;
    private Player? player;
    private SessionVolume? lowered;

    // The floor is read when a player is lowered, the fade down when it starts, and the wait and the
    // fade up when dictation ends. The last callback reports each state as it begins. Players that a
    // previous run left low are in the pending volumes.
    public DictationDucker(Func<(Player? Player, string Reason)> openPlayer, Func<string, PlayerState> getState,
        Func<DictationSettings> getSettings, Action<string> log, Action<DuckingState>? onStateChanged = null,
        PendingVolumes? pending = null)
    {
        this.pending = pending ?? new();
        this.openPlayer = openPlayer;
        this.getState = getState;
        this.getSettings = getSettings;
        this.log = log;
        this.onStateChanged = onStateChanged;
    }

    // While either is true, call Update often enough for the fade to sound smooth.
    public DuckingState State => reported;
    public bool HasPlayer => player != null;
    public bool IsLowering => loweringSince is not null;

    public bool IsRestoring => endedAt is not null;

    // While true, call Update often enough to catch playback as soon as it starts.
    public bool IsWaitingForPlayer => inDictation && endedAt is null && (player is null || pausedAt is not null);

    public void Update(bool microphoneActive, TimeSpan now, bool lateStart = false)
    {
        try
        {
            if (microphoneActive)
                Dictating(now, lateStart);
            else if (inDictation)
                Restoring(now);
            else if (pending.Any && now >= nextRecovery)
            {
                nextRecovery = now + RecoveryInterval;
                Recover();
            }
            failingSince = null;
        }
        catch
        {
            failingSince ??= now;
            if (player is not null && now - failingSince >= FailureLimit)
            {
                failingSince = null;
                Finish(atOnce: true);
            }
            throw;
        }
    }

    // Continue an interrupted Pause fade on the same mixer handle without
    // restoring full volume between modes. This channel takes ownership.
    public void Adopt(Player current, float original)
    {
        player = current;
        inDictation = true;
        var target = Math.Min(original, getSettings().Floor / 100f);
        lowered = new SessionVolume(current.Volume, target, original);
        pending.Remember(current.AppId, original, target);
        lowered.LowerAtOnce();
        Report(DuckingState.Lowered);
    }

    // Ends the dictation now and restores the player if it was lowered, with a quick fade unless
    // atOnce is set.
    public void Finish(bool atOnce)
    {
        try
        {
            if (lowered is not null)
            {
                if (atOnce)
                    lowered.RestoreAtOnce();
                Restored(atOnce || lowered.Restore());
            }
        }
        finally
        {
            Reset();
        }
    }

    // Restores a player that was left low, as soon as it is the one playing.
    private void Recover()
    {
        var (found, _) = openPlayer();
        if (found is null)
            return;
        try
        {
            if (pending.OriginalOf(found.AppId, found.Volume.GetMasterVolume()) is not { } original)
                return;
            found.Volume.SetMasterVolume(original, IntPtr.Zero);
            pending.Forget(found.AppId);
            log($"Recovered to {original:P0}: {found.Description}.");
        }
        finally
        {
            Release(found);
        }
    }

    private void Dictating(TimeSpan now, bool lateStart)
    {
        // Playback that starts during the dictation is lowered without a fade.
        var late = inDictation || lateStart;
        if (!inDictation)
            log("Dictation detected.");
        else if (endedAt is not null)
        {
            log("Dictation resumed.");
            if (lowered is not null)
                Report(DuckingState.Lowered);
        }
        inDictation = true;
        endedAt = null;

        if (player is null)
            Open(late, now);
        else if (rising || interrupted)
            StartLowering(now);
        else
            CheckPause(now);

        if (loweringSince is not null)
            StepLowering(now);
    }

    private void CheckPause(TimeSpan now)
    {
        var state = getState(player!.AppId);
        if (state == PlayerState.Playing)
        {
            pausedAt = null;
            return;
        }
        pausedAt ??= now;
        // Another player leaves no doubt about the pause and must be lowered right away.
        if (state == PlayerState.Paused && now - pausedAt < PauseConfirmation)
            return;

        log(state == PlayerState.Replaced ? "Another player took over." : "Playback is paused.");
        try
        {
            // Nothing is playing, so a fade would serve no purpose.
            if (lowered is not null)
            {
                lowered.RestoreAtOnce();
                Restored(true);
            }
        }
        finally
        {
            ReleasePlayer();
        }
        if (state == PlayerState.Replaced)
            Open(atOnce: true, now);
    }

    private void Restoring(TimeSpan now)
    {
        if (endedAt is null)
        {
            endedAt = now;
            pausedAt = null;
            interrupted = loweringSince is not null;
            loweringSince = null;
            var settings = getSettings();
            wait = Seconds(settings.Wait);
            fadeUp = Seconds(settings.FadeUp);
            log($"Dictation ended. Waiting {settings.Wait:0.#} s, then raising over {settings.FadeUp:0.#} s.");
            if (lowered is not null)
                Report(DuckingState.Raising);
        }
        var elapsed = now - endedAt.Value - wait;
        if (elapsed < TimeSpan.Zero)
            return;
        var progress = Progress(elapsed, fadeUp);
        if (lowered is null)
        {
            if (progress >= 1)
                Reset();
            return;
        }

        if (!rising)
            lowered.BeginFade();
        rising = true;
        var applied = lowered.StepRestore(progress);
        if (applied && progress < 1)
            return;
        Restored(applied);
        Reset();
    }

    private void Open(bool atOnce, TimeSpan now)
    {
        (player, var reason) = openPlayer();
        if (player is null)
        {
            // Keep trying, since media can start during the dictation.
            if (reason != skipReason)
                log($"Nothing changed: {reason}.");
            skipReason = reason;
            return;
        }

        var volume = new SessionVolume(player.Volume, getSettings().Floor / 100f,
            pending.OriginalOf(player.AppId, player.Volume.GetMasterVolume()));
        if (volume.Original <= volume.Target)
        {
            log($"Nothing changed: {player.Description} is already low.");
            return;
        }
        pending.Remember(player.AppId, volume.Original, volume.Target);
        lowered = volume;
        Report(DuckingState.Lowered);
        if (atOnce)
        {
            volume.LowerAtOnce();
            LogLowered(true);
        }
        else
            StartLowering(now);
    }

    private void StartLowering(TimeSpan now)
    {
        rising = interrupted = false;
        fadeDown = Seconds(getSettings().FadeDown);
        lowered!.BeginFade();
        loweringSince = now;
    }

    private void StepLowering(TimeSpan now)
    {
        var progress = Progress(now - loweringSince!.Value, fadeDown);
        var applied = lowered!.StepLower(progress);
        if (applied && progress < 1)
            return;
        loweringSince = null;
        LogLowered(applied);
    }

    private void Report(DuckingState state)
    {
        if (state == reported)
            return;
        reported = state;
        onStateChanged?.Invoke(state);
    }

    private void ReleasePlayer()
    {
        if (player is not null)
            Release(player);
        player = null;
        lowered = null;
        rising = interrupted = false;
        loweringSince = null;
        pausedAt = null;
        skipReason = null;
        Report(DuckingState.Idle);
    }

    private static void Release(Player player)
    {
        if (Marshal.IsComObject(player.Volume))
            Marshal.ReleaseComObject(player.Volume);
    }

    private void Reset()
    {
        ReleasePlayer();
        inDictation = false;
        endedAt = null;
    }

    private static TimeSpan Seconds(decimal value) => TimeSpan.FromSeconds((double)value);

    private static double Progress(TimeSpan elapsed, TimeSpan duration) => duration > TimeSpan.Zero ? elapsed / duration : 1;

    private void LogLowered(bool completed) => log(completed
        ? $"Lowered to {lowered!.Target:P0}: {player!.Description}."
        : $"You changed the volume. Keeping it until you finish: {player!.Description}.");

    // A restore that throws never gets here, so its volume stays pending.
    private void Restored(bool completed)
    {
        pending.Forget(player!.AppId);
        log(completed ? $"Restored to {lowered!.Original:P0}."
            : "You changed the volume during the restore. Leaving it as it is.");
    }
}

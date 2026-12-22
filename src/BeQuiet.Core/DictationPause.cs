using System.Runtime.InteropServices;

internal sealed record PlaybackControl(object Identity, Func<int> Status, Func<bool, bool> Send, string AppId);

// A transport command targets one Windows session. A volume fade needs a separate,
// unambiguous Core Audio match. Multiple players therefore pause and resume directly.
internal sealed class DictationPause(Func<List<PlaybackControl>> playing, Func<Player?> open,
    Action<DuckingState>? report, PendingVolumes pending)
{
    private readonly HashSet<object> seen = new(ReferenceEqualityComparer.Instance);
    private readonly List<PlaybackControl> paused = [];
    private readonly HashSet<object> confirmed = new(ReferenceEqualityComparer.Instance);
    private PlaybackControl? owner, fading;
    private float original;
    private Player? player;
    private SessionVolume? volume;
    private TimeSpan start, nextScan;
    private TimeSpan? end;
    private bool active, rising;
    public bool Fast => fading != null || end != null;

    public void Update(bool microphone, TimeSpan now, DictationSettings settings)
    {
        if (microphone)
        {
            if (rising)
                Finish();
            if (!active || end != null)
                report?.Invoke(DuckingState.Lowered);
            active = true;
            end = null;
            if (fading != null)
            {
                if (!Step((now - start).TotalSeconds / (double)settings.PauseDown))
                    return;
                Pause(fading);
                Restore();
            }
            if (now < nextScan)
                return;
            ObserveManualPlayback();
            var sessions = playing();
            nextScan = now + TimeSpan.FromMilliseconds(250);
            foreach (var session in sessions)
            {
                if (!seen.Add(session.Identity))
                    continue;
                if (sessions.Count == 1 && player == null && paused.Count == 0 && Begin(session, now, false))
                    return;
                Pause(session);
            }
            return;
        }

        if (!active)
            return;
        if (end == null)
        {
            ObserveManualPlayback();
            end = now;
            report?.Invoke(DuckingState.Raising);
            // A short dictation can end before the pause command.
            if (fading != null)
                Restore();
        }
        if (now - end < TimeSpan.FromSeconds((double)settings.PauseWait))
            return;
        if (!rising)
        {
            rising = true;
            try
            {
                if (paused.Count == 1 && owner == paused[0] && IsPaused(owner) && playing().Count == 0)
                    Begin(owner, now, true);
            }
            catch (Exception e) when (Unavailable(e)) { }
            Resume();
        }
        if (fading == null || Step((now - start).TotalSeconds / (double)settings.PauseUp))
            Finish();
    }

    private bool Begin(PlaybackControl session, TimeSpan now, bool up)
    {
        try
        {
            if (!up)
            {
                player = open();
                if (player == null || player.AppId != session.AppId || session.Status() != 4)
                    return false;
                var current = player.Volume.GetMasterVolume();
                original = pending.OriginalOf(player.AppId, current) ?? current;
                owner = session;
            }
            if (player == null || original <= 0 || (up && Math.Abs(player.Volume.GetMasterVolume() - original) > 0.005f))
                return false;
            volume = new SessionVolume(player.Volume, 0, original);
            pending.Remember(player.AppId, original, 0);
            if (up)
                volume.LowerAtOnce();
            volume.BeginFade();
            start = now;
            fading = session;
            return true;
        }
        catch (Exception e) when (Unavailable(e)) { Restore(); return false; }
    }

    private bool Step(double progress)
    {
        try
        {
            if (rising ? volume!.StepRestore(progress) : volume!.StepLower(progress))
                return progress >= 1;
            if (rising)
                ClearFade();
        }
        catch (Exception e) when (Unavailable(e)) { }
        return true;
    }

    // Once a pause is confirmed, any subsequent playback belongs to the user.
    private void ObserveManualPlayback()
    {
        paused.RemoveAll(session =>
        {
            if (IsPaused(session))
            {
                confirmed.Add(session.Identity);
                return false;
            }
            return confirmed.Contains(session.Identity);
        });
    }

    private void Pause(PlaybackControl session)
    {
        try
        {
            if (session.Status() == 4 && session.Send(false))
            {
                paused.Add(session);
                if (IsPaused(session))
                    confirmed.Add(session.Identity);
            }
        }
        catch (Exception e) when (Unavailable(e)) { }
    }

    private static bool IsPaused(PlaybackControl session)
    {
        try { return session.Status() == 5; }
        catch (Exception e) when (Unavailable(e)) { return false; }
    }

    private void Resume()
    {
        foreach (var session in paused)
        {
            try
            {
                if (IsPaused(session) && session.Send(true))
                    continue;
            }
            catch (Exception e) when (Unavailable(e)) { }
            if (session == fading)
                Restore();
        }
        paused.Clear();
    }

    private static bool Unavailable(Exception e) =>
        e is COMException or InvalidCastException or UnauthorizedAccessException or InvalidComObjectException;

    private void ClearFade()
    {
        fading = null;
        volume = null;
        if (player != null && owner != null)
            pending.Forget(player.AppId);
    }

    private void Restore()
    {
        try
        {
            volume?.RestoreAtOnce();
            ClearFade();
        }
        catch (Exception e) when (Unavailable(e)) { fading = null; volume = null; }
    }

    public void Finish()
    {
        Restore();
        Resume();
        if (player != null && Marshal.IsComObject(player.Volume))
            Marshal.ReleaseComObject(player.Volume);
        player = null;
        owner = null;
        seen.Clear();
        confirmed.Clear();
        nextScan = TimeSpan.Zero;
        end = null;
        if (active)
            report?.Invoke(DuckingState.Idle);
        active = rising = false;
    }
}

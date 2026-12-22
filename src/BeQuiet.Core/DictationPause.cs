using System.Runtime.InteropServices;

internal sealed record PlaybackControl(object Identity, Func<int> Status, Func<bool, bool> Send, string AppId);

// A transport command targets one Windows session. A volume fade needs a separate,
// unambiguous Core Audio match. Multiple players therefore pause and resume directly.
internal sealed class DictationPause(Func<List<PlaybackControl>> playing, Func<Player?> open,
    Action<DuckingState>? report, PendingVolumes pending)
{
    private readonly List<PlaybackControl> paused = [];
    private readonly HashSet<object> confirmed = new(ReferenceEqualityComparer.Instance);
    private PlaybackControl? owner, fading;
    private float original;
    private Player? player;
    private SessionVolume? volume;
    private TimeSpan start, nextScan;
    private TimeSpan? end, retryAt;
    private bool active, rising;
    public bool Fast => fading != null || end != null;

    // On a mode change, send Pause at the current low level. Only restore the
    // mixer after the transport command, then remember that level for the next Play.
    public void TakeOver(Action finishDampen)
    {
        try
        {
            var sessions = playing();
            if (sessions.Count == 1)
            {
                try { player = open(); }
                catch (Exception e) when (Unavailable(e)) { }
            }
            foreach (var session in sessions)
                Pause(session);
            // Some transports acknowledge the command before playback actually stops.
            var deadline = Environment.TickCount64 + 250;
            while (paused.Any(session => !IsPaused(session)) && Environment.TickCount64 < deadline)
                Thread.Sleep(10);
        }
        finally { finishDampen(); }

        active = true;
        report?.Invoke(DuckingState.Lowered);
        if (paused.Count == 1 && player != null && player.AppId == paused[0].AppId)
        {
            original = player.Volume.GetMasterVolume();
            owner = paused[0];
        }
    }

    public void Update(bool microphone, TimeSpan now, DictationSettings settings)
    {
        if (microphone)
        {
            if (rising)
                Finish();
            bool starting = !active;
            if (starting || end != null)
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
            // Take one snapshot at the start. Later playback is a user choice, even
            // when a hotkey starts a completely different player during dictation.
            if (starting)
            {
                var sessions = playing();
                if (sessions.Count == 1 && Begin(sessions[0], now, false))
                    return;
                foreach (var session in sessions)
                    Pause(session);
            }
            else
                ObserveManualPlayback();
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
        {
            if (now >= nextScan)
            {
                ObserveManualPlayback();
                nextScan = now + TimeSpan.FromMilliseconds(100);
            }
            return;
        }
        if (!rising)
        {
            rising = true;
            try
            {
                if (paused.Count == 1 && owner == paused[0] && IsPaused(owner) && playing().Count == 0)
                    Begin(owner, now, true, settings.ResumeVolume);
            }
            catch (Exception e) when (Unavailable(e)) { }
            Resume(allowRetry: true);
            if (paused.Count > 0)
                retryAt = now + TimeSpan.FromMilliseconds(300);
        }
        if (retryAt != null)
        {
            if (now < retryAt)
                return;
            retryAt = null;
            Resume();
        }
        if (fading == null || Step((now - start).TotalSeconds / (double)settings.PauseUp))
            Finish();
    }

    private bool Begin(PlaybackControl session, TimeSpan now, bool up, int resumeVolume = 0)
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
            var target = resumeVolume / 100f;
            if (up && target >= original)
                return false;
            volume = new SessionVolume(player.Volume, target, original);
            pending.Remember(player.AppId, original, target);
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
            try
            {
                var status = session.Status();
                if (status == 5)
                    confirmed.Add(session.Identity);
                // A transient state or a failed read is not evidence of manual playback.
                return status is 0 or 3 || (status == 4 && confirmed.Contains(session.Identity));
            }
            catch (Exception e) when (Unavailable(e)) { return false; }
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

    // Retry a rejected Play or transient status only once, on the same session.
    private void Resume(bool allowRetry = false)
    {
        paused.RemoveAll(session =>
        {
            var retry = allowRetry;
            try
            {
                var status = session.Status();
                if (status == 5 && session.Send(true))
                    return true;
                if (status is 0 or 3 or 4)
                    retry = false;
            }
            catch (Exception e) when (Unavailable(e)) { }
            if (session == fading)
                Restore();
            return !retry;
        });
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

    public void Finish(DampenGroup? dampen = null, TimeSpan now = default)
    {
        if (dampen != null && fading != null && player != null)
        {
            dampen.Adopt(player, original);
            player = null;
            volume = null;
            fading = null;
        }
        else
            Restore();
        dampen?.Prepare(paused.Where(IsPaused).Select(session => session.AppId).ToList(), now);
        Resume();
        if (player != null && Marshal.IsComObject(player.Volume))
            Marshal.ReleaseComObject(player.Volume);
        player = null;
        owner = null;
        confirmed.Clear();
        retryAt = null;
        nextScan = TimeSpan.Zero;
        end = null;
        if (active)
            report?.Invoke(DuckingState.Idle);
        active = rising = false;
    }
}

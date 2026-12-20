using System.Diagnostics;

// The selected app and the volume of its playback session.
internal sealed record Player(string AppId, ISimpleAudioVolume Volume, string Description);

// Lowers one playback session and restores its original volume. A fade starts from the current
// value and stops if the user moves the volume while it runs. A given original replaces the current
// volume, for a session that a previous run left low.
internal sealed class SessionVolume(ISimpleAudioVolume volume, float target = 0.20f, float? original = null)
{
    private const float Tolerance = 0.005f;
    private static readonly TimeSpan QuickFade = TimeSpan.FromMilliseconds(400);
    private float start, applied;

    public float Original { get; } = original ?? volume.GetMasterVolume();

    public float Target { get; } = target;

    // Both block until the fade ends and return false if the user changed the volume.
    // Lowering never raises a volume that is already below the target.
    public bool Lower() => FadeTo(Math.Min(Target, volume.GetMasterVolume()));

    public bool Restore() => FadeTo(Original);

    public void LowerAtOnce() => volume.SetMasterVolume(Target, IntPtr.Zero);

    public void RestoreAtOnce() => volume.SetMasterVolume(Original, IntPtr.Zero);

    public void BeginFade() => start = applied = volume.GetMasterVolume();

    // Both apply one linear step of the fade that started at BeginFade, with progress from 0 to 1.
    // They return false, without changing anything, if the user moved the volume since the last step.
    public bool StepLower(double progress) => Step(Math.Min(Target, start), progress);

    public bool StepRestore(double progress) => Step(Original, progress);

    private bool FadeTo(float target)
    {
        BeginFade();
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var progress = clock.Elapsed / QuickFade;
            if (!Step(target, progress))
                return false;
            if (progress >= 1)
                return true;
            Thread.Sleep(10);
        }
    }

    private bool Step(float target, double progress)
    {
        if (Math.Abs(volume.GetMasterVolume() - applied) > Tolerance)
            return false;
        volume.SetMasterVolume(progress < 1 ? start + (target - start) * (float)progress : target, IntPtr.Zero);
        applied = volume.GetMasterVolume();
        return true;
    }
}

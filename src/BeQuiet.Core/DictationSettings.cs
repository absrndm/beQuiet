using System.Globalization;

// The values the user can change from the tray panel. Times are in seconds. Each change makes a new
// instance, so the dictation thread always reads a complete set.
internal sealed record DictationSettings
{
    public static readonly TimeRange FadeDownRange = new(0.1m, 10), WaitRange = new(0, 10), FadeUpRange = new(1, 10);

    public static readonly IReadOnlyList<string> DefaultExcludedApps = ["Discord", "ms-teams", "Teams", "Zoom"];

    public static readonly TimeRange PlaybackPollRange = new(20, 200, Milliseconds: true);
    public int PlaybackPollMs { get; init; } = 60;
    public bool Pause { get; init; }
    public bool CheckUpdates { get; init; } = true;
    public int ResumeVolume { get; init; } = 50;
    public decimal PauseDown { get; init; } = 0.2m;
    public decimal PauseWait { get; init; } = 0.5m;
    public decimal PauseUp { get; init; } = 2;

    // Percentage of the player's volume to drop to.
    public int Floor { get; init; } = 15;
    public decimal FadeDown { get; init; } = 0.2m;
    public decimal Wait { get; init; } = 0.5m;
    public decimal FadeUp { get; init; } = 2;
    // Process names of the apps that can use the microphone without lowering the player.
    public IReadOnlyList<string> ExcludedApps { get; init; } = DefaultExcludedApps;

    public DictationSettings WithinLimits() => this with
    {
        PlaybackPollMs = (int)PlaybackPollRange.Clamp(PlaybackPollMs),
        ResumeVolume = Math.Clamp(ResumeVolume, 0, 100),
        PauseDown = FadeDownRange.Clamp(PauseDown),
        PauseWait = WaitRange.Clamp(PauseWait),
        PauseUp = FadeUpRange.Clamp(PauseUp),
        Floor = Math.Clamp(Floor, 0, 100),
        FadeDown = FadeDownRange.Clamp(FadeDown),
        Wait = WaitRange.Clamp(Wait),
        FadeUp = FadeUpRange.Clamp(FadeUp),
        // An empty list is valid and excludes nothing. A file can still hold a null.
        ExcludedApps = ExcludedApps is null ? DefaultExcludedApps : CleanNames(ExcludedApps)
    };

    public bool Excludes(string app) => ExcludedApps.Contains(app, StringComparer.OrdinalIgnoreCase);

    public DictationSettings WithExcluded(string app, bool excluded) => this with
    {
        ExcludedApps = CleanNames(excluded ? ExcludedApps.Append(app)
            : ExcludedApps.Where(name => !name.Equals(app, StringComparison.OrdinalIgnoreCase)))
    };

    // The apps to offer in the panel. The defaults stay in the list, so they can be excluded again.
    public IReadOnlyList<string> AppChoices(IEnumerable<string> microphoneApps) =>
        CleanNames([.. ExcludedApps, .. DefaultExcludedApps, .. microphoneApps]);

    // Records compare lists by reference, so this compares the names.
    public bool Equals(DictationSettings? other) => other is not null
        && (Floor, FadeDown, Wait, FadeUp) == (other.Floor, other.FadeDown, other.Wait, other.FadeUp)
        && PlaybackPollMs == other.PlaybackPollMs
        && ResumeVolume == other.ResumeVolume
        && (Pause, CheckUpdates, PauseDown, PauseWait, PauseUp) ==
            (other.Pause, other.CheckUpdates, other.PauseDown, other.PauseWait, other.PauseUp)
        && ExcludedApps.SequenceEqual(other.ExcludedApps);

    public override int GetHashCode() => HashCode.Combine(Floor, FadeDown, Wait, FadeUp, PlaybackPollMs);

    // Sorts the names and drops the empty ones, the repeated ones and the .exe suffix.
    private static string[] CleanNames(IEnumerable<string?> names) =>
        [.. names.Select(name => name?.Trim() ?? "")
            .Select(name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name)
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];
}

// Fade and wait times use tenths of a second. Playback polling uses 10 ms steps.
internal readonly record struct TimeRange(decimal Min, decimal Max, bool Milliseconds = false)
{
    public decimal Clamp(decimal value)
    {
        value = Math.Clamp(value, Min, Max);
        return Milliseconds ? Math.Round(value / 10, MidpointRounding.AwayFromZero) * 10
            : Math.Round(value, 1, MidpointRounding.AwayFromZero);
    }

    public decimal Step(decimal value, int steps) => Clamp(value + steps * (Milliseconds ? 10m : 0.1m));

    // Goes to the next whole second in the direction of the steps, and then one second at a time.
    public decimal StepSeconds(decimal value, int steps) =>
        steps == 0 ? value : Clamp((steps > 0 ? Math.Floor(value) : Math.Ceiling(value)) + steps);

    // Accepts both decimal separators and returns null for anything that is not a plain number.
    public decimal? Parse(string text) => decimal.TryParse(text.Trim().Replace(',', '.'),
        NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? Clamp(value) : null;

    public static string Format(decimal value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}

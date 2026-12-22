using System.Diagnostics;
using System.Runtime.InteropServices;

// The violet of the panel, which fades to gray when the app is turned off and back when it is turned on.
internal sealed class PanelAccent : IDisposable
{
    private static readonly TimeSpan FadeOff = TimeSpan.FromSeconds(0.3), FadeOn = TimeSpan.FromSeconds(0.15);
    private readonly PanelTheme theme;
    private readonly Action onChange;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 15 };
    private readonly Stopwatch clock = new();
    private TimeSpan duration;
    private float from, target;

    public PanelAccent(PanelTheme theme, bool on, Action onChange)
    {
        this.theme = theme;
        this.onChange = onChange;
        Level = target = on ? 1 : 0;
        timer.Tick += (_, _) => Advance();
    }

    // 1 is violet and 0 is gray.
    public float Level { get; private set; }

    public static readonly Color Magenta = Color.FromArgb(224, 92, 230);
    public bool Pause { get; set; }
    public Color Color => Blend(theme.AccentOff, Pause ? Magenta : theme.Accent);

    public Color Rail => Blend(theme.RailOff, Pause ? theme.RailOff : theme.Rail);

    // Changing direction halfway starts from the current color and takes a part of the time.
    public void Turn(bool on, bool animate)
    {
        from = Level;
        target = on ? 1 : 0;
        duration = (on ? FadeOn : FadeOff) * Math.Abs(target - from);
        if (!animate || !AnimationsEnabled())
            duration = TimeSpan.Zero;
        clock.Restart();
        timer.Start();
        Advance();
    }

    // Mixes two colors by the current level.
    public Color Blend(Color off, Color on)
    {
        int Mix(int a, int b) => (int)Math.Round(a + (b - a) * Level);
        return Color.FromArgb(Mix(off.A, on.A), Mix(off.R, on.R), Mix(off.G, on.G), Mix(off.B, on.B));
    }

    public void Dispose() => timer.Dispose();

    private void Advance()
    {
        var progress = duration > TimeSpan.Zero ? Math.Min(1, clock.Elapsed / duration) : 1;
        // Starts fast and slows down at the end.
        Level = progress < 1 ? from + (target - from) * (float)(1 - Math.Pow(1 - progress, 3)) : target;
        if (progress >= 1)
            timer.Stop();
        onChange();
    }

    // Follows the Windows setting that turns animations off.
    internal static bool AnimationsEnabled()
    {
        const uint getClientAreaAnimation = 0x1042;
        return !SystemParametersInfo(getClientAreaAnimation, 0, out var enabled, 0) || enabled;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, out bool value, uint flags);
}

// Moves the chevron of the tray icon in short passes, about one per second, while the volume changes.
// The direction can also be down, which no state uses.
internal sealed class TrayAnimation : IDisposable
{
    private const int FrameTime = 60, RestTime = 500;
    private readonly Action<Icon> show;
    private readonly Icon[] frames;
    private readonly System.Windows.Forms.Timer timer = new();
    private int frame;
    private Action? ending;

    public TrayAnimation(bool up, Action<Icon> show)
    {
        this.show = show;
        frames = TrayIcon.CreatePass(up);
        timer.Tick += (_, _) => Advance();
    }

    // Starts a pass at once, or keeps going if it is already running.
    public void Start()
    {
        ending = null;
        if (!timer.Enabled)
            Show(0);
    }

    public void Stop()
    {
        ending = null;
        timer.Stop();
    }

    // Completes the pass in progress before the given action. Without one, the action runs at once.
    public void Finish(Action then)
    {
        if (timer.Enabled && !AtRest)
        {
            ending = then;
            return;
        }
        Stop();
        then();
    }

    public void Dispose()
    {
        timer.Dispose();
        foreach (var icon in frames)
            icon.Dispose();
    }

    // The last frame is the chevron at rest.
    private bool AtRest => frame == frames.Length - 1;

    private void Advance()
    {
        if (AtRest && ending is { } then)
        {
            Stop();
            then();
        }
        else
            Show((frame + 1) % frames.Length);
    }

    private void Show(int next)
    {
        frame = next;
        show(frames[frame]);
        timer.Interval = AtRest && ending is null ? RestTime : FrameTime;
        timer.Start();
    }
}

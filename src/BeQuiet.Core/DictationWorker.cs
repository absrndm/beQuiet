// Runs the dictation loop on its own thread, so fades and COM calls never block the UI. A single
// thread means that a new run cannot start until the previous one has restored the player.
internal sealed class DictationWorker : IDisposable
{
    private readonly Action<Func<TimeSpan, LoopCommand>> run;
    private readonly Action<Exception> onFailure;
    private readonly AutoResetEvent changed = new(false);
    private readonly Thread thread;
    private volatile bool enabled, exiting;

    // The run action blocks until the wait it receives returns a command to stop. A failure
    // disables the worker and is reported on its thread.
    public DictationWorker(Action<Func<TimeSpan, LoopCommand>> run, Action<Exception> onFailure)
    {
        this.run = run;
        this.onFailure = onFailure;
        thread = new Thread(Work) { IsBackground = true, Name = "Dictation" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    // Returns at once. Disabling restores the player in the background with a quick fade.
    public bool Enabled
    {
        get => enabled;
        set
        {
            enabled = value;
            changed.Set();
        }
    }

    // Restores the player in one step and waits for it, with a limit so that a stuck call cannot
    // block the exit.
    public void Dispose()
    {
        exiting = true;
        changed.Set();
        thread.Join(TimeSpan.FromSeconds(4));
    }

    private void Work()
    {
        while (!exiting)
        {
            if (!enabled)
            {
                changed.WaitOne();
                continue;
            }
            try
            {
                run(Wait);
            }
            // Catching everything lets the loop restore the player. An unhandled exception would
            // end the process without running its finally blocks.
            catch (Exception error)
            {
                enabled = false;
                onFailure(error);
            }
        }
    }

    private LoopCommand Wait(TimeSpan time)
    {
        if (enabled && !exiting)
            changed.WaitOne(time);
        return exiting ? LoopCommand.Exit : enabled ? LoopCommand.Continue : LoopCommand.TurnOff;
    }
}

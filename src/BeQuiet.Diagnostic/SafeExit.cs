using System.Runtime.InteropServices;

// Turns Ctrl+C, closing the console and shutdown into a stop request. Windows ends the process
// when the handler returns, so it waits until the owner has restored the volume and disposed this.
internal sealed class SafeExit : IDisposable
{
    private readonly ManualResetEventSlim stop = new(), finished = new();
    private readonly PosixSignalRegistration[] registrations;

    public SafeExit() => registrations =
    [
        PosixSignalRegistration.Create(PosixSignal.SIGINT, OnSignal),
        PosixSignalRegistration.Create(PosixSignal.SIGHUP, OnSignal),
        PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal)
    ];

    // Returns true if a stop was requested.
    public bool Wait(TimeSpan time) => stop.Wait(time);

    public void Dispose()
    {
        finished.Set();
        foreach (var registration in registrations)
            registration.Dispose();
    }

    private void OnSignal(PosixSignalContext context)
    {
        context.Cancel = true;
        stop.Set();
        if (context.Signal != PosixSignal.SIGINT)
            finished.Wait(TimeSpan.FromSeconds(3));
    }
}

// Only one process per Windows session may change volumes. A second one could take an already
// lowered volume as the original.
internal static class SingleInstance
{
    // Returns null if another process holds it. Keep the result alive until the volume is restored.
    // Windows removes the name when its last holder exits, even after a crash.
    public static IDisposable? TryAcquire(string name = @"Local\BeQuiet")
    {
        var mutex = new Mutex(false, name, out var created);
        if (created)
            return mutex;
        mutex.Dispose();
        return null;
    }
}

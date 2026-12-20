using System.Runtime.InteropServices;

if (args is ["--playback", ..])
{
    Environment.ExitCode = PlaybackDiagnostic.Run(check: args.Contains("--check"));
    return;
}
if (args is ["--volume-test", ..])
{
    if (args is ["--volume-test", "--dry-run"])
        Environment.ExitCode = VolumeTest.Run(dryRun: true);
    else if (args is ["--volume-test"])
        Environment.ExitCode = RunAlone(() => VolumeTest.Run(dryRun: false));
    else
    {
        Console.Error.WriteLine("Usage: --volume-test [--dry-run]");
        Environment.ExitCode = 2;
    }
    return;
}
if (args is ["--dictation", .. var names])
{
    Environment.ExitCode = RunAlone(() =>
    {
        using var exit = new SafeExit();
        Log("Waiting for dictation. Stop with Ctrl+C.");
        var settings = Excluding(names);
        DictationLoop.Run(() => settings, time => exit.Wait(time) ? LoopCommand.Exit : LoopCommand.Continue, Log);
        return 0;
    });
    return;
}

bool check = args is ["--check"];
var exclusions = Excluding(check ? [] : args);

using var stop = new ManualResetEventSlim();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };
var active = new Dictionary<string, MicrophoneSession>();
var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
bool failed = false;
try
{
    do
    {
        try
        {
            var current = MicrophoneSessions.Active(devices, exclusions, active);
            foreach (var id in active.Keys.Except(current.Keys))
                Console.WriteLine($"{DateTimeOffset.Now:O} end {active[id]}");
            foreach (var id in current.Keys.Except(active.Keys))
                Console.WriteLine($"{DateTimeOffset.Now:O} start {current[id]}");
            active = current;
            failed = false;
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException)
        {
            if (!failed)
                Console.Error.WriteLine($"Core Audio error ({error.Message}, 0x{error.HResult:X8}).");
            failed = true;
        }
    } while (!check && !stop.Wait(250));
    if (failed) Environment.ExitCode = 1;
}
finally
{
    Marshal.ReleaseComObject(devices);
}

// The default exclusions apply when there are no names.
static DictationSettings Excluding(string[] names) =>
    names.Length == 0 ? new() : new DictationSettings { ExcludedApps = names }.WithinLimits();

static void Log(string message) => Console.WriteLine($"{DateTimeOffset.Now:HH:mm:ss.fff} {message}");

// Modes that change the volume must not overlap with the tray app or with each other.
static int RunAlone(Func<int> run)
{
    using var instance = SingleInstance.TryAcquire();
    if (instance is not null)
        return run();
    Console.Error.WriteLine("beQuiet is already running. Exit it before using this mode.");
    return 1;
}

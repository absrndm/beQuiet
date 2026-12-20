using System.Runtime.InteropServices;

// Excluded is null when the process cannot be identified.
internal sealed record MicrophoneSession(string? Process, uint Pid, bool? Excluded = null)
{
    public MicrophoneSession Classify(DictationSettings settings) =>
        this with { Excluded = Process is null ? null : settings.Excludes(Process) };

    public override string ToString() => Process is null ? "ambiguous identity | exclusion unknown"
        : $"{Process} ({Pid}) | {(Excluded == true ? "excluded" : "included")}";
}

// Reads which apps hold the microphone from session metadata. It never opens a stream.
internal static class MicrophoneSessions
{
    private const int Capture = 1;

    // Sessions already present in the previous snapshot keep their identity, but the exclusions can
    // change between snapshots.
    public static Dictionary<string, MicrophoneSession> Active(IMMDeviceEnumerator devices,
        DictationSettings settings, Dictionary<string, MicrophoneSession> previous)
    {
        const int sessionActive = 1;
        var result = new Dictionary<string, MicrophoneSession>();
        var count = CoreAudio.Visit(devices, Capture, (session, _) =>
        {
            if (session.GetState() != sessionActive)
                return;

            var id = session.GetSessionInstanceIdentifier();
            result[id] = (previous.GetValueOrDefault(id) ?? Identify(session)).Classify(settings);
        });
        if (count == 0)
            throw new COMException("There are no active capture devices.", unchecked((int)0x80070490));
        return result;
    }

    // True when the last app that counted as dictation still holds the microphone but is now excluded.
    public static bool ExcludedInUse(Dictionary<string, MicrophoneSession> previous, Dictionary<string, MicrophoneSession> current) =>
        current.Values.All(session => session.Excluded != false)
        && current.Any(entry => entry.Value.Excluded == true && previous.GetValueOrDefault(entry.Key)?.Excluded == false);

    // Names the running apps that Windows lists with a microphone session, whether in use or not.
    public static IReadOnlyList<string> Apps()
    {
        var devices = (IMMDeviceEnumerator)new DeviceEnumerator();
        try
        {
            var names = new List<string>();
            CoreAudio.Visit(devices, Capture, (session, _) =>
            {
                if (Identify(session).Process is { } name)
                    names.Add(name);
            });
            return names;
        }
        finally
        {
            Marshal.ReleaseComObject(devices);
        }
    }

    private static MicrophoneSession Identify(IAudioSessionControl2 session)
    {
        var status = session.GetProcessId(out var pid);
        Marshal.ThrowExceptionForHR(status);
        // A positive success code can indicate a shared session.
        return new(status == 0 && pid != 0 ? AudioProcess.Name(pid) : null, pid);
    }
}

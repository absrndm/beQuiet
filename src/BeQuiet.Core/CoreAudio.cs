using System.Diagnostics;
using System.Runtime.InteropServices;

// COM declarations follow the Windows SDK vtable order. Unused slots are never called.
[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class DeviceEnumerator { }

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    IMMDeviceCollection EnumAudioEndpoints(int flow, uint stateMask);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    int GetCount();
    IMMDevice Item(int index);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object Activate(ref Guid iid, uint context, IntPtr parameters);
}

[ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionManager2
{
    void GetAudioSessionControl();
    void GetSimpleAudioVolume();
    IAudioSessionEnumerator GetSessionEnumerator();
}

[ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionEnumerator
{
    int GetCount();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object GetSession(int index);
}

[ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioSessionControl2
{
    int GetState();
    void GetDisplayName();
    void SetDisplayName();
    void GetIconPath();
    void SetIconPath();
    void GetGroupingParam();
    void SetGroupingParam();
    void RegisterAudioSessionNotification();
    void UnregisterAudioSessionNotification();
    void GetSessionIdentifier();
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetSessionInstanceIdentifier();
    [PreserveSig] int GetProcessId(out uint pid);
    [PreserveSig] int IsSystemSoundsSession();
}

[ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface ISimpleAudioVolume
{
    void SetMasterVolume(float level, IntPtr eventContext);
    float GetMasterVolume();
}

internal static class CoreAudio
{
    // Visits the sessions of every active endpoint in one direction and returns the endpoint
    // count. The session is released after the visit.
    public static int Visit(IMMDeviceEnumerator devices, int flow, Action<IAudioSessionControl2, int> visit)
    {
        const uint deviceActive = 1, clsctxAll = 23;
        var objects = new Stack<object>();
        T Track<T>(T instance) where T : class
        {
            objects.Push(instance);
            return instance;
        }

        try
        {
            var endpoints = Track(devices.EnumAudioEndpoints(flow, deviceActive));
            var count = endpoints.GetCount();
            var iid = typeof(IAudioSessionManager2).GUID;
            for (int i = 0; i < count; i++)
            {
                var endpoint = Track(endpoints.Item(i));
                var manager = (IAudioSessionManager2)Track(endpoint.Activate(ref iid, clsctxAll, IntPtr.Zero));
                var sessions = Track(manager.GetSessionEnumerator());
                var size = sessions.GetCount();
                for (int j = 0; j < size; j++)
                    visit((IAudioSessionControl2)Track(sessions.GetSession(j)), i + 1);
            }
            return count;
        }
        finally
        {
            while (objects.TryPop(out var instance))
                Marshal.ReleaseComObject(instance);
        }
    }
}

internal static class AudioProcess
{
    // Returns null for unpackaged apps and for processes that cannot be queried.
    public static string? AppId(uint pid)
    {
        const uint queryLimitedInformation = 0x1000;
        var process = OpenProcess(queryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            var buffer = new char[256];
            var length = (uint)buffer.Length;
            return GetApplicationUserModelId(process, ref length, buffer) == 0 && length > 1
                ? new string(buffer, 0, (int)length - 1)
                : null;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, [Out] char[] id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    public static string? Name(uint pid)
    {
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}

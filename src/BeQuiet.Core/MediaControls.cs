using System.Runtime.InteropServices;

// Hand-written WinRT declarations for Windows.Media.Control. Modern .NET has no built-in
// IInspectable support, so each interface derives from IUnknown and declares its three slots.
// Methods follow the vtable order. Unused slots are never called and trailing ones are omitted.
[ComImport, Guid("2050C4EE-11A0-57DE-AED7-C97C70338245"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaSessionManagerStatics
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object RequestAsync();
}

[ComImport, Guid("00000036-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAsyncInfo
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    uint GetId();
    int GetStatus();
    int GetErrorCode();
    void Cancel();
    void Close();
}

// IAsyncOperation<GlobalSystemMediaTransportControlsSessionManager>. The IID is computed with
// the WinRT parameterized type algorithm, as is the IVectorView one below.
[ComImport, Guid("3EEC115E-7346-5C27-8C5F-DA78514A277B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaSessionManagerOperation
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    void SetCompleted();
    void GetCompleted();
    IMediaSessionManager GetResults();
}

[ComImport, Guid("CACE8EAC-E86E-504A-AB31-5FF8FF1BCE49"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaSessionManager
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    void GetCurrentSession();
    IMediaSessionList GetSessions();
}

// IVectorView<GlobalSystemMediaTransportControlsSession>.
[ComImport, Guid("9B2672DA-5088-5A1D-ACD9-A3FC5EF1CFA4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaSessionList
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    IMediaSession GetAt(uint index);
    uint GetSize();
}

[ComImport, Guid("7148C835-9B14-5AE2-AB85-DC9B1C14E1A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaSession
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    IntPtr GetSourceAppUserModelId();
    // Returns media titles. Never call it.
    void TryGetMediaPropertiesAsync();
    void GetTimelineProperties();
    IMediaPlaybackInfo GetPlaybackInfo();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object TryPlayAsync();
    [return: MarshalAs(UnmanagedType.IUnknown)]
    object TryPauseAsync();
}

// IAsyncOperation<Boolean>.
[ComImport, Guid("CDB5EFB3-5788-509D-9BE1-71CCB8A3362A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaCommand
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    void SetCompleted();
    void GetCompleted();
    [return: MarshalAs(UnmanagedType.U1)]
    bool GetResults();
}

[ComImport, Guid("94B4B6CF-E8BA-51AD-87A7-C10ADE106127"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMediaPlaybackInfo
{
    void GetIids();
    void GetRuntimeClassName();
    void GetTrustLevel();
    void GetControls();
    int GetPlaybackStatus();
}

internal sealed record MediaPlayer(string AppId, int Status)
{
    private static readonly string[] StatusNames =
        ["closed", "opened", "changing", "stopped", "playing", "paused"];

    public bool IsPlaying => Status == 4;

    // Opened and changing are brief states between tracks, not a pause.
    public bool IsPaused => Status is not (1 or 2 or 4);

    public override string ToString() =>
        $"{AppId} | {(Status >= 0 && Status < StatusNames.Length ? StatusNames[Status] : $"status {Status}")}";
}

internal sealed class MediaControls : IDisposable
{
    private const string ManagerClass = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
    private readonly IMediaSessionManager manager;

    public MediaControls()
    {
        const int multithreaded = 1;
        Marshal.ThrowExceptionForHR(RoInitialize(multithreaded));
        try
        {
            manager = RequestManager();
        }
        catch
        {
            RoUninitialize();
            throw;
        }
    }

    public List<MediaPlayer> Snapshot()
    {
        var result = new List<MediaPlayer>();
        var sessions = manager.GetSessions();
        try
        {
            var count = sessions.GetSize();
            for (uint i = 0; i < count; i++)
            {
                var session = sessions.GetAt(i);
                IMediaPlaybackInfo? info = null;
                try
                {
                    info = session.GetPlaybackInfo();
                    result.Add(new(TakeString(session.GetSourceAppUserModelId()), info.GetPlaybackStatus()));
                }
                finally
                {
                    if (info is not null)
                        Marshal.ReleaseComObject(info);
                    Marshal.ReleaseComObject(session);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(sessions);
        }
        return result;
    }

    // Keep the actual session while paused. App IDs alone cannot distinguish browser tabs.
    public List<PlaybackControl> Playing()
    {
        var result = new List<PlaybackControl>();
        var sessions = manager.GetSessions();
        try
        {
            var count = sessions.GetSize();
            for (uint i = 0; i < count; i++)
            {
                try
                {
                    var session = sessions.GetAt(i);
                    if (Status(session) == 4)
                        result.Add(new(session, () => Status(session), play => Send(session, play), TakeString(session.GetSourceAppUserModelId())));
                }
                catch (COMException) { } // A player closed during enumeration.
            }
        }
        finally { Marshal.ReleaseComObject(sessions); }
        return result;
    }

    private static int Status(IMediaSession session)
    {
        var info = session.GetPlaybackInfo();
        try { return info.GetPlaybackStatus(); }
        finally { Marshal.ReleaseComObject(info); }
    }

    private static bool Send(IMediaSession session, bool play)
    {
        var operation = play ? session.TryPlayAsync() : session.TryPauseAsync();
        try
        {
            var info = (IAsyncInfo)operation;
            var deadline = Environment.TickCount64 + 750;
            while (info.GetStatus() == 0)
            {
                if (Environment.TickCount64 >= deadline)
                {
                    info.Cancel();
                    return false;
                }
                Thread.Sleep(10);
            }
            return info.GetStatus() == 1 && ((IMediaCommand)operation).GetResults();
        }
        finally { Marshal.ReleaseComObject(operation); }
    }

    public void Dispose()
    {
        Marshal.ReleaseComObject(manager);
        RoUninitialize();
    }

    private static IMediaSessionManager RequestManager()
    {
        const int started = 0, completed = 1;
        Marshal.ThrowExceptionForHR(WindowsCreateString(ManagerClass, ManagerClass.Length, out var name));
        object factory;
        try
        {
            var iid = typeof(IMediaSessionManagerStatics).GUID;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(name, ref iid, out factory));
        }
        finally
        {
            WindowsDeleteString(name);
        }

        object? operation = null;
        try
        {
            operation = ((IMediaSessionManagerStatics)factory).RequestAsync();
            var info = (IAsyncInfo)operation;
            var deadline = Environment.TickCount64 + 5000;
            while (info.GetStatus() == started)
            {
                if (Environment.TickCount64 > deadline)
                {
                    info.Cancel();
                    throw new COMException("Windows media controls did not respond.", unchecked((int)0x800705B4));
                }
                Thread.Sleep(10);
            }
            if (info.GetStatus() != completed)
                throw new COMException("Windows denied access to the media controls.", info.GetErrorCode());
            var result = ((IMediaSessionManagerOperation)operation).GetResults();
            info.Close();
            return result;
        }
        finally
        {
            if (operation is not null)
                Marshal.ReleaseComObject(operation);
            Marshal.ReleaseComObject(factory);
        }
    }

    private static string TakeString(IntPtr value)
    {
        try
        {
            var text = Marshal.PtrToStringUni(WindowsGetStringRawBuffer(value, out var length), (int)length);
            return text.Length == 0 ? "unidentified app" : text;
        }
        finally
        {
            WindowsDeleteString(value);
        }
    }

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
    private static extern int RoInitialize(int type);

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
    private static extern void RoUninitialize();

    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")]
    private static extern int RoGetActivationFactory(IntPtr name, ref Guid iid,
        [MarshalAs(UnmanagedType.IUnknown)] out object factory);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr value);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
    private static extern int WindowsDeleteString(IntPtr value);

    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")]
    private static extern IntPtr WindowsGetStringRawBuffer(IntPtr value, out uint length);
}

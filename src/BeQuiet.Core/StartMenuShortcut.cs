using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

// Puts the app in the user's own Start menu, where Windows search finds it. The shortcut is the only
// place that stores this, so it is always read from there. The folder is a parameter for the checks.
internal sealed class StartMenuShortcut(string program, string? folder = null)
{
    private readonly string path = Path.Combine(
        folder ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), "beQuiet.lnk");

    // False when the shortcut opens a copy of the app in another folder. Call it from an STA thread.
    public bool Exists => program.Equals(Target, StringComparison.OrdinalIgnoreCase);

    // The program that the shortcut opens, or null when it is missing or damaged.
    private string? Target
    {
        get
        {
            if (!File.Exists(path))
                return null;
            var link = new ShellLink();
            try
            {
                const int read = 0;
                ((IPersistFile)link).Load(path, read);
                var target = new char[1024];
                ((IShellLink)link).GetPath(target, target.Length, IntPtr.Zero, 0);
                return new string(target).TrimEnd('\0');
            }
            catch (Exception error) when (error is COMException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
            finally
            {
                Marshal.ReleaseComObject(link);
            }
        }
    }

    // Corrects a shortcut whose program is gone, which happens when the user moves the app. One to a copy
    // that is still there is left alone.
    public void FollowMove()
    {
        if (Target is { Length: > 0 } target && !File.Exists(target))
            Create();
    }

    // Also replaces a damaged shortcut or one to a copy in another folder.
    public void Create()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var link = new ShellLink();
        try
        {
            ((IShellLink)link).SetPath(program);
            ((IShellLink)link).SetWorkingDirectory(Path.GetDirectoryName(program)!);
            ((IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    // Follows the Windows SDK vtable order. Unused slots are never called.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] char[] file, int size, IntPtr data, uint flags);
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory();
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments();
        void SetArguments();
        void GetHotkey();
        void SetHotkey();
        void GetShowCmd();
        void SetShowCmd();
        void GetIconLocation();
        void SetIconLocation();
        void SetRelativePath();
        void Resolve();
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}

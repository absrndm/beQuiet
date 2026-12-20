using Microsoft.Win32;

// Starts the app when the user signs in, through the user's own Run key. Windows is the only place
// that stores this choice, so it is always read from there. The root is a parameter for the checks.
internal sealed class StartupEntry(string program, string root = @"Software\Microsoft\Windows\CurrentVersion")
{
    private const string Name = "BeQuiet";
    private readonly string command = $"\"{program}\"";
    private readonly string runKey = $@"{root}\Run";
    // Task Manager and the Windows settings turn an app off here and leave its Run value in place.
    private readonly string approvedKey = $@"{root}\Explorer\StartupApproved\Run";

    // False when the entry starts a copy of the app in another folder.
    public bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(runKey);
            using var approved = Registry.CurrentUser.OpenSubKey(approvedKey);
            // Windows marks a disabled app with an odd first byte.
            var disabled = approved?.GetValue(Name) is byte[] { Length: > 0 } state && state[0] % 2 == 1;
            return !disabled && command.Equals(run?.GetValue(Name) as string, StringComparison.OrdinalIgnoreCase);
        }
    }

    // Corrects an entry whose program is gone, which happens when the user moves the app. One to a copy
    // that is still there is left alone, and so is a choice made in Task Manager.
    public void FollowMove()
    {
        using var run = Registry.CurrentUser.OpenSubKey(runKey, writable: true);
        if (run?.GetValue(Name) is string { Length: > 0 } old && !File.Exists(old.Trim('"')))
            run.SetValue(Name, command);
    }

    // Turning it on also replaces an old path and a previous choice in Task Manager.
    public void Set(bool on)
    {
        using var run = Registry.CurrentUser.CreateSubKey(runKey);
        if (on)
            run.SetValue(Name, command);
        else
            run.DeleteValue(Name, throwOnMissingValue: false);
        using var approved = Registry.CurrentUser.OpenSubKey(approvedKey, writable: true);
        approved?.DeleteValue(Name, throwOnMissingValue: false);
    }
}

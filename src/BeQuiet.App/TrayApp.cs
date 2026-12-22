using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;

// Owns the tray icon and its panel. Turning Enabled off, exiting and signing out all restore the player.
internal sealed class TrayApp : ApplicationContext
{
    private Dictionary<TrayState, Icon> icons = [];
    private readonly NotifyIcon tray = new();
    private TrayAnimation returning = null!;
    private readonly bool preview;
    private ReleaseUpdate? update;
    private bool downloading, exiting;
    public (ReleaseUpdate Release, byte[] Bytes)? Installation { get; private set; }
    private readonly StartupEntry startup = new(Environment.ProcessPath!);
    private readonly StartMenuShortcut shortcut = new(Environment.ProcessPath!);
    private readonly DictationWorker worker;
    // Written here and read by the dictation thread.
    private volatile DictationSettings settings;
    private DictationSettings saved;
    private TrayPanel? panel;
    private DuckingState ducking;
    private bool enabled;

    public TrayApp(bool preview)
    {
        this.preview = preview;
        settings = saved = preview ? new() : SettingsFile.Load(SettingsFile.DefaultPath);
        // Brings worker events back to this thread. Windows Forms only installs it with the first control.
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        worker = new DictationWorker(
            wait => DictationLoop.Run(() => settings, wait, message => Debug.WriteLine(message),
                value => ui.Post(_ => { ducking = value; ShowState(); }, null)),
            error => ui.Post(_ => ShowFailure(error), null));

        LoadIcons();
        tray.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                OpenPanel();
        };
        // Ended rather than Ending, since another app can still cancel a shutdown.
        SystemEvents.SessionEnded += OnSessionEnded;
        SetEnabled(!preview);
        tray.Visible = true;
        if (preview)
            ui.Post(_ => OpenPanel(), null);
        else
        {
            FollowMove();
            if (settings.CheckUpdates && string.IsNullOrEmpty(typeof(TrayApp).Assembly.Location))
                ui.Post(_ => CheckUpdates(), null);
        }
    }

    private void LoadIcons()
    {
        returning?.Dispose();
        TrayIcon.Pause = settings.Pause;
        returning = new TrayAnimation(up: true, icon => tray.Icon = icon);
        var previous = icons;
        icons = Enum.GetValues<TrayState>().ToDictionary(state => state, TrayIcon.Create);
        ShowState();
        foreach (var icon in previous.Values)
            icon.Dispose();
    }

    private async void CheckUpdates()
    {
        try
        {
            if (exiting || !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                return;
            update = await ReleaseUpdate.Check(typeof(TrayApp).Assembly.GetName().Version!);
            if (!exiting)
                panel?.ShowUpdate(update != null, downloading);
        }
        catch (Exception) { } // Offline and unavailable releases are silent until the next launch.
    }

    private async void Install()
    {
        if (update == null || downloading || exiting || !settings.CheckUpdates)
            return;
        downloading = true;
        panel?.ShowUpdate(true, true);
        try
        {
            if (!ReleaseUpdate.CanStage(Environment.ProcessPath!))
            {
                downloading = false;
                panel?.ShowUpdate(true, false);
                if (MessageBox.Show("beQuiet cannot write to its folder. Open GitHub to download the update and replace the file manually?",
                    "Manual update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    Process.Start(new ProcessStartInfo("https://github.com/absrndm/beQuiet/releases/latest")
                        { UseShellExecute = true })?.Dispose();
                return;
            }
            var bytes = await update.Download();
            if (exiting)
                return;
            panel?.Close();
            SaveSettings();
            if (settings != saved)
                throw new IOException();
            Installation = (update, bytes);
            ExitThread();
        }
        catch (Exception)
        {
            downloading = false;
            if (exiting)
                return;
            panel?.ShowUpdate(true, false);
            tray.ShowBalloonTip(8000, "Update failed", "Could not prepare the update. Try again later.", ToolTipIcon.Warning);
        }
    }

    // If it fails, Settings still shows both options as off, so the user can turn them on again.
    private void FollowMove()
    {
        try
        {
            startup.FollowMove();
            shortcut.FollowMove();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or COMException)
        {
            Debug.WriteLine(error.Message);
        }
    }

    // Restores the player before the message loop ends, while the worker can still post to it.
    protected override void ExitThreadCore()
    {
        exiting = true;
        tray.Visible = false;
        worker.Dispose();
        panel?.Close();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.SessionEnded -= OnSessionEnded;
            worker.Dispose();
            returning.Dispose();
            tray.Dispose();
            foreach (var icon in icons.Values)
                icon.Dispose();
        }
        base.Dispose(disposing);
    }

    // A new panel each time picks up the current theme and screen scale.
    private void OpenPanel()
    {
        panel?.Close();
        var opened = new TrayPanel(PanelTheme.Current(), settings, enabled, !preview && startup.IsOn, FindMicrophoneApps,
            changed =>
            {
                var modeChanged = settings.Pause != changed.Pause;
                settings = changed;
                if (modeChanged)
                    LoadIcons();
            }, () => SetEnabled(!enabled), ToggleStartup,
            () => preview || shortcut.Exists, AddToStartMenu, ExitThread, Install);
        opened.ShowUpdate(update != null, downloading);
        if (preview)
            opened.DisableSystemChanges();
        opened.FormClosed += (_, _) =>
        {
            SaveSettings();
            if (panel == opened)
                panel = null;
        };
        panel = opened;
        opened.OpenAt(TrayIcon.Center(tray) ?? Cursor.Position);
    }

    // The list still shows the saved and default apps when Windows cannot name the others.
    private static IEnumerable<string> FindMicrophoneApps()
    {
        try
        {
            return MicrophoneSessions.Apps();
        }
        catch (Exception error) when (error is COMException or UnauthorizedAccessException or InvalidCastException)
        {
            return [];
        }
    }

    private void SaveSettings()
    {
        if (preview || settings == saved)
            return;
        try
        {
            SettingsFile.Save(SettingsFile.DefaultPath, settings);
            saved = settings;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            tray.ShowBalloonTip(10000, "beQuiet could not save your settings",
                "They work until you exit. Change a value to try again.", ToolTipIcon.Warning);
        }
    }

    private void ToggleStartup()
    {
        try
        {
            startup.Set(!startup.IsOn);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            tray.ShowBalloonTip(10000, "beQuiet could not change how it starts",
                "Windows did not allow the change.", ToolTipIcon.Warning);
        }
        panel?.SetStartsWithWindows(startup.IsOn);
    }

    private void AddToStartMenu()
    {
        try
        {
            shortcut.Create();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException)
        {
            tray.ShowBalloonTip(10000, "beQuiet could not be added to the Start menu",
                "Windows did not allow the change.", ToolTipIcon.Warning);
        }
        panel?.UpdateStartMenu();
    }

    private void SetEnabled(bool value)
    {
        enabled = value;
        worker.Enabled = value;
        panel?.SetEnabled(value);
        ShowState();
    }

    // Off wins over the rest, since the player is already on its way back.
    private void ShowState()
    {
        var state = !enabled ? TrayState.Off : ducking switch
        {
            DuckingState.Lowered => TrayState.Dictating,
            DuckingState.Raising => TrayState.Returning,
            _ => TrayState.Media
        };
        if (state == TrayState.Returning && PanelAccent.AnimationsEnabled())
            returning.Start();
        else if (state == TrayState.Media)
            returning.Finish(() => tray.Icon = icons[TrayState.Media]);
        // Dictating again and turning the app off show at once.
        else
        {
            returning.Stop();
            tray.Icon = icons[state];
        }
        tray.Text = enabled ? "beQuiet: on" : "beQuiet: off";
    }

    private void ShowFailure(Exception error)
    {
        SetEnabled(false);
        tray.ShowBalloonTip(10000, "beQuiet turned itself off",
            $"There was an audio error (0x{error.HResult:X8}). You can turn it back on from the panel.", ToolTipIcon.Warning);
    }

    // Windows can end the process as soon as this returns, and exiting waits for the restore.
    private void OnSessionEnded(object sender, SessionEndedEventArgs e) => ExitThread();
}

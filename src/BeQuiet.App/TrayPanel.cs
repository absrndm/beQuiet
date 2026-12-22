using System.Runtime.InteropServices;

// The popup of the tray icon, with five pages. The main one has the name, the switch, the floor, the three
// times, Settings and Exit. Settings has Start with the system and opens the excluded apps and About.
// About opens the licenses. Escape and the back button of the mouse go back.
// It is a plain window because a ContextMenuStrip keeps the arrow keys for itself. It closes when it
// loses the focus.
internal sealed class TrayPanel : Form, IMessageFilter
{
    private enum Page { Main, Settings, Apps, About, Licenses }

    private const float PanelWidth = 320, MainHeight = 288, SettingsHeight = 230, AboutHeight = 123, LicensesHeight = 264, RowLeft = 15, FieldTop = 134, CaptionTop = 169;
    private const float FieldWidth = 63, FieldHeight = 32, FieldSpacing = 113.5f;
    private const float HeaderHeight = 44, FloorTop = 92;
    private const float MenuLeft = 5, MenuWidth = 310, MenuHeight = 34, AppsTop = 76, AppsFooter = 56;
    // Longer lists scroll.
    private const int MaxVisibleApps = 8;
    private readonly PanelTheme theme;
    private readonly PanelAccent accent;
    private readonly Action<DictationSettings> onChange;
    private readonly Func<IEnumerable<string>> findMicrophoneApps;
    private readonly Func<bool> isInStartMenu;
    private readonly Button dampen = new(), pause = new(), update = new();
    private readonly MenuRow checks;
    private readonly Label pollingLabel = new() { Text = "Playback polling interval", TextAlign = ContentAlignment.MiddleLeft };
    private readonly TimeField polling;
    private readonly PowerSwitch power;
    private readonly FloorSlider floor;
    private readonly TimeField[] times;
    private readonly MenuRow settingsRow, exitRow, settingsBack, startupRow, startMenuRow, appsRow, appsBack, aboutRow, aboutBack, licensesRow, licensesBack;
    private readonly Panel appList = new();
    private readonly TextBox licenses = new()
    {
        Multiline = true, ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, AccessibleName = "Licenses"
    };
    private readonly PanelTip tips = new();
    private DictationSettings settings;
    private Page page = Page.Main;
    private Point? anchor;
    private float zoom = 1;
    // Whether Settings offers to add the app to the Start menu, which only makes sense while it is missing.
    private bool offersStartMenu = true;
    private long rowsMovedAt;
    private bool closing;
    private Font? textFont, captionFont;

    // Every change is reported at once with the full settings. All the actions run on the UI thread.
    // The microphone apps are looked up each time the excluded apps open.
    public TrayPanel(PanelTheme theme, DictationSettings settings, bool enabled, bool startsWithWindows,
        Func<IEnumerable<string>> findMicrophoneApps, Action<DictationSettings> onChange, Action onToggle,
        Action onToggleStartup, Func<bool> isInStartMenu, Action onAddToStartMenu, Action onExit, Action install)
    {
        this.theme = theme;
        this.settings = settings;
        this.findMicrophoneApps = findMicrophoneApps;
        this.isInStartMenu = isInStartMenu;
        this.onChange = onChange;
        Text = "beQuiet";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = theme.Back;

        accent = new PanelAccent(theme, enabled, ShowAccent) { Pause = settings.Pause };
        ConfigureButton(dampen, "Dampen", () => SelectMode(false));
        ConfigureButton(pause, "Pause", () => SelectMode(true));
        dampen.Paint += RoundOuterCorners;
        pause.Paint += RoundOuterCorners;
        ConfigureButton(update, "↓ Update", install);
        pollingLabel.ForeColor = theme.Text;
        polling = new TimeField(theme, accent, pollingLabel.Text, DictationSettings.PlaybackPollRange, settings.PlaybackPollMs,
            value => Change(this.settings with { PlaybackPollMs = (int)value }));
        const string pollingTip = "Lower values respond faster but use more CPU.\nHigher values use less CPU but may add a slight delay.";
        tips.SetToolTip(pollingLabel, pollingTip);
        tips.SetToolTip(polling, pollingTip);
        tips.SetToolTip(polling.Input, pollingTip);
        checks = new MenuRow(theme, "Check for updates on startup", ToggleChecks, RowMark.Switch);
        checks.SetChecked(settings.CheckUpdates);
        power = new PowerSwitch(theme, accent, enabled, onToggle);
        floor = new FloorSlider(theme, accent, settings.Pause ? settings.ResumeVolume : settings.Floor,
            value => Change(this.settings.Pause ? this.settings with { ResumeVolume = value } : this.settings with { Floor = value }), ResetValues);
        times =
        [
            new(theme, accent, "Fade down", DictationSettings.FadeDownRange, settings.Pause ? settings.PauseDown : settings.FadeDown,
                value => Change(this.settings.Pause ? this.settings with { PauseDown = value } : this.settings with { FadeDown = value })),
            new(theme, accent, "Wait before fading up", DictationSettings.WaitRange, settings.Pause ? settings.PauseWait : settings.Wait,
                value => Change(this.settings.Pause ? this.settings with { PauseWait = value } : this.settings with { Wait = value })),
            new(theme, accent, "Fade up", DictationSettings.FadeUpRange, settings.Pause ? settings.PauseUp : settings.FadeUp,
                value => Change(this.settings.Pause ? this.settings with { PauseUp = value } : this.settings with { FadeUp = value }))
        ];
        settingsRow = new MenuRow(theme, "Settings", OpenSettings, RowMark.Open);
        exitRow = new MenuRow(theme, "Exit", onExit);
        settingsBack = new MenuRow(theme, "Settings", GoBack, RowMark.Back);
        startupRow = new MenuRow(theme, "Start with the system", () =>
        {
            // Adding the app to the Start menu moves this row under the mouse, so a double click there
            // would also change it.
            if (Environment.TickCount64 - rowsMovedAt > SystemInformation.DoubleClickTime)
                onToggleStartup();
        }, RowMark.Switch);
        startupRow.SetChecked(startsWithWindows);
        startMenuRow = new MenuRow(theme, "Add to Start menu", onAddToStartMenu, RowMark.Add);
        appsRow = new MenuRow(theme, "Excluded apps", OpenApps, RowMark.Open);
        appsBack = new MenuRow(theme, "Excluded apps", GoBack, RowMark.Back);
        aboutRow = new MenuRow(theme, "About", () => ShowPage(Page.About, aboutBack!), RowMark.Open);
        aboutBack = new MenuRow(theme, "About", GoBack, RowMark.Back);
        licensesRow = new MenuRow(theme, "Licenses", OpenLicenses, RowMark.Open);
        licensesBack = new MenuRow(theme, "Licenses", GoBack, RowMark.Back);
        (licenses.BackColor, licenses.ForeColor) = (theme.Back, theme.Text);
        // Windows draws the scroll bars, which are light unless the control asks for its dark theme.
        if (theme.Back.GetBrightness() < 0.5f)
            foreach (var scrolls in (Control[])[appList, licenses])
                scrolls.HandleCreated += (_, _) => _ = SetWindowTheme(scrolls.Handle, "DarkMode_Explorer", null);
        foreach (var shown in Enum.GetValues<Page>())
            foreach (var control in ControlsOf(shown))
            {
                control.Visible = shown == Page.Main;
                Controls.Add(control);
            }

        Controls.Add(update);
        update.Visible = false;
        DescribeVolume();
        tips.SetToolTip(appsRow, "Apps that can use the microphone without triggering beQuiet");
        foreach (var (time, tip) in times.Zip(["Fade down when you start dictating", "Wait after you stop dictating", "Fade back up"]))
        {
            tips.SetToolTip(time, tip);
            tips.SetToolTip(time.Input, tip);
        }
        DescribeSwitch();
        ApplyZoom(1);
        // Otherwise the switch gets the focus, and a stray Space would turn the app off.
        ActiveControl = floor;
        ShowAccent();
        Application.AddMessageFilter(this);
    }

    private void ConfigureButton(Button button, string label, Action action)
    {
        button.Text = label;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = theme.Hover;
        button.ForeColor = theme.Text;
        button.Click += (_, _) => action();
    }

    private void RoundOuterCorners(object? sender, PaintEventArgs e)
    {
        var button = (Button)sender!;
        var radius = 5 * zoom;
        // Extend the inner corners past the shared edge so the two halves meet squarely.
        var bounds = new RectangleF(button == dampen ? 0 : -radius, 0, button.Width + radius, button.Height);
        using var corners = PanelArt.RoundedRectangle(bounds, radius);
        corners.AddRectangle(RectangleF.Inflate(bounds, 1, 1));
        using var background = new SolidBrush(theme.Back);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillPath(background, corners);
    }

    private void DescribeVolume() => tips.SetToolTip(floor, settings.Pause
        ? "Starting volume when playback resumes. Never louder than before dictation."
        : "Media volume while you dictate. Quieter media is left alone.");

    private void SelectMode(bool value)
    {
        if (settings.Pause == value)
            return;
        foreach (var time in times)
            time.Commit();
        Change(settings with { Pause = value });
        accent.Pause = value;
        floor.SetValue(value ? settings.ResumeVolume : settings.Floor);
        DescribeVolume();
        times[0].SetValue(value ? settings.PauseDown : settings.FadeDown);
        times[1].SetValue(value ? settings.PauseWait : settings.Wait);
        times[2].SetValue(value ? settings.PauseUp : settings.FadeUp);
        ShowAccent();
    }

    private void ToggleChecks()
    {
        Change(settings with { CheckUpdates = !settings.CheckUpdates });
        checks.SetChecked(settings.CheckUpdates);
    }

    private bool available;
    public void ShowUpdate(bool ready, bool busy)
    {
        available = ready;
        update.Visible = page == Page.Main && ready && settings.CheckUpdates;
        update.Enabled = !busy;
        update.Text = busy ? "Updating…" : "↓ Update";
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int toolWindow = 0x80;
            var parameters = base.CreateParams;
            parameters.ExStyle |= toolWindow; // Keeps it out of Alt+Tab.
            return parameters;
        }
    }

    public void SetEnabled(bool value)
    {
        if (value == power.Checked)
            return;
        power.Checked = value;
        DescribeSwitch();
        accent.Turn(value, animate: Visible && page == Page.Main);
    }

    public void DisableSystemChanges() => startupRow.Enabled = startMenuRow.Enabled = false;

    public void SetStartsWithWindows(bool value) => startupRow.SetChecked(value);

    private void DescribeSwitch() => tips.SetToolTip(power,
        power.Checked ? "beQuiet is on. Click to turn it off." : "beQuiet is off. Click to turn it on.");

    // Repaints only what uses the accent: the header, the floor, the captions and the field being edited.
    private void ShowAccent()
    {
        Invalidate(Scaled(0, 0, PanelWidth, HeaderHeight));
        Invalidate(Scaled(0, CaptionTop, PanelWidth, 20));
        foreach (var button in new[] { dampen, pause })
        {
            bool selected = settings.Pause == (button == pause);
            button.BackColor = selected ? accent.Color : theme.Field;
            button.ForeColor = selected ? (accent.Color.GetBrightness() > 0.55f ? Color.Black : Color.White) : theme.Text;
            button.FlatAppearance.MouseOverBackColor = selected ? accent.Color : theme.Hover;
        }
        power.Invalidate();
        floor.Invalidate();
        foreach (var time in times)
            time.Invalidate();
    }

    // Opens above the given point.
    public void OpenAt(Point point)
    {
        PlaceAt(point);
        Show();
        Activate();
    }

    // Centers the window above the point and keeps it inside the screen's working area.
    internal void PlaceAt(Point point)
    {
        // Asks the screen for its scale, since a window can report the one of another screen until it moves.
        const int nearest = 2, effective = 0;
        if (GetDpiForMonitor(MonitorFromPoint(point, nearest), effective, out var dpi, out _) == 0)
            ApplyZoom(dpi / 96f);
        anchor = point;
        MoveToAnchor();
    }

    // Each page has its own height, so the window moves to keep its bottom edge next to the icon.
    private void MoveToAnchor()
    {
        if (anchor is { } point)
            Location = PanelPlacement.Above(point, Size, Screen.FromPoint(point).WorkingArea, (int)Math.Round(8 * zoom));
    }

    // Lays everything out for a scale, where 1 is 96 dpi.
    internal void ApplyZoom(float value)
    {
        // Windows Forms ignores a font equal to the current one, so the old one must not be disposed.
        if (textFont is not null && value == zoom)
            return;
        zoom = value;
        var (oldText, oldCaption) = (textFont, captionFont);
        textFont = new Font("Segoe UI", 14 * zoom, GraphicsUnit.Pixel);
        captionFont = new Font("Segoe UI", 12 * zoom, GraphicsUnit.Pixel);
        Font = textFont;
        licenses.Font = captionFont;
        oldText?.Dispose();
        oldCaption?.Dispose();
        Arrange();
    }

    // Places the controls of every page and sizes the window for the one in view.
    private void Arrange()
    {
        var visibleApps = Math.Min(appList.Controls.Count, MaxVisibleApps);
        ClientSize = Scaled(0, 0, PanelWidth, page switch
        {
            Page.Main => MainHeight,
            Page.Settings => SettingsHeight + StartMenuHeight,
            Page.About => AboutHeight,
            Page.Licenses => LicensesHeight,
            _ => AppsTop + MenuHeight * visibleApps + AppsFooter
        }).Size;
        floor.Zoom = power.Zoom = zoom;
        foreach (var row in Controls.OfType<MenuRow>())
            row.Zoom = zoom;
        power.Bounds = Scaled(257, 6, 56, 32);
        dampen.Bounds = Scaled(RowLeft, 52, 145, 32);
        pause.Bounds = Scaled(160, 52, 145, 32);
        update.Bounds = Scaled(151, 6, 102, 32);
        floor.Bounds = Scaled(RowLeft, FloorTop, 290, 32);
        for (int i = 0; i < times.Length; i++)
        {
            times[i].Zoom = zoom;
            times[i].Bounds = Scaled(RowLeft + FieldSpacing * i, FieldTop, FieldWidth, FieldHeight);
            times[i].PerformLayout();
        }
        settingsRow.Bounds = Scaled(MenuLeft, 206, MenuWidth, MenuHeight);
        exitRow.Bounds = Scaled(MenuLeft, 249, MenuWidth, MenuHeight);

        settingsBack.Bounds = appsBack.Bounds = aboutBack.Bounds = licensesBack.Bounds = Scaled(MenuLeft, 5, MenuWidth, MenuHeight);
        startupRow.Bounds = Scaled(MenuLeft, 49, MenuWidth, MenuHeight);
        checks.Bounds = Scaled(MenuLeft, 83, MenuWidth, MenuHeight);
        pollingLabel.Bounds = Scaled(12, 117, 210, 40);
        polling.Zoom = zoom;
        polling.Bounds = Scaled(227, 121, 78, FieldHeight);
        polling.PerformLayout();
        startMenuRow.Bounds = Scaled(MenuLeft, 157, MenuWidth, MenuHeight);
        appsRow.Bounds = Scaled(MenuLeft, 157 + StartMenuHeight, MenuWidth, MenuHeight);
        aboutRow.Bounds = Scaled(MenuLeft, 191 + StartMenuHeight, MenuWidth, MenuHeight);
        licensesRow.Bounds = Scaled(MenuLeft, 49, MenuWidth, MenuHeight);
        licenses.Bounds = Scaled(RowLeft, 54, PanelWidth - RowLeft - MenuLeft, LicensesHeight - 64);

        appList.AutoScrollPosition = Point.Empty;
        appList.AutoScroll = appList.Controls.Count > MaxVisibleApps;
        appList.Bounds = Scaled(MenuLeft, AppsTop, MenuWidth, MenuHeight * visibleApps);
        var width = appList.Width - (appList.AutoScroll ? SystemInformation.VerticalScrollBarWidth : 0);
        var height = (int)Math.Round(MenuHeight * zoom);
        for (int i = 0; i < appList.Controls.Count; i++)
        {
            var row = (MenuRow)appList.Controls[i];
            row.Zoom = zoom;
            row.Bounds = new(0, (int)Math.Round(MenuHeight * i * zoom), width, height);
        }
        Invalidate(true);
    }

    private Control[] ControlsOf(Page shown) => shown switch
    {
        Page.Main => [power, dampen, pause, floor, .. times, settingsRow, exitRow],
        Page.Settings => offersStartMenu ? [settingsBack, startupRow, checks, pollingLabel, polling, startMenuRow, appsRow, aboutRow] : [settingsBack, startupRow, checks, pollingLabel, polling, appsRow, aboutRow],
        Page.About => [aboutBack, licensesRow],
        Page.Licenses => [licensesBack, licenses],
        _ => [appsBack, appList]
    };

    private void Change(DictationSettings changed) => onChange(settings = changed);

    private float StartMenuHeight => offersStartMenu ? MenuHeight : 0;

    // Looks for the shortcut only here, so opening the panel costs nothing.
    private void OpenSettings()
    {
        offersStartMenu = !isInStartMenu();
        ShowPage(Page.Settings, settingsBack);
    }

    // Takes the row away once the app is in the Start menu.
    public void UpdateStartMenu()
    {
        if (page != Page.Settings || !offersStartMenu || !isInStartMenu())
            return;
        ActiveControl = appsRow;
        startMenuRow.Visible = offersStartMenu = false;
        rowsMovedAt = Environment.TickCount64;
        Arrange();
        MoveToAnchor();
    }

    private void OpenApps()
    {
        foreach (var old in appList.Controls.Cast<Control>().ToArray())
            old.Dispose();
        foreach (var app in settings.AppChoices(findMicrophoneApps()))
        {
            MenuRow? row = null;
            row = new MenuRow(theme, app, () =>
            {
                Change(settings.WithExcluded(app, !settings.Excludes(app)));
                row!.SetChecked(settings.Excludes(app));
            }, RowMark.Check);
            row.SetChecked(settings.Excludes(app));
            appList.Controls.Add(row);
        }
        ShowPage(Page.Apps, appsBack);
    }

    private void OpenLicenses()
    {
        using var notices = new StreamReader(typeof(TrayPanel).Assembly.GetManifestResourceStream("Notices")!);
        licenses.Text = notices.ReadToEnd().ReplaceLineEndings();
        licenses.Select(0, 0);
        ShowPage(Page.Licenses, licensesBack);
    }

    // Goes up one page and focuses the row that had opened the current one. The main page closes.
    private void GoBack()
    {
        switch (page)
        {
            case Page.Main:
                Close();
                break;
            case Page.Settings:
                ShowPage(Page.Main, settingsRow);
                break;
            case Page.Licenses:
                ShowPage(Page.About, licensesRow);
                break;
            default:
                ShowPage(Page.Settings, page == Page.Apps ? appsRow : aboutRow);
                break;
        }
    }

    // Catches the back button of the mouse over any control of the panel.
    public bool PreFilterMessage(ref Message message)
    {
        const int down = 0x20B, up = 0x20C, doubleClick = 0x20D, back = 1;
        if (message.Msg is not (down or up or doubleClick) || (message.WParam >> 16 & 0xFFFF) != back
            || FromChildHandle(message.HWnd)?.FindForm() != this)
            return false;
        if (message.Msg == up)
            GoBack();
        return true;
    }

    private void ShowPage(Page next, MenuRow focus)
    {
        var previous = page;
        page = next;
        update.Visible = next == Page.Main && available && settings.CheckUpdates;
        // Shows the new page before hiding the old one, so the focus always has somewhere to go.
        foreach (var control in ControlsOf(next))
            control.Visible = true;
        ActiveControl = focus;
        foreach (var control in ControlsOf(previous))
            control.Visible = false;
        Arrange();
        MoveToAnchor();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11 draws the rounded corners, the border and the shadow.
        const int cornerPreference = 33, borderColor = 34, round = 2;
        var corners = round;
        var edge = ColorTranslator.ToWin32(theme.Edge);
        _ = DwmSetWindowAttribute(Handle, cornerPreference, ref corners, sizeof(int));
        _ = DwmSetWindowAttribute(Handle, borderColor, ref edge, sizeof(int));
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        e.Cancel = true;
        ApplyZoom(e.DeviceDpiNew / 96f);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        // Closing the window also deactivates it.
        if (!closing)
            Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        closing = true;
        polling.Commit();
        // Applies a number that was still being typed.
        foreach (var time in times)
            time.Commit();
        base.OnFormClosing(e);
    }

    protected override bool ProcessDialogKey(Keys key)
    {
        // A mouse or a keyboard can also send the last two, which browsers use to go back.
        if (key is not (Keys.Escape or Keys.BrowserBack or (Keys.Alt | Keys.Left)))
            return base.ProcessDialogKey(key);
        GoBack();
        return true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var appsBottom = appList.Bottom / zoom;
        using var line = new SolidBrush(theme.Line);
        foreach (var y in page switch { Page.Main => (float[])[HeaderHeight, 201, 244], Page.Settings or Page.Licenses => [HeaderHeight], Page.About => [HeaderHeight, 88], _ => [HeaderHeight, appsBottom + 5] })
            e.Graphics.FillRectangle(line, 0, (int)Math.Round(y * zoom), Width, Math.Max(1, (int)zoom));

        if (page == Page.Apps)
        {
            DrawNote(e.Graphics, 52, 20, "Checked apps never trigger beQuiet.");
            DrawFooter(e.Graphics, appsBottom + 5, "Is an app missing? Use the microphone in it and open this list again.");
        }
        if (page == Page.About)
            DrawFooter(e.Graphics, 88, $"beQuiet {Application.ProductVersion}", "Designed and Vibed by ABSRNDM");
        if (page != Page.Main)
            return;

        // The baseline centers the capital letter in the header.
        PanelArt.At(e.Graphics, zoom, RowLeft, 28.3f, g => PanelArt.Wordmark(g, accent.Color));
        DrawCaption(e.Graphics, 0, "Fade", iconFirst: false, g => PanelArt.Arrow(g, accent.Color, up: false));
        DrawCaption(e.Graphics, 1, "Wait", iconFirst: true, g => PanelArt.Clock(g, accent.Color));
        DrawCaption(e.Graphics, 2, "Fade", iconFirst: false, g => PanelArt.Arrow(g, accent.Color, up: true));
        PanelArt.At(e.Graphics, zoom, RowLeft + (FieldSpacing + FieldWidth) / 2, FieldTop + FieldHeight / 2,
            g => PanelArt.Path(g, theme.Muted, FieldSpacing));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Application.RemoveMessageFilter(this);
            accent.Dispose();
            tips.Dispose();
            textFont?.Dispose();
            captionFont?.Dispose();
        }
        base.Dispose(disposing);
    }

    // Shows the defaults, and the controls pass them on to the settings.
    private void ResetValues()
    {
        var defaults = new DictationSettings();
        floor.SetValue(settings.Pause ? defaults.ResumeVolume : defaults.Floor);
        times[0].SetValue(defaults.FadeDown);
        times[1].SetValue(defaults.Wait);
        times[2].SetValue(defaults.FadeUp);
    }

    private void DrawNote(Graphics graphics, float top, float height, string note) =>
        TextRenderer.DrawText(graphics, note, captionFont, Scaled(RowLeft, top, PanelWidth - 2 * RowLeft, height), theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);

    // Centers a note between the last line of the page and the bottom edge, with an optional word on the right.
    private void DrawFooter(Graphics graphics, float line, string note, string side = "")
    {
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding;
        var area = Scaled(RowLeft, line, PanelWidth - 2 * RowLeft, 0);
        area.Y += Math.Max(1, (int)zoom);
        var height = TextRenderer.MeasureText(graphics, note, captionFont, area.Size with { Height = int.MaxValue }, flags).Height;
        area.Y += (ClientSize.Height - area.Y - height) / 2;
        area.Height = height;
        TextRenderer.DrawText(graphics, note, captionFont, area, theme.Muted, flags | TextFormatFlags.Left);
        TextRenderer.DrawText(graphics, side, captionFont, area, theme.Muted, flags | TextFormatFlags.Right);
    }

    // Centers a word and its 12-unit icon below a time field.
    private void DrawCaption(Graphics graphics, int index, string word, bool iconFirst, Action<Graphics> icon)
    {
        const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        const float iconSize = 12, gap = 4;
        var width = TextRenderer.MeasureText(graphics, word, captionFont, Size.Empty, flags).Width / zoom;
        var left = RowLeft + FieldSpacing * index + (FieldWidth - width - gap - iconSize) / 2;
        var wordLeft = iconFirst ? left + iconSize + gap : left;
        TextRenderer.DrawText(graphics, word, captionFont, Scaled(wordLeft, CaptionTop, width + 2, 20), theme.Text, flags);
        PanelArt.At(graphics, zoom, iconFirst ? left : left + width + gap, CaptionTop + 4, icon);
    }

    private Rectangle Scaled(float x, float y, float width, float height) => Rectangle.Round(
        new RectangleF(x * zoom, y * zoom, width * zoom, height * zoom));

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, int fallback);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string? theme, string? classes);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

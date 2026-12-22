using System.ComponentModel;

// Adds up wheel movement until it makes a full step, so precise touchpads do not jump.
internal sealed class WheelSteps
{
    private int sum;

    public int Add(MouseEventArgs e)
    {
        // Otherwise Windows Forms also sends the event to the parent.
        if (e is HandledMouseEventArgs handled)
            handled.Handled = true;
        sum += e.Delta;
        var steps = sum / SystemInformation.MouseWheelScrollDelta;
        sum %= SystemInformation.MouseWheelScrollDelta;
        return steps;
    }
}

// Picks the volume that media drops to. Arrow keys and dragging move 1%, the wheel 5%. Holding the
// speaker icon for three seconds is a hidden way to reset the panel.
internal sealed class FloorSlider : Control
{
    private const float Left0 = 32, Width0 = 210, ThumbRadius = 10;
    private readonly PanelTheme theme;
    private readonly PanelAccent accent;
    private readonly WheelSteps wheel = new();
    private readonly Action<int> onChange;
    private int value;
    private bool dragging;
    private readonly System.Windows.Forms.Timer hold = new() { Interval = 3000 };

    public FloorSlider(PanelTheme theme, PanelAccent accent, int value, Action<int> onChange, Action onReset)
    {
        hold.Tick += (_, _) => { hold.Stop(); onReset(); };
        this.theme = theme;
        this.accent = accent;
        this.value = value;
        this.onChange = onChange;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        AccessibleRole = AccessibleRole.Slider;
        Describe();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Zoom { get; set; } = 1;

    protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        int? next = e.KeyCode switch
        {
            Keys.Right or Keys.Up => value + 1,
            Keys.Left or Keys.Down => value - 1,
            Keys.PageUp => value + 10,
            Keys.PageDown => value - 10,
            Keys.Home => 0,
            Keys.End => 100,
            _ => null
        };
        if (next is int target)
        {
            Change(target);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => Change(value + 5 * wheel.Add(e));

    protected override void OnMouseDown(MouseEventArgs e)
    {
        // The speaker and the percentage are part of the control but do not start a drag.
        var x = e.X / Zoom;
        if (e.Button == MouseButtons.Left && IsOverSpeaker(e.Location))
            hold.Start();
        if (e.Button != MouseButtons.Left || x < Left0 || x > Left0 + Width0)
            return;
        Focus();
        dragging = true;
        Follow(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (dragging)
            Follow(e.X);
        if (!IsOverSpeaker(e.Location))
            hold.Stop();
    }

    protected override void OnMouseUp(MouseEventArgs e) => Release();

    protected override void OnMouseCaptureChanged(EventArgs e) => Release();

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }

    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.Back);
        PanelArt.At(e.Graphics, Zoom, 0, 7, g => PanelArt.SpeakerVolume(g, theme.Text, accent.Pause));
        PanelArt.At(e.Graphics, Zoom, Left0, 0, g =>
        {
            var x = ThumbRadius + (Width0 - 2 * ThumbRadius) * value / 100f;
            using var rail = PanelArt.RoundedRectangle(new(0, 14, Width0, 4), 2);
            using var fill = PanelArt.RoundedRectangle(accent.Pause
                ? new(x, 14, Width0 - x, 4) : new(0, 14, x, 4), 2);
            using var railBrush = new SolidBrush(accent.Rail);
            using var violet = new SolidBrush(accent.Color);
            using var thumb = new SolidBrush(theme.Thumb);
            using var border = new Pen(theme.ThumbLine);
            g.FillPath(railBrush, rail);
            g.FillPath(violet, fill);
            // The arrow points toward the thumb from the starting side of the fade.
            if (accent.Pause)
            {
                using var mark = PanelArt.Pen(accent.Color);
                g.DrawLines(mark, [new PointF(x - 18.5f, 12), new(x - 14.5f, 16), new(x - 18.5f, 20)]);
            }
            else if (value <= 88)
                using (var mark = PanelArt.Pen(accent.Color))
                    g.DrawLines(mark, [new PointF(x + 18.5f, 12), new(x + 14.5f, 16), new(x + 18.5f, 20)]);
            g.FillEllipse(thumb, x - 9.5f, 6.5f, 19, 19);
            g.DrawEllipse(border, x - 9.5f, 6.5f, 19, 19);
            g.FillEllipse(violet, x - 5.5f, 10.5f, 11, 11);
            if (Focused && ShowFocusCues)
                using (var ring = new Pen(theme.Text, 2))
                    g.DrawEllipse(ring, x - 11.5f, 4.5f, 23, 23);
        });
        TextRenderer.DrawText(e.Graphics, $"{value}%", Font, ClientRectangle, theme.Text,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            hold.Dispose();
        base.Dispose(disposing);
    }

    public void SetValue(int target) { Change(target); Describe(); }

    private bool IsOverSpeaker(Point point) => ClientRectangle.Contains(point) && point.X < 24 * Zoom;

    private void Release()
    {
        dragging = false;
        hold.Stop();
    }

    private void Follow(int x) =>
        Change((int)Math.Round((x / Zoom - Left0 - ThumbRadius) / (Width0 - 2 * ThumbRadius) * 100));

    private void Change(int target)
    {
        target = Math.Clamp(target, 0, 100);
        if (target == value)
            return;
        value = target;
        Describe();
        Invalidate();
        onChange(value);
    }

    private void Describe() => AccessibleName = accent.Pause
        ? $"Starting volume when playback resumes, {value}%" : $"Media volume while you dictate, {value}%";
}

// A time in seconds that can be typed or changed with the wheel, the arrow keys or the two buttons.
internal sealed class TimeField : Control
{
    private const float TextLeft = 4, TextWidth = 30, UnitLeft = 36;
    private float ButtonsFrom => range.Milliseconds ? 60 : 45;
    private readonly PanelTheme theme;
    private readonly PanelAccent accent;
    private readonly TimeRange range;
    private readonly Action<decimal> onChange;
    private readonly TextBox text;
    private readonly WheelSteps wheel = new();
    private readonly System.Windows.Forms.Timer repeat = new();
    private decimal value;
    private bool typing, showing, justEntered;
    private int held, hovered;

    public TimeField(PanelTheme theme, PanelAccent accent, string name, TimeRange range, decimal value, Action<decimal> onChange)
    {
        this.theme = theme;
        this.accent = accent;
        this.range = range;
        this.value = range.Clamp(value);
        this.onChange = onChange;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        text = new TextBox
        {
            BorderStyle = BorderStyle.None, BackColor = theme.Field, ForeColor = theme.Text, MaxLength = range.Milliseconds ? 3 : 4,
            TextAlign = HorizontalAlignment.Right, // Keeps the number next to the unit.
            AccessibleName = range.Milliseconds ? $"{name}, milliseconds" : $"{name}, seconds", AccessibleRole = AccessibleRole.SpinButton
        };
        Controls.Add(text);
        Show(this.value);

        text.TextChanged += OnTextChanged;
        text.KeyDown += OnTextKeyDown;
        text.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && !Fits(e.KeyChar);
        text.MouseWheel += (_, e) => StepByWheel(e);
        // The click that enters the field selects the number, so typing replaces it.
        text.MouseUp += (_, _) =>
        {
            if (justEntered && text.SelectionLength == 0)
                text.SelectAll();
            justEntered = false;
        };
        text.GotFocus += (_, _) => { justEntered = true; Invalidate(); };
        text.LostFocus += (_, _) => { Commit(); Invalidate(); };
        repeat.Tick += (_, _) => { repeat.Interval = 70; Step(held); };
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Zoom { get; set; } = 1;

    internal TextBox Input => text;

    public void SetValue(decimal target) => Change(range.Clamp(target));

    // Applies what was typed, or goes back to the last value if it is not a number.
    public void Commit()
    {
        if (typing)
            Change(range.Parse(text.Text) ?? value);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (text is null)
            return;
        text.Width = (int)Math.Round(TextWidth * Zoom);
        text.Location = new((int)Math.Round(TextLeft * Zoom), (Height - text.Height + 1) / 2);
    }

    protected override bool ProcessDialogKey(Keys key)
    {
        if (key == Keys.Enter)
        {
            Commit();
            text.SelectAll();
            return true;
        }
        // The first Escape discards what was typed and the next one closes the panel.
        if (key == Keys.Escape && typing)
        {
            Show(value);
            return true;
        }
        return base.ProcessDialogKey(key);
    }

    protected override void OnMouseWheel(MouseEventArgs e) => StepByWheel(e);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left)
            return;
        text.Focus();
        held = ButtonAt(e.Location);
        if (held == 0)
        {
            text.SelectAll();
            return;
        }
        Step(held);
        repeat.Interval = 400;
        repeat.Start();
    }

    protected override void OnMouseUp(MouseEventArgs e) => repeat.Stop();

    protected override void OnMouseCaptureChanged(EventArgs e) => repeat.Stop();

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var button = ButtonAt(e.Location);
        if (button != held)
            repeat.Stop();
        Hover(button);
    }

    protected override void OnMouseLeave(EventArgs e) => Hover(0);

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.Back);
        PanelArt.At(e.Graphics, Zoom, 0, 0, g =>
        {
            float width = Width / Zoom, height = Height / Zoom;
            using var box = PanelArt.RoundedRectangle(new(0.5f, 0.5f, width - 1, height - 1), 4);
            using var back = new SolidBrush(theme.Field);
            using var border = new Pen(theme.FieldLine);
            g.FillPath(back, box);
            g.SetClip(box);
            if (hovered != 0)
                using (var hover = new SolidBrush(theme.Hover))
                    g.FillRectangle(hover, ButtonsFrom, hovered > 0 ? 0 : height / 2, width - ButtonsFrom, height / 2);
            g.ResetClip();
            g.DrawPath(border, box);
            // The bottom edge is stronger and takes the accent color while typing.
            using var bottom = new Pen(text.Focused ? accent.Color : theme.FieldBase, text.Focused ? 2 : 1);
            var y = height - bottom.Width / 2;
            g.DrawLine(bottom, 3, y, width - 3, y);
            using var up = PanelArt.Pen(hovered > 0 ? theme.Text : theme.Muted);
            using var down = PanelArt.Pen(hovered < 0 ? theme.Text : theme.Muted);
            g.DrawLines(up, [new PointF(ButtonsFrom + 5, 12.5f), new(ButtonsFrom + 8, 9.5f), new(ButtonsFrom + 11, 12.5f)]);
            g.DrawLines(down, [new PointF(ButtonsFrom + 5, 19.5f), new(ButtonsFrom + 8, 22.5f), new(ButtonsFrom + 11, 19.5f)]);
        });
        // The unit is only drawn, so it cannot be edited.
        var unitLeft = (int)Math.Round(UnitLeft * Zoom);
        TextRenderer.DrawText(e.Graphics, range.Milliseconds ? "ms" : "s", Font, new Rectangle(unitLeft, 0, (int)(ButtonsFrom * Zoom) - unitLeft, Height), theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            repeat.Dispose();
        base.Dispose(disposing);
    }

    private static bool IsSeparator(char key) => key is '.' or ',';

    // Accepts digits and a single decimal separator.
    private bool Fits(char key) => char.IsAsciiDigit(key)
        || !range.Milliseconds && IsSeparator(key) && !text.Text.Remove(text.SelectionStart, text.SelectionLength).Any(IsSeparator);

    private void OnTextChanged(object? sender, EventArgs e)
    {
        if (showing)
            return;
        typing = true;
        // Pasted text skips the key filter.
        if (!text.Text.All(key => char.IsAsciiDigit(key) || (!range.Milliseconds && IsSeparator(key))))
            Show(value);
    }

    private void OnTextKeyDown(object? sender, KeyEventArgs e)
    {
        var steps = e.KeyCode switch { Keys.Up => 1, Keys.Down => -1, Keys.PageUp => 5, Keys.PageDown => -5, _ => 0 };
        if (steps == 0)
            return;
        Step(steps);
        e.Handled = true;
    }

    // Returns 1 for the upper button, -1 for the lower one and 0 elsewhere.
    private int ButtonAt(Point point) =>
        !ClientRectangle.Contains(point) || point.X < ButtonsFrom * Zoom ? 0 : point.Y < Height / 2 ? 1 : -1;

    private void Hover(int button)
    {
        if (hovered == button)
            return;
        hovered = button;
        Invalidate();
    }

    private void Step(int steps, bool seconds = false)
    {
        Commit();
        if (steps != 0)
            Change(seconds && !range.Milliseconds ? range.StepSeconds(value, steps) : range.Step(value, steps));
    }

    // Holding Shift moves by whole seconds.
    private void StepByWheel(MouseEventArgs e) => Step(wheel.Add(e), seconds: ModifierKeys.HasFlag(Keys.Shift));

    private void Change(decimal target)
    {
        var changed = target != value;
        value = target;
        Show(value);
        if (changed)
            onChange(value);
    }

    private void Show(decimal shown)
    {
        showing = true;
        text.Text = range.Milliseconds ? shown.ToString("0") : TimeRange.Format(shown);
        showing = false;
        typing = false;
        // Keeps the number ready to be replaced after the wheel, an arrow or a button.
        if (text.Focused)
            text.SelectAll();
    }
}

// Lets the mouse through. A click on a normal tooltip takes the focus, which closes the panel.
internal sealed class PanelTip : ToolTip
{
    protected override CreateParams CreateParams
    {
        get
        {
            const int transparent = 0x20;
            var parameters = base.CreateParams;
            parameters.ExStyle |= transparent;
            return parameters;
        }
    }
}

// The mark of a row. Check and Back go on the left and the others on the right, where they tell whether
// the row opens another page, adds something or turns it on and off.
internal enum RowMark { None, Check, Back, Open, Add, Switch }

// A row that looks like a menu item.
internal sealed class MenuRow : Button
{
    private readonly PanelTheme theme;
    private readonly string label;
    private readonly RowMark mark;
    private bool isChecked, hovered;

    public MenuRow(PanelTheme theme, string label, Action onClick, RowMark mark = RowMark.None)
    {
        this.theme = theme;
        this.label = label;
        this.mark = mark;
        AccessibleName = mark == RowMark.Back ? $"{label}, back" : label;
        Click += (_, _) => onClick();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Zoom { get; set; } = 1;

    public void SetChecked(bool value)
    {
        isChecked = value;
        AccessibleName = $"{label}, {(value ? "on" : "off")}";
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { hovered = true; base.OnMouseEnter(e); }

    protected override void OnMouseLeave(EventArgs e) { hovered = false; base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.Back);
        PanelArt.At(e.Graphics, Zoom, 0, 0, g =>
        {
            using var area = PanelArt.RoundedRectangle(new(1, 1, Width / Zoom - 2, Height / Zoom - 2), 4);
            using var hover = new SolidBrush(theme.Hover);
            if (hovered)
                g.FillPath(hover, area);
            if (Focused && ShowFocusCues)
                using (var ring = new Pen(theme.Text, 2))
                    g.DrawPath(ring, area);
        });
        var onLeft = mark is RowMark.Check or RowMark.Back;
        PanelArt.At(e.Graphics, Zoom, onLeft ? 10 : Width / Zoom - 26, 9, DrawMark);
        var left = (int)Math.Round((onLeft ? 38 : 10) * Zoom);
        var right = (int)Math.Round((mark switch { RowMark.Open or RowMark.Add => 30, RowMark.Switch => 46, _ => 8 }) * Zoom);
        TextRenderer.DrawText(e.Graphics, label, Font, new Rectangle(left, 0, Width - left - right, Height), theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix
            | TextFormatFlags.EndEllipsis);
    }

    // Draws in a 16-unit square. The switch ends with it and is wider.
    private void DrawMark(Graphics graphics)
    {
        switch (mark)
        {
            case RowMark.Check when isChecked:
                PanelArt.Check(graphics, theme.Text);
                break;
            case RowMark.Back or RowMark.Open:
                PanelArt.Chevron(graphics, theme.Text, back: mark == RowMark.Back);
                break;
            case RowMark.Add:
                PanelArt.Plus(graphics, theme.Text);
                break;
            case RowMark.Switch:
                // Gray, since the violet one turns the whole app on and off.
                PanelArt.Switch(graphics, theme.Muted, hovered ? theme.Hover : theme.Back, isChecked);
                break;
        }
    }
}

// Turns the app on and off. The knob moves and the track empties while the accent fades, so the state
// does not depend on the color.
internal sealed class PowerSwitch : CheckBox
{
    private readonly PanelTheme theme;
    private readonly PanelAccent accent;

    public PowerSwitch(PanelTheme theme, PanelAccent accent, bool on, Action onClick)
    {
        this.theme = theme;
        this.accent = accent;
        // The owner sets the state, since the app can also turn itself off.
        AutoCheck = false;
        Checked = on;
        AccessibleName = "Enabled";
        Click += (_, _) => onClick();
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal float Zoom { get; set; } = 1;

    // A check box only answers to Space.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            OnClick(EventArgs.Empty);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.Back);
        PanelArt.At(e.Graphics, Zoom, 0, 0, g =>
        {
            using var track = PanelArt.RoundedRectangle(new(8.8f, 6.8f, 38.4f, 18.4f), 9.2f);
            using var fill = new SolidBrush(accent.Blend(Color.FromArgb(0, accent.Color), accent.Color));
            using var edge = PanelArt.Pen(accent.Color);
            using var knob = new SolidBrush(accent.Blend(theme.AccentOff, theme.Back));
            g.FillPath(fill, track);
            g.DrawPath(edge, track);
            g.FillEllipse(knob, 12 + 20 * accent.Level, 10, 12, 12);
            if (Focused && ShowFocusCues)
                using (var ring = new Pen(theme.Text, 2))
                using (var area = PanelArt.RoundedRectangle(new(1, 1, Width / Zoom - 2, Height / Zoom - 2), 4))
                    g.DrawPath(ring, area);
        });
    }
}

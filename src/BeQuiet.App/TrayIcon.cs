using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;

internal enum TrayState { Off, Media, Dictating, Returning }

// Draws the tray icon, a white symbol on a violet disc: play while waiting, a microphone during
// dictation and a chevron that moves up while the media comes back. The disc turns gray when the app is off.
internal static class TrayIcon
{
    public static bool Pause { get; set; }
    private static Color Disc => Pause ? PanelAccent.Magenta : Color.FromArgb(91, 80, 214);

    public static Icon Create(TrayState state)
    {
        using var bitmap = Draw(state, SystemInformation.SmallIconSize.Width);
        return ToIcon(bitmap);
    }

    // The frames of one pass of the chevron, which starts and stops smoothly. The last one is at rest.
    public static Icon[] CreatePass(bool up)
    {
        const int count = 8;
        return [.. Enumerable.Range(1, count).Select(step =>
        {
            var progress = (1 - MathF.Cos(MathF.PI * step / count)) / 2;
            using var bitmap = DrawPass(progress, up, SystemInformation.SmallIconSize.Width);
            return ToIcon(bitmap);
        })];
    }

    private static Icon ToIcon(Bitmap bitmap)
    {
        // Icon.FromHandle does not own the handle, so keep a copy and free the original.
        var handle = bitmap.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    internal static Bitmap Draw(TrayState state, int size)
    {
        var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        PanelArt.At(graphics, size / 16f, 0, 0, g =>
        {
            using var disc = new SolidBrush(state == TrayState.Off ? Color.FromArgb(128, 128, 128) : Disc);
            g.FillEllipse(disc, 0, 0, 16, 16);
            switch (state)
            {
                case TrayState.Returning: DrawChevron(g, 0, up: true); break;
                case TrayState.Dictating: DrawMicrophone(g); break;
                default: DrawPlay(g); break;
            }
        });
        return bitmap;
    }

    private static void DrawPlay(Graphics graphics)
    {
        // The thick outline rounds the corners.
        PointF[] triangle = [new(6.2f, 4.9f), new(6.2f, 11.1f), new(11.4f, 8)];
        using var outline = PanelArt.Pen(Color.White, 2);
        graphics.FillPolygon(Brushes.White, triangle);
        graphics.DrawPolygon(outline, triangle);
    }

    // One chevron leaves and an equal one takes its place. Both are hidden by a violet border inside the
    // disc. Progress goes from 0 to 1, and both ends look the same.
    internal static Bitmap DrawPass(float progress, bool up, int size)
    {
        // A part of the diameter, enough to hide the chevrons before they reach the edge.
        const float border = 0.125f;
        const float inner = 8 - 16 * border;
        // Just enough for a chevron to go from the center to fully hidden.
        const float distance = inner + 3;
        using var marks = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(marks))
        {
            graphics.Clear(Disc);
            PanelArt.At(graphics, size / 16f, 0, 0, g =>
            {
                DrawChevron(g, distance * progress, up);
                DrawChevron(g, distance * (progress - 1), up);
            });
        }
        var bitmap = new Bitmap(size, size);
        using var disc = Graphics.FromImage(bitmap);
        using var violet = new SolidBrush(Disc);
        // Filling the inner circle with the drawing keeps the cut smooth, unlike a clip.
        using var window = new TextureBrush(marks);
        disc.SmoothingMode = SmoothingMode.AntiAlias;
        disc.PixelOffsetMode = PixelOffsetMode.Half;
        disc.FillEllipse(violet, 0, 0, size, size);
        var edge = size * border;
        disc.FillEllipse(window, edge, edge, size - 2 * edge, size - 2 * edge);
        return bitmap;
    }

    // The offset is the distance from the center in the direction of the movement.
    private static void DrawChevron(Graphics graphics, float offset, bool up)
    {
        const float x = 3.6f, y = 1.8f;
        var way = up ? -1 : 1;
        var center = 8 + way * offset;
        using var pen = PanelArt.Pen(Color.White, 2);
        graphics.DrawLines(pen, [new PointF(8 - x, center - way * y), new(8, center + way * y), new(8 + x, center - way * y)]);
    }

    private static void DrawMicrophone(Graphics graphics)
    {
        using var body = PanelArt.RoundedRectangle(new(6, 2.4f, 4, 6.8f), 2);
        using var pen = PanelArt.Pen(Color.White);
        graphics.FillPath(Brushes.White, body);
        graphics.DrawArc(pen, 4.1f, 3.6f, 7.8f, 7.8f, 0, 180);
        graphics.DrawLine(pen, 8, 11.4f, 8, 13.4f);
    }

    // Returns the center of the icon on the screen, or null if Windows does not report it.
    public static Point? Center(NotifyIcon icon)
    {
        // Windows identifies the icon by the window and number that NotifyIcon keeps private.
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        if (typeof(NotifyIcon).GetField("_window", hidden)?.GetValue(icon) is not NativeWindow window
            || typeof(NotifyIcon).GetField("_id", hidden)?.GetValue(icon) is not uint id)
            return null;
        return Center(window.Handle, id);
    }

    internal static Point? Center(IntPtr window, uint id)
    {
        var identifier = new NotifyIconIdentifier { Size = (uint)Marshal.SizeOf<NotifyIconIdentifier>(), Window = window, Id = id };
        return Shell_NotifyIconGetRect(ref identifier, out var area) == 0
            ? new((area.Left + area.Right) / 2, (area.Top + area.Bottom) / 2) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NotifyIconIdentifier
    {
        public uint Size;
        public IntPtr Window;
        public uint Id;
        public Guid Item;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("shell32.dll")]
    private static extern int Shell_NotifyIconGetRect(ref NotifyIconIdentifier identifier, out Edges area);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);
}

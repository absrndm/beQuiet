using System.Drawing;

// Finds where the tray panel goes, in pixels.
internal static class PanelPlacement
{
    // Centers the panel above the icon. Near an edge it moves inwards, so that all of it stays inside
    // the screen's working area.
    public static Point Above(Point icon, Size panel, Rectangle area, int gap) => new(
        Fit(icon.X - panel.Width / 2, panel.Width, area.Left, area.Right, gap),
        Fit(icon.Y - panel.Height - gap, panel.Height, area.Top, area.Bottom, gap));

    // Gives up the gap when there is no room for it, and shows the start if the panel does not fit.
    private static int Fit(int wanted, int size, int start, int end, int gap)
    {
        var margin = Math.Clamp((end - start - size) / 2, 0, gap);
        return Math.Clamp(wanted, start + margin, Math.Max(start + margin, end - size - margin));
    }
}

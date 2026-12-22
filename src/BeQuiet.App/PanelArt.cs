using System.Drawing.Drawing2D;

// Draws the panel's icons with lines, in units of 1/96 inch. The caller sets the position and scale.
internal static class PanelArt
{
    // Runs a drawing with its origin at the given point, also in units.
    public static void At(Graphics graphics, float zoom, float x, float y, Action<Graphics> draw)
    {
        var state = graphics.Save();
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        graphics.ScaleTransform(zoom, zoom);
        graphics.TranslateTransform(x, y);
        draw(graphics);
        graphics.Restore(state);
    }

    // GDI+ draws lines of up to 1.5 pixels as thin as one pixel, so the default is slightly wider.
    public static Pen Pen(Color color, float width = 1.6f) =>
        new(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };

    public static void Arrow(Graphics graphics, Color color, bool up)
    {
        using var pen = Pen(color);
        graphics.DrawLine(pen, 6, 1.5f, 6, 10.5f);
        graphics.DrawLines(pen, up ? [new(2.8f, 4.7f), new(6, 1.5f), new(9.2f, 4.7f)]
            : [new PointF(2.8f, 7.3f), new(6, 10.5f), new(9.2f, 7.3f)]);
    }

    public static void Clock(Graphics graphics, Color color)
    {
        using var pen = Pen(color);
        graphics.DrawEllipse(pen, 1, 1, 10, 10);
        graphics.DrawLines(pen, [new PointF(6, 3.2f), new(6, 6), new(7.8f, 7.2f)]);
    }

    public static void Microphone(Graphics graphics, Color color)
    {
        using var pen = Pen(color);
        using var body = RoundedRectangle(new(5.5f, 1, 5, 8.5f), 2.5f);
        using var fill = new SolidBrush(Color.FromArgb(46, color));
        graphics.FillPath(fill, body);
        graphics.DrawPath(pen, body);
        graphics.DrawArc(pen, 2.8f, 2.3f, 10.4f, 10.4f, 0, 180);
        graphics.DrawLine(pen, 8, 12.7f, 8, 15);
    }

    public static void SpeakerVolume(Graphics graphics, Color color, bool up)
    {
        using var pen = Pen(color);
        graphics.DrawPolygon(pen, [new PointF(2, 6.8f), new(2, 11.2f), new(4.8f, 11.2f), new(9, 14.6f), new(9, 3.4f), new(4.8f, 6.8f)]);
        if (up)
        {
            graphics.TranslateTransform(0, 16);
            graphics.ScaleTransform(1, -1);
        }
        graphics.DrawLine(pen, 16, 3.5f, 16, 12.5f);
        graphics.DrawLines(pen, [new PointF(12.8f, 9.5f), new(16, 12.7f), new(19.2f, 9.5f)]);
    }

    public static void Check(Graphics graphics, Color color)
    {
        using var pen = Pen(color);
        graphics.DrawLines(pen, [new PointF(3, 8.5f), new(6.2f, 11.7f), new(13, 4.8f)]);
    }

    // Points to the page a row opens, or back to the previous one.
    public static void Chevron(Graphics graphics, Color color, bool back)
    {
        using var pen = Pen(color);
        graphics.DrawLines(pen, back ? [new PointF(9.5f, 4), new(5.5f, 8), new(9.5f, 12)]
            : [new PointF(6.5f, 4), new(10.5f, 8), new(6.5f, 12)]);
    }

    public static void Plus(Graphics graphics, Color color)
    {
        using var pen = Pen(color);
        graphics.DrawLine(pen, 8, 3.5f, 8, 12.5f);
        graphics.DrawLine(pen, 3.5f, 8, 12.5f, 8);
    }

    // A small switch, full when on and empty when off. The knob of the full one shows the background.
    public static void Switch(Graphics graphics, Color color, Color back, bool on)
    {
        using var track = RoundedRectangle(new(-15.2f, 0.8f, 30.4f, 14.4f), 7.2f);
        using var pen = Pen(color);
        using var fill = new SolidBrush(color);
        using var knob = new SolidBrush(on ? back : color);
        if (on)
            graphics.FillPath(fill, track);
        graphics.DrawPath(pen, track);
        graphics.FillEllipse(knob, on ? 3 : -13, 3, 10, 10);
    }

    // The name as an outline, with the baseline at the origin. The font draws the stem of the b taller
    // than the Q, so it is cut to the same height.
    public static void Wordmark(Graphics graphics, Color color)
    {
        const float size = 18, capitalHeight = 0.7f * size, stem = 4;
        using var family = new FontFamily("Segoe UI Semibold");
        var ascent = size * family.GetCellAscent(FontStyle.Regular) / family.GetEmHeight(FontStyle.Regular);
        using var text = new GraphicsPath();
        text.AddString("beQuiet", family, (int)FontStyle.Regular, size, new PointF(0, -ascent), StringFormat.GenericTypographic);
        var left = text.PathPoints.Min(point => point.X);
        var points = text.PathPoints.Select(point =>
            new PointF(point.X - left, point.X < left + stem ? Math.Max(point.Y, -capitalHeight) : point.Y)).ToArray();
        using var cut = new GraphicsPath(points, text.PathTypes, text.FillMode);
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, cut);
    }

    // Links the three fields, with the microphone in the first gap and a chevron in the second. Each
    // has two dots on both sides. The origin is the center of the first gap.
    public static void Path(Graphics graphics, Color color, float spacing)
    {
        using var dot = new SolidBrush(color);
        foreach (var center in (float[])[0, spacing])
            foreach (var offset in (float[])[-17, -12, 12, 17])
                graphics.FillEllipse(dot, center + offset - 1, -1, 2, 2);

        using var pen = Pen(color, 2);
        graphics.DrawLines(pen, [new PointF(spacing - 2.75f, -5.5f), new(spacing + 2.75f, 0), new(spacing - 2.75f, 5.5f)]);
        graphics.TranslateTransform(-8, -8);
        Microphone(graphics, color);
    }

    public static GraphicsPath RoundedRectangle(RectangleF area, float radius)
    {
        var path = new GraphicsPath();
        var size = radius * 2;
        path.AddArc(area.X, area.Y, size, size, 180, 90);
        path.AddArc(area.Right - size, area.Y, size, size, 270, 90);
        path.AddArc(area.Right - size, area.Bottom - size, size, size, 0, 90);
        path.AddArc(area.X, area.Bottom - size, size, size, 90, 90);
        path.CloseFigure();
        return path;
    }
}

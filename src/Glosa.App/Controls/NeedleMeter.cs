using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Glosa.App.Controls;

/// <summary>What the monitor shows of each part, besides its tone, volume and pan.</summary>
public enum MonitorLook
{
    /// <summary>A keyboard with the notes on it, a part to a line.</summary>
    Keyboards,

    /// <summary>A meter with a needle, a part to a box, eight across.</summary>
    Meters,
}

/// <summary>A meter with a needle, as on an old tape deck.</summary>
/// <remarks>
/// Drawn for the same reason as <see cref="NoteStrip"/>. As wide as it is given, in the
/// proportions of <see cref="Face"/>.
/// </remarks>
public sealed class NeedleMeter : Control
{
    /// <summary>The size everything below is measured on.</summary>
    private static readonly Size Face = new(94, 58);

    /// <summary>What the needle turns about, below the face, and how far to either side.</summary>
    private static readonly Point Pivot = new(47, 66);
    private const double Swing = 48;

    private const double Top = 127;
    private const double ArcRadius = 47;
    private const int Marks = 10;

    /// <summary>The mark the red part of the scale starts at.</summary>
    private const double Red = 7.5;

    private static readonly IBrush Paper = Solid(0xF1, 0xE6, 0xC8);
    private static readonly IBrush Hub = Solid(0x57, 0x50, 0x3D);
    private static readonly IPen Edge = new ImmutablePen(Solid(0x57, 0x50, 0x3D));
    private static readonly IPen Needle = new ImmutablePen(Solid(0x16, 0x18, 0x1D), 1.8, lineCap: PenLineCap.Round);

    private static readonly ImmutableSolidColorBrush Ink = Solid(0x3A, 0x34, 0x28), Warning = Solid(0xC8, 0x37, 0x2B);

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<NeedleMeter, double>(nameof(Value));

    static NeedleMeter() => AffectsRender<NeedleMeter>(ValueProperty);

    /// <summary>0 to 127, over the whole of the scale.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    private static ImmutableSolidColorBrush Solid(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

    protected override Size MeasureOverride(Size availableSize)
    {
        double scale = ScaleFor(availableSize);
        return Face * (double.IsFinite(scale) ? scale : 1);
    }

    private static double ScaleFor(Size room) => Math.Min(room.Width / Face.Width, room.Height / Face.Height);

    /// <summary>Where on the face <paramref name="value"/> is, <paramref name="radius"/> from the pivot.</summary>
    public static Point At(double value, double radius)
    {
        double angle = (Math.Clamp(value / Top, 0, 1) * 2 - 1) * Swing * Math.PI / 180;
        return new Point(Pivot.X + radius * Math.Sin(angle), Pivot.Y - radius * Math.Cos(angle));
    }

    public override void Render(DrawingContext context)
    {
        double scale = ScaleFor(Bounds.Size);
        if (scale <= 0) return;

        Size shown = Face * scale;
        using var _ = context.PushTransform(
            Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation((Bounds.Width - shown.Width) / 2, (Bounds.Height - shown.Height) / 2));

        var face = new RoundedRect(new Rect(Face).Deflate(0.5), 4);
        context.DrawRectangle(Paper, Edge, face);
        using var clip = context.PushClip(face);

        foreach ((IPen pen, Geometry lines) in Dial.Scale) context.DrawGeometry(null, pen, lines);
        context.DrawLine(Needle, At(Value, 18), At(Value, 51));
        context.DrawEllipse(Hub, null, Pivot, 19, 19);
    }

    /// <summary>The scale, which never changes, made ready to be drawn over and over.</summary>
    /// <remarks>Apart, so that it is made on the UI thread, as geometry must be, by the first to draw.</remarks>
    private static class Dial
    {
        public static readonly (IPen Pen, Geometry Lines)[] Scale = [.. ScaleLines()];
    }

    private static IEnumerable<(IPen, Geometry)> ScaleLines()
    {
        foreach ((IBrush ink, double from, double to) in ((IBrush, double, double)[])[(Ink, 0, Red), (Warning, Red, Marks)])
        {
            var bold = new StreamGeometry();
            var fine = new StreamGeometry();
            using (StreamGeometryContext bolds = bold.Open())
            using (StreamGeometryContext fines = fine.Open())
            {
                bolds.BeginFigure(OnScale(from, ArcRadius), isFilled: false);
                bolds.ArcTo(OnScale(to, ArcRadius), new Size(ArcRadius, ArcRadius), 0, false, SweepDirection.Clockwise);
                bolds.EndFigure(false);
                for (int mark = (int)Math.Ceiling(from); mark <= to; mark++)
                {
                    bool large = mark % (Marks / 2) == 0;
                    StreamGeometryContext lines = large ? bolds : fines;
                    lines.BeginFigure(OnScale(mark, ArcRadius), isFilled: false);
                    lines.LineTo(OnScale(mark, large ? 54 : 51));
                    lines.EndFigure(false);
                }
            }
            yield return (new Pen(ink, 1.6), bold);
            yield return (new Pen(ink, 1), fine);
        }

        static Point OnScale(double mark, double radius) => At(mark / Marks * Top, radius);
    }
}

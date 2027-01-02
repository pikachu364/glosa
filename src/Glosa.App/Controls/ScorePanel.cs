using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Glosa.Core.Notation;

namespace Glosa.App.Controls;

/// <summary>
/// Draws the parts chosen of a song as sheet music, a page at a time, with the notes that are
/// sounding lit.
/// </summary>
/// <remarks>
/// In two layers: the page, drawn when it is turned, and over it what moves with the song.
/// The signs are from a music font (Bravura); lines, stems and beams are drawn.
/// </remarks>
public sealed class ScorePanel : Panel
{
    /// <summary>The least and the most a space between two lines is drawn, in units of the screen.</summary>
    private const double LeastSpace = 6.5, MostSpace = 9;

    /// <summary>What is kept over the first staff for the numbers of the bars, in spaces.</summary>
    private const double Top = 2.5;

    /// <summary>A note played shorter than this is lit for as long, or it would not be seen.</summary>
    private const long ShownAtLeastUs = 100_000;

    /// <summary>How long before its place on the page a note may be struck, in steps.</summary>
    private const int Early = 3;

    private static readonly FontFamily Font = new("avares://glosa/Assets/Bravura.otf#Bravura");

    public static readonly StyledProperty<SongScore?> ScoreProperty =
        AvaloniaProperty.Register<ScorePanel, SongScore?>(nameof(Score));

    public static readonly StyledProperty<IReadOnlyList<ScorePart>?> PartsProperty =
        AvaloniaProperty.Register<ScorePanel, IReadOnlyList<ScorePart>?>(nameof(Parts));

    /// <summary>Where the song is, or below zero when it is not playing.</summary>
    public static readonly StyledProperty<long> TimeUsProperty =
        AvaloniaProperty.Register<ScorePanel, long>(nameof(TimeUs), -1);

    /// <summary>The height there is to fill, past which the staves scroll.</summary>
    public static readonly StyledProperty<double> RoomProperty =
        AvaloniaProperty.Register<ScorePanel, double>(nameof(Room));

    public static readonly StyledProperty<IBrush?> InkProperty =
        AvaloniaProperty.Register<ScorePanel, IBrush?>(nameof(Ink), Brushes.White);

    public static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<ScorePanel, IBrush?>(nameof(Accent), Brushes.Cyan);

    private readonly Layer _page, _now;
    private ScoreLayout? _layout;
    private double _space = MostSpace;
    private (int First, int Next) _shown;
    private double _stretch = 1;

    /// <summary>Where the heads on the page were drawn.</summary>
    private readonly List<(ScoreNote Note, int Glyph, Point At)> _heads = [];

    public ScorePanel()
    {
        ClipToBounds = true;
        _page = new Layer(DrawPage);
        _now = new Layer(DrawNow);
        Children.Add(_page);
        Children.Add(_now);
    }

    public SongScore? Score { get => GetValue(ScoreProperty); set => SetValue(ScoreProperty, value); }

    public IReadOnlyList<ScorePart>? Parts { get => GetValue(PartsProperty); set => SetValue(PartsProperty, value); }

    public long TimeUs { get => GetValue(TimeUsProperty); set => SetValue(TimeUsProperty, value); }

    public double Room { get => GetValue(RoomProperty); set => SetValue(RoomProperty, value); }

    public IBrush? Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    public IBrush? Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ScoreProperty || change.Property == PartsProperty)
        {
            _layout = Score is { } score && Parts is { Count: > 0 } parts ? new ScoreLayout(score, parts) : null;
            InvalidateMeasure();
            _page.InvalidateVisual();
            _now.InvalidateVisual();
        }
        else if (change.Property == RoomProperty)
        {
            InvalidateMeasure();
        }
        else if (change.Property == InkProperty || change.Property == AccentProperty)
        {
            _page.InvalidateVisual();
        }
        else if (change.Property == TimeUsProperty)
        {
            if (_layout is { } layout && PageNow(layout) != _shown) _page.InvalidateVisual();
            _now.InvalidateVisual();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double spaces = _layout is { } layout ? Top + layout.Staves.Sum(s => Above(s) + 4 + Below(s)) : 1;
        _space = Math.Clamp(Room / spaces, LeastSpace, MostSpace);
        foreach (Control layer in Children) layer.Measure(availableSize);
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 600;
        return new Size(width, _layout is null ? 0 : Math.Max(Math.Floor(Room), Math.Ceiling(spaces * _space)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _page.InvalidateVisual();
        _now.InvalidateVisual();
        return base.ArrangeOverride(finalSize);
    }

    /// <summary>What a staff needs over its lines for notes, stems and its name, and under them.</summary>
    private static double Above(ScoreStaff staff) => Math.Clamp((staff.Highest - 8) / 2.0 + 2, 3.5, 9);

    private static double Below(ScoreStaff staff) => Math.Clamp(-staff.Lowest / 2.0 + 1.5, 3, 9);

    private double PageWidth => Bounds.Width / _space - 1;

    private int BarNow(ScoreLayout layout)
        => TimeUs < 0 ? 1 : Math.Clamp(layout.Score.Bars.BarAt((long)layout.Score.Bars.StepAt(TimeUs)), 1, layout.Score.Bars.Bars);

    private (int First, int Next) PageNow(ScoreLayout layout) => layout.PageOf(BarNow(layout), PageWidth);

    /// <summary>Where each staff's lowest line is.</summary>
    private double[] Feet(ScoreLayout layout)
    {
        var feet = new double[layout.Staves.Count];
        double y = Top;
        for (int i = 0; i < feet.Length; i++)
        {
            y += Above(layout.Staves[i]) + 4;
            feet[i] = y * _space;
            y += Below(layout.Staves[i]);
        }
        return feet;
    }

    /// <summary>Where each bar on the page starts.</summary>
    private IEnumerable<(ScoreBar Bar, double X)> BarsShown(ScoreLayout layout)
    {
        double x = (0.5 + layout.HeaderWidth) * _space;
        for (int number = _shown.First; number < _shown.Next; number++)
        {
            ScoreBar bar = layout.Bar(number);
            yield return (bar, x);
            x += bar.Width * _stretch * _space;
        }
    }

    private void DrawPage(DrawingContext context)
    {
        _heads.Clear();
        // Somewhere for the pointer to scroll by.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (_layout is not { } layout || Ink is not { } ink || Bounds.Width < 1) return;

        _shown = PageNow(layout);
        double widths = 0;
        for (int number = _shown.First; number < _shown.Next; number++) widths += layout.Bar(number).Width;
        // The last page is left short rather than pulled apart.
        _stretch = (PageWidth - layout.HeaderWidth) / widths;
        if (_shown.Next > layout.Score.Bars.Bars) _stretch = Math.Min(_stretch, 1.5);

        var draw = new Pen(ink, Math.Max(1, _space * 0.13));
        using (context.PushOpacity(0.5)) DrawStaves(context, layout, new Pen(ink, Math.Max(0.8, _space * 0.09)));

        double[] feet = Feet(layout);
        int first = 0;
        foreach (ScorePart part in layout.Parts)
        {
            Write(context, PartRowLabel(part), new Point(0.5 * _space, feet[first] - (4 + Above(layout.Staves[first])) * _space), 11, 0.8);
            first += part.Staves.Count;
        }

        for (int i = 0; i < layout.Staves.Count; i++) DrawHeader(context, layout, layout.Staves[i], feet[i]);

        var last = new Dictionary<int, (ScoreSign Sign, double X)>();
        foreach ((ScoreBar bar, double barX) in BarsShown(layout))
        {
            Write(context, bar.Number.ToString(CultureInfo.InvariantCulture), new Point(barX, 2), 11, 0.55);
            for (int i = 0; i < layout.Staves.Count; i++)
            {
                if (bar.ShowsMeter) DrawMeter(context, layout.Score.Bars.MeterOf(bar.Number), barX + 0.6 * _space, feet[i]);
                DrawCell(context, layout, bar, i, barX, feet[i], draw, last);
            }
        }
    }

    private static string PartRowLabel(ScorePart part) => $"{ViewModels.PartRowViewModel.PortLetter(part.Port)}{part.Channel + 1:00}";

    private void Write(DrawingContext context, string text, Point at, double size, double opacity)
    {
        using (context.PushOpacity(opacity))
            context.DrawText(new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                                               Typeface.Default, size, Ink), at);
    }

    private void DrawStaves(DrawingContext context, ScoreLayout layout, Pen line)
    {
        double[] feet = Feet(layout);
        double left = 0.5 * _space, right = left;
        foreach ((ScoreBar bar, double x) in BarsShown(layout)) right = x + bar.Width * _stretch * _space;

        foreach (double foot in feet)
            for (int i = 0; i < 5; i++)
                context.DrawLine(line, new Point(left, foot - i * _space), new Point(right, foot - i * _space));
        context.DrawLine(line, new Point(left, feet[0] - 4 * _space), new Point(left, feet[^1]));

        // Through both staves of a part, and not from one part to the next.
        int first = 0;
        foreach (ScorePart part in layout.Parts)
        {
            double top = feet[first] - 4 * _space, foot = feet[first + part.Staves.Count - 1];
            foreach ((ScoreBar bar, double x) in BarsShown(layout))
                context.DrawLine(line, new Point(x + bar.Width * _stretch * _space, top), new Point(x + bar.Width * _stretch * _space, foot));
            first += part.Staves.Count;
        }
    }

    private void DrawHeader(DrawingContext context, ScoreLayout layout, ScoreStaff staff, double foot)
    {
        ScoreClef clef = staff.Clef;
        int glyph = clef.IsTreble ? clef.Octaves switch { 1 => 0xE052, -1 => 0xE053, _ => 0xE050 } : clef.Octaves == 1 ? 0xE064 : 0xE062;
        Glyph(context, glyph, new Point(0.9 * _space, foot - (clef.IsTreble ? 1 : 3) * _space));

        // Where each is put on a staff in the treble clef; two half spaces lower in the bass.
        int fifths = layout.Score.Key.Fifths;
        int[] heights = fifths > 0 ? [8, 5, 9, 6, 3, 7, 4] : [4, 7, 3, 6, 2, 5, 1];
        for (int i = 0; i < Math.Abs(fifths); i++)
            Glyph(context, fifths > 0 ? 0xE262 : 0xE260,
                  new Point((0.5 + ScoreLayout.ClefWidth + i) * _space, foot - (heights[i] - (clef.IsTreble ? 0 : 2)) * _space / 2));
    }

    private void DrawMeter(DrawingContext context, (int Length, int Beats) meter, double x, double foot)
    {
        Number(meter.Beats, 6);
        Number(meter.Beats * 192 / meter.Length, 2);

        void Number(int value, int height)
        {
            string digits = value.ToString(CultureInfo.InvariantCulture);
            double at = x + (2 - digits.Length) * 0.85 * _space;
            foreach (char digit in digits)
            {
                Glyph(context, 0xE080 + digit - '0', new Point(at, foot - height * _space / 2));
                at += 1.7 * _space;
            }
        }
    }

    private void DrawCell(DrawingContext context, ScoreLayout layout, ScoreBar bar, int staff, double barX, double foot,
                          Pen stem, Dictionary<int, (ScoreSign Sign, double X)> last)
    {
        int length = layout.Score.Bars.MeterOf(bar.Number).Length;
        long start = layout.Score.Bars.StepOf(bar.Number);
        double Y(double height) => foot - height * _space / 2;

        ScoreCell cell = bar.Cells[staff];
        if (!cell.Signs.Any())
        {
            // A bar with nothing in it has the rest of a whole note in its middle, whatever its length.
            Glyph(context, 0xE4E3, new Point(barX + (bar.Lead + bar.Width) / 2 * _stretch * _space - 0.6 * _space, Y(6)));
            last.Remove(staff);
            return;
        }

        foreach (IReadOnlyList<ScoreSign> group in cell.Groups)
        {
            double[] xs = [.. group.Select(s => barX + XIn(bar, s.Item.At, length))];
            for (int i = 0; i < group.Count; i++)
            {
                ScoreSign sign = group[i];
                if (sign.Item.IsRest)
                {
                    int flags = sign.Item.Value.Flags;
                    Glyph(context, 0xE4E5 + flags, new Point(xs[i], Y(flags == -2 ? 6 : 4)));
                    if (sign.Item.Value.Dotted) Glyph(context, 0xE1E7, new Point(xs[i] + 1.5 * _space, Y(5)));
                    last.Remove(staff);
                    continue;
                }
                DrawHeads(context, sign, xs[i], Y, stem);
                DrawTies(context, sign, xs[i], start + sign.Item.At, Y, last.TryGetValue(staff, out var before) ? before : null);
                last[staff] = (sign, xs[i]);
            }
            if (!group[0].Item.IsRest) DrawStems(context, group, xs, Y, stem);
        }
    }

    private double XIn(ScoreBar bar, double at, int length)
    {
        double x = bar.XOf(at, length);
        // What is pulled apart is the bar's own room, not the gap after its line.
        return x * _stretch * _space - Math.Max(0, _stretch - 1) * (bar.ShowsMeter ? 0 : 0.6) * _space;
    }

    private void DrawHeads(DrawingContext context, ScoreSign sign, double x, Func<double, double> y, Pen line)
    {
        NoteValue value = sign.Item.Value;
        int glyph = value.Flags switch { -2 => 0xE0A2, -1 => 0xE0A3, _ => 0xE0A4 };
        double width = ScoreLayout.HeadWidth * _space;

        int low = sign.Heads[0].Height, high = sign.Heads[^1].Height;
        bool left = sign.Heads.Any(h => h.Aside < 0), right = sign.Heads.Any(h => h.Aside > 0);
        for (int height = -2; height >= low; height -= 2) Ledger(height);
        for (int height = 10; height <= high; height += 2) Ledger(height);

        foreach (ScoreHead head in sign.Heads)
        {
            var at = new Point(x + head.Aside * width, y(head.Height));
            Glyph(context, glyph, at);
            _heads.Add((head.Note, glyph, at));
            if (value.Dotted)
                Glyph(context, 0xE1E7, new Point(x + (right ? 2 : 1) * width + 0.4 * _space, y(head.Height | 1)));
            if (head.Accidental is { } alter)
                Glyph(context, 0xE261 + alter,
                      new Point(x - (left ? width : 0) - (0.15 + (head.AccidentalColumn + 1) * ScoreLayout.AccidentalWidth - 0.1) * _space, y(head.Height)));
        }

        void Ledger(int height) => context.DrawLine(line, new Point(x - (left ? width : 0) - 0.35 * _space, y(height)),
                                                    new Point(x + (right ? 2 : 1) * width + 0.35 * _space, y(height)));
    }

    /// <summary>Ties what began before this to where it was last written, or to the edge of the page.</summary>
    private void DrawTies(DrawingContext context, ScoreSign sign, double x, long start, Func<double, double> y, (ScoreSign Sign, double X)? before)
    {
        double width = ScoreLayout.HeadWidth * _space;
        foreach (ScoreHead head in sign.Heads)
        {
            if (head.Note.From >= start) continue;
            double from = before is { } b ? b.X + width + 0.1 * _space : x - 2.5 * _space, to = x - 0.1 * _space;
            if (to - from < 0.6 * _space) (from, to) = (from - 0.3 * _space, to + 0.3 * _space);
            // The outer notes of a chord bow away from it, one on its own away from its stem.
            bool over = sign.Heads.Count > 1 ? head == sign.Heads[^1] : !sign.Up;
            double side = over ? -1 : 1, at = y(head.Height) + side * 0.6 * _space, middle = (from + to) / 2;
            double bow = side * Math.Min(1.3, 0.5 + (to - from) / _space * 0.06) * _space;

            var shape = new StreamGeometry();
            using (StreamGeometryContext path = shape.Open())
            {
                path.BeginFigure(new Point(from, at), isFilled: true);
                path.QuadraticBezierTo(new Point(middle, at + bow + side * 0.2 * _space), new Point(to, at));
                path.QuadraticBezierTo(new Point(middle, at + bow - side * 0.1 * _space), new Point(from, at));
                path.EndFigure(true);
            }
            context.DrawGeometry(Ink, null, shape);
        }
    }

    /// <summary>Draws the stems of the notes under one beam, or of one note, and what is on their ends.</summary>
    private void DrawStems(DrawingContext context, IReadOnlyList<ScoreSign> group, double[] xs, Func<double, double> y, Pen stem)
    {
        bool up = group[0].Up;
        int side = up ? 1 : -1;
        double Near(ScoreSign s) => up ? s.Heads[^1].Height : s.Heads[0].Height;
        double Far(ScoreSign s) => up ? s.Heads[0].Height : s.Heads[^1].Height;
        double[] stems = [.. xs.Select(x => up ? x + ScoreLayout.HeadWidth * _space - stem.Thickness / 2 : x + stem.Thickness / 2)];
        bool triplet = group.Any(s => s.Item.Value.Triplet);

        // A line over the heads, sloping a little the way the notes go, and reaching the middle
        // of the staff.
        double slope = group.Count > 1 && stems[^1] > stems[0]
            ? Math.Clamp(Near(group[^1]) - Near(group[0]), -2, 2) / (stems[^1] - stems[0]) : 0;
        double End(int i) => slope * (stems[i] - stems[0]);
        int flags = group.Max(s => s.Item.Value.Flags);
        double reach = group.Count > 1 ? 5.5 + Math.Max(0, flags - 1) : 7 + Math.Max(0, flags - 2);
        double foot = side * Enumerable.Range(0, group.Count)
            .Max(i => side * (Near(group[i]) - End(i)) + reach);
        foot = side * Math.Max(side * foot, side * (4 - End(0)));
        foot = side * Math.Max(side * foot, side * (4 - End(group.Count - 1)));

        if (group[0].Item.Value.Flags == -2) return;
        for (int i = 0; i < group.Count; i++)
            context.DrawLine(stem, new Point(stems[i], y(Far(group[i])) - side * 0.15 * _space), new Point(stems[i], y(foot + End(i))));

        if (group.Count == 1)
        {
            if (flags > 0) Glyph(context, 0xE240 + (flags - 1) * 2 + (up ? 0 : 1), new Point(stems[0] - stem.Thickness / 2, y(foot)));
        }
        else
        {
            for (int level = 1; level <= flags; level++)
            {
                for (int i = 0; i < group.Count; i++)
                {
                    if (group[i].Item.Value.Flags < level) continue;
                    int to = i;
                    while (to + 1 < group.Count && group[to + 1].Item.Value.Flags >= level) to++;
                    // One on its own has a short end of a beam, towards the rest.
                    double from = stems[i], until = stems[to];
                    if (to == i) until = from + (i > 0 ? -1.1 : 1.1) * _space;
                    Beam(Math.Min(from, until), Math.Max(from, until), level);
                    i = to;
                }
            }
        }
        if (triplet)
        {
            double middle = (stems[0] + stems[^1]) / 2;
            double height = foot + slope * (middle - stems[0]) + side * (up ? 1 : 3);
            Glyph(context, 0xE883, new Point(middle - 0.6 * _space, y(height)));
        }

        void Beam(double from, double to, int level)
        {
            double At(double x) => y(foot + slope * (x - stems[0]) - side * (level - 1) * 1.5);
            double thick = side * 0.5 * _space, half = stem.Thickness / 2;
            var shape = new StreamGeometry();
            using (StreamGeometryContext path = shape.Open())
            {
                path.BeginFigure(new Point(from - half, At(from)), isFilled: true);
                path.LineTo(new Point(to + half, At(to)));
                path.LineTo(new Point(to + half, At(to) + thick));
                path.LineTo(new Point(from - half, At(from) + thick));
                path.EndFigure(true);
            }
            context.DrawGeometry(Ink, null, shape);
        }
    }

    /// <summary>Lights the notes that are sounding, and marks where on the page that is.</summary>
    private void DrawNow(DrawingContext context)
    {
        if (_layout is not { } layout || TimeUs < 0 || Accent is not { } accent || Bounds.Width < 1) return;

        double step = layout.Score.Bars.StepAt(TimeUs);
        int now = BarNow(layout);
        double[] feet = Feet(layout);
        foreach ((ScoreBar bar, double barX) in BarsShown(layout))
        {
            if (bar.Number != now) continue;
            (int length, int beats) = layout.Score.Bars.MeterOf(now);
            int beat = SongScore.BeatOf(length, beats);
            // On what was struck last rather than on its way to the next, and beat by beat
            // through what is held.
            double into = step - layout.Score.Bars.StepOf(now) + Early, at = Math.Min(Math.Floor(into / beat) * beat, length - beat);
            foreach ((int column, _) in bar.Columns)
                if (column <= into) at = Math.Max(at, column);
            double x = barX + XIn(bar, Math.Max(0, at), length);
            using (context.PushOpacity(0.25))
                context.FillRectangle(accent, new Rect(x - 0.4 * _space, feet[0] - 6 * _space, 2 * _space, feet[^1] - feet[0] + 8 * _space));
        }
        foreach ((ScoreNote note, int glyph, Point at) in _heads)
            if (note.FromUs <= TimeUs && TimeUs < Math.Max(note.ToUs, note.FromUs + ShownAtLeastUs)) Glyph(context, glyph, at, accent);
    }

    /// <summary>The signs as shapes, for the size they were last drawn at.</summary>
    private readonly Dictionary<int, Geometry?> _glyphs = [];
    private double _glyphSpace;

    private void Glyph(DrawingContext context, int code, Point at, IBrush? brush = null)
    {
        if (_glyphSpace != _space) { _glyphs.Clear(); _glyphSpace = _space; }
        if (!_glyphs.TryGetValue(code, out Geometry? shape))
        {
            // Four spaces to the size of the font, as all music fonts of its kind are made.
            var text = new FormattedText(char.ConvertFromUtf32(code), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                         new Typeface(Font), 4 * _space, Brushes.White);
            _glyphs[code] = shape = text.BuildGeometry(new Point(0, -text.Baseline));
        }
        if (shape is null) return;
        using (context.PushTransform(Matrix.CreateTranslation(at.X, at.Y))) context.DrawGeometry(brush ?? Ink, null, shape);
    }

    private sealed class Layer(Action<DrawingContext> draw) : Control
    {
        public override void Render(DrawingContext context) => draw(context);
    }
}

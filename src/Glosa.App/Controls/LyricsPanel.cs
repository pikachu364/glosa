using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Glosa.Core.Text;

namespace Glosa.App.Controls;

/// <summary>
/// Shows the lyrics inside a song a few lines at a time: the one being sung large in the
/// middle, coloured as far as it has been sung, the one before and the two after it dimmer.
/// </summary>
public sealed class LyricsPanel : Control
{
    /// <summary>The size of the other lines and of the readings, as parts of the line being sung.</summary>
    private const double OtherSize = 0.75, RubySize = 0.45;

    /// <summary>A line's height with the reading over it, in its own font size.</summary>
    private const double LineHeight = 1.95;

    private const double LargestFont = 48;

    private static readonly Typeface Face = new(
        "Yu Gothic UI, Meiryo, Hiragino Sans, Noto Sans CJK JP, Noto Sans JP, IPAGothic, sans-serif");

    /// <summary>Over a picture, dark enough to read the words by; on black it is black.</summary>
    private static readonly IBrush Veil = new ImmutableSolidColorBrush(Colors.Black, 0.6);

    private static readonly IBrush Other = new ImmutableSolidColorBrush(Color.FromRgb(0x80, 0x86, 0x92));

    public static readonly StyledProperty<SongLyrics?> LyricsProperty =
        AvaloniaProperty.Register<LyricsPanel, SongLyrics?>(nameof(Lyrics));

    /// <summary>How many pieces have been sung (<see cref="SongLyrics.SungAt"/>).</summary>
    public static readonly StyledProperty<int> SungProperty =
        AvaloniaProperty.Register<LyricsPanel, int>(nameof(Sung));

    /// <summary>The words that have been sung, of the line being sung.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<LyricsPanel, IBrush?>(nameof(Foreground));

    static LyricsPanel() => AffectsRender<LyricsPanel>(LyricsProperty, SungProperty, ForegroundProperty);

    public SongLyrics? Lyrics
    {
        get => GetValue(LyricsProperty);
        set => SetValue(LyricsProperty, value);
    }

    public int Sung
    {
        get => GetValue(SungProperty);
        set => SetValue(SungProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>
    /// The line to show as the one being sung, and how many of its pieces have been. A line
    /// stays until the next one begins; before the first, the first is up, none of it sung.
    /// </summary>
    public static (int Line, int Pieces) PlaceOf(SongLyrics lyrics, int sung)
    {
        int line = 0;
        while (line + 1 < lyrics.Lines.Count && sung > lyrics.Lines[line].Count)
            sung -= lyrics.Lines[line++].Count;
        return (line, sung);
    }

    public override void Render(DrawingContext context)
    {
        Rect area = new(Bounds.Size);
        if (Lyrics is not { } lyrics || area.Width <= 0 || area.Height <= 0) return;

        context.FillRectangle(Veil, area);
        (int current, int pieces) = PlaceOf(lyrics, Sung);

        // Room for four lines, whether or not there are that many, so the one being sung is
        // always in the same place.
        double lines = LineHeight * (1 + 3 * OtherSize);
        double font = Math.Min(LargestFont, area.Height * 0.94 / lines);
        double y = (area.Height - font * lines) / 2;

        using (context.PushClip(area))
        {
            for (int i = current - 1; i <= current + 2; i++)
            {
                double size = i == current ? font : font * OtherSize;
                if (i >= 0 && i < lyrics.Lines.Count)
                    DrawLine(context, lyrics.Lines[i], size, y, area.Width, i == current ? pieces : null);
                y += size * LineHeight;
            }
        }
    }

    /// <param name="sung">How many of the pieces are sung; null for a line that is not up.</param>
    private void DrawLine(DrawingContext context, IReadOnlyList<LyricPiece> line, double size, double y,
                          double width, int? sung)
    {
        var laid = new (FormattedText Text, FormattedText? Ruby, double Width)[line.Count];
        double total = 0;
        for (int i = 0; i < line.Count; i++)
        {
            IBrush brush = sung is not { } done ? Other
                         : i < done ? Foreground ?? Brushes.White : Brushes.White;
            FormattedText text = Laid(line[i].Text, size, brush);
            FormattedText? ruby = line[i].Ruby.Length > 0 ? Laid(line[i].Ruby, size * RubySize, brush) : null;
            double wide = Math.Max(text.WidthIncludingTrailingWhitespace, ruby?.Width ?? 0);
            laid[i] = (text, ruby, wide);
            total += wide;
        }

        // A line too long for the window is made to fit rather than cut off.
        double scale = Math.Min(1, width * 0.96 / Math.Max(1, total));
        var place = Matrix.CreateScale(scale, scale)
                    * Matrix.CreateTranslation((width - total * scale) / 2,
                                               y + size * LineHeight * (1 - scale) / 2);
        using (context.PushTransform(place))
        {
            double x = 0;
            foreach ((FormattedText text, FormattedText? ruby, double wide) in laid)
            {
                double baseline = size * 1.6;
                context.DrawText(text, new Point(
                    x + (wide - text.WidthIncludingTrailingWhitespace) / 2, baseline - text.Baseline));
                if (ruby is not null)
                    context.DrawText(ruby, new Point(
                        x + (wide - ruby.Width) / 2, baseline - size * 0.98 - ruby.Baseline));
                x += wide;
            }
        }
    }

    private static FormattedText Laid(string text, double size, IBrush brush)
        => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush);
}

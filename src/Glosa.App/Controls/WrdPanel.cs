using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Glosa.Core.Wrd;

namespace Glosa.App.Controls;

/// <summary>
/// Draws the screen of the words and pictures that go with a song, as large as it fits.
/// </summary>
/// <remarks>
/// The picture is a bitmap of the screen's own dots; the text over it is drawn with a font of
/// the system, one cell at a time, so it stays on the grid whatever the font. Like
/// <see cref="LcdPanel"/>, it reads the screen as it stands and redraws when
/// <see cref="Revision"/> changes.
/// </remarks>
public sealed class WrdPanel : Control
{
    private const double CellWidth = (double)WrdScreen.Width / WrdScreen.Columns;
    private const double CellHeight = (double)WrdScreen.Height / WrdScreen.Rows;

    /// <summary>Fixed-pitch Japanese fonts of Windows, macOS and Linux, then whatever there is.</summary>
    private static readonly Typeface Face =
        new("MS Gothic, Osaka-Mono, Noto Sans Mono CJK JP, IPAGothic, Hiragino Sans, monospace");

    /// <summary>The colours of the text, by <see cref="WrdCell.Colour"/>.</summary>
    private static readonly IBrush[] Colours =
        [.. Enumerable.Range(0, 8).Select(c => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromRgb(
            (byte)((c & 2) != 0 ? 255 : 0), (byte)((c & 4) != 0 ? 255 : 0), (byte)((c & 1) != 0 ? 255 : 0))))];

    public static readonly StyledProperty<WrdScreen?> ScreenProperty =
        AvaloniaProperty.Register<WrdPanel, WrdScreen?>(nameof(Screen));

    /// <summary>Bumped by the owner when the screen has moved on.</summary>
    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<WrdPanel, int>(nameof(Revision));

    static WrdPanel() => AffectsRender<WrdPanel>(ScreenProperty, RevisionProperty);

    /// <summary>Characters as laid out before, by character and colour. Laying one out is the slow part.</summary>
    private readonly Dictionary<(char, byte), FormattedText> _characters = [];

    private readonly int[] _dots = new int[WrdScreen.Width * WrdScreen.Height];
    private WriteableBitmap? _picture;

    public WrdScreen? Screen
    {
        get => GetValue(ScreenProperty);
        set => SetValue(ScreenProperty, value);
    }

    public int Revision
    {
        get => GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _picture?.Dispose();
        _picture = null;
    }

    public override void Render(DrawingContext context)
    {
        Rect area = new(Bounds.Size);
        context.FillRectangle(Brushes.Black, area);
        if (Screen is not { } screen || area.Width <= 0 || area.Height <= 0) return;

        double scale = Math.Min(area.Width / WrdScreen.Width, area.Height / WrdScreen.Height);
        var place = Matrix.CreateScale(scale, scale)
                    * Matrix.CreateTranslation((area.Width - WrdScreen.Width * scale) / 2,
                                               (area.Height - WrdScreen.Height * scale) / 2);
        using (context.PushTransform(place))
        {
            if (screen.GraphicsVisible) DrawPicture(context, screen);
            if (screen.TextVisible) DrawText(context, screen);
        }
    }

    private void DrawPicture(DrawingContext context, WrdScreen screen)
    {
        Span<int> colours = stackalloc int[16];
        for (int i = 0; i < 16; i++)
        {
            int rgb = screen.Palette[i];
            colours[i] = unchecked((int)0xFF000000) | (rgb >> 8 & 0xF) * 0x11 << 16
                         | (rgb >> 4 & 0xF) * 0x11 << 8 | (rgb & 0xF) * 0x11;
        }

        ReadOnlySpan<byte> pixels = screen.Pixels;
        for (int i = 0; i < _dots.Length; i++) _dots[i] = colours[pixels[i] & 0x0F];

        _picture ??= new WriteableBitmap(new PixelSize(WrdScreen.Width, WrdScreen.Height), new Vector(96, 96),
                                         PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using (ILockedFramebuffer frame = _picture.Lock())
            for (int y = 0; y < WrdScreen.Height; y++)
                Marshal.Copy(_dots, y * WrdScreen.Width, frame.Address + y * frame.RowBytes, WrdScreen.Width);

        context.DrawImage(_picture, new Rect(0, 0, WrdScreen.Width, WrdScreen.Height));
    }

    private void DrawText(DrawingContext context, WrdScreen screen)
    {
        ReadOnlySpan<WrdCell> cells = screen.Cells;
        for (int i = 0; i < cells.Length; i++)
        {
            WrdCell cell = cells[i];
            if (cell.Character == '\0') continue;

            double width = cell.Wide ? CellWidth * 2 : CellWidth;
            var box = new Rect(i % WrdScreen.Columns * CellWidth, i / WrdScreen.Columns * CellHeight,
                               width, CellHeight);
            IBrush colour = Colours[cell.Colour];
            if (cell.Reverse) context.FillRectangle(colour, box);
            if (cell.Underline)
                context.FillRectangle(cell.Reverse ? Brushes.Black : colour, new Rect(box.X, box.Bottom - 1, width, 1));
            if (cell.Character is ' ' or '\u3000') continue;

            FormattedText character = Character(cell.Character, cell.Reverse ? (byte)0 : cell.Colour);
            context.DrawText(character, new Point(box.X + (width - character.Width) / 2,
                                                  box.Y + (CellHeight - character.Height) / 2));
        }
    }

    private FormattedText Character(char c, byte colour)
    {
        if (_characters.TryGetValue((c, colour), out FormattedText? known)) return known;

        return _characters[(c, colour)] = new FormattedText(
            c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, CellHeight, Colours[colour]);
    }
}

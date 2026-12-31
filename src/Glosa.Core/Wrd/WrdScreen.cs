using Glosa.Core.Text;

namespace Glosa.Core.Wrd;

/// <summary>One half-width cell of the text screen.</summary>
/// <param name="Character">What stands in it; <c>'\0'</c> in the right half of a wide character.</param>
/// <param name="Colour">Bit 0 blue, bit 1 red, bit 2 green, as the PC-98 numbers them.</param>
public readonly record struct WrdCell(char Character, byte Colour, bool Reverse = false,
                                      bool Underline = false, bool Wide = false)
{
    public static readonly WrdCell Blank = new(' ', 0);
}

/// <summary>
/// The screen a WRD file draws on: the PC-98's text of 80 by 25 cells, over the shown one of
/// two graphics pages of 640 by 400 dots in sixteen colours.
/// </summary>
/// <remarks>
/// Text and graphics are kept apart, as they were on the machine: text has eight colours of
/// its own that the palette does not touch, and clearing one leaves the other.
/// </remarks>
public sealed class WrdScreen
{
    public const int Columns = 80;
    public const int Rows = 25;
    public const int Width = 640;
    public const int Height = 400;

    /// <summary>Palettes: 0 is the one in use, 17 to 19 are filled in by <see cref="Draw"/>.</summary>
    private const int Palettes = 20;

    private const byte White = 7;

    /// <summary>The sixteen colours a PC-98 starts with, as <c>0xRGB</c>.</summary>
    private static readonly ushort[] InitialPalette =
    [
        0x000, 0x007, 0x700, 0x707, 0x070, 0x077, 0x770, 0x777,
        0x444, 0x00F, 0xF00, 0xF0F, 0x0F0, 0x0FF, 0xFF0, 0xFFF,
    ];

    private readonly WrdCell[] _cells = new WrdCell[Columns * Rows];
    private readonly byte[][] _pages = [new byte[Width * Height], new byte[Width * Height]];
    private readonly ushort[][] _palettes = new ushort[Palettes][];

    private WrdCell _pen = new(' ', White);
    private bool _secret;
    private int _row, _column;
    private int _active, _shown;

    /// <summary>The fade under way and the colours it goes between; a later one takes over.</summary>
    private int _fade;
    private ushort[] _fadeFrom = InitialPalette, _fadeTo = InitialPalette;

    public WrdScreen() => Reset();

    /// <summary>Goes up whenever something on the screen may have changed.</summary>
    public int Revision { get; private set; }

    public bool TextVisible { get; private set; }

    public bool GraphicsVisible { get; private set; }

    /// <summary>The text, row by row.</summary>
    public ReadOnlySpan<WrdCell> Cells => _cells;

    /// <summary>The page on show, one colour number per dot.</summary>
    public ReadOnlySpan<byte> Pixels => _pages[_shown];

    /// <summary>The colours in use, as <c>0xRGB</c>.</summary>
    public ReadOnlySpan<ushort> Palette => _palettes[0];

    /// <summary>Puts everything back to how it is before a file is run.</summary>
    public void Reset()
    {
        Array.Fill(_cells, WrdCell.Blank);
        foreach (byte[] page in _pages) Array.Clear(page);
        for (int i = 0; i < Palettes; i++) _palettes[i] = [.. InitialPalette];
        _pen = new WrdCell(' ', White);
        _secret = false;
        _row = _column = _active = _shown = _fade = 0;
        TextVisible = GraphicsVisible = true;
        Revision++;
    }

    /// <summary>Writes words at the cursor. A row that is full goes on in the next.</summary>
    public void Write(string text)
    {
        foreach (char c in text) Write(c);
        Revision++;
    }

    private void Write(char c)
    {
        if (c < ' ') return;

        // As wide as it is long in Shift-JIS, which is how the machine laid text out.
        bool wide = Cp932.Encoding.GetByteCount([c]) > 1;
        if (_column + (wide ? 2 : 1) > Columns) NewLine();

        Erase(_row, _column);
        if (wide) Erase(_row, _column + 1);
        char shown = _secret ? ' ' : c;
        _cells[_row * Columns + _column++] = _pen with { Character = shown, Wide = wide && !_secret };
        if (wide) _cells[_row * Columns + _column++] = _pen with { Character = _secret ? ' ' : '\0' };
    }

    /// <summary>Takes away the other half of a wide character about to lose this one.</summary>
    private void Erase(int row, int column)
    {
        int at = row * Columns + column;
        if (_cells[at].Character == '\0' && column > 0) _cells[at - 1] = WrdCell.Blank;
        if (_cells[at].Wide && column + 1 < Columns) _cells[at + 1] = WrdCell.Blank;
    }

    /// <summary>Goes to the start of the next row, moving everything up at the foot.</summary>
    public void NewLine()
    {
        _column = 0;
        if (_row < Rows - 1) _row++;
        else Scroll(1, 1, Columns, Rows, 0, WrdCell.Blank);
        Revision++;
    }

    /// <summary>Moves the cursor, counting from one. Zero is taken as one.</summary>
    public void Locate(int row, int column)
    {
        _row = Math.Clamp(row, 1, Rows) - 1;
        _column = Math.Clamp(column, 1, Columns) - 1;
    }

    /// <summary>
    /// Sets how the words after it look, by the numbers of MS-DOS's escape sequences.
    /// </summary>
    public void SetAttribute(int code)
    {
        switch (code)
        {
            case 0:
                _pen = new WrdCell(' ', White);
                _secret = false;
                break;
            case 4: _pen = _pen with { Underline = true }; break;
            case 7: _pen = _pen with { Reverse = true }; break;
            case 8 or 16: _secret = true; break;
            case >= 17 and <= 23:
                // Red, blue, purple, green, yellow, light blue, white.
                SetColour("\x02\x01\x03\x04\x06\x05\x07"[code - 17], reverse: false);
                break;
            case >= 30 and <= 37: SetColour(Ansi(code - 30), reverse: false); break;
            case >= 40 and <= 47: SetColour(Ansi(code - 40), reverse: true); break;
        }
    }

    private void SetColour(int colour, bool reverse)
    {
        _pen = _pen with { Colour = (byte)colour, Reverse = reverse };
        _secret = false;
    }

    /// <summary>From the order of the escape sequences (red, green, blue) to the machine's.</summary>
    private static int Ansi(int colour) => (colour & 1) << 1 | (colour & 2) << 1 | (colour & 4) >> 2;

    /// <summary>
    /// Runs one escape sequence, given as what follows the <c>ESC [</c>.
    /// </summary>
    public void Escape(string sequence)
    {
        if (sequence.Length == 0) return;

        string[] given = sequence[..^1].Split(';', ',');
        int Number(int i, int missing) => i < given.Length && int.TryParse(given[i], out int n) ? n : missing;
        switch (sequence[^1])
        {
            case 'm':
                for (int i = 0; i < given.Length; i++) SetAttribute(Number(i, 0));
                break;
            case 'H' or 'f': Locate(Number(0, 1), Number(1, 1)); break;
            case 'A': Locate(_row + 1 - Math.Clamp(Number(0, 1), 0, Rows), _column + 1); break;
            case 'B': Locate(_row + 1 + Math.Clamp(Number(0, 1), 0, Rows), _column + 1); break;
            case 'C': Locate(_row + 1, _column + 1 + Math.Clamp(Number(0, 1), 0, Columns)); break;
            case 'D': Locate(_row + 1, _column + 1 - Math.Clamp(Number(0, 1), 0, Columns)); break;
            case 'J' or 'j':
                int here = _row * Columns + _column;
                switch (Number(0, 0))
                {
                    case 0: _cells.AsSpan(Math.Min(here, _cells.Length)).Fill(WrdCell.Blank); break;
                    case 1: _cells.AsSpan(0, Math.Min(here + 1, _cells.Length)).Fill(WrdCell.Blank); break;
                    case 2:
                        Array.Fill(_cells, WrdCell.Blank);
                        Locate(1, 1);
                        break;
                }
                break;
            case 'K' or 'k':
                Span<WrdCell> row = _cells.AsSpan(_row * Columns, Columns);
                switch (Number(0, 0))
                {
                    case 0: row[_column..].Fill(WrdCell.Blank); break;
                    case 1: row[..Math.Min(_column + 1, Columns)].Fill(WrdCell.Blank); break;
                    case 2: row.Fill(WrdCell.Blank); break;
                }
                break;
        }
        Revision++;
    }

    /// <summary>What an area is filled with: 0 to 7 the colours as they are, 8 and on reversed.</summary>
    public static WrdCell Filler(int colour, int character)
        => new(character is >= 0x20 and < 0x7F ? (char)character : ' ', (byte)(colour & 7), Reverse: colour >= 8);

    /// <summary>Fills an area of the text, counting from one, corners included.</summary>
    public void ClearText(int x1, int y1, int x2, int y2, WrdCell filler)
    {
        if (!Area(ref x1, ref y1, ref x2, ref y2)) return;
        for (int y = y1; y <= y2; y++) _cells.AsSpan(y * Columns + x1, x2 - x1 + 1).Fill(filler);
        Revision++;
    }

    /// <summary>Moves an area of the text by one cell: 0 up, 1 down, 2 right, 3 left.</summary>
    public void Scroll(int x1, int y1, int x2, int y2, int way, WrdCell filler)
    {
        if (!Area(ref x1, ref y1, ref x2, ref y2)) return;

        int width = x2 - x1 + 1;
        Span<WrdCell> Row(int y) => _cells.AsSpan(y * Columns + x1, width);
        switch (way)
        {
            case 0:
                for (int y = y1; y < y2; y++) Row(y + 1).CopyTo(Row(y));
                Row(y2).Fill(filler);
                break;
            case 1:
                for (int y = y2; y > y1; y--) Row(y - 1).CopyTo(Row(y));
                Row(y1).Fill(filler);
                break;
            case 2:
                for (int y = y1; y <= y2; y++)
                {
                    Row(y)[..^1].CopyTo(Row(y)[1..]);
                    Row(y)[0] = filler;
                }
                break;
            case 3:
                for (int y = y1; y <= y2; y++)
                {
                    Row(y)[1..].CopyTo(Row(y));
                    Row(y)[^1] = filler;
                }
                break;
        }
        Revision++;
    }

    /// <summary>Makes an area count from zero and lie on the screen; false when none of it does.</summary>
    private static bool Area(ref int x1, ref int y1, ref int x2, ref int y2)
    {
        x1 = Math.Max(x1, 1) - 1;
        y1 = Math.Max(y1, 1) - 1;
        x2 = Math.Clamp(x2, 0, Columns) - 1;
        y2 = Math.Clamp(y2, 0, Rows) - 1;
        return x1 <= x2 && y1 <= y2;
    }

    public void ShowText(bool on)
    {
        TextVisible = on;
        Revision++;
    }

    public void ShowGraphics(bool on)
    {
        GraphicsVisible = on;
        Revision++;
    }

    /// <summary>Which page is drawn on, and which is on show. Null leaves one as it is.</summary>
    public void SelectPages(int? active, int? shown)
    {
        if (active is { } a) _active = a & 1;
        if (shown is { } s) _shown = s & 1;
        Revision++;
    }

    /// <summary>Clears the planes named by the bits of <paramref name="planes"/>; 0 is all four.</summary>
    public void ClearGraphics(int planes)
    {
        byte keep = (byte)(planes == 0 ? 0 : ~planes & 0x0F);
        foreach (ref byte dot in _pages[_active].AsSpan()) dot &= keep;
        Revision++;
    }

    /// <summary>
    /// Puts a picture on the page being drawn on.
    /// </summary>
    /// <param name="x">Where, or null for where the picture says; taken to a multiple of eight.</param>
    /// <param name="scale">Shows one dot in so many, each way.</param>
    /// <param name="what">0 dots and colours, 1 dots only, 2 colours only.</param>
    public void Draw(MagImage image, int? x = null, int? y = null, int scale = 1, int what = 0)
    {
        image.Palette.CopyTo(_palettes[17], 0);
        image.Palette.CopyTo(_palettes[18 + _active], 0);
        if (what != 1) image.Palette.CopyTo(_palettes[0], 0);

        if (what != 2)
        {
            scale = Math.Clamp(scale, 1, 16);
            int left = (Math.Max(0, x ?? image.Left) & ~7) % Width, top = Math.Max(0, y ?? image.Top);
            byte[] page = _pages[_active];
            for (int row = 0; row * scale < image.Height && top + row < Height; row++)
                for (int column = 0; column * scale < image.Width; column++)
                    page[(top + row) * Width + (left + column) % Width] =
                        image.Pixels[row * scale * image.Width + column * scale];
        }
        Revision++;
    }

    /// <summary>A line (0), a box (1) or a filled box (2), corners included.</summary>
    public void DrawLine(int x1, int y1, int x2, int y2, int colour, int shape, int fill)
    {
        // Off the screen is allowed, but not so far that drawing there takes for ever.
        (x1, x2) = (Math.Clamp(x1, -Width, Width * 2), Math.Clamp(x2, -Width, Width * 2));
        (y1, y2) = (Math.Clamp(y1, -Height, Height * 2), Math.Clamp(y2, -Height, Height * 2));
        if (shape == 0)
        {
            Line(x1, y1, x2, y2, colour);
        }
        else
        {
            if (shape == 2)
                for (int y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++) Line(x1, y, x2, y, fill);
            Line(x1, y1, x2, y1, colour);
            Line(x1, y2, x2, y2, colour);
            Line(x1, y1, x1, y2, colour);
            Line(x2, y1, x2, y2, colour);
        }
        Revision++;
    }

    private void Line(int x1, int y1, int x2, int y2, int colour)
    {
        // Level ones at once: a filled box is hundreds of them, much of it perhaps off the screen.
        if (y1 == y2)
        {
            int left = Math.Max(0, Math.Min(x1, x2)), right = Math.Min(Width - 1, Math.Max(x1, x2));
            if (y1 is >= 0 and < Height && left <= right)
                _pages[_active].AsSpan(y1 * Width + left, right - left + 1).Fill((byte)(colour & 0x0F));
            return;
        }

        int steps = Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1));
        for (int i = 0; i <= steps; i++)
        {
            int x = steps == 0 ? x1 : x1 + (int)Math.Round((x2 - x1) * (double)i / steps);
            int y = steps == 0 ? y1 : y1 + (int)Math.Round((y2 - y1) * (double)i / steps);
            if (x is >= 0 and < Width && y is >= 0 and < Height)
                _pages[_active][y * Width + x] = (byte)(colour & 0x0F);
        }
    }

    /// <summary>Fills in a palette. Number 0 is the one in use.</summary>
    public void SetPalette(int number, IReadOnlyList<ushort> colours)
    {
        if (number is < 0 or >= Palettes) return;
        for (int i = 0; i < Math.Min(16, colours.Count); i++) _palettes[number][i] = colours[i];
        Revision++;
    }

    /// <summary>Turns a palette into its negative.</summary>
    public void ReversePalette(int number)
    {
        if (number is < 0 or >= Palettes) return;
        foreach (ref ushort colour in _palettes[number].AsSpan()) colour = (ushort)(~colour & 0xFFF);
        Revision++;
    }

    /// <summary>Starts a fade from one palette to another, which ends the one before it.</summary>
    public void BeginFade(int fade, int from, int to)
    {
        _fade = fade;
        _fadeFrom = [.. _palettes[Math.Clamp(from, 0, Palettes - 1)]];
        _fadeTo = [.. _palettes[Math.Clamp(to, 0, Palettes - 1)]];
    }

    /// <summary>Takes a fade to its step <paramref name="step"/> of <paramref name="steps"/>.</summary>
    public void Fade(int fade, int step, int steps)
    {
        if (fade != _fade) return;

        for (int i = 0; i < 16; i++)
        {
            int mixed = 0;
            for (int shift = 0; shift < 12; shift += 4)
            {
                int a = _fadeFrom[i] >> shift & 0x0F, b = _fadeTo[i] >> shift & 0x0F;
                mixed |= (a + (int)Math.Round((b - a) * (double)step / steps)) << shift;
            }
            _palettes[0][i] = (ushort)mixed;
        }
        Revision++;
    }
}

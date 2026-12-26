using System.Buffers.Binary;

namespace Glosa.Core.Wrd;

/// <summary>
/// A picture in the MAG format (<c>MAKI02</c>), the sixteen-colour format of the PC-98.
/// </summary>
/// <remarks>
/// Only sixteen colours: that is what the screen it goes on has. A picture drawn for a
/// 200-line screen has each line doubled, as the screen showed it.
/// </remarks>
public sealed class MagImage
{
    /// <summary>
    /// The most dots a side may have. Far past the screen's 640 by 400; the header says the
    /// size, and is not trusted to be sensible.
    /// </summary>
    private const int MaxSide = 4096;

    /// <summary>Length of the header, counted from the zero byte that starts it.</summary>
    private const int HeaderLength = 32;

    /// <summary>
    /// Where each flag copies from: so many words to the left, and so many lines up. Flag 0
    /// takes the next word of the data instead.
    /// </summary>
    private static readonly (int Left, int Up)[] Sources =
    [
        (0, 0), (1, 0), (2, 0), (4, 0), (0, 1), (1, 1), (0, 2), (1, 2),
        (2, 2), (0, 4), (1, 4), (2, 4), (0, 8), (1, 8), (2, 8), (0, 16),
    ];

    private MagImage(int left, int top, int width, int height, byte[] pixels, ushort[] palette)
    {
        Left = left;
        Top = top;
        Width = width;
        Height = height;
        Pixels = pixels;
        Palette = palette;
    }

    /// <summary>Where the picture says it goes on the screen. A multiple of eight.</summary>
    public int Left { get; }

    public int Top { get; }

    /// <summary>Dots across; a multiple of eight.</summary>
    public int Width { get; }

    public int Height { get; }

    /// <summary>One colour number (0 to 15) per dot, row by row.</summary>
    public byte[] Pixels { get; }

    /// <summary>Sixteen colours as <c>0xRGB</c>.</summary>
    public ushort[] Palette { get; }

    /// <exception cref="InvalidDataException">It is not a picture this can read.</exception>
    public static MagImage Read(ReadOnlySpan<byte> data)
    {
        if (!data.StartsWith("MAKI02"u8)) throw Broken();

        // A comment runs up to the end-of-file mark, and the header follows it.
        int mark = data.IndexOf((byte)0x1A);
        if (mark < 0) throw Broken();
        ReadOnlySpan<byte> body = data[(mark + 1)..];
        if (body.Length < HeaderLength + 48) throw Broken();

        byte mode = body[3];
        if ((mode & 0x80) != 0) throw new InvalidDataException(Strings.MagTooManyColours);

        int left = BinaryPrimitives.ReadUInt16LittleEndian(body[4..]) & ~7;
        int top = BinaryPrimitives.ReadUInt16LittleEndian(body[6..]);
        int width = (BinaryPrimitives.ReadUInt16LittleEndian(body[8..]) | 7) + 1 - left;
        int height = BinaryPrimitives.ReadUInt16LittleEndian(body[10..]) + 1 - top;
        if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide) throw Broken();

        ReadOnlySpan<byte> flagsA = From(body, 12);
        ReadOnlySpan<byte> flagsB = From(body, 16);
        ReadOnlySpan<byte> words = From(body, 24);

        // The palette is stored green, red, blue, with the level in the high half.
        var palette = new ushort[16];
        for (int i = 0; i < 16; i++)
        {
            ReadOnlySpan<byte> grb = body.Slice(HeaderLength + i * 3, 3);
            palette[i] = (ushort)((grb[1] >> 4) << 8 | (grb[0] >> 4) << 4 | grb[2] >> 4);
        }

        byte[] pixels = Unpack(width, height, flagsA, flagsB, words);
        if ((mode & 1) == 0) return new MagImage(left, top, width, height, pixels, palette);

        var doubled = new byte[pixels.Length * 2];
        for (int y = 0; y < height * 2; y++)
            pixels.AsSpan(y / 2 * width, width).CopyTo(doubled.AsSpan(y * width));
        return new MagImage(left, top * 2, width, height * 2, doubled, palette);
    }

    /// <summary>
    /// Unpacks the picture four dots (a word) at a time.
    /// </summary>
    /// <remarks>
    /// Each half byte of a line's flags says where a word comes from. The flags of a line are
    /// those of the line above, changed where a bit of the first block (A) says so by the next
    /// byte of the second (B).
    /// </remarks>
    private static byte[] Unpack(int width, int height, ReadOnlySpan<byte> flagsA,
                                 ReadOnlySpan<byte> flagsB, ReadOnlySpan<byte> words)
    {
        var pixels = new byte[width * height];
        var flags = new byte[width / 8];
        int bit = 0, nextB = 0, nextWord = 0;

        for (int y = 0; y < height; y++)
        {
            for (int i = 0; i < flags.Length; i++, bit++)
            {
                if (bit / 8 >= flagsA.Length) throw Broken();
                if ((flagsA[bit / 8] & (0x80 >> (bit % 8))) == 0) continue;
                if (nextB >= flagsB.Length) throw Broken();
                flags[i] ^= flagsB[nextB++];
            }

            for (int word = 0; word < flags.Length * 2; word++)
            {
                int flag = word % 2 == 0 ? flags[word / 2] >> 4 : flags[word / 2] & 0x0F;
                Span<byte> to = pixels.AsSpan(y * width + word * 4, 4);
                if (flag == 0)
                {
                    if (nextWord + 2 > words.Length) throw Broken();
                    to[0] = (byte)(words[nextWord] >> 4);
                    to[1] = (byte)(words[nextWord] & 0x0F);
                    to[2] = (byte)(words[nextWord + 1] >> 4);
                    to[3] = (byte)(words[nextWord + 1] & 0x0F);
                    nextWord += 2;
                    continue;
                }

                (int across, int up) = Sources[flag];
                int from = (y - up) * width + (word - across) * 4;
                if (from < 0) throw Broken();
                pixels.AsSpan(from, 4).CopyTo(to);
            }
        }
        return pixels;
    }

    /// <summary>What starts at the offset the header holds at <paramref name="at"/>.</summary>
    private static ReadOnlySpan<byte> From(ReadOnlySpan<byte> body, int at)
    {
        uint offset = BinaryPrimitives.ReadUInt32LittleEndian(body[at..]);
        return offset <= body.Length ? body[(int)offset..] : throw Broken();
    }

    private static InvalidDataException Broken() => new(Strings.MagBroken);
}

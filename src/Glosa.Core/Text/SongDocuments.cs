using System.Text;
using Glosa.Core.Archives;

namespace Glosa.Core.Text;

/// <summary>
/// The documents handed round with a song: what its maker wrote about it, for a person to read.
/// </summary>
public static class SongDocuments
{
    /// <summary>
    /// What a document is called, the likeliest to be the one to read first: <c>.hed</c> is a
    /// short notice for passing the song on.
    /// </summary>
    private static readonly string[] Extensions = [".doc", ".txt", ".hed", ".man", ".me", ".1st"];

    /// <summary>
    /// The most documents by other names that are taken to belong with the song. A folder with
    /// more is a collection, and they are about its other songs.
    /// </summary>
    private const int MaxOthers = 20;

    /// <summary>The most of a document that is shown, in bytes.</summary>
    private const int MaxLength = 1024 * 1024;

    /// <summary>How the files of older Word versions, also called <c>.doc</c>, begin.</summary>
    private static ReadOnlySpan<byte> WordSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>
    /// The documents beside a song, inside the same archive for a song that is in one: those of
    /// its own name first, then the others.
    /// </summary>
    public static IReadOnlyList<string> Find(string songPath)
    {
        string song = Path.GetFileNameWithoutExtension(songPath);
        bool IsOwn(string path)
            => string.Equals(Path.GetFileNameWithoutExtension(path), song, StringComparison.OrdinalIgnoreCase);

        string[] all =
        [
            .. SongStore.FilesBeside(songPath).Where(path => Rank(path) >= 0).OrderBy(Rank)
                        .ThenBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase),
        ];
        string[] others = [.. all.Where(path => !IsOwn(path))];
        return [.. all.Where(IsOwn), .. others.Length <= MaxOthers ? others : []];
    }

    private static int Rank(string path)
        => Array.FindIndex(Extensions, e => string.Equals(e, Path.GetExtension(path), StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a document as text, without what was only meant for a terminal.</summary>
    /// <exception cref="InvalidDataException">It is not text: a word processor's file, say.</exception>
    public static string Read(string path)
    {
        ReadOnlySpan<byte> bytes = SongStore.ReadAllBytes(path);
        if (bytes.Length > MaxLength) bytes = Cut(bytes);

        // Said by its first bytes, which hold whatever the rest is made of.
        if (bytes.StartsWith(WordSignature)) throw new InvalidDataException(Strings.DocumentNotText);

        string text = DocumentText.Decode(bytes);

        // Everything after the end-of-file mark of MS-DOS is left over from something else.
        int end = text.IndexOf('\x1A');
        if (end >= 0) text = text[..end];
        if (text.Contains('\0')) throw new InvalidDataException(Strings.DocumentNotText);

        return WithoutControls(text);
    }

    /// <summary>The first <see cref="MaxLength"/> bytes, less a UTF-8 character the end falls inside.</summary>
    /// <remarks>Half a character there would have the whole text taken for Shift-JIS.</remarks>
    private static ReadOnlySpan<byte> Cut(ReadOnlySpan<byte> bytes)
    {
        int end = MaxLength;
        while (end > MaxLength - 3 && (bytes[end] & 0xC0) == 0x80) end--;
        return DocumentText.IsUtf8(bytes[..end]) ? bytes[..end] : bytes[..MaxLength];
    }

    /// <summary>Takes out escape sequences (<c>ESC [ ... letter</c>) and stray control characters.</summary>
    private static string WithoutControls(string text)
    {
        var plain = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\x1B' && i + 1 < text.Length && text[i + 1] == '[')
            {
                int at = i + 2;
                while (at < text.Length && text[at] is >= ' ' and < '@') at++;
                i = at;
                continue;
            }
            if (c is '\r' or '\n' or '\t' || !char.IsControl(c)) plain.Append(c);
        }
        return plain.ToString();
    }
}

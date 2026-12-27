using System.Buffers.Binary;

namespace Glosa.Core.Pc98;

/// <summary>
/// Turns the song data of Japanese sequencers of the PC-98 days into a Standard MIDI File,
/// so the SMF reader does the rest.
/// </summary>
/// <remarks>
/// None of these formats was ever documented by its maker. What is known of them comes from
/// studying how MIMPI V4.27, a player of the time, reads them, and from checking that against
/// real songs; no code or text was taken from it. IMPLEMENTATION.md says what is certain
/// and what is not.
/// </remarks>
public static class Pc98Song
{
    public static bool IsSong(ReadOnlySpan<byte> data)
        => McpReader.Matches(data) || Mm2Reader.Matches(data) || Mm3Reader.Matches(data)
           || SswReader.Matches(data) || SeqReader.Matches(data);

    /// <summary>Converts, or throws <see cref="InvalidDataException"/>.</summary>
    /// <param name="infiniteLoopRepeatCount">
    /// How many times the body of a loop marked endless plays; zero still plays it once.
    /// </param>
    public static byte[] ToSmf(ReadOnlySpan<byte> data, int infiniteLoopRepeatCount)
    {
        int endless = Math.Max(1, infiniteLoopRepeatCount);
        try
        {
            SongBuilder song =
                Mm2Reader.Matches(data) ? Mm2Reader.Read(data)
                : Mm3Reader.Matches(data) ? Mm3Reader.Read(data)
                : SswReader.Matches(data) ? SswReader.Read(data)
                : SeqReader.Matches(data) ? SeqReader.Read(data, endless)
                : McpReader.Matches(data) ? McpReader.Read(data, endless)
                : throw new InvalidDataException(Strings.SequencerBroken);
            return song.Build();
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            // Something in the file points past its end.
            throw new InvalidDataException(Strings.SequencerBroken, ex);
        }
    }

    internal static int U16(ReadOnlySpan<byte> data, int at)
        => BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(at, 2));
}

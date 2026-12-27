using System.Buffers.Binary;

namespace Glosa.Core.Pc98;

/// <summary>Reads MM3, the song data of Micro Musician 3.</summary>
/// <remarks>
/// Four chunks: <c>genh</c>, <c>sngh</c> with the title, <c>trkh</c> with 32 tracks, and
/// <c>data</c>, which is the tempo and then one stream of 6-byte events for all tracks,
/// each at its place in the bar.
/// </remarks>
internal static class Mm3Reader
{
    private const int TempoAt = 0x5ED, EventLength = 6;
    private const int TracksAt = 0x41, TrackLength = 0x2D, TrackCount = 32;

    public static bool Matches(ReadOnlySpan<byte> data)
        => data.Length > TempoAt && data.StartsWith("genh"u8) && data[8..].StartsWith("MicroMusician"u8);

    public static SongBuilder Read(ReadOnlySpan<byte> data)
    {
        int tempo = data[TempoAt];
        var song = new SongBuilder(480, tempo, maxTempo: 240);
        song.Title(data.Slice(0x25, 20));

        // Events carry their own times, so each channel can be a track of the result.
        var parts = new SongBuilder.Part?[TrackCount];
        long bar = 0;
        long end = BinaryPrimitives.ReadUInt32LittleEndian(data[(TempoAt - 4)..]) + (long)TempoAt;
        ReadOnlySpan<byte> events = data[(TempoAt + 1)..(int)Math.Min(end, data.Length)];

        for (int at = 0; at + EventLength <= events.Length;)
        {
            song.Step();
            ReadOnlySpan<byte> e = events.Slice(at, EventLength);
            byte command = e[0], track = e[1], a = e[4], b = e[5];
            int place = Pc98Song.U16(e, 2);
            at += EventLength;
            if (command == 0xFC) break;

            if (command == 0xFA)
            {
                // A bar line, at the end of the bar before; the first has none.
                if (place != 0xFFFF) bar += place;
                if (a < 8) song.Meter(bar, b, 1 << a);
                continue;
            }

            long now = bar + place;
            if (command == 0xF8)
            {
                song.Tempo(now, tempo + (short)Pc98Song.U16(e, 4));
                continue;
            }
            if (command == 0xF0)
            {
                // Its data is filled up to whole events, and an event of F7 closes it.
                ReadOnlySpan<byte> body = events.Slice(at, Pc98Song.U16(e, 4));
                while (at < events.Length && events[at] != 0xF7) at += EventLength;
                at += EventLength;
                if (PartOf(data, song, parts, command, track, out _) is { } to)
                {
                    to.MoveTime(now);
                    to.SysEx(body);
                }
                continue;
            }
            if (command is < 0x80 or >= 0xF0) continue;

            bool isNote = (command & 0xF0) == 0x90;
            ReadOnlySpan<byte> off = isNote ? events.Slice(at, EventLength) : [];
            // A note is followed by where it ends, counted from the same bar.
            if (isNote) at += EventLength;

            if (PartOf(data, song, parts, command, track, out int transpose) is not { } part) continue;
            part.MoveTime(now);
            switch (command & 0xF0)
            {
                case 0x90:
                    int gate = Pc98Song.U16(off, 2) - place;
                    if (b != 0 && gate > 0) part.Struck(a + transpose & 0x7F, gate, b);
                    break;
                case 0xA0: part.Send(0xA0, (byte)(a + transpose), b); break;
                case 0xB0: part.Send(0xB0, a, b); break;
                case 0xC0: part.Send(0xC0, a); break;
                case 0xD0: part.Send(0xD0, a); break;
                case 0xE0: part.Send(0xE0, a, b); break;
            }
        }
        foreach (SongBuilder.Part? part in parts) part?.MoveTime(bar);
        return song;
    }

    /// <summary>Where a track's event goes, or null when the track is turned off.</summary>
    private static SongBuilder.Part? PartOf(ReadOnlySpan<byte> data, SongBuilder song, SongBuilder.Part?[] parts,
                                            byte command, byte track, out int transpose)
    {
        transpose = 0;
        if (track >= TrackCount) return null;
        ReadOnlySpan<byte> header = data.Slice(TracksAt + TrackLength * track, TrackLength);
        byte flags = header[0x1A], port = header[0x1B], channel = header[0x1C];
        if ((flags & 4) != 0 || port > 1) return null;
        transpose = header[0x1E];

        // A track set to no channel in particular leaves it to each event.
        int to = (channel & 0x80) == 0 ? channel & 0x0F : command < 0xF0 ? command & 0x0F : 0;
        to |= port << 4;
        return parts[to] ??= song.AddPart(to, []);
    }
}

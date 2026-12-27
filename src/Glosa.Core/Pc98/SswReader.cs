namespace Glosa.Core.Pc98;

/// <summary>Reads SSW, the song data of Singer Song Writer for Windows (version 5).</summary>
/// <remarks>
/// A header, a block of no use here, 49 tracks of 8-byte events, and the song's system
/// exclusive messages, which events call for by number. An event is played first and its
/// step taken after. Other versions lay their files out differently and are turned away.
/// </remarks>
internal static class SswReader
{
    private const int TrackCount = 49, EventLength = 8, NameLength = 32;

    public static bool Matches(ReadOnlySpan<byte> data)
        => data.Length > 0x20 && data.StartsWith("SSW Song"u8);

    public static SongBuilder Read(ReadOnlySpan<byte> data)
    {
        if (!data[0x0E..].StartsWith("Ver5."u8)) throw new InvalidDataException(Strings.SequencerVersion);

        int tempo = data[0x54] == 0 ? 120 : data[0x54];
        var song = new SongBuilder(480, tempo, maxTempo: 240);
        song.Title(data.Slice(0x27, 0x2C));

        int at = data[0x13] < (byte)'2' ? 0x807 : 0x837;
        Block(data, ref at);

        // The messages come after the tracks, so they are looked for first.
        int tracksAt = at;
        for (int track = 0; track < TrackCount; track++) TrackBlock(data, ref at);
        List<byte[]> messages = ReadMessages(data, at);

        at = tracksAt;
        for (int track = 0; track < TrackCount; track++)
        {
            ReadOnlySpan<byte> events = TrackBlock(data, ref at);
            // The first is the conductor's. Its channel says nothing.
            int channel = track == 0 ? 0 : data[0x146 + track];
            ReadOnlySpan<byte> name = track == 0 ? [] : data.Slice(0x177 + NameLength * (track - 1), NameLength);
            ReadTrack(events, song, song.AddPart(channel, name, muted: channel >= 0x20), messages);
        }
        return song;
    }

    private static ReadOnlySpan<byte> Block(ReadOnlySpan<byte> data, ref int at)
    {
        int size = Pc98Song.U16(data, at);
        ReadOnlySpan<byte> body = data.Slice(at + 4, size);
        at += 4 + size;
        return body;
    }

    private static ReadOnlySpan<byte> TrackBlock(ReadOnlySpan<byte> data, ref int at)
    {
        // Some tracks have a 128-byte table in front, told by a size too large to be one.
        if (Pc98Song.U16(data, at + 2) != 0) at += 0x80;
        return Block(data, ref at);
    }

    private static List<byte[]> ReadMessages(ReadOnlySpan<byte> data, int at)
    {
        var messages = new List<byte[]>();
        if (at + 2 > data.Length) return messages;
        int count = Pc98Song.U16(data, at);
        at += 2;
        for (int i = 0; i < count && at + 2 <= data.Length; i++)
        {
            int size = Pc98Song.U16(data, at);
            if (at + 2 + size > data.Length) break;
            messages.Add(Compose(data.Slice(at + 2, size)));
            at += 2 + size;
        }
        return messages;
    }

    /// <summary>
    /// Works a message out, without its F0 and F7. <c>FE</c> marks where the checksum
    /// starts from and <c>FF</c> where it goes.
    /// </summary>
    private static byte[] Compose(ReadOnlySpan<byte> written)
    {
        var body = new List<byte>();
        int sum = 0;
        foreach (byte value in written)
        {
            if (value == 0xF7) break;
            if (value == 0xF0) continue;
            if (value == 0xFE) { sum = 0; continue; }
            byte sent = value == 0xFF ? (byte)(-sum & 0x7F) : (byte)(value & 0x7F);
            body.Add(sent);
            sum += sent;
        }
        return [.. body];
    }

    private static void ReadTrack(ReadOnlySpan<byte> events, SongBuilder song, SongBuilder.Part part,
                                  List<byte[]> messages)
    {
        for (int at = 0; at + EventLength <= events.Length; at += EventLength)
        {
            ReadOnlySpan<byte> e = events.Slice(at, EventLength);
            int step = Pc98Song.U16(e, 0), gate = Pc98Song.U16(e, 6);
            byte command = e[2], a = e[4], b = e[5];
            if (command == 0xFC) break;

            switch (command)
            {
                case < 0x80: if (gate != 0 && b != 0) part.Note(command, gate + 1, b); break;
                case >= 0xB0 and < 0xC0: part.Send(0xB0, a, b); break;
                case >= 0xC0 and < 0xD0: part.Send(0xC0, a); break;
                case >= 0xE0 and < 0xF0: part.Send(0xE0, a, b); break;
                case 0xF0: if (a < messages.Count && messages[a].Length > 0) part.SysEx(messages[a]); break;
                case 0xFA: song.ScaledTempo(part.Now, a); break;
                case 0xFB: song.Meter(part.Now, b >> 4, b & 0x0F); break;
            }
            part.Wait(step);
        }
    }
}

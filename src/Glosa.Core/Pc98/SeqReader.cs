namespace Glosa.Core.Pc98;

/// <summary>Reads SEQ, the song data of Geitassha (芸達者).</summary>
/// <remarks>
/// A header, then ten blocks: the rhythm patterns, eight tracks of 8-byte events, and the
/// list of patterns to play. What follows them is not music.
/// </remarks>
internal static class SeqReader
{
    private const int HeaderLength = 0x2B9, SizesAt = 0x2A3;
    private const int BlockCount = 10, RhythmBlock = 9, EventLength = 8;
    private const int NameAt = 0x69, NameLength = 28, NameStride = 29;

    public static bool Matches(ReadOnlySpan<byte> data)
    {
        // Other programs use the name too, so the block sizes have to fit the file.
        if (data.Length < HeaderLength || !data.StartsWith("SEQ"u8)) return false;
        int total = HeaderLength;
        for (int block = 0; block < BlockCount; block++)
        {
            int size = Pc98Song.U16(data, SizesAt + 2 * block);
            if (size == 0 || block is > 0 and < RhythmBlock && size % EventLength != 0) return false;
            total += size;
        }
        return total <= data.Length && data[0x28F] != 0;
    }

    public static SongBuilder Read(ReadOnlySpan<byte> data, int endless)
    {
        int timeBase = data[0x272] < 24 ? 48 : data[0x272];
        var song = new SongBuilder(timeBase, data[0x28F], maxTempo: 240);
        song.Title(data.Slice(3, 20));
        song.Meter(0, data[0x291], data[0x292]);

        int at = HeaderLength;
        ReadOnlySpan<byte> patterns = [];
        for (int block = 0; block < BlockCount; block++)
        {
            int size = Pc98Song.U16(data, SizesAt + 2 * block);
            ReadOnlySpan<byte> body = data.Slice(at, size);
            at += size;
            if (block == 0) { patterns = body; continue; }

            // Channels count from zero, as in MCP.
            int header = NameAt + NameStride * (block - 1);
            var part = song.AddPart(data[header - 1] & 0x0F, data.Slice(header, NameLength));
            if (block == RhythmBlock) ReadRhythm(body, patterns, part);
            else ReadTrack(body, song, part, endless);
        }
        return song;
    }

    private static void ReadTrack(ReadOnlySpan<byte> events, SongBuilder song, SongBuilder.Part part, int endless)
    {
        var loops = new LoopStack(endless);
        int device = 0x10, model = 0x16;
        for (int at = 0; at + EventLength <= events.Length;)
        {
            ReadOnlySpan<byte> e = events.Slice(at, EventLength);
            byte command = e[0], step = e[1], a = e[2], b = e[3];
            at += EventLength;

            if (command == 0xFF) break;
            if (command == 0x90) { song.Step(); loops.Start(at); continue; }
            if (command == 0x91) { song.Step(); at = loops.End(step, at); continue; }
            // A bar line.
            if (command == 0x80) continue;

            switch (command)
            {
                // Velocities go up to 100 here.
                case < 0x80: if (a != 0 && b != 0) part.Note(command, a + 1, Math.Min(127, b * 127 / 100)); break;
                case 0xA0: part.Send(0xC0, a); break;
                case 0xA1: part.Send(0xB0, a, b); break;
                case 0xA2: part.Send(0xA0, a, b); break;
                case 0xA3: part.Send(0xD0, a); break;
                case 0xA4: part.Send(0xE0, a, b); break;
                case 0xC0: part.MoveTo(a - 1); break;
                case 0xC1: song.ScaledTempo(part.Now, a, RcmTempo.Speed(b)); break;
                case 0xC2: device = a - 1; break;
                case 0xB3:
                    // Three bytes of address and one of data; more data can follow.
                    var message = new List<byte> { a, b, e[4], e[5] };
                    while (at + EventLength <= events.Length && events[at] == 0xB4)
                    {
                        song.Step();
                        message.Add(events[at + 5]);
                        step = events[at + 1];
                        at += EventLength;
                    }
                    part.Roland(device, model, [.. message]);
                    break;
            }
            part.Wait(step);
        }
    }

    private const int PatternInstruments = 12, PatternRow = 6;

    // The key each of the format's instrument numbers plays.
    private static ReadOnlySpan<byte> InstrumentKeys =>
    [
        62, 60, 59, 57, 71, 54, 51, 53, 50, 48, 52, 45, 55, 56, 63, 49,
        76, 74, 78, 77, 76, 70, 69, 66, 65, 64, 68, 94, 51, 49, 46, 42,
        54, 39, 37, 48, 45, 41, 38, 36, 56, 69, 40, 44, 67, 68, 71, 72,
        73, 65, 66, 62, 63, 64, 60, 61, 70, 75, 82, 83, 84, 47, 43, 42,
    ];

    /// <summary>
    /// Plays the patterns the list names. Each entry is a pattern's number and its loudness
    /// in percent; <c>FF</c> ends the list.
    /// </summary>
    private static void ReadRhythm(ReadOnlySpan<byte> list, ReadOnlySpan<byte> patterns, SongBuilder.Part part)
    {
        // A pattern is its twelve instruments, then rows of six bytes up to one that starts
        // with 80: twelve levels of three bits, and the step to the next row.
        var starts = new List<int>();
        for (int at = 0; at + PatternInstruments <= patterns.Length && patterns[at] != 0xFF;)
        {
            starts.Add(at);
            at += PatternInstruments;
            while (at < patterns.Length && patterns[at] != 0x80) at += PatternRow;
            at += PatternRow;
        }

        for (int i = 0; i + 2 <= list.Length && list[i] != 0xFF; i += 2)
        {
            if (list[i] == 0 || list[i] > starts.Count) continue;
            int at = starts[list[i] - 1], loudness = Math.Min((int)list[i + 1], 100);
            ReadOnlySpan<byte> instruments = patterns.Slice(at, PatternInstruments);
            for (at += PatternInstruments; at + PatternRow <= patterns.Length && patterns[at] != 0x80; at += PatternRow)
            {
                ReadOnlySpan<byte> row = patterns.Slice(at, PatternRow);
                long levels = 0;
                foreach (byte value in row[..5]) levels = levels << 8 | value;
                for (int slot = 0; slot < PatternInstruments; slot++)
                {
                    int level = (int)(levels >> 33 - 3 * slot & 7);
                    if (level == 0 || instruments[slot] >= InstrumentKeys.Length) continue;
                    // Six steps up to the full loudness; seven is a barely heard stroke.
                    int velocity = level == 7 ? 1 : level * loudness * 127 / 600;
                    if (velocity > 0) part.Note(InstrumentKeys[instruments[slot]], 1, velocity);
                }
                part.Wait(row[5]);
            }
        }
    }
}

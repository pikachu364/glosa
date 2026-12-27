namespace Glosa.Core.Pc98;

/// <summary>Reads MCP, the song data of the first RCM, the sequencer that became Recomposer.</summary>
/// <remarks>
/// A header of 256 bytes, then blocks of 4-byte events, each closed by a row of <c>FE</c>:
/// the rhythm patterns, eight tracks, and the rhythm track, which lists patterns to play.
/// </remarks>
internal static class McpReader
{
    private const int HeaderLength = 0x100, EventLength = 4;
    private const int TrackCount = 9, RhythmTrack = 8;
    private const int PatternSteps = 16, PatternLength = 0x44;
    private const byte End = 0xFE, Unused = 0xFF;

    public static bool Matches(ReadOnlySpan<byte> data)
    {
        // Two letters are not much to go by, so the header has to make sense too.
        if (data.Length < HeaderLength + EventLength || !data.StartsWith("M1"u8)) return false;
        if (data[0x20] > 192 || data[0x21] == 0) return false;
        foreach (byte channel in data.Slice(0x40, TrackCount))
            if (channel is > 16 and not Unused) return false;
        return true;
    }

    public static SongBuilder Read(ReadOnlySpan<byte> data, int endless)
    {
        int timeBase = data[0x20] == 0 ? 48 : data[0x20];
        var song = new SongBuilder(timeBase, data[0x21], maxTempo: 240);
        song.Title(data.Slice(2, 30));
        song.Meter(0, data[0x22], data[0x23]);

        int at = HeaderLength;
        ReadOnlySpan<byte> patterns = Block(data, ref at);
        for (int track = 0; track < TrackCount; track++)
        {
            ReadOnlySpan<byte> events = Block(data, ref at);
            // Channels count from zero: an MT-32 plays its first part on MIDI channel 2.
            var part = song.AddPart(data[0x40 + track] & 0x0F, data.Slice(0x70 + 16 * track, 16),
                                    muted: data[0x40 + track] > 0x0F);
            if (track == RhythmTrack) ReadRhythm(events, patterns, part);
            else ReadTrack(events, song, part, endless);
        }
        return song;
    }

    /// <summary>The events up to the next end mark. A file cut short just ends there.</summary>
    private static ReadOnlySpan<byte> Block(ReadOnlySpan<byte> data, ref int at)
    {
        int start = Math.Min(at, data.Length), end = start;
        while (end + EventLength <= data.Length && data[end] != End) end += EventLength;
        at = end + EventLength;
        return data[start..end];
    }

    private static void ReadTrack(ReadOnlySpan<byte> events, SongBuilder song, SongBuilder.Part part, int endless)
    {
        var loops = new LoopStack(endless);
        int addressHigh = 0x10, addressMiddle = 0x00;
        for (int at = 0; at + EventLength <= events.Length;)
        {
            byte command = events[at], step = events[at + 1], a = events[at + 2], b = events[at + 3];
            at += EventLength;

            if (command == 0xFC) { song.Step(); loops.Start(at); continue; }
            if (command == 0xFB) { song.Step(); at = loops.End(step, at); continue; }
            // Bar lines, and marks that take no time.
            if (command >= 0xF0 && command != 0xFA) continue;

            switch (command)
            {
                case < 0x80: if (a != 0 && b != 0) part.Note(command, a + 1, b); break;
                case 0xD0: part.MoveTo(a - 1); break;
                case 0xE0: part.Send(0xC0, a); break;
                case 0xE1: part.Send(0xA0, a, b); break;
                case 0xE2: part.Send(0xB0, a, b); break;
                case 0xE3: part.Send(0xD0, a); break;
                case 0xE4: part.Send(0xE0, a, b); break;
                case 0xE7: (addressHigh, addressMiddle) = (a, b); break;
                case 0xE8: part.Roland(0x10, 0x16, (byte)addressHigh, (byte)addressMiddle, a, b); break;
                case 0xFA: song.ScaledTempo(part.Now, a, RcmTempo.Speed(b)); break;
            }
            part.Wait(step);
        }
    }

    // The keys of the pattern's instruments, in the order their two bits come in the first
    // three bytes of a step. The top two bits of the first byte are not used.
    private static ReadOnlySpan<byte> RhythmKeys => [36, 38, 41, 45, 48, 37, 39, 42, 46, 49, 51];

    private static void ReadRhythm(ReadOnlySpan<byte> events, ReadOnlySpan<byte> patterns, SongBuilder.Part part)
    {
        int count = patterns.Length / PatternLength;
        if (count == 0) return;
        for (int at = 0; at + EventLength <= events.Length; at += EventLength)
        {
            // Then the velocities that levels 1 to 3 stand for.
            int number = events[at] <= count ? Math.Max(1, (int)events[at]) : 1;
            ReadOnlySpan<byte> pattern = patterns.Slice((number - 1) * PatternLength, PatternLength);
            for (int row = 0; row < PatternSteps; row++)
            {
                ReadOnlySpan<byte> step = pattern.Slice(4 * row, 4);
                int bits = step[0] << 16 | step[1] << 8 | step[2];
                for (int i = 0; i < RhythmKeys.Length; i++)
                {
                    int level = bits >> 20 - 2 * i & 3;
                    if (level != 0 && events[at + level] is not 0 and var velocity)
                        part.Note(RhythmKeys[i], 2, velocity);
                }
                part.Wait(step[3]);
            }
        }
    }
}

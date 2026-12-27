namespace Glosa.Core.Pc98;

/// <summary>Reads MM2, the song data of Micro Musician 2.</summary>
/// <remarks>
/// A header, then sixteen tracks, the list of rhythm patterns to play, and the patterns.
/// A note takes eight bytes and anything else four; the last four bytes of a note say how
/// to print it. HELLO! MUSIC! 98 writes another layout, which is not read here.
/// </remarks>
internal static class Mm2Reader
{
    private const int HeaderLength = 0xD40, TrackStartsAt = 0x1FE;
    private const int TrackCount = 16, PatternList = 16, Patterns = 17;
    private const int MeterAt = 0x194, MutedAt = 0x198, ChannelsAt = 0x1A9, DelaysAt = 0x1CB;
    private const int TransposeAt = 0x1DC, PortsAt = 0x368, PatternStartsAt = 0xC30, LevelsAt = 0xD31;
    private const int NameLength = 20;

    public static bool Matches(ReadOnlySpan<byte> data)
        => data.Length > HeaderLength && data.StartsWith("MicroMusicianVer2."u8);

    public static SongBuilder Read(ReadOnlySpan<byte> data)
    {
        int timeBase = data[MeterAt + 3] switch { 2 => 96, 6 => 192, _ => 48 };
        var song = new SongBuilder(timeBase, data[MeterAt + 2], maxTempo: 480);
        song.Title(data.Slice(0x18, 0x3C));
        song.Meter(0, data[MeterAt], data[MeterAt + 1]);

        bool gs = IsForGs(data);
        // Partial reserves are gathered and sent whole, whichever track sets them.
        var reserves = new byte[16];
        for (int track = 0; track < TrackCount; track++)
        {
            var part = song.AddPart(ChannelOf(data, track), data.Slice(0x54 + NameLength * track, NameLength),
                                    IsMuted(data, track));
            part.Wait(data[DelaysAt + track]);
            ReadTrack(TrackBody(data, track), song, part, data[TransposeAt + track], gs, reserves);
        }
        ReadRhythm(data, song.AddPart(ChannelOf(data, PatternList), "RHYTHM"u8, IsMuted(data, PatternList)));
        return song;
    }

    private static bool IsMuted(ReadOnlySpan<byte> data, int track)
        => data[MutedAt + track] == 1 || data[ChannelsAt + track] > 0x0F;

    private static int ChannelOf(ReadOnlySpan<byte> data, int track)
        => data[ChannelsAt + track] & 0x0F | (data[PortsAt + track] & 1) << 4;

    private static ReadOnlySpan<byte> TrackBody(ReadOnlySpan<byte> data, int track)
    {
        // Starts are counted in 16-byte paragraphs.
        int origin = Pc98Song.U16(data, TrackStartsAt);
        int start = HeaderLength + 16 * (Pc98Song.U16(data, TrackStartsAt + 2 * track) - origin);
        int end = HeaderLength + 16 * (Pc98Song.U16(data, TrackStartsAt + 2 * track + 2) - origin);
        return data[start..Math.Min(end, data.Length)];
    }

    private static bool IsEnd(ReadOnlySpan<byte> e) => e[0] == 0xFF && e[1] == 0xFC;

    /// <summary>
    /// Whether commands 80-8F are for a GS module. Songs for an LA one use the same numbers
    /// for other messages, and nothing in the header tells them apart.
    /// </summary>
    /// <remarks>
    /// 89 is an address in one and a device in the other, and 8A the other way about. The
    /// rest are told by values an LA module has no use for: it has eight parts, nine
    /// partial reserves and four kinds of reverb.
    /// </remarks>
    private static bool IsForGs(ReadOnlySpan<byte> data)
    {
        for (int track = 0; track < TrackCount; track++)
        {
            ReadOnlySpan<byte> events = TrackBody(data, track);
            for (int at = 0; at + 4 <= events.Length;)
            {
                ReadOnlySpan<byte> e = events[at..];
                if (IsEnd(e)) break;
                byte a = e[2], b = e[3];
                switch (e[0])
                {
                    case 0x89 when a == 0x10 && b == 0x16:
                    case 0x89 when a == 0x10 && b == 0x42: return false;
                    case 0x89 when a >= 0x40:
                    case 0x8A when a == 0x10 && b >= 0x42:
                    case 0x8B when a > 3:
                    case 0x8C or 0x8D or 0x8E when a > 8:
                    case 0x8F when a > 9: return true;
                }
                at += e[0] < 0x80 ? 8 : 4;
            }
        }
        return false;
    }

    private static void ReadTrack(ReadOnlySpan<byte> events, SongBuilder song, SongBuilder.Part part,
                                  int transpose, bool gs, byte[] reserves)
    {
        var setup = new ModuleSetup(part, reserves);
        for (int at = 0; at + 4 <= events.Length;)
        {
            ReadOnlySpan<byte> e = events.Slice(at, 4);
            byte command = e[0], step = e[1], a = e[2], b = e[3];
            at += command < 0x80 ? 8 : 4;
            if (command == 0xFF)
            {
                if (step == 0xFC) break;
                continue;       // a bar line
            }

            switch (command)
            {
                case < 0x80: if (a != 0 && b != 0) part.Note(command + transpose & 0x7F, a, b); break;
                case < 0x90: if (gs) setup.ForGs(command, a, b); else setup.ForLa(command, a, b); break;
                case >= 0xA0 and < 0xB0: part.Send(0xA0, (byte)(a + transpose), b); break;
                case >= 0xB0 and < 0xC0: part.Send(0xB0, a, b); break;
                case >= 0xC0 and < 0xD0: part.Send(0xC0, a); break;
                case >= 0xD0 and < 0xE0: part.Send(0xD0, a); break;
                case >= 0xE0 and < 0xF0: part.Send(0xE0, a, b); break;
                case 0xF0: song.ScaledTempo(part.Now, a, b == 0 ? default : new TempoSpeed(384 / b, 1760)); break;
                case 0xF1:
                    part.Send(0xB0, 32, 0);
                    part.Send(0xB0, 0, a);
                    part.Send(0xC0, b);
                    break;
                case 0xF2: if (a != 0) part.MoveTo(a - 1); break;
                case 0xF4: song.Meter(part.Now, a, b); break;
            }
            part.Wait(step);
        }
    }

    private static void ReadRhythm(ReadOnlySpan<byte> data, SongBuilder.Part part)
    {
        ReadOnlySpan<byte> list = TrackBody(data, PatternList), patterns = TrackBody(data, Patterns);
        for (int at = 0; at + 4 <= list.Length && !IsEnd(list[at..]); at += 4)
        {
            if (list[at] == 0xFF) continue;
            if (list[at] >= 0x80) throw new InvalidDataException(Strings.SequencerBroken);
            part.Send(0xB0, 7, list[at + 3]);

            for (int row = Pc98Song.U16(data, PatternStartsAt + 2 * list[at]);
                 row + 4 <= patterns.Length && patterns[row] != 0xFF; row += 4)
            {
                byte key = patterns[row], gate = patterns[row + 2], level = patterns[row + 3];
                // Loudness is a number into a table in the header.
                if (key < 0x80 && gate != 0 && level < 15 && data[LevelsAt + level] is not 0 and var velocity)
                    part.Note(key, gate, velocity);
                part.Wait(patterns[row + 1]);
            }
        }
    }

    /// <summary>Commands 80-8F, which set up a sound module.</summary>
    private sealed class ModuleSetup(SongBuilder.Part part, byte[] reserves)
    {
        private (byte A, byte B) _yamahaDevice = (0x10, 0x27), _yamahaAddress = (0x30, 0x00);
        private (byte A, byte B) _gsDevice = (0x10, 0x42), _gsAddress = (0x40, 0x00);
        private (byte A, byte B) _laDevice = (0x10, 0x16), _laAddress = (0x10, 0x00);

        public void ForGs(byte command, byte a, byte b)
        {
            switch (command)
            {
                case 0x80: Yamaha(_yamahaDevice, _yamahaAddress.A, _yamahaAddress.B, a, b); break;
                case 0x81: _yamahaAddress = (a, b); break;
                case 0x82: _yamahaDevice = (a, b); break;
                case 0x83: Yamaha((0x10, 0x27), 0x30, 0, 0x0A, a); break;
                case 0x84: Yamaha((0x10, 0x27), 0x30, 0, 0x0B, a); break;
                case 0x85: Yamaha((0x10, 0x27), 0x30, 0, 0x0C, a); break;
                case 0x87: Yamaha((0x10, 0x27), 0x30, 0, 0x07, a); break;
                case 0x88: part.Roland(_gsDevice.A, _gsDevice.B, _gsAddress.A, _gsAddress.B, a, b); break;
                case 0x89: _gsAddress = (a, b); break;
                case 0x8A: _gsDevice = (a, b); break;
                case 0x8B: part.Roland(0x10, 0x42, 0x40, 0x01, 0x30, a); break;
                case 0x8C: part.Roland(0x10, 0x42, 0x40, 0x01, 0x34, a); break;
                case 0x8D: part.Roland(0x10, 0x42, 0x40, 0x01, 0x33, a); break;
                case 0x8E: part.Roland(0x10, 0x42, 0x40, 0x01, 0x35, a); break;
                case 0x8F when a is >= 1 and <= 16:
                    reserves[a - 1] = b;
                    if (a == 16) part.Roland(0x10, 0x42, [0x40, 0x01, 0x10, .. reserves]);
                    break;
            }
        }

        public void ForLa(byte command, byte a, byte b)
        {
            switch (command)
            {
                case 0x88: part.Roland(_laDevice.A, _laDevice.B, _laAddress.A, _laAddress.B, a, b); break;
                case 0x89: _laDevice = (a, b); break;
                case 0x8A: _laAddress = (a, b); break;
                case 0x8B: part.Roland(0x10, 0x16, 0x10, 0x00, 0x01, 0, a, b); break;
                case 0x8C: Patch(a, 6, b); break;
                case 0x8D: Patch(a, 4, b); break;
                case 0x8E: Patch(a, 5, b); break;
                case 0x8F when a is >= 1 and <= 9:
                    reserves[a - 1] = b;
                    if (a == 9) part.Roland(0x10, 0x16, [0x10, 0x00, 0x04, .. reserves.AsSpan(0, 9)]);
                    break;
                // The Yamaha ones are as they are for GS.
                case <= 0x87: ForGs(command, a, b); break;
            }
        }

        /// <summary>Sets one value of a part's patch, parts counting from one.</summary>
        private void Patch(byte number, int offset, byte value)
        {
            if (number is 0 or > 8) return;
            part.Roland(0x10, 0x16, 0x03, 0x00, (byte)(16 * (number - 1) + offset), value);
        }

        private void Yamaha((byte Device, byte Model) to, params ReadOnlySpan<byte> addressAndData)
            => part.WithChecksum([0x43, to.Device, to.Model], addressAndData);
    }
}

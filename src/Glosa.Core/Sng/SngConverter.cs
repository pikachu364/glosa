using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Glosa.Core.Sng;

/// <summary>Converts Roland/Boss Ballade SNG song data to Standard MIDI Files.</summary>
/// <remarks>
/// Historical parts of this converter were ported from jmplayer's sngmidi.cpp (MIT License).
/// That port is provenance only, not a specification or behavioral reference: JMPlayer is
/// incomplete for this project's compatibility target, which is the output of SNG2S v3.3.
/// The remaining ported paths are subject to replacement where they do not reproduce it.
/// </remarks>
public static class SngConverter
{
    private const int TicksPerQuarter = 48;
    // At one tick, finished notes come first, then controllers, then new notes.
    private const int ExpiryOrder = 0, ControllerOrder = 1;
    private static ReadOnlySpan<byte> EndOfBars => [0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF];
    private static ReadOnlySpan<byte> Signature => "BALLADE SONG"u8;

    public static bool IsSng(ReadOnlySpan<byte> data)
        => data.Length >= 32 && data.StartsWith(Signature);

    public static byte[] ToSmf(ReadOnlySpan<byte> data)
    {
        if (!IsSng(data)) throw new InvalidDataException("Not a Ballade SNG file.");
        if (!TryLayout(data, out Layout layout, out SngLayout source)) throw new InvalidDataException("Invalid or unsupported Ballade SNG layout.");

        int barLength = 192, numerator = 4, denominator = 4;
        int conductorStart = layout.Starts[0];
        int conductorEnd = Math.Min(data.Length, conductorStart + layout.Sizes[0]);
        // v1 stores the bar/signature record at +65; later versions use +77.
        int meterAt = conductorStart + (layout.IsLegacyV1 ? 65 : 77);
        if (meterAt + 12 <= conductorEnd)
        {
            int len = U16(data, meterAt);
            int num = data[meterAt + 2], den = data[meterAt + 3];
            if (len is > 0 and <= 4000 && num is > 0 and <= 32 &&
                den is 1 or 2 or 4 or 8 or 16 or 32)
            { barLength = len; numerator = num; denominator = den; }
        }

        string version = Encoding.ASCII.GetString(data.Slice(18, 4));
        SngSoundSetup setup = SngSoundSetup.Read(data, source);
        int leadIn = FirstBarLineAfter(setup.Ticks, barLength);
        setup.AddSongMessages(data, source, leadIn);
        List<TempoPoint> tempi = ReadTempi(
            data, layout, conductorStart, conductorEnd, version, setup.Ticks, leadIn);
        int songEnd = leadIn;
        int settings = 0x46 + 4 * (layout.Parts + 1);
        int transposeAt = settings + (layout.IsLegacyV1 ? 33 : 9);
        int transpose = transposeAt + 2 <= data.Length ? (short)U16(data, transposeAt) : 0;
        int barCountAt = settings + (layout.IsLegacyV1 ? 45 : 17);
        int barCount = barCountAt + 2 <= data.Length ? U16(data, barCountAt) : 0;
        var tracks = new List<Track>();
        for (int part = 1; part <= layout.Parts; part++)
        {
            int start = layout.Starts[part], end = Math.Min(data.Length, start + layout.Sizes[part]);
            int streamOffset = layout.IsLegacyV1 ? 145 : 158;
            if (start + streamOffset > data.Length) break;
            int used = U16(data, start + (layout.IsLegacyV1 ? 115 : 112));
            int controllerBytes = U16(data, start + (layout.IsLegacyV1 ? 117 : 114));
            int stream = start + streamOffset, controllers = stream + used;
            int channel = part - 1;
            // Every part but the rhythm part is transposed, whatever its sound module.
            int shift = channel == 9 ? 0 : transpose;
            // The song's author can turn a part off. After v1 the lowest bit does not count.
            bool off = layout.IsLegacyV1 ? data[start + 103] != 0 : (data[start + 96] & 0xFE) != 0;
            int nameOffset = layout.IsLegacyV1 ? start + 69 : start + 81;
            // Parts 11-16 give up their PCM channels to parts 9-4 when those play PCM sounds.
            bool replaced = part > 10 && data[layout.Starts[20 - part] + 94] == 2;
            byte[] name =
                [.. ReadText(data, nameOffset, 10), (byte)' ', .. ModuleLabel(source.Version, part, data[start + 94], replaced)];
            var track = new Track(name, channel);
            int safeUsed = Math.Min(used, Math.Max(0, end - stream));
            int noteTicks = AddNotes(data, stream, safeUsed, channel, shift, off, leadIn, track);
            songEnd = Math.Max(songEnd, leadIn + noteTicks);

            AddSetupControllers(
                version, part, setup, data[start + 94], data[conductorStart + 75], track);
            int safeControllers = Math.Min(controllerBytes, Math.Max(0, end - controllers));
            int controllerTicks = AddControllers(
                data.Slice(controllers, safeControllers), channel, setup, leadIn, track);
            songEnd = Math.Max(songEnd, leadIn + controllerTicks);
            tracks.Add(track);
        }
        List<Meter> meters = [new Meter(0, numerator, denominator)];
        int barTicks = ReadBars(data, meterAt, conductorEnd, layout.IsLegacyV1 ? 10 : 12, barCount, leadIn, meters);
        if (barTicks > 0) songEnd = leadIn + barTicks;
        if (tracks.Count == 0) throw new InvalidDataException("Ballade SNG contains no readable parts.");

        using var output = new MemoryStream();
        output.Write("MThd"u8); WriteBE32(output, 6);
        output.WriteByte(0); output.WriteByte(1);
        WriteBE16(output, checked((ushort)(tracks.Count + 2)));
        WriteBE16(output, TicksPerQuarter);

        // The conductor track goes first but lasts as long as the longest of the others.
        var conductor = new List<MidiOutEvent>
        {
            // The title is padded with spaces in the file.
            new(0, 0, TextEvent(ReadText(data, 0x19, 30).AsSpan().TrimEnd((byte)' '))),
        };
        foreach (Meter meter in meters)
            conductor.Add(new MidiOutEvent(meter.Tick, 0,
                [0xFF, 0x58, 0x04, (byte)meter.Numerator, (byte)BitOperations.Log2((uint)meter.Denominator), 24, 8]));
        conductor.Add(new MidiOutEvent(0, 0, TempoEvent(500000)));
        foreach (TempoPoint tempo in tempi.Where(tempo => tempo.Tick <= songEnd))
            conductor.Add(new MidiOutEvent(tempo.Tick, 0, TempoEvent(tempo.Microseconds)));

        var setupEvents = setup.Messages.TakeWhile(message => message.Tick <= songEnd)
            .Select(message => new MidiOutEvent(message.Tick, 0, SysExEvent(message.Bytes))).ToList();

        var others = new List<List<MidiOutEvent>> { setupEvents };
        foreach (Track track in InOutputOrder(tracks))
        {
            // At the very end of the song, notes finish but nothing else is sent.
            var events = track.Events.Where(e =>
                e.Tick < songEnd || e.Tick == songEnd && e.Order == ExpiryOrder);
            others.Add([new MidiOutEvent(0, -1, TextEvent(track.Name)), .. events]);
        }

        int lastTick = conductor.Concat(others.SelectMany(events => events)).Max(e => e.Tick);
        WriteTrack(output, conductor, lastTick);
        foreach (var events in others) WriteTrack(output, events);
        return output.ToArray();
    }

    /// <summary>The order SNG2S writes parts in: the rhythm part, then from the last to the first.</summary>
    private static IEnumerable<Track> InOutputOrder(List<Track> tracks)
        => tracks.OrderByDescending(track => track.Channel == 9).ThenByDescending(track => track.Channel);

    /// <summary>The sound module a part is made for, as SNG2S adds it to the part's name.</summary>
    private static ReadOnlySpan<byte> ModuleLabel(SngVersion version, int part, byte type, bool replaced)
    {
        bool la = replaced || version switch
        {
            SngVersion.V1 => true,
            SngVersion.V2 => type is 0 or 2,
            _ => type is 0 or 1
        };
        // The first LA part is the keyboard's own.
        if (la) return part == 1 ? "     "u8 : "(LA) "u8;
        if (type is 1 or 2) return "(PCM)"u8;
        return type is 4 or 5 ? "(GS) "u8 : "(OT) "u8;
    }

    /// <summary>Reads a text up to its zero or line end, padded with spaces to its full length.</summary>
    private static byte[] ReadText(ReadOnlySpan<byte> data, int at, int length)
    {
        var text = new byte[length];
        Array.Fill(text, (byte)' ');
        for (int i = 0; i < length && at + i < data.Length && data[at + i] is not (0 or (byte)'\r'); i++) text[i] = data[at + i];
        return text;
    }

    // Program numbers the sound modules start with, by channel. Entries 10-15 hold the
    // PCM parts in reverse, so that channel c uses entry 18 - c when it plays a PCM part.
    private static ReadOnlySpan<byte> InitialPrograms =>
        [0, 68, 48, 95, 78, 41, 3, 110, 122, 0, 27, 29, 0, 37, 13, 46];
    private const byte InitialVolume = 96;

    /// <summary>Adds the channel messages that belong to a part's sound-module setup.</summary>
    private static void AddSetupControllers(
        string version, int part, SngSoundSetup setup, byte partType, byte bendRange, Track track)
    {
        if (version == "1.00") return;

        int channel = part - 1;
        void Add(int tick, int status, params byte[] values) =>
            track.Events.Add(new MidiOutEvent(tick, ControllerOrder,
                [(byte)(status | channel), .. values]));

        bool pcm;
        if (version == "2.00")
        {
            if (part is < 4 or > 9) return;
            pcm = partType == 1;
        }
        else
        {
            // Pitch-bend range, from the song header, once the tones have been sent.
            int first = 4 * setup.ToneCount;
            Add(first, 0xB0, 101, 0);
            Add(first, 0xB0, 100, 0);
            Add(first, 0xB0, 6, (byte)(bendRange & 0x7F));
            if (partType != 2 || part is < 4 or > 9) return;
            pcm = true;
        }

        int start = setup.PartTicks[part];
        int programTick = start + (pcm ? 8 : 12);
        Add(start, 0xB0, 121, 0);
        Add(programTick, 0xB0, 121, 0);
        Add(programTick, 0xC0, InitialPrograms[pcm ? 18 - channel : channel]);
        Add(start + 12, 0xB0, 10, 64);
        Add(start + 12, 0xB0, 1, 0);
        Add(start + 12, 0xB0, 64, 0);
        Add(start + 12, 0xB0, 11, 127);
        Add(start + 12, 0xB0, 7, InitialVolume);
        Add(start + 12, 0xE0, 0, 64);
    }

    /// <summary>Adds a part's controller stream and returns its length in ticks.</summary>
    private static int AddControllers(
        ReadOnlySpan<byte> records, int channel, SngSoundSetup setup, int leadIn, Track track)
    {
        int length = 0;
        int program = InitialPrograms[channel], volume = InitialVolume;
        for (int pos = 0; pos + 4 <= records.Length; pos += 4)
        {
            byte status = records[pos], data1 = records[pos + 2], data2 = records[pos + 3];
            if (status == 0xFC) break;

            // Opening messages follow the setup; later ones are one tick ahead, like tempo.
            bool opening = length == 0;
            int tick = opening ? setup.Ticks : leadIn - 1 + length;
            length += records[pos + 1];

            int kind = status & 0xF0;
            if (kind is < 0xA0 or > 0xE0) continue;

            // Repeated programs and volumes are sent only among the opening messages.
            if (kind == 0xC0)
            {
                // Values 1-3 select one of the song's own tones, where those can play.
                bool ownTone = data2 is >= 1 and <= 3 && setup.PlaysOwnTones(channel);
                if (program == data1 && !opening) continue;
                // Once an own tone is sent, the next program is never a repeat.
                program = ownTone ? -1 : data1;
                if (ownTone)
                {
                    setup.SelectTone(tick, channel, data1);
                    continue;
                }
            }
            else if (kind == 0xB0 && data1 == 7)
            {
                bool repeated = volume == data2;
                volume = data2;
                if (repeated && !opening) continue;
            }

            byte statusByte = (byte)(kind | channel);
            track.Events.Add(new MidiOutEvent(tick, ControllerOrder, kind is 0xC0 or 0xD0
                ? [statusByte, (byte)(data1 & 0x7F)]
                : [statusByte, (byte)(data1 & 0x7F), (byte)(data2 & 0x7F)]));
        }
        return length;
    }

    /// <summary>
    /// Adds up the song's bars, which decide when it ends, and collects its later time
    /// signatures. The list ends at its end mark or after the header's number of bars,
    /// whichever comes first. Returns zero when it has no proper end; the longest part then
    /// decides when the song ends instead.
    /// </summary>
    /// <param name="count">The number of bars in the header; zero when it says nothing.</param>
    private static int ReadBars(ReadOnlySpan<byte> data, int start, int end, int recordSize,
                                int count, int leadIn, List<Meter> meters)
    {
        int ticks = 0, bars = 0;
        var later = new List<Meter>();
        int previous = -1;
        for (int at = start; at + recordSize <= end; at += recordSize)
        {
            int length = U16(data, at);
            if (count != 0 && bars == count || data.Slice(at, 6).SequenceEqual(EndOfBars))
            {
                meters.AddRange(later);
                return ticks;
            }
            if (length == 0) return 0;

            int signature = U16(data, at + 2);
            int numerator = signature & 0xFF, denominator = signature >> 8;
            if (at != start && signature != previous && numerator != 0 && denominator != 0)
                later.Add(new Meter(leadIn + ticks, numerator, denominator));
            previous = signature;
            ticks += length;
            bars++;
        }
        return 0;
    }

    /// <summary>Playback starts at the first bar line after the setup messages.</summary>
    private static int FirstBarLineAfter(int setupTicks, int barLength)
    {
        // SNG2S keeps only the low byte of the bar length here, so a 6/4 bar (288)
        // counts as 32. It produces no file at all when that byte is zero.
        int bar = barLength & 0xFF;
        return bar == 0 ? barLength : (setupTicks / bar + 1) * bar;
    }

    /// <summary>Adds a part's notes and returns the part's length in ticks.</summary>
    /// <param name="off">
    /// The part is turned off: it takes its time but starts no notes. SNG2S still writes the
    /// Note-offs, which do nothing.
    /// </param>
    private static int AddNotes(
        ReadOnlySpan<byte> data, int stream, int used, int channel, int shift, bool off, int leadIn, Track track)
    {
        var records = new List<NoteRecord>();
        int tick = 0, step = 0, shiftBefore = 0, waitBefore = 0;
        bool afterTieStart = false;
        for (int pos = 0; pos + 8 <= used; pos += 8)
        {
            var record = data.Slice(stream + pos, 8);

            // Records, rests included, can be shifted but never overtake the one before. When
            // the wait would be negative, only the next one that is not zero makes up for it.
            // The first record is never shifted.
            int recordShift = pos == 0 ? 0 : (sbyte)record[3];
            int wait = step + recordShift - shiftBefore;
            if (wait != 0)
            {
                tick += Math.Max(0, wait + Math.Min(0, waitBefore));
                waitBefore = wait;
            }
            if (record[0] == 0xFC)
            {
                step = 0;
                break;
            }
            step = record[2];
            shiftBefore = recordShift;
            byte key = record[0], duration = record[1], velocity = record[4];
            byte flags = (byte)(record[7] & 0xC0);
            // Without a duration or velocity a record is a rest, whatever its flags. A plain
            // note written right on top of the start of a tie may only repeat it.
            bool sounds = duration != 0 && velocity != 0;
            bool repeatsTie = afterTieStart && flags == 0 && data[stream + pos - 8] == key;
            if (sounds && flags != 0x80)
                records.Add(new NoteRecord(tick, key, duration, velocity, flags, repeatsTie));

            afterTieStart = sounds && flags == 0x40 && record[2] == 0;
        }

        // The end mark is timed like any other record. Without one, the last step still counts.
        int length = tick + step;

        // SNG2S keeps one active timer per channel/pitch. A collision can emit an
        // immediate Note-off; duration comparison decides whether to replace the timer.
        // Flag 0x40 starts a tied note (no timer), 0xC0 ends one (timer only), and
        // 0x80 continues one (skipped above).
        var timers = new Dictionary<int, int>();
        int eventOrder = ControllerOrder + 1;
        int index = 0;
        while (index < records.Count || timers.Count != 0)
        {
            int nextRecord = index < records.Count ? records[index].Tick : int.MaxValue;
            int nextExpiry = timers.Count != 0 ? timers.Values.Min() : int.MaxValue;
            int at = Math.Min(nextRecord, nextExpiry);
            if (at == int.MaxValue) break;

            foreach (var timer in timers.Where(item => item.Value <= at).ToArray())
            {
                int outputKey = Transpose(timer.Key, shift);
                track.Events.Add(new MidiOutEvent(leadIn + timer.Value, ExpiryOrder,
                    [(byte)(0x90 | channel), (byte)outputKey, 0]));
                timers.Remove(timer.Key);
            }

            while (index < records.Count && records[index].Tick == at)
            {
                var record = records[index++];
                int rawKey = record.Key;
                int outputKey = Transpose(rawKey, shift);
                bool hasTimer = timers.TryGetValue(rawKey, out int expiry);
                if (record.RepeatsTie && !hasTimer) continue;
                bool registerTimer = true;
                if (hasTimer)
                {
                    if (record.Flags != 0xC0)
                        track.Events.Add(new MidiOutEvent(leadIn + at, eventOrder++,
                            [(byte)(0x90 | channel), (byte)outputKey, 0]));

                    if (expiry - at < record.Duration)
                        timers.Remove(rawKey);
                    else
                        registerTimer = false;
                }

                if (registerTimer && record.Flags != 0x40)
                    timers[rawKey] = at + record.Duration;

                if (record.Flags != 0xC0 && !off)
                    track.Events.Add(new MidiOutEvent(leadIn + at, eventOrder++,
                        [(byte)(0x90 | channel), (byte)outputKey, record.Velocity]));
            }
        }

        return length;
    }

    /// <summary>Transposes a key. One that would leave the MIDI range stays where it was.</summary>
    private static int Transpose(int key, int shift)
        => key + shift is >= 0 and <= 127 and var moved ? moved : key;

    /// <summary>Reads the tempo curve as absolute output ticks.</summary>
    /// <remarks>
    /// Each record is a step to the next record and a slider value, where 64 is the base
    /// tempo. The first record takes effect after the setup messages, the others one tick
    /// ahead of their position in the song. A record without a step is passed over, and a
    /// value of 255 or more ends the curve.
    /// </remarks>
    private static List<TempoPoint> ReadTempi(
        ReadOnlySpan<byte> data, Layout layout, int start, int end,
        string version, int setupTicks, int leadIn)
    {
        int baseTempo = ReadBaseTempo(data, layout, version);
        var result = new List<TempoPoint>();
        int current = baseTempo, tempoAtLeadIn = baseTempo;

        int marker = data[start..end].LastIndexOf(EndOfBars);
        if (marker >= 0)
        {
            int first = start + marker + (layout.IsLegacyV1 ? 10 : 12);
            int steps = 0;
            bool opening = true;
            for (int at = first; at + 4 <= end; at += 4)
            {
                int step = U16(data, at), value = U16(data, at + 2);
                // A zero is no tempo at all, so what follows is taken not to be the curve.
                if (value is 0 or >= 255) break;
                if (step == 0) continue;

                int tick = opening ? setupTicks : leadIn - 1 + steps;
                int tempo = Math.Clamp(baseTempo * value / 64, 1, 480);
                // Curve changes are rounded to whole milliseconds per quarter note.
                if (tempo != current)
                    result.Add(new TempoPoint(tick, 60000 / tempo * 1000));
                current = tempo;
                if (tick <= leadIn) tempoAtLeadIn = tempo;
                steps += step;
                opening = false;
            }
        }

        // The tempo in effect is repeated, unrounded, where playback starts.
        if (tempoAtLeadIn != 120)
            result.Add(new TempoPoint(leadIn, 60000000 / tempoAtLeadIn));

        return result.OrderBy(point => point.Tick).ToList();
    }

    private static bool TryLayout(ReadOnlySpan<byte> data, out Layout layout, out SngLayout source)
    {
        layout = default;
        source = null!;
        try
        {
            SngLayout parsed = source = SngLayoutReader.Read(data);
            layout = new Layout(parsed.PartCount, parsed.Starts, parsed.Sizes, parsed.IsVersion1);
            return true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private static int ReadBaseTempo(ReadOnlySpan<byte> data, Layout layout, string version)
    {
        int offset = layout.IsLegacyV1 ? layout.Starts[0] + 27 : version == "4.00" ? 0x91 : 0x79;
        if ((uint)offset >= (uint)data.Length)
            throw new InvalidDataException("Ballade SNG tempo header is truncated.");

        // A zero byte leaves the default tempo in effect for minimal files.
        return data[offset] == 0 ? 120 : data[offset];
    }

    private static int U16(ReadOnlySpan<byte> d, int o) => BinaryPrimitives.ReadUInt16LittleEndian(d.Slice(o, 2));
    private static uint U32(ReadOnlySpan<byte> d, int o) => BinaryPrimitives.ReadUInt32LittleEndian(d.Slice(o, 4));
    private static void WriteBE16(Stream s, ushort v) { s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void WriteBE32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void WriteVar(Stream s, uint v)
    {
        Span<byte> bytes = stackalloc byte[5]; int n = 0;
        bytes[n++] = (byte)(v & 0x7F); v >>= 7;
        while (v != 0) { bytes[n++] = (byte)((v & 0x7F) | 0x80); v >>= 7; }
        while (n > 0) s.WriteByte(bytes[--n]);
    }
    private static byte[] TempoEvent(int us) => [0xFF, 0x51, 0x03, (byte)(us >> 16), (byte)(us >> 8), (byte)us];
    /// <summary>A track name, or in the first track the song's title.</summary>
    private static byte[] TextEvent(ReadOnlySpan<byte> text) => [0xFF, 0x03, (byte)text.Length, .. text];
    private static byte[] SysExEvent(byte[] message)
    {
        using var body = new MemoryStream();
        body.WriteByte(0xF0);
        WriteVar(body, (uint)message.Length);
        body.Write(message);
        return body.ToArray();
    }

    private static void WriteTrack(Stream output, List<MidiOutEvent> events, int end = 0)
    {
        using var body = new MemoryStream();
        int previous = 0;
        // OrderBy/ThenBy are stable, preserving source order for otherwise equal events.
        foreach (var e in events.OrderBy(e => e.Tick).ThenBy(e => e.Order))
        {
            WriteVar(body, (uint)(e.Tick - previous));
            body.Write(e.Bytes);
            previous = e.Tick;
        }
        WriteVar(body, (uint)Math.Max(0, end - previous));
        body.Write([0xFF, 0x2F, 0]);
        output.Write("MTrk"u8); WriteBE32(output, checked((uint)body.Length));
        body.WriteTo(output);
    }

    private readonly record struct Layout(int Parts, int[] Starts, int[] Sizes, bool IsLegacyV1);
    private readonly record struct Meter(int Tick, int Numerator, int Denominator);
    private readonly record struct TempoPoint(int Tick, int Microseconds);
    private readonly record struct NoteRecord(int Tick, byte Key, byte Duration, byte Velocity, byte Flags, bool RepeatsTie);
    private readonly record struct MidiOutEvent(int Tick, int Order, byte[] Bytes);
    private sealed class Track(byte[] name, int channel)
    {
        public byte[] Name { get; } = name;
        public int Channel { get; } = channel;
        public List<MidiOutEvent> Events { get; } = [];
    }
}
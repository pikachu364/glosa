using System.Buffers.Binary;

namespace Glosa.Core.Sng;

/// <summary>A system exclusive message, from its manufacturer byte to the closing F7.</summary>
internal readonly record struct SngSysEx(int Tick, byte[] Bytes);

/// <summary>
/// Builds the Roland system exclusive messages that prepare the sound modules for a
/// Ballade SNG song: tones, channel assignment, effects and master volume.
/// </summary>
internal sealed class SngSoundSetup
{
    private const int ToneSize = 246;
    private const byte La = 0x16, Gs = 0x42;
    private const byte LaChannels = 0x10, PcmChannels = 0x52;
    private const int DefaultVolume = 75;

    // The song header stores effect settings as slider positions.
    private static ReadOnlySpan<byte> ReverbLevels => [0, 18, 36, 54, 72, 90, 108, 127];
    private static ReadOnlySpan<byte> ChorusRates => [0, 1, 2, 3, 5, 9, 15, 21];
    private static ReadOnlySpan<byte> ChorusDepths => [2, 5, 10, 16, 19, 24, 32, 127];
    // Reverb time and level pairs, which v1 stores as a single choice.
    private static ReadOnlySpan<byte> LegacyReverbs =>
        [0, 0, 2, 0, 3, 1, 4, 2, 4, 3, 5, 3, 5, 4, 5, 5, 5, 6, 5, 7, 6, 7];

    private readonly List<SngSysEx> _setup = [], _tones = [], _song = [], _volumes = [];
    private readonly int _version;

    private SngSoundSetup(int version) => _version = version;

    /// <summary>When the setup is complete.</summary>
    public int Ticks { get; private set; }

    /// <summary>When each one-based part's own setup starts.</summary>
    public int[] PartTicks { get; private init; } = [];

    /// <summary>The number of tones the song brings along.</summary>
    public int ToneCount { get; private init; }

    /// <summary>All messages in playing order.</summary>
    public IEnumerable<SngSysEx> Messages
    {
        get
        {
            // Among tones selected at one tick, the highest channel comes first. Opening
            // tones wait for the opening volume; later ones precede what shares their tick.
            var tones = _tones.OrderByDescending(message => message.Bytes[6]).ToLookup(message => message.Tick == Ticks);
            return _setup.Concat(tones[false]).Concat(_song).Concat(_volumes).Concat(tones[true])
                .OrderBy(message => message.Tick);
        }
    }

    /// <summary>Reads everything that is sent before playback, four ticks apart.</summary>
    public static SngSoundSetup Read(ReadOnlySpan<byte> data, SngLayout layout)
    {
        int version = data[18] - '0';
        int parts = layout.PartCount;
        // Counts above 64 are ignored.
        int tones = data[0x3B] <= 64 ? data[0x3B] : 0;
        var setup = new SngSoundSetup(version) { PartTicks = new int[parts + 1], ToneCount = tones };

        // The tones follow the last part and a fixed block of settings.
        int tonesAt = layout.Starts[parts] + layout.Sizes[parts] + (version == 1 ? 65 : 77);
        for (int tone = 0; tone < tones; tone++)
            setup.AddTone(data, tonesAt + tone * ToneSize, tone);

        int header = 0x46 + 4 * (parts + 1) + 1;
        var types = new byte[parts + 1];
        for (int part = 1; part <= parts; part++) types[part] = data[layout.Starts[part] + 94];

        int tick = 4 * tones;
        setup.Ticks = version switch
        {
            1 => setup.AddVersionOne(data, header, tick),
            2 => setup.AddVersionTwo(data, header, tick, types),
            _ => setup.AddLaterVersions(data, header, tick, types)
        };
        return setup;
    }

    /// <summary>Adds the song's own messages and its master volume curve.</summary>
    /// <remarks>
    /// In both streams a record holds the step to the next one. The first records follow the
    /// setup and the others are one tick ahead of their position in the song.
    /// </remarks>
    public void AddSongMessages(ReadOnlySpan<byte> data, SngLayout layout, int leadIn)
    {
        int header = 0x46 + 4 * (layout.PartCount + 1) + 1;
        int sizes = header + (_version == 1 ? 0x34 : 0x28);
        int second = header + (_version == 1 ? 0x36 : 0x34);
        int volumeAt = header + _version switch { 1 => 0x42, 2 => 0x4E, _ => 0xAA }
            + U16(data, sizes) + U16(data, second) + U16(data, second + 2) + U16(data, second + 4);
        int volumeSize = U16(data, second + 6);

        AddVolumes(data, volumeAt, volumeSize, leadIn, U16(data, header + (_version == 1 ? 0x1A : 4)));
        if (_version == 1) return;

        int recordsAt = volumeAt + volumeSize + U16(data, second + 8) + U16(data, second + 10);
        int recordsSize = U16(data, second + 12);
        int payloads = recordsAt + recordsSize;
        int payloadEnd = Math.Min(data.Length, payloads + U16(data, second + 14));
        int elapsed = 0;
        for (int at = recordsAt; at + 4 <= Math.Min(data.Length, payloads); at += 4)
        {
            if (data[at + 1] == 0xFF) break;
            int from = payloads + U16(data, at + 2);
            if (data[at + 1] == 0xF0 && from < payloadEnd && data[from] == 0xF0)
            {
                int length = data[from..payloadEnd].IndexOf((byte)0xF7);
                if (length > 0)
                    _song.Add(new SngSysEx(
                        TickAt(elapsed, leadIn), data.Slice(from + 1, length).ToArray()));
            }
            elapsed += data[at];
        }
    }

    /// <summary>Whether a channel can play the song's own tones: LA parts 1-8 use channels 2-9.</summary>
    public bool PlaysOwnTones(int channel) => ToneCount > 0 && channel is >= 1 and <= 8;

    /// <summary>Selects one of the song's own tones on a zero-based channel.</summary>
    public void SelectTone(int tick, int channel, byte tone)
        => _tones.Add(new SngSysEx(tick, Message(La, 0x03, 0, (byte)((channel - 1) << 4), 2, (byte)(tone & 0x7F))));

    private int TickAt(int elapsed, int leadIn) => elapsed == 0 ? Ticks : leadIn - 1 + elapsed;

    private void AddVolumes(ReadOnlySpan<byte> data, int at, int size, int leadIn, int initial)
    {
        var changes = new List<(int Tick, int Volume)>();
        int volume = Volume(initial), elapsed = 0;
        initial = volume;
        for (int end = Math.Min(data.Length, at + size); at + 4 <= end; at += 4)
        {
            int step = U16(data, at), value = U16(data, at + 2);
            if (step == 0xFFFF || value == 0xFFFF) break;

            value = Volume(value);
            if (elapsed == 0) initial = value;
            else if (value != volume) changes.Add((TickAt(elapsed, leadIn), value));
            volume = value;
            elapsed += step;
        }

        AddVolume(Ticks, initial);
        foreach (var change in changes) AddVolume(change.Tick, change.Volume);
    }

    private void AddVolume(int tick, int volume)
    {
        byte scaled = (byte)(volume * 127 / 100);
        _volumes.Add(new SngSysEx(tick, Message(La, LaChannels, 0, 0x16, (byte)volume)));
        _volumes.Add(new SngSysEx(tick, Message(La, PcmChannels, 0, 0x10, (byte)volume)));
        if (_version >= 3)
            _volumes.Add(new SngSysEx(tick, Message(Gs, 0x40, 0, 0x04, scaled)));
        // The General MIDI master volume, which carries no checksum.
        if (_version >= 4)
            _volumes.Add(new SngSysEx(tick, [0x7F, 0x7F, 0x04, 0x01, scaled, scaled, 0xF7]));
    }

    // Volumes are percentages.
    private static int Volume(int value) => value <= 100 ? value : DefaultVolume;

    private void AddTone(ReadOnlySpan<byte> data, int at, int tone)
    {
        // The name and common settings, then four partials.
        int offset = 0;
        foreach (int size in (ReadOnlySpan<int>)[14, 58, 58, 58, 58])
        {
            if (at + offset + size > data.Length) return;
            byte[] values = data.Slice(at + offset, size).ToArray();
            for (int i = 0; i < values.Length; i++) values[i] &= 0x7F;
            Add(4 * tone, La, 0x08, (byte)(2 * tone + (offset >> 7)), (byte)(offset & 0x7F), values);
            offset += size;
        }
    }

    private int AddVersionOne(ReadOnlySpan<byte> data, int header, int tick)
    {
        int choice = Math.Min(U16(data, header + 0x1E), LegacyReverbs.Length / 2 - 1);
        byte[] reverb = [0, LegacyReverbs[2 * choice], LegacyReverbs[2 * choice + 1]];
        Add(tick, La, LaChannels, 0, 1, reverb);
        Add(tick + 4, La, PcmChannels, 0, 1, reverb);
        return tick + 8;
    }

    private int AddVersionTwo(ReadOnlySpan<byte> data, int header, int tick, byte[] types)
    {
        for (int part = 4; part <= 9; part++, tick += 16)
        {
            PartTicks[part] = tick;
            AddChannelSwap(tick + 4, part, types[part] == 1);
        }

        Add(tick, La, PcmChannels, 0, 0x10, DefaultVolume);
        int mode = U16(data, header + 0x22), choice = mode < 4 ? mode : 0;
        byte[] reverb =
            [(byte)mode, (byte)U16(data, header + 0x12 + 4 * choice), (byte)U16(data, header + 0x14 + 4 * choice)];
        Add(tick + 4, La, LaChannels, 0, 1, reverb);
        Add(tick + 8, La, PcmChannels, 0, 1, reverb);
        return tick + 12;
    }

    private int AddLaterVersions(ReadOnlySpan<byte> data, int header, int tick, byte[] types)
    {
        for (int part = 1; part < types.Length; part++)
        {
            PartTicks[part] = tick + 8;
            byte type = types[part];
            // Sixteen is no channel at all: the part belongs to another module.
            if (part > 1 && type >= 3)
                Add(tick += 4, La, part <= 10 ? LaChannels : PcmChannels, 0,
                    (byte)(part <= 10 ? part + 11 : part - 1), 16);
            if (type <= 3)
                Add(tick += 4, Gs, 0x40, (byte)(0x10 + (part == 10 ? 0 : part < 10 ? part : part - 1)), 2, 16);
            if (type == 2 && part is >= 4 and <= 9)
            {
                AddChannelSwap(tick + 8, part, pcm: true);
                tick += 16;
            }
        }

        void Next(byte model, byte high, byte middle, byte low, int value)
            => Add(tick += 4, model, high, middle, low, (byte)value);

        Next(La, PcmChannels, 0, 0x10, DefaultVolume);

        // GS reverb. The delay types have a feedback setting instead of a time.
        int type1 = U16(data, header + 0x50), settings = header + 0x58 + 4 * (type1 & 7);
        Next(Gs, 0x40, 1, 0x30, type1);
        Next(Gs, 0x40, 1, 0x33, Slider(ReverbLevels, U16(data, settings + 2), 90));
        Next(Gs, 0x40, 1, (byte)(type1 >= 5 ? 0x35 : 0x34), Slider(ReverbLevels, U16(data, settings), 90));

        // GS chorus.
        type1 = U16(data, header + 0x52);
        settings = header + 0x78 + 4 * (type1 & 7);
        Next(Gs, 0x40, 1, 0x38, type1);
        Next(Gs, 0x40, 1, 0x3D, Slider(ChorusRates, U16(data, settings), 3));
        Next(Gs, 0x40, 1, 0x3E, Slider(ChorusDepths, U16(data, settings + 2), 24));

        // LA and PCM reverb, each with four modes.
        for (int module = 0; module < 2; module++)
        {
            byte address = module == 0 ? LaChannels : PcmChannels;
            int mode = U16(data, header + 0x54 + 2 * module);
            settings = header + (module == 0 ? 0x12 : 0x98) + 4 * (mode < 4 ? mode : 0);
            Next(La, address, 0, 1, mode);
            Next(La, address, 0, 2, U16(data, settings));
            Next(La, address, 0, 3, U16(data, settings + 2));
        }
        return tick + 4;
    }

    /// <summary>Gives a channel to the LA or the PCM section and parks the other on a spare one.</summary>
    private void AddChannelSwap(int tick, int part, bool pcm)
    {
        byte channel = (byte)(part - 1), spare = (byte)(19 - part);
        Add(tick, La, LaChannels, 0, (byte)(11 + part), pcm ? spare : channel);
        Add(tick + 4, La, PcmChannels, 0, spare, pcm ? channel : spare);
    }

    private static byte Slider(ReadOnlySpan<byte> values, int position, byte fallback)
        => position < values.Length ? values[position] : fallback;

    private void Add(int tick, byte model, byte high, byte middle, byte low, params byte[] values)
        => _setup.Add(new SngSysEx(tick, Message(model, high, middle, low, values)));

    /// <summary>Builds a Roland "data set" message with its checksum.</summary>
    private static byte[] Message(byte model, byte high, byte middle, byte low, params byte[] values)
    {
        byte[] message = [0x41, 0x10, model, 0x12, high, middle, low, .. values, 0, 0xF7];
        int sum = 0;
        for (int i = 4; i < message.Length - 2; i++) sum += message[i] &= 0x7F;
        message[^2] = (byte)(-sum & 0x7F);
        return message;
    }

    // Settings missing from a shortened file read as zero.
    private static int U16(ReadOnlySpan<byte> data, int at)
        => at + 2 <= data.Length ? BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(at, 2)) : 0;
}

namespace Glosa.Core.Emulation;

/// <summary>What kind of machine a module's names belong to, which is how it picks a tone.</summary>
internal enum ToneFamily { SoundCanvas, Mu, Cm64 }

/// <summary>What a part of the connected module was last told to play.</summary>
/// <param name="Selected">Whether a program change has arrived since the reset.</param>
internal readonly record struct PartTone(byte BankMsb, byte BankLsb, byte Program,
                                         bool Rhythm, bool Selected);

/// <summary>What the whole machine is set to, where it changes which tone a number picks.</summary>
/// <param name="Gs">An MU in its TG300B mode, where GS Reset puts it.</param>
/// <param name="VoiceMap">An MU's Voice Map: 0 = MU Basic, 1 = MU100 Native.</param>
/// <param name="ToneMap">The map a Sound Canvas plays a CC#32 of 0 on, or 0 for its own.</param>
internal readonly record struct ToneMode(bool Gs, byte VoiceMap, byte ToneMap);

/// <summary>
/// The names a module gives its own tones and drum sets, for the performance monitor.
/// </summary>
/// <remarks>
/// Read from <c>ToneNames.txt</c>, which <c>tools/make-tone-names.py</c> makes. A module
/// that is not listed has the General MIDI names (<see cref="GeneralMidi"/>).
/// </remarks>
public sealed class ToneNames
{
    /// <summary>Banks from here on stand for no other on a Sound Canvas.</summary>
    private const int SpecialBanks = 64;

    /// <summary>The CM-64's parts from this channel on are its PCM half, before it the LA one.</summary>
    private const int PcmChannel = 10;

    private readonly Dictionary<string, Map> _maps;
    private readonly byte _native;

    private ToneNames(string model, Dictionary<string, Map> maps)
    {
        Model = model;
        _maps = maps;
        Family = model.StartsWith("SC-", StringComparison.Ordinal) ? ToneFamily.SoundCanvas
            : model.StartsWith("MU", StringComparison.Ordinal) ? ToneFamily.Mu
            : ToneFamily.Cm64;
        if (Family == ToneFamily.SoundCanvas) _native = maps.Keys.Max(byte.Parse);
    }

    /// <summary>The names of one map: tones by bank and program, drum sets the same way.</summary>
    private sealed class Map
    {
        public Dictionary<int, string> Tones { get; } = [];

        public Dictionary<int, string> Drums { get; } = [];

        public static int Key(int msb, int lsb, int program) => msb << 14 | lsb << 7 | program;

        public static (int Msb, int Lsb, int Program) Parts(int key) => (key >> 14, key >> 7 & 0x7F, key & 0x7F);

        public string? Tone(int msb, int lsb, int program)
            => Tones.GetValueOrDefault(Key(msb, lsb, program));

        public string? Drum(int bank, int program) => Drums.GetValueOrDefault(Key(bank, 0, program));
    }

    /// <summary>The model whose names these are.</summary>
    public string Model { get; }

    internal ToneFamily Family { get; }

    /// <summary>The modules with names, by the names the player may give them.</summary>
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["SC-55"] = "SC-55",
        ["SC-55mk2"] = "SC-55mk2",
        ["SC-55ST"] = "SC-55mk2",
        ["SC-33"] = "SC-33",
        ["SC-88"] = "SC-88",
        ["SC-88VL"] = "SC-88",
        ["SC-88ST"] = "SC-88",
        ["SC-88_2"] = "SC-88",
        ["SC-88PRO"] = "SC-88PRO",
        ["SC-8820"] = "SC-8850",
        ["SC-8850"] = "SC-8850",
        ["MU50"] = "MU50",
        ["MU80"] = "MU80",
        ["MU90"] = "MU90",
        ["MU100"] = "MU100",
        ["MU128"] = "MU128",
        ["MU1000"] = "MU2000",
        ["MU2000"] = "MU2000",
        ["CM-64"] = "CM-64",
    };

    private static readonly Lazy<Dictionary<string, ToneNames>> Models = new(Load);

    /// <summary>The names of a module, or null when it has none of its own here.</summary>
    public static ToneNames? Of(string useModule)
        => Names.TryGetValue(useModule, out string? model) ? Models.Value[model] : null;

    /// <summary>What a monitor row shows for a part.</summary>
    /// <remarks>
    /// A bank the machine has nothing in is named after the tone it varies, with the bank
    /// alongside, as <see cref="GeneralMidi.PartLabel"/> does. What the machine has no name
    /// for at all is left to that.
    /// </remarks>
    internal string Label(PartTone tone, ToneMode mode, int channel) => Family switch
    {
        ToneFamily.SoundCanvas => SoundCanvas(tone, mode),
        ToneFamily.Mu when mode.Gs => Gs(_maps["gs"], tone, tone.BankLsb),
        ToneFamily.Mu => Xg(tone, mode),
        _ => Cm64(tone, channel),
    };

    /// <summary>The tones a part can be put on, or the drum sets for a rhythm part, in order.</summary>
    /// <remarks>
    /// On a Sound Canvas those of its own map, whichever the song is on: all it has. A CM-64
    /// has one drum set, so nothing to choose from.
    /// </remarks>
    internal IReadOnlyList<ToneChoice> Choices(bool rhythm, ToneMode mode, int channel)
    {
        bool xg = Family == ToneFamily.Mu && !mode.Gs;
        Map map = Family switch
        {
            ToneFamily.SoundCanvas => _maps[_native.ToString()],
            ToneFamily.Mu when mode.Gs => _maps["gs"],
            ToneFamily.Mu => XgMap(mode),
            _ => _maps[channel < PcmChannel ? "la" : "pcm"],
        };

        if (rhythm)
        {
            if (Family == ToneFamily.Cm64) return [];
            // XG picks the kind of set by the bank. GS has the program alone, and the map.
            return [.. map.Drums.Select(entry => (Of: Map.Parts(entry.Key), entry.Value))
                          .OrderByDescending(drum => drum.Of.Msb == (xg ? 127 : 0))
                          .ThenByDescending(drum => drum.Of.Msb).ThenBy(drum => drum.Of.Program)
                          .Select(drum => new ToneChoice((byte)drum.Of.Msb, _native, (byte)drum.Of.Program, drum.Value,
                                                         drum.Of.Msb is 0 or 127 ? "" : $"{drum.Of.Msb}", Rhythm: true))];
        }

        return [.. map.Tones.Select(entry => (Of: Map.Parts(entry.Key), entry.Value))
                      .OrderBy(tone => tone.Of.Program).ThenBy(tone => tone.Of.Msb).ThenBy(tone => tone.Of.Lsb)
                      .Select(tone => new ToneChoice(
                          Family == ToneFamily.Cm64 ? null : (byte)tone.Of.Msb,
                          Family == ToneFamily.SoundCanvas ? _native : (byte)tone.Of.Lsb,
                          (byte)tone.Of.Program, tone.Value,
                          tone.Of is { Msb: 0, Lsb: 0 } ? "" : xg ? $"{tone.Of.Msb}/{tone.Of.Lsb}" : $"{tone.Of.Msb}",
                          Rhythm: false))];
    }

    private Map XgMap(ToneMode mode) => _maps.GetValueOrDefault("xg") ?? _maps[mode.VoiceMap == 0 ? "basic" : "native"];

    private string SoundCanvas(PartTone tone, ToneMode mode)
    {
        int number = _native == 0 ? 0
            : tone.BankLsb != 0 ? tone.BankLsb
            : mode.ToneMap != 0 ? mode.ToneMap : _native;
        return _maps.TryGetValue(number.ToString(), out Map? map)
            ? Gs(map, tone, tone.BankLsb) : Unnamed(tone);
    }

    /// <summary>GS: the bank is CC#0 alone, and a drum set is picked by the program alone.</summary>
    private static string Gs(Map map, PartTone tone, int bankLsb)
    {
        int bank = tone.BankMsb, program = tone.Program;
        if (tone.Rhythm) return map.Drum(0, program) ?? Unnamed(tone);
        if (map.Tone(bank, 0, program) is { } own) return own;
        if (bank >= SpecialBanks) return Unnamed(tone);

        string? near = map.Tone(bank & 0x78, 0, program) ?? map.Tone(0, 0, program);
        return near is null ? Unnamed(tone) : $"{near} ({bank}:{bankLsb})";
    }

    private string Xg(PartTone tone, ToneMode mode)
    {
        Map map = XgMap(mode);

        // A rhythm part that was sent no rhythm bank is on the drum bank.
        bool drumBank = tone.BankMsb is 120 or 126 or 127;
        if (tone.Rhythm || drumBank)
            return map.Drum(drumBank ? tone.BankMsb : 127, tone.Program)
                ?? Unnamed(tone with { Rhythm = true });

        if (map.Tone(tone.BankMsb, tone.BankLsb, tone.Program) is { } own) return own;
        return tone.BankMsb == 0 && map.Tone(0, 0, tone.Program) is { } capital
            ? $"{capital} (0:{tone.BankLsb})" : Unnamed(tone);
    }

    /// <summary>
    /// The CM-64 has no banks. Before a program change its parts are on tones of their own
    /// choosing, not on the first one.
    /// </summary>
    private string Cm64(PartTone tone, int channel)
    {
        if (tone.Rhythm) return GeneralMidi.PartLabel(0, 0, 0, rhythm: true);
        if (!tone.Selected) return "-";
        if (channel < PcmChannel) return _maps["la"].Tone(0, 0, tone.Program) ?? "-";
        return $"PCM: {_maps["pcm"].Tone(0, 0, tone.Program) ?? $"{tone.Program + 1}"}";
    }

    private static string Unnamed(PartTone tone)
        => GeneralMidi.PartLabel(tone.BankMsb, tone.BankLsb, tone.Program, tone.Rhythm);

    private static Dictionary<string, ToneNames> Load()
    {
        using Stream stream = typeof(ToneNames).Assembly
            .GetManifestResourceStream("Glosa.Core.Emulation.ToneNames.txt")
            ?? throw new InvalidOperationException("ToneNames.txt is not embedded.");
        using var reader = new StreamReader(stream);

        var models = new Dictionary<string, Dictionary<string, Map>>();
        Map? map = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;

            if (line[0] == '[')
            {
                string[] head = line.Trim('[', ']').Split(' ');
                if (!models.TryGetValue(head[0], out Dictionary<string, Map>? maps))
                    models[head[0]] = maps = [];
                maps[head[1]] = map = new Map();
                continue;
            }

            if (map is null) throw new FormatException($"A line before any map: {line}");
            Read(map, line);
        }

        return models.ToDictionary(entry => entry.Key, entry => new ToneNames(entry.Key, entry.Value));
    }

    private static void Read(Map map, string line)
    {
        const string Drums = "drums ";
        int colon = line.IndexOf(':');
        bool drums = line.StartsWith(Drums, StringComparison.Ordinal);
        int head = int.Parse(line.AsSpan(drums ? Drums.Length : 0, colon - (drums ? Drums.Length : 0)));

        foreach (string entry in line[(colon + 2)..].Split('|'))
        {
            int space = entry.IndexOf(' ');
            string name = entry[(space + 1)..];
            if (drums)
            {
                map.Drums[Map.Key(head, 0, int.Parse(entry.AsSpan(0, space)))] = name;
                continue;
            }

            string[] bank = entry[..space].Split('/');
            map.Tones[Map.Key(int.Parse(bank[0]), bank.Length > 1 ? int.Parse(bank[1]) : 0, head)] = name;
        }
    }
}

using System.Buffers.Binary;
using System.Text;
using Glosa.Core.Pc98;
using Glosa.Core.Playback;
using Glosa.Core.Smf;

namespace Glosa.Tests;

/// <summary>Songs made up here, byte by byte, for the five formats Pc98 reads.</summary>
public sealed class Pc98SongTests
{
    [Theory]
    [InlineData("a.MCP")]
    [InlineData("a.mm2")]
    [InlineData("a.mm3")]
    [InlineData("a.ssw")]
    [InlineData("a.seq")]
    public void TheExtensionsAreSongs(string path) => Assert.True(SongFiles.IsSong(path));

    // ---- MCP

    [Fact]
    public void McpPlaysNotesOnChannelsCountedFromZero()
    {
        byte[] song = Mcp([60, 24, 11, 100, 0, 24, 0, 0]);

        Assert.True(Pc98Song.IsSong(song));
        Assert.Equal(["0 91 3C 64", "12 91 3C 00"], Messages(song));
        Assert.Equal("TITLE", SmfReader.Read(song).Title);
        Assert.Equal("TITLE", SmfReader.ReadSummary(song, 4).Title);
    }

    [Fact]
    public void McpCarriesAHeldKeyOnInsteadOfStrikingItAgain()
        => Assert.Equal(["0 91 3C 64", "36 91 3C 00"],
                        Messages(Mcp([60, 24, 24, 100, 60, 24, 11, 90])));

    [Fact]
    public void McpEndsANoteBeforeTheNextOfTheSameKey()
        => Assert.Equal(["0 91 3C 64", "24 91 3C 00", "24 91 3C 5A", "36 91 3C 00"],
                        Messages(Mcp([60, 24, 23, 100, 60, 24, 11, 90])));

    [Theory]
    [InlineData(3, 3)]
    [InlineData(0, 4)]   // endless: as often as the caller says
    public void McpRepeatsLoops(byte count, int plays)
    {
        byte[] song = Mcp([0xFC, 0, 0, 0, 60, 24, 1, 100, 0xFB, count, 0, 0]);
        MidiSequence sequence = SmfReader.Read(song, infiniteLoopRepeatCount: 4);
        Assert.Equal(plays, Told(sequence).Count(m => m.EndsWith("3C 64")));
    }

    [Fact]
    public void McpSendsRolandMessagesWithAChecksum()
        => Assert.Equal(["0 F0 41 10 16 12 20 00 00 41 1F F7"],
                        Messages(Mcp([0xE7, 0, 0x20, 0, 0xE8, 0, 0, 0x41])));

    [Fact]
    public void McpTempoIsIn64thsOfTheSongs()
    {
        byte[] song = Mcp([0, 48, 0, 0, 0xFA, 48, 32, 0, 60, 48, 9, 100]);
        // A beat at 120, then two at 60.
        Assert.Equal(2_500_000, SmfReader.Read(song).DurationUs);
    }

    [Fact]
    public void McpTempoCanChangeGradually()
    {
        // From 120 to 60 over 384 ticks at the slowest: later than half way, not there yet.
        byte[] song = Mcp([0xFA, 0, 32, 1, 60, 200, 9, 100]);
        long length = SmfReader.Read(song).DurationUs;
        Assert.InRange(length, 200 * 500_000L / 48 + 1, 200 * 1_000_000L / 48 - 1);
    }

    [Fact]
    public void McpRhythmPlaysPatterns()
    {
        var pattern = new byte[0x44];
        // Bass drum at the first level and closed hi-hat at the third, then a rest.
        new byte[] { 0x10, 0, 0xC0, 24, 0, 0, 0, 24 }.CopyTo(pattern, 0);
        byte[] song = Mcp([], pattern, [1, 50, 70, 90, 1, 50, 70, 90]);
        Assert.Equal(["0 99 24 32", "0 99 2A 5A", "2 99 24 00", "2 99 2A 00",
                      "48 99 24 32", "48 99 2A 5A", "50 99 24 00", "50 99 2A 00"], Messages(song));
    }

    [Fact]
    public void McpUnusedTracksStaySilentButKeepTheirTempo()
    {
        byte[] song = Mcp([60, 48, 9, 100], first: [0xFA, 48, 32, 0, 62, 48, 9, 100]);
        song[0x40] = 0xFF;
        Assert.True(Pc98Song.IsSong(song));
        Assert.Equal(["0 91 3C 64", "10 91 3C 00"], Messages(song));
        Assert.Equal(2_000_000, SmfReader.Read(song).DurationUs);
    }

    [Fact]
    public void LoopsThatNeverSeemToEndAreRefused()
    {
        var track = new List<byte>();
        for (int i = 0; i < 6; i++) track.AddRange([0xFC, 0, 0, 0]);
        track.AddRange([60, 1, 1, 1]);
        for (int i = 0; i < 6; i++) track.AddRange([0xFB, 255, 0, 0]);
        Assert.Throws<InvalidDataException>(() => SmfReader.Read(Mcp([.. track])));
    }

    [Fact]
    public void TextThatOnlyBeginsLikeASongIsNotOne()
    {
        byte[] text = Encoding.ASCII.GetBytes(new string('x', 2000));
        "M1"u8.CopyTo(text);
        Assert.False(Pc98Song.IsSong(text));
        "SEQ"u8.CopyTo(text);
        Assert.False(Pc98Song.IsSong(text));
    }

    // ---- SEQ

    [Fact]
    public void SeqPlaysNotesAndSetsUpTheModule()
    {
        byte[] song = Seq([0xA0, 0, 5, 0, 0, 0, 0, 0,
                           0xB3, 0, 0x10, 0, 1, 2, 0, 0,
                           0xB4, 0, 0, 0, 0, 3, 0, 0,
                           60, 24, 11, 100, 0, 0, 0, 0]);
        Assert.Equal(["0 C1 05", "0 F0 41 10 16 12 10 00 01 02 03 6A F7", "0 91 3C 7F", "12 91 3C 00"],
                     Messages(song));
    }

    [Fact]
    public void SeqRhythmLevelsScaleWithTheListsLoudness()
    {
        // Instrument 0x27 is a bass drum. Level 6 is full, 7 a barely heard stroke.
        byte[] pattern = [.. Enumerable.Repeat((byte)0x27, 12),
                          6 << 1, 0, 0, 0, 0, 24, 7 << 1, 0, 0, 0, 0, 24, 0x80, 0, 0, 0, 0, 0, 0xFF];
        Assert.Equal(["0 99 24 3F", "1 99 24 00", "24 99 24 01", "25 99 24 00"],
                     Messages(Seq([], pattern, [1, 50, 0xFF, 0])));
    }

    // ---- MM2

    [Fact]
    public void Mm2TakesTheGateAsWrittenAndTransposes()
    {
        byte[] song = Mm2([0xF1, 0, 8, 5, 60, 24, 12, 100, 0, 0, 0, 0, 60, 24, 24, 90, 0, 0, 0, 0]);
        song[0x1DC] = 2;
        song[0x1CB] = 10;
        Assert.Equal(["10 B0 20 00", "10 B0 00 08", "10 C0 05", "10 90 3E 64", "22 90 3E 00",
                      "34 90 3E 5A", "58 90 3E 00"], Messages(song));
    }

    [Fact]
    public void Mm2SecondPortIsKeptApart()
    {
        byte[] song = Mm2([60, 24, 12, 100, 0, 0, 0, 0]);
        song[0x368] = 1;
        Assert.Contains(SmfReader.Read(song).Events, e => e.Kind == MidiEventKind.Channel && e.Port == 1);
    }

    [Theory]
    // The same address, device and data, in each of the two layouts.
    [InlineData(new byte[] { 0x89, 0, 0x40, 0x00, 0x8A, 0, 0x10, 0x42, 0x88, 0, 0x7F, 0 })]
    [InlineData(new byte[] { 0x8A, 0, 0x40, 0x00, 0x89, 0, 0x10, 0x42, 0x88, 0, 0x7F, 0 })]
    public void Mm2AddressAndDeviceSwapPlacesByLayout(byte[] track)
        => Assert.Equal(["0 F0 41 10 42 12 40 00 7F 00 41 F7"], Messages(Mm2(track)));

    [Fact]
    public void Mm2RhythmLooksItsLoudnessUp()
    {
        byte[] song = Mm2([], list: [1, 0, 0, 80], pattern: [36, 24, 1, 2, 0, 24, 0, 0]);
        song[0xD31 + 2] = 77;
        Assert.Equal(["0 B9 07 50", "0 99 24 4D", "1 99 24 00"], Messages(song));
    }

    // ---- MM3

    [Fact]
    public void Mm3CountsPlacesFromEachBar()
    {
        byte[] song = Mm3(0xFA, 0, 0xFF, 0xFF, 2, 4,
                          0x90, 0, 0xD0, 0x02, 60, 100, 0x80, 0, 0x70, 0x08, 60, 0,   // 720 to 2160
                          0xFA, 0, 0x80, 0x07, 2, 4,                                  // 1920
                          0xF0, 0, 0, 0, 2, 0, 0x7E, 0x09, 0, 0, 0, 0, 0xF7, 0, 0, 0, 0, 0,
                          0xF8, 0, 0, 0, 0xC4, 0xFF,                                  // 120 - 60
                          0xFA, 0, 0x80, 0x07, 2, 4,
                          0xFC, 0, 0, 0, 0, 0);
        Assert.Equal(["720 90 3C 64", "1920 F0 7E 09 F7", "2160 90 3C 00"], Messages(song));
        Assert.Equal(2_000_000 + 4_000_000, SmfReader.Read(song).DurationUs);
    }

    // ---- SSW

    [Fact]
    public void SswPlaysNotesAndCallsMessagesByNumber()
    {
        byte[] song = Ssw("Ver5.20", [0, 0, 0xF0, 0, 0, 0, 0, 0, 0xE0, 1, 60, 0, 0, 100, 0xEF, 0, 0, 0, 0xFC, 0, 0, 0, 0, 0]);
        Assert.Equal(["0 F0 41 10 42 12 40 00 7F 00 41 F7", "0 93 3C 64", "240 93 3C 00"], Messages(song));
    }

    [Fact]
    public void OtherSswVersionsAreTurnedAway()
    {
        byte[] song = Ssw("Ver3.00", []);
        Assert.True(Pc98Song.IsSong(song));
        Assert.Throws<InvalidDataException>(() => SmfReader.Read(song));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(1000, false)]
    public void ALongSswMessageCalledForTooOftenIsRefused(int times, bool read)
    {
        // The song's one message, made 60,000 bytes long.
        byte[] calls = [.. Enumerable.Repeat<byte[]>([1, 0, 0xF0, 0, 0, 0, 0, 0], times).SelectMany(b => b)];
        byte[] song = [.. Ssw("Ver5.20", calls)[..^14], 60_000 & 0xFF, 60_000 >> 8, .. new byte[60_000]];

        if (read) Assert.Equal(times, Messages(song).Count);
        else Assert.Throws<InvalidDataException>(() => SmfReader.Read(song));
    }

    // ---- all of them

    [Fact]
    public void DamagedSongsNeverFailInAnotherWay()
    {
        byte[][] songs =
        [
            Mcp([60, 24, 11, 100, 0xFC, 0, 0, 0, 62, 9, 9, 9, 0xFB, 2, 0, 0], new byte[0x44], [1, 50, 70, 90]),
            Seq([0xB3, 0, 16, 0, 1, 2, 0, 0, 60, 24, 11, 100, 0, 0, 0, 0]),
            Mm2([60, 24, 12, 100, 0, 0, 0, 0, 0x8F, 0, 1, 2], [1, 0, 0, 80], [36, 24, 1, 2]),
            Mm3(0xF0, 0, 0, 0, 2, 0, 0x7E, 0x09, 0, 0, 0, 0, 0xF7, 0, 0, 0, 0, 0, 0x90, 0, 0, 0, 60, 100, 0x80, 0, 9, 0, 60, 0),
            Ssw("Ver5.20", [0, 0, 0xF0, 0, 0, 0, 0, 0, 0xE0, 1, 60, 0, 0, 100, 0xEF, 0]),
        ];
        var random = new Random(1);
        foreach (byte[] song in songs)
            for (int i = 0; i < 400; i++)
            {
                byte[] damaged = song[..(i % 2 == 0 ? song.Length : random.Next(song.Length))];
                for (int n = 0; n < 6 && damaged.Length > 0; n++)
                    damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
                try { if (Pc98Song.IsSong(damaged)) SmfReader.Read(damaged); }
                catch (InvalidDataException) { }
            }
    }

    // ---- making songs

    private static List<string> Messages(byte[] song) => Told(SmfReader.Read(song));

    /// <summary>What is sent, as "tick bytes", without tempo and the like.</summary>
    private static List<string> Told(MidiSequence sequence)
    {
        var told = new List<string>();
        foreach (MidiEvent e in sequence.Events)
        {
            byte[] bytes = e.Kind switch
            {
                MidiEventKind.SysEx => sequence.GetData(e).ToArray(),
                MidiEventKind.Channel when (e.Status & 0xE0) == 0xC0 => [e.Status, e.Data1],
                MidiEventKind.Channel => [e.Status, e.Data1, e.Data2],
                _ => [],
            };
            if (bytes.Length > 0) told.Add($"{e.Ticks} {BitConverter.ToString(bytes).Replace('-', ' ')}");
        }
        return told;
    }

    private static readonly byte[] McpEnd = [0xFE, 0xFE, 0xFE, 0xFE];

    private static byte[] Mcp(byte[] track, byte[]? patterns = null, byte[]? rhythm = null, byte[]? first = null)
    {
        var header = new byte[0x100];
        "M1TITLE   "u8.CopyTo(header);
        (header[0x20], header[0x21], header[0x22], header[0x23]) = (48, 120, 4, 4);
        for (int i = 0; i < 8; i++) header[0x40 + i] = 1;
        header[0x48] = 9;
        var song = new List<byte>(header);
        void Add(byte[] block) { song.AddRange(block); song.AddRange(McpEnd); }
        Add(patterns ?? []);
        Add(first ?? []);
        Add(track);
        for (int i = 2; i < 8; i++) Add([]);
        Add(rhythm ?? []);
        return [.. song];
    }

    private static byte[] Seq(byte[] track, byte[]? patterns = null, byte[]? list = null)
    {
        var header = new byte[0x2B9];
        "SEQTITLE"u8.CopyTo(header);
        (header[0x272], header[0x28F], header[0x291], header[0x292]) = (48, 120, 4, 4);
        for (int i = 0; i < 8; i++) header[0x68 + 29 * i] = 1;
        header[0x68 + 29 * 8] = 9;
        byte[] end = [0xFF, 0, 0, 0, 0, 0, 0, 0];
        byte[][] blocks = [patterns ?? [0xFF], [.. track, .. end], end, end, end, end, end, end, end, list ?? [0xFF, 0]];
        for (int i = 0; i < blocks.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x2A3 + 2 * i), (ushort)blocks[i].Length);
        return [.. header, .. blocks.SelectMany(b => b)];
    }

    private static byte[] Mm2(byte[] track, byte[]? list = null, byte[]? pattern = null)
    {
        var header = new byte[0xD40];
        "MicroMusicianVer2.00SNG TITLE"u8.CopyTo(header);
        (header[0x194], header[0x195], header[0x196]) = (4, 4, 120);
        for (int i = 0; i < 16; i++) header[0x1A9 + i] = (byte)i;
        header[0x1B9] = 9;
        byte[] end = [0xFF, 0xFC, 0, 0];
        var body = new List<byte>();
        for (int i = 0; i < 19; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x1FE + 2 * i), (ushort)(body.Count / 16));
            body.AddRange(i switch { 0 => [.. track, .. end], 16 => [.. list ?? [], .. end], 17 => [.. pattern ?? [], 0xFF, 0xF9, 0, 0], _ => end });
            while (body.Count % 16 != 0) body.Add(0);
        }
        return [.. header, .. body];
    }

    private static byte[] Mm3(params byte[] events)
    {
        var header = new byte[0x5EE];
        "genh"u8.CopyTo(header);
        "MicroMusician"u8.CopyTo(header.AsSpan(8));
        header[0x5ED] = 120;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(0x5E9), events.Length + 1);
        return [.. header, .. events];
    }

    private static byte[] Ssw(string version, byte[] track)
    {
        var header = new byte[0x837];
        Encoding.ASCII.GetBytes("SSW Song Dara " + version).CopyTo(header, 0);
        header[0x54] = 120;
        header[0x147] = 3;
        var song = new List<byte>(header);
        song.AddRange([0, 0, 0, 0]);
        for (int i = 0; i < 49; i++)
        {
            byte[] events = i == 1 ? track : [];
            song.AddRange([(byte)events.Length, (byte)(events.Length >> 8), 0, 0, .. events]);
        }
        byte[] message = [0xF0, 0x41, 0x10, 0x42, 0x12, 0xFE, 0x40, 0x00, 0x7F, 0x00, 0xFF, 0xF7];
        song.AddRange([1, 0, (byte)message.Length, 0, .. message]);
        return [.. song];
    }
}

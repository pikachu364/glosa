using System.Buffers.Binary;
using System.Text;
using Glosa.Core.Smf;
using Glosa.Core.Playback;
using Glosa.Core.Sng;

namespace Glosa.Tests;

public sealed class SngConverterTests
{

    [Fact]
    public void SmfReaderAndSongFilesRecognizeBalladeSng()
    {
        byte[] sng = CreateMinimalSong("3.00", 10);

        Assert.True(SongFiles.IsSong("concert.SNG"));
        MidiSequence sequence = SmfReader.Read(sng);
        // Tempo, sound-module setup, and ten parts.
        Assert.Equal(12, sequence.TrackCount);

        // Playlist summaries use the same SNG-to-SMF path as full playback.
        _ = SmfReader.ReadSummary(sng, openingMessages: 4);
    }


    [Fact]
    public void ConvertsVersionTwoInitialTempoUsingItsBaseTempo()
    {
        byte[] sng = CreateMinimalSong("2.00", 10);
        sng[0x79] = 60;

        int conductor = 0x46 + 4 * 11 + 94;
        // A 6/4 bar starts the song at tick 128.
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 77), 288);
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }
            .CopyTo(sng, conductor + 84);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 96), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 98), 64);

        var tempos = ReadTempos(SmfReader.Read(sng));
        Assert.Contains((Ticks: 128L, Microseconds: 1_000_000), tempos);
    }

    [Fact]
    public void ConvertsAllTempoChangesInTheObservedVersionTwoStartupPath()
    {
        byte[] sng = CreateMinimalSong("2.00", 10, conductorSize: 160, noteBytes: 32);
        WriteNotes(sng, 10, Rests, conductorSize: 160);
        sng[0x79] = 60;

        int conductor = 0x46 + 4 * 11 + 94;
        // A 6/4 bar starts the song at tick 128.
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 77), 288);
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }
            .CopyTo(sng, conductor + 84);

        ushort[] records =
        [
            0, 64,
            192, 64,
            96, 64,
            192, 64,
            12, 64,
            12, 63,
            12, 61,
            12, 59
        ];
        for (int i = 0; i < records.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(
                sng.AsSpan(conductor + 96 + i * 2), records[i]);

        var tempos = ReadTempos(SmfReader.Read(SngConverter.ToSmf(sng)));
        Assert.Contains((Ticks: 128L, Microseconds: 1_000_000), tempos);
        Assert.Contains((Ticks: 619L, Microseconds: 1_016_000), tempos);
        Assert.Contains((Ticks: 631L, Microseconds: 1_052_000), tempos);
        Assert.Contains((Ticks: 643L, Microseconds: 1_090_000), tempos);
    }

    [Theory]
    [InlineData("3.00", 10, 0x79, 92)]
    [InlineData("4.00", 16, 0x91, 116)]
    public void UsesVersionSpecificBaseTempoForLaterVersionCurves(
        string version, int parts, int baseTempoOffset, int initialTempoTick)
    {
        byte[] sng = CreateMinimalSong(version, parts, noteBytes: 32);
        WriteNotes(sng, parts, Rests);
        sng[baseTempoOffset] = 60;

        int conductor = 0x46 + 4 * (parts + 1) + 94;
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }
            .CopyTo(sng, conductor + 84);

        // baseTempo 60 * slider 89 / 64 = timerCount 83.
        // SNG2S's coarse tempo is floor(60000 / 83) ms.
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 96), 192);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 98), 89);
        // The next record changes the curve after the first bar.
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 100), 192);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 102), 36);

        MidiSequence sequence = SmfReader.Read(SngConverter.ToSmf(sng));
        var tempos = ReadTempos(sequence);

        Assert.Contains((Ticks: (long)initialTempoTick, Microseconds: 722_000), tempos);
        Assert.Contains((Ticks: 192L, Microseconds: 722_891), tempos);
        Assert.Contains((Ticks: 383L, Microseconds: 1_818_000), tempos);
    }

    [Theory]
    [InlineData("2.00", 10, 192, 0, 192)]
    [InlineData("2.00", 10, 72, 0, 144)]
    [InlineData("2.00", 10, 288, 0, 128)]
    [InlineData("3.00", 10, 96, 4, 96)]
    [InlineData("3.00", 10, 96, 3, 192)]
    [InlineData("4.00", 16, 96, 4, 192)]
    [InlineData("4.00", 16, 144, 4, 144)]
    [InlineData("4.00", 16, 144, 2, 288)]
    public void PartsStartAtTheFirstBarLineAfterSetup(
        string version, int parts, int barLength, byte partType, int expectedTick)
    {
        byte[] sng = CreateMinimalSong(version, parts, noteBytes: 16);
        int conductor = 0x46 + 4 * (parts + 1) + 94;
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 77), (ushort)barLength);
        for (int part = 1; part <= parts; part++)
            sng[PartStart(parts, part) + 94] = partType;
        WriteNotes(sng, parts, [60, 24, 24, 0, 100, 0, 0, 0]);

        Assert.Equal((expectedTick, 60, 100), ReadNotes(sng)[0]);
    }

    [Theory]
    [InlineData("overlap", 0x00, 0x00, "192:60:100 216:60:0 216:60:90 264:60:0")]
    [InlineData("tie", 0x40, 0xC0, "192:60:100 264:60:0")]
    public void SamePitchNotesReplaceTheRunningNoteUnlessTied(
        string _, byte firstFlags, byte secondFlags, string expected)
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 24);
        WriteNotes(sng, 10,
            [60, 48, 24, 0, 100, 0, 0, firstFlags,
             60, 48, 48, 0, 90, 0, 0, secondFlags]);

        Assert.Equal(expected, string.Join(' ',
            ReadNotes(sng).Select(n => $"{n.Tick}:{n.Key}:{n.Velocity}")));
    }

    [Theory]
    // A plain note on top of the start of a tie only repeats it, once.
    [InlineData(new byte[] { 60, 24, 0, 0, 80, 0, 0, 0x40, 60, 24, 0, 0, 80, 0, 0, 0, 60, 24, 9, 0, 80, 0, 0, 0 },
        "192:60:80 192:60:80 216:60:0")]
    // Unless it comes later, or the pitch is already sounding.
    [InlineData(new byte[] { 60, 24, 9, 0, 80, 0, 0, 0x40, 60, 24, 9, 0, 80, 0, 0, 0 },
        "192:60:80 201:60:80 225:60:0")]
    [InlineData(new byte[] { 60, 48, 0, 0, 80, 0, 0, 0, 60, 24, 0, 0, 80, 0, 0, 0x40, 60, 24, 9, 0, 80, 0, 0, 0 },
        "192:60:80 192:60:0 192:60:80 192:60:0 192:60:80 240:60:0")]
    // Silent notes are rests, tied or not.
    [InlineData(new byte[] { 60, 48, 9, 0, 0, 0, 0, 0x40, 60, 24, 9, 0, 80, 0, 0, 0 },
        "201:60:80 225:60:0")]
    public void TiesAndSilentNotesFollowTheOriginal(byte[] records, string expected)
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        WriteNotes(sng, 10, [.. records, 0, 0, 100, 0, 0, 0, 0, 0]);

        Assert.Equal(expected, NoteText(sng));
    }

    [Theory]
    // The first record is never shifted.
    [InlineData(new sbyte[] { 9, 3, 0 }, "192 205 212")]
    // An early note waits for the one before it.
    [InlineData(new sbyte[] { 0, 0, -30 }, "192 202 202")]
    // A late note holds back the next.
    [InlineData(new sbyte[] { 0, 30, 0 }, "192 232 232")]
    public void ShiftedNotesKeepTheirOrder(sbyte[] shifts, string expected)
    {
        byte[] records = shifts.SelectMany((shift, i) =>
            new byte[] { (byte)(60 + i), 1, 10, (byte)shift, 80, 0, 0, 0 }).ToArray();
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        WriteNotes(sng, 10, [.. records, 0, 0, 100, 0, 0, 0, 0, 0]);

        Assert.Equal(expected, string.Join(' ', ReadNotes(sng).Where(n => n.Velocity != 0).Select(n => n.Tick)));
    }

    [Fact]
    public void TheBarsDecideWhenTheSongEnds()
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        // One bar of 192 ticks, then the end of the list.
        int bars = 0x46 + 4 * 11 + 94 + 77;
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }.CopyTo(sng, bars + 12);
        WriteNotes(sng, 10,
            [60, 192, 96, 0, 80, 0, 0, 0,
             62, 200, 96, 0, 80, 0, 0, 0,
             64, 24, 96, 0, 80, 0, 0, 0]);

        // The first note finishes with the bar, the second never does, the third never starts.
        Assert.Equal("192:60:80 288:62:80 384:60:0", NoteText(sng));
    }

    [Fact]
    public void LaterTimeSignaturesStartWithTheirBars()
    {
        byte[] sng = CreateMinimalSong("3.00", 10);
        int bars = 0x46 + 4 * 11 + 94 + 77;
        // 4/4, 3/4 twice, 6/8, and the end of the list.
        sng = InsertConductorBytes(sng, bars,
            [192, 0, 4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
             144, 0, 3, 4, 0, 0, 0, 0, 0, 0, 0, 0,
             144, 0, 3, 4, 0, 0, 0, 0, 0, 0, 0, 0,
             144, 0, 6, 8, 0, 0, 0, 0, 0, 0, 0, 0,
             0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0]);

        MidiSequence sequence = SmfReader.Read(SngConverter.ToSmf(sng));

        Assert.Equal("0:04021808 384:03021808 672:06031808",
            string.Join(' ', sequence.Events
                .Where(e => e.Kind == MidiEventKind.Meta && (byte)e.MetaType == 0x58)
                .Select(e => $"{e.Ticks}:{Convert.ToHexString(sequence.GetData(e))}")));
    }

    [Fact]
    public void TheSongAndItsPartsKeepTheirNames()
    {
        byte[] sng = CreateMinimalSong("3.00", 10);
        Encoding.ASCII.GetBytes("My song\r\nrest").CopyTo(sng, 0x19);
        for (int part = 1; part <= 10; part++)
        {
            Encoding.ASCII.GetBytes($"Part {part}").CopyTo(sng, PartStart(10, part) + 81);
            sng[PartStart(10, part) + 94] = (byte)(part % 4);
        }

        byte[] smf = SngConverter.ToSmf(sng);

        Assert.Equal("My song", SmfReader.Read(smf).Title);
        string text = Encoding.Latin1.GetString(smf);
        string[] names =
        [
            "Part 10    (PCM)", "Part 9     (LA) ", "Part 8     (LA) ", "Part 7     (OT) ", "Part 6     (PCM)",
            "Part 5     (LA) ", "Part 4     (LA) ", "Part 3     (OT) ", "Part 2     (PCM)", "Part 1          "
        ];
        int[] found = names.Select(name => text.IndexOf(name, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, found);
        Assert.Equal(found.Order(), found);
    }

    [Theory]
    [InlineData("1.00", 0)]
    [InlineData("2.00", 1)]
    [InlineData("3.00", 2)]
    [InlineData("4.00", 2)]
    public void EveryPartButTheRhythmIsTransposed(string version, byte pcm)
    {
        (byte[] sng, int transpose, _) = CreateSongWithANotePerPart(version);
        int parts = version == "4.00" ? 16 : 10;
        if (version != "1.00") sng[PartStart(parts, 5) + 94] = pcm;
        BinaryPrimitives.WriteInt16LittleEndian(sng.AsSpan(transpose), -3);

        var events = SmfReader.Read(SngConverter.ToSmf(sng)).Events
            .Where(e => e.Kind == MidiEventKind.Channel && (e.Status & 0xF0) == 0x90).ToArray();

        Assert.Equal(parts, events.Count(e => e.Data2 != 0));
        Assert.All(events, e => Assert.Equal(e.Channel == 9 ? 60 : 57, e.Data1));
    }

    [Theory]
    [InlineData(126, 2, 126)]
    [InlineData(125, 2, 127)]
    [InlineData(1, -2, 1)]
    public void AKeyTransposedOutOfRangeStaysWhereItIs(byte key, short shift, int expected)
    {
        byte[] sng = CreateMinimalSong("3.00", 10);
        BinaryPrimitives.WriteInt16LittleEndian(sng.AsSpan(0x46 + 4 * 11 + 9), shift);
        WriteNotes(sng, 10, [key, 24, 24, 0, 100, 0, 0, 0]);

        Assert.All(ReadNotes(sng), note => Assert.Equal(expected, note.Key));
    }

    [Theory]
    [InlineData("1.00", 1, true)]
    [InlineData("2.00", 2, true)]
    [InlineData("3.00", 2, true)]
    [InlineData("4.00", 2, true)]
    [InlineData("4.00", 1, false)]
    public void APartTurnedOffStartsNoNotes(string version, byte value, bool off)
    {
        (byte[] sng, _, Func<int, int> flag) = CreateSongWithANotePerPart(version);
        int parts = version == "4.00" ? 16 : 10;
        sng[flag(3)] = value;

        int[] sounding = SmfReader.Read(SngConverter.ToSmf(sng)).Events
            .Where(e => e.Kind == MidiEventKind.Channel && (e.Status & 0xF0) == 0x90 && e.Data2 != 0)
            .Select(e => (int)e.Channel).Order().ToArray();

        Assert.Equal(Enumerable.Range(0, parts).Where(channel => !off || channel != 2), sounding);
    }

    [Theory]
    // Without a number of bars in the header, only the end mark counts.
    [InlineData(0, "192:60:80 288:62:80 384:60:0 384:64:80 408:64:0 488:62:0")]
    [InlineData(1, "192:60:80 288:62:80 384:60:0")]
    [InlineData(9, "192:60:80 288:62:80 384:60:0 384:64:80 408:64:0 488:62:0")]
    public void TheNumberOfBarsAlsoEndsTheSong(byte count, string expected)
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        sng[0x46 + 4 * 11 + 17] = count;
        sng = InsertConductorBytes(sng, 0x46 + 4 * 11 + 94 + 77 + 12,
            [192, 0, 4, 4, 0, 0, 0, 0, 0, 0, 0, 0,
             0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0]);
        WriteNotes(sng, 10,
            [60, 192, 96, 0, 80, 0, 0, 0,
             62, 200, 96, 0, 80, 0, 0, 0,
             64, 24, 96, 0, 80, 0, 0, 0], conductorSize: 144);

        Assert.Equal(expected, NoteText(sng));
    }

    [Fact]
    public void TheTempoCurveEndsAt255AndPassesOverRecordsWithoutAStep()
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        WriteNotes(sng, 10, Rests);
        sng[0x79] = 60;
        int conductor = 0x46 + 4 * 11 + 94;
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }.CopyTo(sng, conductor + 84);
        ushort[] records = [0, 32, 96, 64, 0, 100, 96, 128, 96, 255, 96, 32];
        for (int i = 0; i < records.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 96 + i * 2), records[i]);

        Assert.Equal([(0L, 500_000), (192L, 1_000_000), (287L, 500_000)],
            ReadTempos(SmfReader.Read(SngConverter.ToSmf(sng))));
    }

    // Also tells where the song keeps its transposition, and where each part is turned off.
    private static (byte[] Sng, int Transpose, Func<int, int> Off) CreateSongWithANotePerPart(string version)
    {
        byte[] note = [60, 24, 24, 0, 100, 0, 0, 0];
        if (version == "1.00")
        {
            byte[] first = CreateVersionOneSong();
            for (int part = 0; part < 10; part++) note.CopyTo(first, 0x74 + 100 + part * 153 + 145);
            return (first, 0x73 + 0x20, part => 0x74 + 100 + (part - 1) * 153 + 103);
        }

        int parts = version == "4.00" ? 16 : 10;
        byte[] sng = CreateMinimalSong(version, parts);
        for (int part = 1; part <= parts; part++)
        {
            int stream = PartStart(parts, part) + 158;
            note.CopyTo(sng, stream);
            sng[stream + 8] = 0xFC;
        }
        return (sng, 0x46 + 4 * (parts + 1) + 9, part => PartStart(parts, part) + 96);
    }

    // Makes room inside the conductor block.
    private static byte[] InsertConductorBytes(byte[] sng, int at, byte[] bytes)
    {
        byte[] result = [.. sng[..at], .. bytes, .. sng[at..]];
        result[0x46] += (byte)bytes.Length;
        return result;
    }

    private static string NoteText(byte[] sng)
        => string.Join(' ', ReadNotes(sng).Select(n => $"{n.Tick}:{n.Key}:{n.Velocity}"));

    [Fact]
    public void EmbeddedToneDataDelaysTheStart()
    {
        byte[] sng = CreateMinimalSong("2.00", 10);
        sng[0x79] = 60;
        sng[0x3B] = 23; // 108 + 23 * 4 = 200, past the first 192-tick bar line
        WriteNotes(sng, 10, [60, 24, 24, 0, 100, 0, 0, 0]);

        Assert.Equal((384, 60, 100), ReadNotes(sng)[0]);
        Assert.Contains((Ticks: 384L, Microseconds: 1_000_000),
            ReadTempos(SmfReader.Read(SngConverter.ToSmf(sng))));
    }

    [Fact]
    public void NothingIsEmittedAfterTheLongestPartEnds()
    {
        byte[] sng = CreateMinimalSong("3.00", 10);
        int conductor = 0x46 + 4 * 11 + 94;
        new byte[] { 0xFF, 0x7F, 0xFF, 0xFF, 0xFF, 0xFF }.CopyTo(sng, conductor + 84);
        ushort[] records = [24, 64, 240, 32, 0, 0];
        for (int i = 0; i < records.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(conductor + 96 + i * 2), records[i]);
        // One note that would sound past the end of its 12-tick part.
        WriteNotes(sng, 10, [60, 48, 12, 0, 100, 0, 0, 0]);

        Assert.Equal((192, 60, 100), Assert.Single(ReadNotes(sng)));
        Assert.Equal((0L, 500_000),
            Assert.Single(ReadTempos(SmfReader.Read(SngConverter.ToSmf(sng)))));
    }

    [Fact]
    public void ControllersFollowSetupAndRepeatedVolumesAndProgramsAreDropped()
    {
        byte[] sng = CreateMinimalSong("3.00", 10);
        sng[0x46 + 4 * 11 + 94 + 75] = 12;
        WriteControllers(sng,
            [0xB0, 0, 7, 96, 0xC0, 48, 5, 0,
             0xB0, 0, 7, 96, 0xC0, 0, 5, 0, 0xB0, 0, 10, 64, 0xB0, 48, 7, 100,
             0xB0, 1, 10, 64]);

        // The opening messages are always sent, right after the setup.
        Assert.Equal(
            "0:B0:101:0 0:B0:100:0 0:B0:6:12 92:B0:7:96 92:C0:5:0 " +
            "239:B0:10:64 239:B0:7:100 287:B0:10:64",
            ReadControllers(sng, channel: 0));
    }

    [Theory]
    [InlineData(0, 12, 95)]
    [InlineData(1, 8, 46)]
    public void VersionTwoResetsReassignedChannels(byte partType, int programTick, int program)
    {
        byte[] sng = CreateMinimalSong("2.00", 10);
        sng[PartStart(10, 4) + 94] = partType;

        Assert.Equal(
            $"0:B3:121:0 {programTick}:B3:121:0 {programTick}:C3:{program}:0 12:B3:10:64 " +
            "12:B3:1:0 12:B3:64:0 12:B3:11:127 12:B3:7:96 12:E3:0:64",
            ReadControllers(sng, channel: 3));
    }

    [Fact]
    public void SongTonesAreSentAndSelectedByExclusiveMessages()
    {
        byte[] sng = CreateMinimalSong("2.00", 10);
        // Program 5, the song's own tone 5 (a repeat) and 6, then program 5 again.
        byte[] records =
            [0xC0, 48, 5, 0xFF, 0xC0, 48, 5, 2, 0xC0, 48, 6, 2, 0xC0, 1, 5, 0xFF];
        WriteControllers(sng, records, part: 2);

        // Without tones of its own, the song can only change programs.
        Assert.Equal("108:C1:5:0 287:C1:6:0 335:C1:5:0", ReadControllers(sng, channel: 1));

        sng[0x3B] = 1;
        byte[] tone = Enumerable.Range(0, 246).Select(i => (byte)(i & 0x7F)).ToArray();
        sng = [.. sng, .. new byte[77], .. tone];

        Assert.Equal("112:C1:5:0 335:C1:5:0", ReadControllers(sng, channel: 1));
        var messages = ReadSysEx(sng);
        Assert.Equal("4110161208000000" + Convert.ToHexString(tone, 1, 13), messages[0].Hex[..42]);
        Assert.Equal([0, 14, 72, 2, 60], messages.Take(5).Select(m => (int)Convert.FromHexString(m.Hex)[6]));
        Assert.Contains((287L, "41101612030000020675F7"), messages);
    }

    [Theory]
    // The effects are at their lowest settings and the module volumes at theirs.
    [InlineData("1.00", 10, 4, "0:411016121000010000006FF7")]
    [InlineData("2.00", 10, 17, "4:4110161210000F035EF7")]
    [InlineData("3.00", 10, 26, "4:41104212401102101DF7")]
    [InlineData("4.00", 16, 33, "4:41104212401102101DF7")]
    public void SetsUpTheSoundModules(string version, int parts, int count, string first)
    {
        byte[] sng = version == "1.00" ? CreateVersionOneSong() : CreateMinimalSong(version, parts);
        if (parts == 10 && version == "3.00" || parts == 16) sng[PartStart(parts, 1) + 94] = 0;

        var messages = ReadSysEx(sng);

        Assert.Equal(count, messages.Length);
        Assert.Equal(first, $"{messages[0].Tick}:{messages[0].Hex}");
        foreach (var message in messages.Where(m => m.Hex.StartsWith("41", StringComparison.Ordinal)))
        {
            byte[] bytes = Convert.FromHexString(message.Hex);
            Assert.Equal(0, bytes[4..^1].Sum(b => b) & 0x7F);
        }
    }

    [Fact]
    public void MasterVolumeFollowsTheSongAndSkipsRepeats()
    {
        byte[] sng = CreateMinimalSong("4.00", 16, noteBytes: 32);
        WriteNotes(sng, 16, Rests);
        const int header = 0x8B, volumes = header + 0xAA;
        sng[header + 0x3A] = 16;
        // 100 at the start, repeated after a beat, 50 after another, and an invalid level.
        ushort[] records = [48, 100, 48, 100, 48, 50, 0, 101];
        for (int i = 0; i < records.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(volumes + 2 * i), records[i]);

        Assert.Equal(
            new[] { (116L, "7F7F04017F7FF7"), (287L, "7F7F04013F3FF7"), (335L, "7F7F04015F5FF7") },
            ReadSysEx(sng).Where(m => m.Hex.StartsWith("7F", StringComparison.Ordinal)));
    }

    [Fact]
    public void ThePlayedSongsOwnExclusiveMessagesAreKept()
    {
        byte[] sng = CreateMinimalSong("3.00", 10, noteBytes: 32);
        WriteNotes(sng, 10, Rests);
        const int header = 0x73, records = header + 0xAA;
        sng[header + 0x40] = 12;
        sng[header + 0x42] = 4;
        // A rest, a message at the payload's start, then the end.
        new byte[] { 48, 0, 0, 0, 0, 0xF0, 0, 0, 0, 0xFF, 0, 0, 0xF0, 0x7D, 1, 0xF7 }.CopyTo(sng, records);

        Assert.Contains((239L, "7D01F7"), ReadSysEx(sng));
    }

    private static byte[] CreateVersionOneSong()
    {
        byte[] data = new byte[0x74 + 100 + 10 * 153 + 65];
        Encoding.ASCII.GetBytes("BALLADE SONG").CopyTo(data, 0);
        Encoding.ASCII.GetBytes("1.00").CopyTo(data, 18);
        for (int i = 0; i <= 10; i++) data[0x46 + 4 * i] = (byte)(i == 0 ? 100 : 73);
        for (int part = 0; part < 10; part++)
        {
            int start = 0x74 + 100 + part * 153;
            data[start + 115] = 8;
            data[start + 119] = 65;
            data[start + 145] = 0xFC;
        }
        return data;
    }

    private static (long Tick, string Hex)[] ReadSysEx(byte[] sng)
    {
        MidiSequence sequence = SmfReader.Read(SngConverter.ToSmf(sng));
        // The reader puts back the F0 that files leave out.
        return sequence.Events.Where(e => e.Kind == MidiEventKind.SysEx)
            .Select(e => (e.Ticks, Convert.ToHexString(sequence.GetData(e))[2..])).ToArray();
    }

    // Replaces a part's note stream, which becomes empty, with controller records.
    private static void WriteControllers(byte[] sng, byte[] records, int part = 1)
    {
        int start = PartStart(10, part);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(start + 112), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(sng.AsSpan(start + 114), (ushort)records.Length);
        records.CopyTo(sng, start + 158);
    }

    private static string ReadControllers(byte[] sng, int channel)
        => string.Join(' ', SmfReader.Read(SngConverter.ToSmf(sng)).Events
            .Where(e => e.Kind == MidiEventKind.Channel && e.Channel == channel &&
                (e.Status & 0xF0) > 0x90)
            .Select(e => $"{e.Ticks}:{e.Status:X2}:{e.Data1}:{e.Data2}"));

    // Three 255-tick rests, so that the song outlasts its tempo changes.
    private static readonly byte[] Rests =
        [60, 0, 255, 0, 0, 0, 0, 0, 60, 0, 255, 0, 0, 0, 0, 0, 60, 0, 255, 0, 0, 0, 0, 0];

    private static int PartStart(int parts, int part, int conductorSize = 120)
        => 0x46 + 4 * (parts + 1) + 94 + conductorSize + (part - 1) * 191;

    // Writes records to part 1, leaving the terminator CreateMinimalSong expects after them.
    private static void WriteNotes(byte[] sng, int parts, byte[] records,
        int conductorSize = 120)
    {
        int stream = PartStart(parts, 1, conductorSize) + 158;
        records.CopyTo(sng, stream);
        sng[stream + records.Length] = 0xFC;
    }

    private static (long Tick, int Key, int Velocity)[] ReadNotes(byte[] sng)
        => SmfReader.Read(SngConverter.ToSmf(sng)).Events
            .Where(e => e.Kind == MidiEventKind.Channel && (e.Status & 0xF0) == 0x90)
            .Select(e => (e.Ticks, (int)e.Data1, (int)e.Data2))
            .ToArray();

    private static (long Ticks, int Microseconds)[] ReadTempos(MidiSequence sequence)
        => sequence.Events
            .Where(e => e.Kind == MidiEventKind.Meta && e.MetaType == MetaType.Tempo)
            .Select(e =>
            {
                ReadOnlySpan<byte> value = sequence.GetData(e);
                return (e.Ticks, (value[0] << 16) | (value[1] << 8) | value[2]);
            })
            .ToArray();

    private static byte[] CreateMinimalSong(string version, int parts, int conductorSize = 120,
        int noteBytes = 16)
    {
        const int table = 0x46;
        int tableEnd = table + 4 * (parts + 1);
        int firstBlock = tableEnd + 94;
        const int partEntrySize = 110;
        const int partBlockSize = partEntrySize + 81;
        byte[] data = new byte[firstBlock + conductorSize + parts * partBlockSize];

        Encoding.ASCII.GetBytes("BALLADE SONG").CopyTo(data, 0);
        Encoding.ASCII.GetBytes(version).CopyTo(data, 18);
        for (int i = 0; i <= parts; i++)
            BinaryPrimitives.WriteUInt32LittleEndian(
                data.AsSpan(table + 4 * i),
                (uint)(i == 0 ? conductorSize : partEntrySize));

        int conductor = firstBlock;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(conductor + 77), 192);
        data[conductor + 79] = 4;
        data[conductor + 80] = 4;

        for (int part = 1; part <= parts; part++)
        {
            int start = firstBlock + conductorSize + (part - 1) * partBlockSize;
            data[start + 94] = 4;
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(start + 112), (ushort)noteBytes);
            data[start + 158] = 0xFC;
        }

        return data;
    }
}

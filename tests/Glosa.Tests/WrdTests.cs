using System.Buffers.Binary;
using System.IO.Compression;
using Glosa.Core.Smf;
using Glosa.Core.Wrd;

namespace Glosa.Tests;

public class MagImageTests
{
    /// <summary>
    /// Packs a picture. <paramref name="flags"/> has a byte for eight dots of a line, already
    /// taken against the line above; <paramref name="words"/> are the dots given outright.
    /// </summary>
    internal static byte[] Pack(byte[] flags, byte[] words, byte mode = 0, ushort left = 0, ushort top = 0,
                                int width = 8)
    {
        int bytesA = (flags.Length + 7) / 8;
        var a = new byte[bytesA];
        var b = new List<byte>();
        for (int i = 0; i < flags.Length; i++)
        {
            if (flags[i] == 0) continue;
            a[i / 8] |= (byte)(0x80 >> (i % 8));
            b.Add(flags[i]);
        }

        var header = new byte[32 + 48];
        header[3] = mode;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), left);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(6), top);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(8), (ushort)(left + width - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(10), (ushort)(top + flags.Length * 8 / width - 1));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(12), (uint)header.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), (uint)(header.Length + a.Length));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), (uint)b.Count);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), (uint)(header.Length + a.Length + b.Count));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), (uint)words.Length);

        // Colour 1 is green F, red 8, blue 2: the order they are stored in.
        header[32 + 3] = 0xF0;
        header[32 + 4] = 0x80;
        header[32 + 5] = 0x20;
        return [.. "MAKI02  TESTcomment"u8, 0x1A, .. header, .. a, .. b, .. words];
    }

    [Fact]
    public void UnpacksDotsAndCopies()
    {
        // Line 1: two words outright. Line 2: a word from the line above, then one from the left.
        // Line 3 has the same flags as line 2, which is a change of nothing.
        MagImage image = MagImage.Read(Pack([0x00, 0x41, 0x00], [0x12, 0x34, 0x56, 0x78]));

        Assert.Equal((8, 3), (image.Width, image.Height));
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8], image.Pixels[..8]);
        Assert.Equal([1, 2, 3, 4, 1, 2, 3, 4], image.Pixels[8..16]);
        Assert.Equal(image.Pixels[8..16], image.Pixels[16..24]);
        Assert.Equal(0x8F2, image.Palette[1]);
    }

    [Fact]
    public void DoublesTheLinesOfA200LineScreen()
    {
        MagImage image = MagImage.Read(Pack([0x00], [0x12, 0x34, 0x56, 0x78], mode: 1, top: 10));

        Assert.Equal((2, 20), (image.Height, image.Top));
        Assert.Equal(image.Pixels[..8], image.Pixels[8..]);
    }

    [Fact]
    public void RefusesWhatItCannotRead()
    {
        byte[] whole = Pack([0x00, 0x41], [0x12, 0x34, 0x56, 0x78]);

        // Cut short anywhere it is refused, never read past.
        for (int length = 0; length < whole.Length; length++)
            Assert.Throws<InvalidDataException>(() => MagImage.Read(whole.AsSpan(0, length)));

        Assert.Throws<InvalidDataException>(() => MagImage.Read(Pack([0x00], [1, 2, 3, 4], mode: 0x80)));

        // A copy from above the first line.
        Assert.Throws<InvalidDataException>(() => MagImage.Read(Pack([0x44], [])));
    }
}

public class WrdScriptTests
{
    private static WrdLine One(string line) => Assert.Single(WrdScript.Parse(line));

    [Fact]
    public void TakesCommandsOffTheFrontOfTheWords()
    {
        WrdLine line = One("@wait(9,96);@color(31) @LOCATE(14;22);  la la ;");

        Assert.Equal(["WAIT", "COLOR", "LOCATE"], line.Commands.Select(c => c.Name));
        Assert.Equal(["14", "22"], line.Commands[2].Arguments);
        Assert.Equal("  la la ", line.Text);
        Assert.True(line.Continues);
    }

    [Fact]
    public void TellsAnEmptyRowFromALineOfNoWords()
    {
        Assert.Equal("", WrdScript.Parse("\r\nla\r\n")[0].Text);
        Assert.Null(One("@").Text);
        Assert.Null(One("@WAIT(2)  ").Text);
        Assert.Null(One(";").Text);
    }

    [Fact]
    public void StopsAtTheEndOfFileMark()
        => Assert.Equal(2, WrdScript.Parse("a\r\nb\r\n\x1Agarbage\r\nmore").Count);
}

public class WrdShowTests
{
    /// <summary>Four bars of 4/4 at 120: a quarter note is half a second, and a bar two.</summary>
    private static MidiSequence Song(params byte[] signature)
        => SmfReader.Read(Smf(signature));

    private static byte[] Smf(params byte[] signature)
        => new SmfBuilder(480).Track(t =>
        {
            if (signature.Length > 0) t.Meta(0, MetaType.TimeSignature, signature);
            t.Meta(480 * 16, MetaType.Text, " "u8).End(0);
        }).Build();

    private static WrdShow Show(string script, MidiSequence? song = null, MagImage? picture = null)
        => WrdShow.Build(script.ReplaceLineEndings("\r\n"), song ?? Song(), _ => picture);

    private static string Row(WrdShow show, int row)
        => new string([.. show.Screen.Cells.Slice((row - 1) * WrdScreen.Columns, WrdScreen.Columns)
                              .ToArray().Where(c => c.Character != '\0').Select(c => c.Character)]).TrimEnd();

    /// <summary>When a row first reads as it should, to the millisecond.</summary>
    private static int When(WrdShow show, int row, string words)
    {
        for (int ms = 0; ms <= 8000; ms++)
        {
            show.MoveTo(ms * 1000L);
            if (Row(show, row) == words) return ms;
        }
        return -1;
    }

    [Fact]
    public void ShowsALineToABar()
    {
        WrdShow show = Show("one\ntwo\nthree\n");

        Assert.Equal(0, When(show, 1, "one"));
        Assert.Equal(2000, When(show, 2, "two"));
        Assert.Equal(4000, When(show, 3, "three"));
    }

    [Fact]
    public void AWmodeBeatIsCountedInMidiClocks()
    {
        // 23 is a quarter note.
        WrdShow show = Show("@WMODE(23);\none\ntwo\n@\nthree\n");

        Assert.Equal(500, When(show, 2, "two"));
        Assert.Equal(1500, When(show, 3, "three"));
    }

    [Fact]
    public void ALineThatSetsTheBeatTakesTheOldOne()
        => Assert.Equal(500, When(Show("@WMODE(23);\n@WMODE(95)\none\n"), 1, "one"));

    [Fact]
    public void ALineThatOnlyWaitsTakesNoBeat()
    {
        WrdShow show = Show("@WMODE(23);\n@WAIT(2,96)\none\n@WAIT(1)\ntwo\n@REST(1);\nthree");

        Assert.Equal(3000, When(show, 1, "one"));
        // Bar 1 is past, so there is nothing to wait for.
        Assert.Equal(3500, When(show, 2, "two"));
        Assert.Equal(6000, When(show, 3, "three"));
    }

    [Fact]
    public void BarsFollowTheTimeSignature()
        => Assert.Equal(1500, When(Show("@WAIT(2);\none", Song(3, 2, 24, 8)), 1, "one"));

    [Fact]
    public void OffsetIsAddedToTheBarsWaitedFor()
        => Assert.Equal(4000, When(Show("@OFFSET(1);\n@WAIT(2);\none"), 1, "one"));

    [Fact]
    public void EndWaitsForTheSongToEnd()
        => Assert.Equal(8000, When(Show("@END();\nbye"), 1, "bye"));

    [Fact]
    public void SpellsWordsOutACharacterToABeat()
    {
        WrdShow show = Show("@WMODE(23,1);\na_|bc|\\_\nd");

        Assert.Equal(0, When(show, 1, "a"));
        Assert.Equal(1000, When(show, 1, "abc"));
        Assert.Equal(1500, When(show, 1, "abc_"));
        Assert.Equal(2000, When(show, 2, "d"));
    }

    [Fact]
    public void GoingBackShowsWhatPlayingThereWould()
    {
        WrdShow show = Show("one\n@ESC(2J);\ntwo\n");
        show.MoveTo(3_000_000);
        Assert.Equal("two", Row(show, 1));

        show.MoveTo(1_000_000);
        Assert.Equal("one", Row(show, 1));
    }

    [Fact]
    public void PassesOverWhatItDoesNotKnow()
        => Assert.Equal(0, When(Show("@COLIR(31);\n@EXEC(FORMAT.COM);\n@MAG(NONE.MAG);\n@PAL(zz);\none"), 1, "one"));

    [Fact]
    public void ColoursAreTheMachines()
    {
        WrdShow show = Show("@COLOR(31);\na;\n@COLOR(18);\nb;\n@COLOR(42);\nc;\n@COLOR(0);\nd;\n\x1B[33;4me");
        ReadOnlySpan<WrdCell> cells = show.Screen.Cells;

        Assert.Equal(new WrdCell('a', 2), cells[0]);
        Assert.Equal(new WrdCell('b', 1), cells[1]);
        Assert.Equal(new WrdCell('c', 4, Reverse: true), cells[2]);
        Assert.Equal(new WrdCell('d', 7), cells[3]);
        Assert.Equal(new WrdCell('e', 6, Underline: true), cells[4]);
    }

    [Fact]
    public void AWideCharacterGoesWhole()
    {
        WrdShow show = Show("\u3042\u3044;\n@LOCATE(1;2);\nx");

        Assert.Equal(" x\u3044", Row(show, 1));
        Assert.Equal('\0', show.Screen.Cells[3].Character);
    }

    [Fact]
    public void AFullRowGoesOnAndTheFootScrolls()
    {
        WrdShow show = Show($"{new string('a', 81)};\n@LOCATE(25;1);\nlast\n;");

        Assert.Equal("a", Row(show, 1));
        Assert.Equal("last", Row(show, 24));
    }

    [Fact]
    public void ClearsAndScrollsAnArea()
    {
        WrdShow show = Show("abcd;\n@LOCATE(2;1);\nefgh;\n@SCROLL(2,1,3,2,0);\n@TCLS(4,1,99,99);");

        Assert.Equal("afg", Row(show, 1));
        Assert.Equal("e", Row(show, 2));
    }

    [Fact]
    public void DrawsAPictureOnTheHiddenPage()
    {
        MagImage picture = MagImage.Read(MagImageTests.Pack([0x00], [0x12, 0x34, 0x56, 0x78]));
        WrdShow show = Show("@GSCREEN(1,0);\n@MAG(A.MAG,16,2,,1);\n@WAIT(2);\n@GSCREEN(,1);\n@WAIT(3);\n@PAL(#17,000,F00);\n@FADE(0,17,0);",
                            picture: picture);
        const int at = 2 * WrdScreen.Width + 16;
        Assert.Equal(0, show.Screen.Pixels[at]);

        show.MoveTo(2_000_000);
        Assert.Equal([1, 2, 3], show.Screen.Pixels.Slice(at, 3).ToArray());
        // Dots only: the colours were not taken from it.
        Assert.Equal(0x007, show.Screen.Palette[1]);

        show.MoveTo(4_000_000);
        Assert.Equal(0xF00, show.Screen.Palette[1]);
    }

    [Fact]
    public void FadesFromOnePaletteToAnother()
    {
        // 16 changes, 12 steps apart: 192 steps, which is a bar.
        WrdShow show = Show("@PAL(#1,000);\n@PAL(#2,FFF);\n@FADE(1,2,12);\none");

        Assert.Equal(0x000, show.Screen.Palette[0]);
        show.MoveTo(1_000_000);
        Assert.Equal(0x888, show.Screen.Palette[0]);
        show.MoveTo(2_000_000);
        Assert.Equal(0xFFF, show.Screen.Palette[0]);
        Assert.Equal("one", Row(show, 1));
    }

    [Theory]
    [InlineData(-5, 3, 700, 6)]
    [InlineData(700, 3, -5, 6)]
    [InlineData(10, -9, 20, 900)]
    [InlineData(10, 5, 10, 5)]
    [InlineData(700, 0, 900, 9)]
    [InlineData(-9, -9, -1, 9)]
    public void AFilledBoxIsKeptToTheScreen(int x1, int y1, int x2, int y2)
    {
        var screen = new WrdScreen();
        screen.DrawLine(x1, y1, x2, y2, colour: 1, shape: 2, fill: 3);

        for (int y = 0; y < WrdScreen.Height; y++)
            for (int x = 0; x < WrdScreen.Width; x++)
            {
                bool inside = x >= Math.Min(x1, x2) && x <= Math.Max(x1, x2) && y >= y1 && y <= y2;
                bool edge = x == x1 || x == x2 || y == y1 || y == y2;
                Assert.Equal(!inside ? 0 : edge ? 1 : 3, screen.Pixels[y * WrdScreen.Width + x]);
            }
    }

    [Fact]
    public void WhatThereIsNoTimeToDrawIsDrawnLater()
    {
        WrdShow show = Show("@WAIT(2);\n@GLINE(0,0,0,0,1);\n@GLINE(1,0,1,0,2);\n@GLINE(2,0,2,0,3);");

        show.MoveTo(long.MaxValue, TimeSpan.Zero);
        Assert.Equal([1, 0, 0], show.Screen.Pixels[..3].ToArray());
        show.CatchUp(TimeSpan.Zero);
        Assert.Equal([1, 2, 0], show.Screen.Pixels[..3].ToArray());
        show.CatchUp(TimeSpan.Zero);
        Assert.Equal([1, 2, 3], show.Screen.Pixels[..3].ToArray());
    }

    [Fact]
    public void AFileThatCountsAbsurdlyFarIsHarmless()
    {
        WrdShow show = Show("@WAIT(2147483647,2147483647);\n@REST(2147483647);\n@OFFSET(-2147483648);\n"
                            + "@GLINE(-2147483648,0,2147483647,9,1,2,3);\n@SCROLL(-9,-9,2147483647,99,0);\n"
                            + "@TCLS(-2147483648,0,0,0);\n@LOCATE(-2147483648;99999);\n@GSCREEN(-1,7);\n@FADE(-5,99,99999);\n@MAG(,-5,9999,-1);\nx",
                            picture: MagImage.Read(MagImageTests.Pack([0x00], [0x12, 0x34, 0x56, 0x78])));
        show.MoveTo(long.MaxValue);
        show.MoveTo(0);
    }

    /// <summary>
    /// Every command that takes numbers, with each number in turn as far out as one goes.
    /// </summary>
    [Theory]
    [InlineData("WMODE", "5,0")]
    [InlineData("WAIT", "1,0")]
    [InlineData("REST", "1,0")]
    [InlineData("OFFSET", "1")]
    [InlineData("LOCATE", "1,1")]
    [InlineData("COLOR", "31,4")]
    [InlineData("ESC", "2J")]
    [InlineData("TON", "1")]
    [InlineData("TCLS", "1,1,80,25,0,32")]
    [InlineData("SCROLL", "1,1,80,25,0,0,32")]
    [InlineData("SCROLL", "1,1,80,25,1,0,32")]
    [InlineData("SCROLL", "1,1,80,25,2,0,32")]
    [InlineData("SCROLL", "1,1,80,25,3,0,32")]
    [InlineData("GON", "1")]
    [InlineData("GCLS", "0")]
    [InlineData("GSCREEN", "0,0")]
    [InlineData("GLINE", "0,0,9,9,1,0,0")]
    [InlineData("GLINE", "0,0,9,9,1,2,3")]
    [InlineData("MAG", "A.MAG,0,0,1,0")]
    [InlineData("PALREV", "0")]
    [InlineData("FADE", "1,2,4")]
    public void ANumberAsFarOutAsOneGoesIsHarmless(string command, string arguments)
    {
        MagImage picture = MagImage.Read(MagImageTests.Pack(new byte[2], [1, 2, 3, 4, 5, 6, 7, 8], width: 16));
        string[] usual = arguments.Split(',');
        for (int i = 0; i < usual.Length; i++)
        {
            foreach (string far in (string[])["-2147483648", "-2147483647", "-1", "0", "2147483640", "2147483647"])
            {
                string[] given = [.. usual];
                given[i] = far;
                string line = $"@{command}({string.Join(',', given)});\n";
                WrdShow show = Show($"{line}a\u3042;\n{line}@ESC({far}A);\n@ESC({far}C);\n@ESC({far};{far}H);\nx", picture: picture);
                show.MoveTo(long.MaxValue);
                show.MoveTo(0);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindsItsFilesWhateverTheirCase(bool archived)
    {
        string folder = Directory.CreateTempSubdirectory("glosa-wrd-").FullName;
        try
        {
            string songs = Directory.CreateDirectory(Path.Combine(folder, "songs")).FullName;
            byte[] picture = MagImageTests.Pack([0x00], [0x12, 0x34, 0x56, 0x78]);
            File.WriteAllBytes(Path.Combine(songs, "song.mid"), Smf());
            File.WriteAllBytes(Path.Combine(songs, "back.mag"), picture);
            File.WriteAllText(Path.Combine(songs, "SONG.WRD"),
                              "@MAG(C:\\ART\\BACK.MAG);\n@MAG(..\\GONE.MAG);\nla");
            string song = Path.Combine(songs, "song.mid");
            if (archived)
            {
                string zip = Path.Combine(folder, "all.zip");
                ZipFile.CreateFromDirectory(songs, zip);
                song = Path.Combine(zip, "song.mid");
            }

            var problems = new List<string>();
            WrdShow? show = WrdShow.Load(song, SmfReader.Read(song), problems.Add);

            Assert.NotNull(show);
            Assert.Equal("la", Row(show, 1));
            Assert.Equal(1, show.Screen.Pixels[0]);
            Assert.StartsWith("GONE.MAG", Assert.Single(problems));

            File.Move(Path.Combine(songs, "song.mid"), Path.Combine(songs, "other.mid"));
            if (!archived) Assert.Null(WrdShow.Load(Path.Combine(songs, "other.mid"), Song()));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

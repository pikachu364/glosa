using System.Text;
using Glosa.App.Controls;
using Glosa.Core.Smf;
using Glosa.Core.Text;

namespace Glosa.Tests;

public class SongLyricsTests
{
    static SongLyricsTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static readonly Encoding ShiftJis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;

    /// <summary>Events half a second apart, the first at 0.</summary>
    private static Action<TrackBuilder> Track(Encoding encoding, byte type, params string[] words) => t =>
    {
        for (int i = 0; i < words.Length; i++) t.Meta(i == 0 ? 0 : 480, type, encoding.GetBytes(words[i]));
        t.End(0);
    };

    private static SongLyrics? Read(params Action<TrackBuilder>[] tracks)
    {
        var song = new SmfBuilder(480);
        foreach (Action<TrackBuilder> track in tracks) song.Track(track);
        return SongLyrics.Read(SmfReader.Read(song.Build()));
    }

    private static SongLyrics Sung(params string[] words) => Read(Track(ShiftJis, MetaType.Lyric, words))!;

    private static string[] Lines(SongLyrics lyrics) =>
        [.. lyrics.Lines.Select(line => string.Concat(
            line.Select(p => p.Ruby.Length > 0 ? $"{p.Text}({p.Ruby})" : p.Text)))];

    [Fact]
    public void LinesEndAtACarriageReturnAndReadingsGoOverTheirWords()
        => Assert.Equal(["春(はる)の風(かぜ)", "朝(あさ)"],
                        Lines(Sung("春[はる]", "の", "風[かぜ]", "\r", "朝[あさ]", "\n")));

    [Fact]
    public void AReadingIsForTheKanjiAndNotTheKanaBeforeThem()
        => Assert.Equal(["お花(はな)と", "空(そら)"], Lines(Sung("お花[はな]と\r", "空", "[そら]")));

    [Fact]
    public void WhatIsInBracesIsNotSung()
        => Assert.Equal(["あさ"], Lines(Sung("{@JP}", "{#TITLE=うた}", "{#}", "あ", "さ")));

    [Fact]
    public void ABackslashMakesTheNextCharacterAnOrdinaryOne()
        => Assert.Equal(["[a]", "b"], Lines(Sung(@"\[a\]", @"\r", "b")));

    [Fact]
    public void ASlashOrABackslashInFrontBeginsALine()
        => Assert.Equal(["One two", "three", "four"], Lines(Sung(@"\One ", "two", "/three", @"\four")));

    [Fact]
    public void WithoutLineEndsALongRestOrALongLineEndsOne()
    {
        Assert.Equal(["あい", "う"], Lines(Read(t => t
            .Meta(0, MetaType.Lyric, ShiftJis.GetBytes("あ")).Meta(480, MetaType.Lyric, ShiftJis.GetBytes("い"))
            .Meta(1920, MetaType.Lyric, ShiftJis.GetBytes("う")).End(0))!));

        string[] lines = Lines(Sung([.. Enumerable.Repeat("あ", 40)]));
        Assert.Equal([18, 18, 4], lines.Select(l => l.Length));

        // Not in the middle of a western word.
        lines = Lines(Sung([.. Enumerable.Repeat(new[] { "sing", "ing " }, 10).SelectMany(w => w)]));
        Assert.All(lines, line => Assert.EndsWith("ing ", line));
        Assert.True(lines.Length > 1);
    }

    [Fact]
    public void Utf8IsReadAsUtf8()
        => Assert.Equal(["朝(あさ)の道"], Lines(Read(Track(Encoding.UTF8, MetaType.Lyric, "朝[あさ]", "の", "道"))!));

    [Fact]
    public void OnlyTheTrackWithTheMostWordsIsTaken()
        => Assert.Equal(["あいう"], Lines(Read(Track(ShiftJis, MetaType.Lyric, "ら", "ら"),
                                            Track(ShiftJis, MetaType.Lyric, "あ", "い", "う"),
                                            Track(ShiftJis, MetaType.Lyric, "あ", "い", "う"))!));

    [Fact]
    public void ASongWithTextButNoLyricsHasNone()
    {
        Assert.Null(Read(Track(ShiftJis, MetaType.Text, "リバーブの設定", "あ")));
        Assert.Null(Read(Track(ShiftJis, MetaType.Lyric, "{@JP}", "\r", " ")));
    }

    [Theory]
    [InlineData("[")]
    [InlineData("]")]
    [InlineData("[]")]
    [InlineData("{")]
    [InlineData("\\")]
    [InlineData("あ[")]
    [InlineData("[あ]")]
    [InlineData("")]
    public void AHalfWrittenEventDoesNoHarm(string words) => Read(Track(ShiftJis, MetaType.Lyric, words, words));

    [Fact]
    public void WhatHasBeenSungFollowsTheClockBothWays()
    {
        SongLyrics lyrics = Sung("あ", "い", "\r", "う");   // 0, 0.5 and 1.5 seconds
        Assert.Equal(1, lyrics.SungAt(0));
        Assert.Equal(2, lyrics.SungAt(1_400_000));
        Assert.Equal(3, lyrics.SungAt(1_500_000));
        Assert.Equal(1, lyrics.SungAt(499_999));
        Assert.Equal(0, lyrics.SungAt(-1));
    }

    [Fact]
    public void ALineStaysUntilTheNextOneBegins()
    {
        SongLyrics lyrics = Sung("あ", "い", "\r", "う");
        Assert.Equal((0, 0), LyricsPanel.PlaceOf(lyrics, 0));
        Assert.Equal((0, 2), LyricsPanel.PlaceOf(lyrics, 2));
        Assert.Equal((1, 1), LyricsPanel.PlaceOf(lyrics, 3));
    }
}

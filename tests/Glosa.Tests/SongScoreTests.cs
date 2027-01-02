using Glosa.App.Controls;
using Glosa.Core.Notation;
using Glosa.Core.Smf;
using Glosa.Core.Wrd;

namespace Glosa.Tests;

public class SongScoreTests
{
    private const int Q = 480;

    /// <summary>A song of notes given as when they start and end, in ticks of 480 to a quarter.</summary>
    private static SongScore? Read(IEnumerable<(int Channel, int Pitch, int From, int To)> notes, int bars = 2,
                                   params (byte Type, byte[] Data)[] said)
    {
        var events = notes.SelectMany(n => new[]
        {
            (At: n.From, On: true, n.Channel, n.Pitch), (At: n.To, On: false, n.Channel, n.Pitch),
        }).OrderBy(e => e.At).ThenBy(e => e.On);
        MidiSequence song = SmfReader.Read(new SmfBuilder(Q).Track(t =>
        {
            foreach ((byte type, byte[] data) in said) t.Meta(0, type, data);
            int now = 0;
            foreach (var e in events)
            {
                t.Short(e.At - now, (byte)((e.On ? 0x90 : 0x80) | e.Channel), (byte)e.Pitch, 100);
                now = e.At;
            }
            t.End(bars * 4 * Q - now);
        }).Build());
        return SongScore.Read(song, new BarMap(song));
    }

    private static string Write(IEnumerable<ScoreItem> items) => string.Join(" ", items.Select(i =>
        $"{i.At}+{i.Length}{(i.IsRest ? "r" : ":" + string.Join(",", i.Notes.Select(n => n.Pitch)))}"));

    private static string Bar(SongScore? score, int bar, int staff = 0) => Write(score!.Parts[0].Staves[staff].Bars[bar - 1]);

    [Fact]
    public void NotesPlayedALittleOffAreWrittenOnTheBeat()
    {
        // Early or late by up to a thirty-second, and let go before the next, as people play.
        SongScore? score = Read([(0, 72, 20, 400), (0, 74, 455, 690), (0, 76, 735, 920), (0, 77, 990, 1900)]);

        Assert.Equal("0+48:72 48+24:74 72+24:76 96+96:77", Bar(score, 1));
        Assert.Empty(score!.Parts[0].Staves[0].Bars[1]);
    }

    [Fact]
    public void ANoteHeldOverTheBarLineIsTiedAndRestsFillTheBar()
    {
        SongScore? score = Read([(0, 72, 3 * Q, 5 * Q)]);

        Assert.Equal("0+144r 144+48:72", Bar(score, 1));
        Assert.Equal("0+48:72 48+144r", Bar(score, 2));
        ScoreNote note = score!.Parts[0].Staves[0].Bars[1][0].Notes[0];
        Assert.Same(score.Parts[0].Staves[0].Bars[0][1].Notes[0], note);
        Assert.Equal((1_500_000, 2_500_000), (note.FromUs, note.ToUs));
    }

    [Fact]
    public void TripletsAndSixteenthsAreToldApart()
    {
        SongScore? score = Read([
            (0, 72, 0, 160), (0, 74, 160, 320), (0, 76, 320, 480),
            (0, 72, 480, 600), (0, 74, 600, 720), (0, 76, 720, 840), (0, 77, 840, 960),
            (0, 79, 960, 1920)]);

        Assert.Equal("0+16:72 16+16:74 32+16:76 48+12:72 60+12:74 72+12:76 84+12:77 96+96:79", Bar(score, 1));
        Assert.True(score!.Parts[0].Staves[0].Bars[0][0].Value.Triplet);
        Assert.Equal(new NoteValue(2), score.Parts[0].Staves[0].Bars[0][3].Value);
    }

    [Fact]
    public void ALengthIsBrokenWhereABeatWouldBeHidden()
    {
        SongScore? score = Read([(0, 72, 0, 240), (0, 74, 240, 960), (0, 76, 960, 1680), (0, 77, 1680, 1920)]);

        Assert.Equal("0+24:72 24+24:74 48+48:74 96+72:76 168+24:77", Bar(score, 1));
    }

    [Fact]
    public void InSixEightTheBeatIsThreeEighths()
    {
        SongScore? score = Read([(0, 72, 0, 720), (0, 74, 720, 960), (0, 76, 960, 1440)], 3, (MetaType.TimeSignature, [6, 3, 24, 8]));

        Assert.Equal("0+72:72 72+24:74 96+48:76", Bar(score, 1));
        Assert.Equal((72, 48), (SongScore.BeatOf(144, 6), SongScore.BeatOf(144, 3)));
    }

    [Fact]
    public void WhateverASongHoldsEveryBarWithNotesIsFull()
    {
        var random = new Random(7);
        var notes = Enumerable.Range(0, 800).Select(_ =>
        {
            int from = random.Next(0, 30 * 7 * Q / 2);
            return (random.Next(0, 3), random.Next(20, 110), from, from + random.Next(1, 3000));
        });
        SongScore score = Read(notes, 40, (MetaType.TimeSignature, [7, 3, 24, 8]))!;

        foreach (ScoreStaff staff in score.Parts.SelectMany(p => p.Staves))
        {
            foreach (IReadOnlyList<ScoreItem> bar in staff.Bars.Where(b => b.Count > 0))
            {
                int at = 0;
                foreach (ScoreItem item in bar)
                {
                    Assert.Equal(at, item.At);
                    Assert.True(item.Length > 0);
                    at += item.Length;
                }
                Assert.Equal(168, at);
            }
        }
    }

    [Fact]
    public void EachPartGetsTheClefItsNotesAreNearestTo()
    {
        ScorePart[] parts = [.. Read([
            (0, 72, 0, Q), (0, 76, Q, 2 * Q),
            (1, 30, 0, Q), (1, 35, Q, 2 * Q),
            (2, 52, 0, Q), (2, 64, 0, Q),
            (3, 36, 0, Q), (3, 43, 0, Q), (3, 72, 0, Q), (3, 79, 0, Q),
            (9, 36, 0, Q)])!.Parts];

        // Nothing for the drums.
        Assert.Equal([0, 1, 2, 3], parts.Select(p => p.Channel));
        Assert.Equal([ScoreClef.Treble], parts[0].Staves.Select(s => s.Clef));
        Assert.Equal([ScoreClef.BassLow], parts[1].Staves.Select(s => s.Clef));
        Assert.Equal([ScoreClef.TrebleLow], parts[2].Staves.Select(s => s.Clef));
        Assert.Equal([ScoreClef.Treble, ScoreClef.Bass], parts[3].Staves.Select(s => s.Clef));
        Assert.Equal("0+48:36,43 48+144r", Write(parts[3].Staves[1].Bars[0]));
    }

    [Theory]
    [InlineData(0, 60, 35, 0)]
    [InlineData(0, 66, 38, 1)]      // F sharp, and B flat, in C
    [InlineData(0, 70, 41, -1)]
    [InlineData(-4, 68, 40, -1)]    // A flat and, off the key, E natural in A flat
    [InlineData(-4, 64, 37, 0)]
    [InlineData(4, 68, 39, 1)]      // the same key in E is G sharp
    [InlineData(-6, 71, 42, -1)]    // C flat goes up into the next octave
    public void NotesAreWrittenAsTheKeyHasThem(int fifths, int note, int place, int alter)
        => Assert.Equal(new WrittenPitch(place, alter), new KeySpelling(fifths).Write(note));

    [Fact]
    public void EveryNoteIsWrittenAsTheSameSoundInEveryKey()
    {
        int[] naturals = [0, 2, 4, 5, 7, 9, 11];
        for (int fifths = -7; fifths <= 7; fifths++)
        {
            for (int note = 0; note < 128; note++)
            {
                WrittenPitch at = new KeySpelling(fifths).Write(note);
                int letter = (at.Place % 7 + 7) % 7;
                Assert.Equal(note, (at.Place - letter) / 7 * 12 + naturals[letter] + at.Alter);
            }
        }
    }

    [Fact]
    public void TheKeyIsTheSongsOwnOrElseTheOneItsNotesAreIn()
    {
        int[] aFlat = [68, 70, 72, 73, 75, 77, 79];
        var scale = aFlat.Select((pitch, i) => (0, pitch, i * Q, (i + 1) * Q)).ToArray();

        Assert.Equal(-4, Read(scale)!.Key.Fifths);
        // None is what is written when nobody said.
        Assert.Equal(-4, Read(scale, 2, (MetaType.KeySignature, [0, 0]))!.Key.Fifths);
        Assert.Equal(2, Read(scale, 2, (MetaType.KeySignature, [2, 0]))!.Key.Fifths);
    }

    [Fact]
    public void ThereIsNoneWithoutBarsOrNotes()
    {
        Assert.Null(Read([(9, 36, 0, Q)]));

        MidiSequence timed = SmfReader.Read(new SmfBuilder(0xE728).Track(t => t
            .Short(0, 0x90, 60, 100).Short(100, 0x80, 60, 0).End(1000)).Build());
        Assert.Null(SongScore.Read(timed, new BarMap(timed)));
    }

    [Fact]
    public void AnAccidentalIsSaidOnceInABar()
    {
        SongScore score = Read([(0, 73, 0, Q), (0, 73, Q, 2 * Q), (0, 72, 2 * Q, 3 * Q), (0, 72, 3 * Q, 4 * Q),
                                (0, 73, 4 * Q, 5 * Q), .. new[] { 60, 62, 64, 65, 67, 69, 71 }.Select((p, i) => (0, p, (5 + i) * Q, (6 + i) * Q))], 4)!;
        Assert.Equal(0, score.Key.Fifths);
        var layout = new ScoreLayout(score, score.Parts);

        int?[] Said(int bar) => [.. layout.Bar(bar).Cells[0].Signs.Select(s => s.Heads[0].Accidental)];
        Assert.Equal([1, null, 0, null], Said(1));
        Assert.Equal(1, Said(2)[0]);
    }

    [Fact]
    public void ABarIsOnTheSamePageHoweverItIsComeTo()
    {
        SongScore score = Read(Enumerable.Range(0, 320).Select(i => (0, 60 + i % 12, i * Q / 2, (i + 1) * Q / 2)), 40)!;
        var through = new ScoreLayout(score, score.Parts);
        var jumped = new ScoreLayout(score, score.Parts);

        (int First, int Next)[] pages = [.. Enumerable.Range(1, 40).Select(bar => through.PageOf(bar, 100))];
        Assert.Equal(pages[29], jumped.PageOf(30, 100));
        Assert.Equal(pages[4], jumped.PageOf(5, 100));
        Assert.All(pages.Index(), p => Assert.InRange(p.Index + 1, p.Item.First, p.Item.Next - 1));
        Assert.Equal(41, pages[^1].Next);
        // However narrow, a page has a bar.
        Assert.Equal((7, 8), jumped.PageOf(7, 5));
    }
}

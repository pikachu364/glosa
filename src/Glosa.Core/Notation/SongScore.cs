using Glosa.Core.Smf;
using Glosa.Core.Wrd;

namespace Glosa.Core.Notation;

/// <summary>One note of a song, where it is written and when it is heard.</summary>
public sealed class ScoreNote
{
    public required int Pitch { get; init; }

    /// <summary>When it sounds, for showing it as it does.</summary>
    public required long FromUs { get; init; }

    /// <inheritdoc cref="FromUs"/>
    public required long ToUs { get; init; }

    /// <summary>Where it is written from and to, in steps from the start of the song.</summary>
    public long From { get; internal set; }

    /// <inheritdoc cref="From"/>
    public long To { get; internal set; }
}

/// <summary>One sign in a bar: a note, a chord, or a rest when it has no notes.</summary>
/// <param name="At">How far into the bar, in steps.</param>
/// <param name="Notes">From the lowest up. One that began before this is tied to it.</param>
public sealed record ScoreItem(int At, int Length, NoteValue Value, IReadOnlyList<ScoreNote> Notes)
{
    public bool IsRest => Notes.Count == 0;
}

/// <summary>The clefs there are, each by the place (<see cref="WrittenPitch.Place"/>) of its lowest line.</summary>
/// <param name="Octaves">How many octaves higher its notes are written than they sound.</param>
public sealed record ScoreClef(int LowestLine, int Octaves = 0)
{
    public static readonly ScoreClef Treble = new(5 * 7 + 2), TrebleLow = new(5 * 7 + 2, 1), TrebleHigh = new(5 * 7 + 2, -1),
                                     Bass = new(3 * 7 + 4), BassLow = new(3 * 7 + 4, 1);

    public bool IsTreble => LowestLine == Treble.LowestLine;

    /// <summary>How many half spaces over the lowest line a note goes.</summary>
    public int HeightOf(WrittenPitch pitch) => pitch.Place + Octaves * 7 - LowestLine;
}

/// <summary>Five lines of a part.</summary>
/// <param name="Bars">What each bar has, the first being at 0. Without a note in it, a bar is empty.</param>
public sealed record ScoreStaff(ScoreClef Clef, IReadOnlyList<ScoreItem>[] Bars, int Lowest, int Highest);

/// <summary>A part, on one staff or on two when it is as wide as a piano's.</summary>
public sealed record ScorePart(int Port, int Channel, IReadOnlyList<ScoreStaff> Staves);

/// <summary>
/// A song as sheet music: its parts, in bars, on staves.
/// </summary>
/// <remarks>
/// Worked out from when the notes are played, as MIDI says nothing else, so it is a reading and
/// not what the writer had on paper: every time is put on the nearest place that can be written
/// (<see cref="Rhythm"/>), and notes that run on into others are tied.
/// </remarks>
public sealed class SongScore
{
    /// <summary>More than any song has; a file that says so is counting something else.</summary>
    private const int MostBars = 5000;

    private const int DrumChannel = 9;

    /// <summary>A gap no longer than this before the next note is how it was played, not a rest.</summary>
    private const int Breath = 12;

    /// <summary>Middle C, where a part on two staves is divided.</summary>
    private const int Middle = 60;

    private SongScore(BarMap bars, KeySpelling key, IReadOnlyList<ScorePart> parts)
        => (Bars, Key, Parts) = (bars, key, parts);

    public BarMap Bars { get; }

    /// <summary>The key of the whole song. A change of key along the way is written out in accidentals.</summary>
    public KeySpelling Key { get; }

    public IReadOnlyList<ScorePart> Parts { get; }

    /// <summary>Reads a song; null when it has no bars, or nothing but drums.</summary>
    public static SongScore? Read(MidiSequence song, BarMap bars)
    {
        if (bars.Bars is 0 or > MostBars) return null;

        var parts = new SortedDictionary<int, List<ScoreNote>>();
        foreach ((int part, ScoreNote note) in NotesOf(song))
        {
            if (!parts.TryGetValue(part, out List<ScoreNote>? notes)) parts[part] = notes = [];
            notes.Add(note);
        }
        if (parts.Count == 0) return null;

        KeySpelling key = KeyOf(song, parts.Values);
        return new SongScore(bars, key,
            [.. parts.Select(p => new ScorePart(p.Key / 16, p.Key % 16, StavesOf(p.Value, bars, key)))]);
    }

    private static IEnumerable<(int Part, ScoreNote Note)> NotesOf(MidiSequence song)
    {
        var down = new Dictionary<(int Part, int Pitch), MidiEvent>();
        double steps = (double)BarMap.StepsPerQuarter / song.Division;

        ScoreNote Ended(int pitch, MidiEvent from, long ticks, long timeUs) => new()
        {
            Pitch = pitch, FromUs = from.TimeUs, ToUs = timeUs,
            From = (long)Math.Round(from.Ticks * steps * Fine), To = (long)Math.Round(ticks * steps * Fine),
        };

        long last = 0;
        foreach (MidiEvent e in song.Events)
        {
            last = Math.Max(last, e.Ticks);
            int kind = e.Status & 0xF0;
            if (e.Kind != MidiEventKind.Channel || kind is not (0x80 or 0x90) || e.Channel == DrumChannel) continue;

            (int, int) key = (e.Port * 16 + e.Channel, e.Data1);
            if (down.Remove(key, out MidiEvent from)) yield return (key.Item1, Ended(e.Data1, from, e.Ticks, e.TimeUs));
            if (kind == 0x90 && e.Data2 > 0) down[key] = e;
        }
        foreach (((int part, int pitch), MidiEvent from) in down)
            yield return (part, Ended(pitch, from, last, song.DurationUs));
    }

    /// <summary>What a step is divided in until the notes are on a grid.</summary>
    private const int Fine = 100;

    private static KeySpelling KeyOf(MidiSequence song, IEnumerable<List<ScoreNote>> parts)
    {
        // No sharps or flats is also what a program writes that was never told the key.
        foreach (MidiEvent e in song.Events)
            if (e.Kind == MidiEventKind.Meta && e.MetaType == MetaType.KeySignature
                && song.GetData(e) is [var said, ..] && (sbyte)said is not 0 and >= -7 and <= 7)
                return new KeySpelling((sbyte)said);

        Span<long> counts = stackalloc long[12];
        foreach (List<ScoreNote> notes in parts)
            foreach (ScoreNote note in notes) counts[note.Pitch % 12]++;
        return KeySpelling.Guess(counts);
    }

    private static IReadOnlyList<ScoreStaff> StavesOf(List<ScoreNote> notes, BarMap bars, KeySpelling key)
    {
        PutOnGrid(notes, bars);
        ScoreClef? one = ClefFor(notes, key);
        if (one is not null) return [Staff(one, notes)];
        return [Staff(ScoreClef.Treble, notes.FindAll(n => n.Pitch >= Middle)),
                Staff(ScoreClef.Bass, notes.FindAll(n => n.Pitch < Middle))];

        ScoreStaff Staff(ScoreClef clef, List<ScoreNote> own)
        {
            int[] heights = [.. own.Select(n => clef.HeightOf(key.Write(n.Pitch)))];
            return new ScoreStaff(clef, BarsOf(own, bars), heights.Min(), heights.Max());
        }
    }

    /// <summary>The clef that leaves the notes nearest its staff, or null for two staves.</summary>
    private static ScoreClef? ClefFor(List<ScoreNote> notes, KeySpelling key)
    {
        int[] places = [.. notes.Select(n => key.Write(n.Pitch).Place)];

        // Lines to be added above or below, on average, and a little for what is less usual.
        double Cost(ScoreClef clef, double unusual) => unusual + places.Average(place =>
        {
            int height = clef.HeightOf(new WrittenPitch(place, 0));
            return Math.Max(0, Math.Max(height - 9, -1 - height)) / 2.0;
        });

        (ScoreClef Clef, double Cost) best = new[]
        {
            (ScoreClef.Treble, 0), (ScoreClef.Bass, 0.1), (ScoreClef.TrebleLow, 0.3), (ScoreClef.BassLow, 0.3), (ScoreClef.TrebleHigh, 0.6),
        }.Select(c => (c.Item1, Cost(c.Item1, c.Item2))).MinBy(c => c.Item2);

        int low = notes.Count(n => n.Pitch < Middle);
        bool both = low * 5 >= notes.Count && (notes.Count - low) * 5 >= notes.Count;
        return both && best.Cost > 0.8 ? null : best.Clef;
    }

    /// <summary>Moves notes to where they can be written, a quarter at a time.</summary>
    private static void PutOnGrid(List<ScoreNote> notes, BarMap bars)
    {
        long QuarterOf(double step)
        {
            long start = bars.StepOf(bars.BarAt((long)step));
            return start + (long)(step - start) / Rhythm.Quarter * Rhythm.Quarter;
        }

        notes.Sort((a, b) => a.From.CompareTo(b.From));
        Dictionary<long, int> grids = notes.Select(n => (double)n.From / Fine).GroupBy(QuarterOf)
            .ToDictionary(g => g.Key, g => Rhythm.GridFor([.. g.Select(at => at - g.Key)]));

        long Put(long fine)
        {
            double at = (double)fine / Fine;
            long quarter = QuarterOf(at);
            int grid = grids.GetValueOrDefault(quarter, Rhythm.Quarter / 2);
            return quarter + (long)Math.Round((at - quarter) / grid) * grid;
        }

        foreach (ScoreNote note in notes)
        {
            note.From = Put(note.From);
            note.To = Math.Max(Put(note.To), note.From + 6);
        }

        // By chords, each up to the next: what is left open or runs over a little is only how
        // it was played.
        ScoreNote[][] chords = [.. notes.GroupBy(n => n.From).OrderBy(g => g.Key).Select(g => g.ToArray())];
        for (int i = 0; i < chords.Length; i++)
        {
            long longest = chords[i].Max(n => n.To);
            long? next = i + 1 < chords.Length ? chords[i + 1][0].From : null;
            foreach (ScoreNote note in chords[i])
            {
                if (longest - note.To <= Breath) note.To = longest;
                if (next is not { } then) continue;
                long room = then - note.From, gap = then - note.To;
                if (Math.Abs(gap) <= Breath || gap > 0 && room <= Rhythm.Quarter && gap * 2 <= room) note.To = then;
            }
        }
    }

    private static IReadOnlyList<ScoreItem>[] BarsOf(List<ScoreNote> notes, BarMap bars)
    {
        var filled = new List<ScoreItem>?[bars.Bars];
        // Where what is sounding changes.
        long[] edges = [.. notes.SelectMany(n => (long[])[n.From, n.To]).Append(0).Distinct().Order()];
        var order = notes.OrderBy(n => n.From).ToArray();
        var held = new List<ScoreNote>();
        int next = 0;

        for (int i = 0; i < edges.Length; i++)
        {
            long from = edges[i], to = i + 1 < edges.Length ? edges[i + 1] : bars.StepOf(bars.Bars + 1);
            held.RemoveAll(n => n.To <= from);
            while (next < order.Length && order[next].From == from) held.Add(order[next++]);
            // Two of one pitch at once are one on paper.
            ScoreNote[] chord = [.. held.OrderBy(n => n.Pitch).ThenByDescending(n => n.To).DistinctBy(n => n.Pitch)];

            while (from < to)
            {
                int bar = bars.BarAt(from);
                if (bar > bars.Bars) break;
                long start = bars.StepOf(bar), end = Math.Min(to, bars.StepOf(bar + 1));
                (int length, int beats) = bars.MeterOf(bar);
                List<ScoreItem> items = filled[bar - 1] ??= [];
                int at = (int)(from - start);
                if (chord.Length > 0 || at > 0 || end - start < length)
                {
                    foreach (int part in Rhythm.Split(at, (int)(end - start), BeatOf(length, beats)))
                    {
                        items.Add(new ScoreItem(at, part, Rhythm.ValueOf(part), chord));
                        at += part;
                    }
                }
                from = end;
            }
        }
        return [.. filled.Select(items => (IReadOnlyList<ScoreItem>?)items ?? [])];
    }

    /// <summary>How long what is beamed together is: three eighths in 6/8 and its like.</summary>
    public static int BeatOf(int length, int beats)
        => beats > 3 && beats % 3 == 0 && length / beats == 24 ? 72 : Rhythm.Quarter;
}

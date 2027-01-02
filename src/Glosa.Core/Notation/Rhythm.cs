namespace Glosa.Core.Notation;

/// <summary>What a length is written as.</summary>
/// <param name="Flags">-2 for a whole note, -1 a half, 0 a quarter, and then its flags.</param>
public readonly record struct NoteValue(int Flags, bool Dotted = false, bool Triplet = false);

/// <summary>
/// Puts times on a grid that can be written down, and lengths into notes. All in
/// <see cref="Wrd.BarMap"/>'s steps of 48 to a quarter.
/// </summary>
internal static class Rhythm
{
    public const int Quarter = 48;
    private const int Eighth = 24, Sixteenth = 12, ThirtySecond = 6;
    private const int TripletEighth = 16, TripletSixteenth = 8;

    /// <summary>How far apart two notes may be struck and still be one chord.</summary>
    private const double Together = 4;

    /// <summary>
    /// The grid the notes struck within one quarter are written on: the coarsest that keeps
    /// them apart and does not move them far.
    /// </summary>
    /// <param name="offsets">How far into the quarter each is struck, in order.</param>
    public static int GridFor(IReadOnlyList<double> offsets)
    {
        // As far off as this it would be a triplet or a sixteenth.
        if (Keeps(offsets, Eighth) && Worst(offsets, Eighth) <= 7) return Eighth;

        int grid = Better(offsets, Sixteenth, TripletEighth);
        return Keeps(offsets, grid) ? grid : Better(offsets, ThirtySecond, TripletSixteenth);
    }

    /// <summary>
    /// Triplets need to be clearly so: one note played off the beat is late far more often than
    /// it is alone in a triplet.
    /// </summary>
    private static int Better(IReadOnlyList<double> offsets, int straight, int triplet)
    {
        double off = offsets.Average(o => Off(o, straight)), offTriplet = offsets.Average(o => Off(o, triplet));
        int inside = offsets.Count(o => o is > Together and < Quarter - Together);
        return offTriplet + 1 < off && (inside >= 2 || offTriplet <= 1) ? triplet : straight;
    }

    private static double Off(double at, int grid) => Math.Abs(at - Math.Round(at / grid) * grid);

    private static double Worst(IReadOnlyList<double> offsets, int grid) => offsets.Max(o => Off(o, grid));

    private static bool Keeps(IReadOnlyList<double> offsets, int grid)
    {
        for (int i = 1; i < offsets.Count; i++)
            if (offsets[i] - offsets[i - 1] > Together
                && Math.Round(offsets[i] / grid) == Math.Round(offsets[i - 1] / grid)) return false;
        return true;
    }

    public static NoteValue ValueOf(int length) => length switch
    {
        >= 192 => new(-2),
        144 => new(-1, Dotted: true),
        96 => new(-1),
        72 => new(0, Dotted: true),
        48 => new(0),
        36 => new(1, Dotted: true),
        32 => new(0, Triplet: true),
        24 => new(1),
        18 => new(2, Dotted: true),
        16 => new(1, Triplet: true),
        12 => new(2),
        8 => new(2, Triplet: true),
        _ => new(3),
    };

    /// <summary>
    /// Breaks a stretch of a bar into lengths that each have a note, so that the beats can be
    /// seen: one that starts off the beat does not run over the next.
    /// </summary>
    /// <param name="beat">How long a beat is: 72 in 6/8 and its like.</param>
    public static IEnumerable<int> Split(int from, int to, int beat)
    {
        while (from < to)
        {
            int length = First(from, to - from, beat);
            yield return length;
            from += length;
        }
    }

    private static readonly int[] Whole = [192, 144, 96, 72, 48, 36, 24, 18, 12, 6];
    private static readonly int[] Triplets = [32, 16, 8];

    private static int First(int from, int room, int beat)
    {
        int into = from % beat;
        if (into != 0) room = Math.Min(room, beat - into);

        if (into == 0 && room >= beat)
        {
            foreach (int length in Whole)
            {
                if (length > room || length == 192 && from != 0) continue;
                // A beat and a half only where the half is not in the way of what follows.
                if (beat == Quarter ? length % beat == 0 || (room - length) % ThirtySecond == 0
                                    : length % beat == 0) return length;
            }
        }
        if (into % ThirtySecond != 0 || room % ThirtySecond != 0)
        {
            foreach (int length in Triplets)
                if (length <= room) return length;
            return room;
        }
        foreach (int length in Whole)
        {
            int plain = length % 9 == 0 ? length * 2 / 3 : length;
            if (length <= room && into % (plain / 2) == 0) return length;
        }
        return Math.Min(room, ThirtySecond);
    }
}

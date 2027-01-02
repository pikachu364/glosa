namespace Glosa.Core.Notation;

/// <summary>A note as it is written: the line or space it is on, and how far from natural it is.</summary>
/// <param name="Place">Counted up by letters from C of octave -1: seven to an octave.</param>
/// <param name="Alter">-1 for a flat, 1 for a sharp.</param>
public readonly record struct WrittenPitch(int Place, int Alter);

/// <summary>How notes are written in a key, and which key a song's notes are in.</summary>
/// <param name="Fifths">How many sharps the key has, or flats when below zero.</param>
public readonly record struct KeySpelling(int Fifths)
{
    /// <summary>Semitones above C of the letters C to B.</summary>
    private static readonly int[] Naturals = [0, 2, 4, 5, 7, 9, 11];

    /// <summary>The letters in the order sharps are added to a key: F, C, G, D, A, E, B.</summary>
    private static readonly int[] SharpOrder = [3, 0, 4, 1, 5, 2, 6];

    /// <summary>How far from natural the key has a letter, C being 0.</summary>
    public int AlterOf(int letter)
    {
        int at = Array.IndexOf(SharpOrder, letter);
        return at < Fifths ? 1 : 6 - at < -Fifths ? -1 : 0;
    }

    /// <summary>Writes a note number.</summary>
    /// <remarks>
    /// Along the circle of fifths, a note outside the key is written as the one of its two names
    /// nearer the key, leaning to sharps for the raised notes a minor key has.
    /// </remarks>
    public WrittenPitch Write(int note)
    {
        // C is 0 on the circle and each fifth up is one more; 7 semitones undo themselves mod 12.
        int fifth = Mod(note * 7, 12);
        int least = Math.Clamp(Fifths - 3, -8, 2);
        fifth = least + Mod(fifth - least, 12);

        int letter = SharpOrder[Mod(fifth + 1, 7)];
        int alter = FloorDiv(fifth + 1, 7);
        int octave = FloorDiv(note - alter - Naturals[letter], 12);
        return new WrittenPitch(octave * 7 + letter, alter);
    }

    /// <summary>The key with the most of a song's notes in it.</summary>
    /// <param name="counts">How many notes there are of each of the twelve, from C.</param>
    public static KeySpelling Guess(ReadOnlySpan<long> counts)
    {
        int best = 0;
        long most = -1;
        // From no sharps or flats outwards, so that the simpler key wins a tie.
        foreach (int fifths in (int[])[0, 1, -1, 2, -2, 3, -3, 4, -4, 5, -5, 6])
        {
            long inside = 0;
            for (int i = -1; i <= 5; i++) inside += counts[Mod((fifths + i) * 7, 12)];
            if (inside > most) (best, most) = (fifths, inside);
        }
        return new KeySpelling(best);
    }

    private static int Mod(int value, int by) => (value % by + by) % by;

    private static int FloorDiv(int value, int by) => (value - Mod(value, by)) / by;
}

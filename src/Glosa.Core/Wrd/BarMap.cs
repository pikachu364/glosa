using Glosa.Core.Smf;

namespace Glosa.Core.Wrd;

/// <summary>Where a moment of a song falls. Bars and beats are counted from one.</summary>
/// <param name="Tempo">Quarter notes a minute.</param>
/// <param name="Beats">How many beats the bar has.</param>
public readonly record struct SongPlace(double Tempo, int Bar, int Beat, int Beats);

/// <summary>
/// Where the bars of a song fall, and when: WRD files count in bars, and in steps of 48 to a
/// quarter note.
/// </summary>
/// <remarks>
/// A song that gives no time signature is taken to be in 4/4. A Recomposer song never gives
/// one once it is converted.
/// </remarks>
public sealed class BarMap
{
    public const int StepsPerQuarter = 48;

    /// <summary>A stretch of bars of one length and number of beats, from a step on.</summary>
    private readonly record struct Stretch(long Step, int Bar, int Length, int Beats);

    private readonly List<Stretch> _stretches = [new(0, 1, 4 * StepsPerQuarter, 4)];

    /// <summary>Tempo changes: the step, the time it is at, and the microseconds a step then takes.</summary>
    private readonly List<(double Step, long TimeUs, double StepUs)> _tempos =
        [(0, 0, 500_000.0 / StepsPerQuarter)];

    public BarMap(MidiSequence song)
    {
        EndUs = song.DurationUs;

        // An SMPTE division counts time and not notes; there are no bars in it to find.
        _timed = (song.Division & 0x8000) != 0;
        if (_timed) return;

        foreach (MidiEvent e in song.Events)
        {
            if (e.Kind != MidiEventKind.Meta) continue;
            ReadOnlySpan<byte> data = song.GetData(e);
            double step = (double)e.Ticks * StepsPerQuarter / song.Division;

            if (e.MetaType == MetaType.Tempo && data.Length >= 3)
            {
                int tempo = data[0] << 16 | data[1] << 8 | data[2];
                if (tempo > 0) _tempos.Add((step, e.TimeUs, (double)tempo / StepsPerQuarter));
            }
            else if (e.MetaType == MetaType.TimeSignature && data.Length >= 2)
            {
                int length = data[1] <= 6 ? data[0] * (4 * StepsPerQuarter) >> data[1] : 0;
                if (length > 0) ChangeAt((long)Math.Round(step), length, data[0]);
            }
        }
        Bars = PlaceAt(Math.Max(0, EndUs - 2))!.Value.Bar;
    }

    /// <summary>Whether the song counts time and has no bars.</summary>
    private readonly bool _timed;

    /// <summary>How many bars the song has; zero when it has none.</summary>
    public int Bars { get; }

    /// <summary>When the song ends.</summary>
    public long EndUs { get; }

    /// <summary>A new time signature counts from the next bar line, where it should be written.</summary>
    private void ChangeAt(long step, int length, int beats)
    {
        Stretch last = _stretches[^1];
        if (step <= last.Step)
        {
            _stretches[^1] = last with { Length = length, Beats = beats };
            return;
        }
        long bars = (step - last.Step + last.Length - 1) / last.Length;
        _stretches.Add(new Stretch(last.Step + bars * last.Length, (int)(last.Bar + bars), length, beats));
    }

    /// <summary>The step a bar starts at. The first bar is number one.</summary>
    public long StepOf(int bar)
    {
        Stretch at = _stretches[0];
        foreach (Stretch s in _stretches)
            if (s.Bar <= bar) at = s;
        return Math.Max(0, at.Step + (long)(bar - at.Bar) * at.Length);
    }

    /// <summary>The bar a step is in.</summary>
    public int BarAt(long step)
    {
        Stretch at = StretchAt(step);
        return (int)Math.Min(int.MaxValue / 2, at.Bar + (step - at.Step) / at.Length);
    }

    private Stretch StretchAt(long step)
    {
        Stretch at = _stretches[0];
        foreach (Stretch s in _stretches)
            if (s.Step <= step) at = s;
        return at;
    }

    /// <summary>The tempo, bar and beat at a time; null for a song that has no bars.</summary>
    public SongPlace? PlaceAt(long timeUs)
    {
        if (_timed) return null;

        (double exact, double stepUs) = ExactStepAt(timeUs);
        long step = (long)exact;
        Stretch at = StretchAt(step);
        long into = (step - at.Step) % at.Length;
        return new SongPlace(60_000_000.0 / (stepUs * StepsPerQuarter), BarAt(step),
                             (int)(into * at.Beats / at.Length) + 1, at.Beats);
    }

    /// <summary>The step a time falls at, between two of them as often as not.</summary>
    public double StepAt(long timeUs) => ExactStepAt(timeUs).Step;

    /// <summary>How many steps a bar is long, and how many beats it has.</summary>
    public (int Length, int Beats) MeterOf(int bar)
    {
        Stretch at = _stretches[0];
        foreach (Stretch s in _stretches)
            if (s.Bar <= bar) at = s;
        return (at.Length, at.Beats);
    }

    private (double Step, double StepUs) ExactStepAt(long timeUs)
    {
        int low = 0, high = _tempos.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_tempos[middle].TimeUs <= timeUs) low = middle;
            else high = middle - 1;
        }
        (double from, long fromUs, double stepUs) = _tempos[low];

        // Event times are cut to whole microseconds; the one added keeps a beat that falls
        // between two from being counted late.
        return (from + (timeUs + 1 - fromUs) / stepUs, stepUs);
    }

    public long TimeOf(long step)
    {
        int low = 0, high = _tempos.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_tempos[middle].Step <= step) low = middle;
            else high = middle - 1;
        }
        (double from, long timeUs, double stepUs) = _tempos[low];
        return timeUs + (long)((step - from) * stepUs);
    }
}

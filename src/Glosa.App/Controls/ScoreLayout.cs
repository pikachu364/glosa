using Glosa.Core.Notation;

namespace Glosa.App.Controls;

/// <summary>One head of a chord.</summary>
/// <param name="Height">Half spaces over the staff's lowest line.</param>
/// <param name="Accidental">-1, 0 or 1 when a flat, natural or sharp is written before it.</param>
/// <param name="AccidentalColumn">How many accidentals of the chord are between that one and the head.</param>
/// <param name="Aside">1 or -1 when it stands on the other side of the stem, next to one it would run into.</param>
internal sealed record ScoreHead(ScoreNote Note, int Height, int? Accidental, int AccidentalColumn, int Aside);

/// <summary>A sign of a bar with what is worked out from the signs around it.</summary>
/// <param name="Up">Whether its stem goes up.</param>
internal sealed record ScoreSign(ScoreItem Item, IReadOnlyList<ScoreHead> Heads, bool Up)
{
    /// <summary>How many columns of accidentals there are.</summary>
    public int AccidentalColumns => Heads.Count(h => h.Accidental is not null) is 0 ? 0 : Heads.Max(h => h.Accidental is null ? 0 : h.AccidentalColumn + 1);
}

/// <summary>What one staff has in a bar.</summary>
/// <param name="Groups">The signs in the order they are played, those under one beam together.</param>
internal sealed record ScoreCell(IReadOnlyList<IReadOnlyList<ScoreSign>> Groups)
{
    public IEnumerable<ScoreSign> Signs => Groups.SelectMany(g => g);
}

/// <summary>A bar over all the staves shown, in spaces between two lines of a staff.</summary>
/// <param name="Columns">Where things are struck, in steps, and how far in that is drawn.</param>
/// <param name="Lead">What comes before the first column: the meter and the accidentals.</param>
internal sealed record ScoreBar(int Number, IReadOnlyList<ScoreCell> Cells, IReadOnlyList<(int At, double X)> Columns,
                                bool ShowsMeter, double Lead, double Width)
{
    /// <summary>How far in a step is, between two columns in proportion.</summary>
    public double XOf(double at, int length)
    {
        for (int i = Columns.Count - 1; i >= 0; i--)
        {
            if (at < Columns[i].At) continue;
            (int to, double x) = i + 1 < Columns.Count ? Columns[i + 1] : (length, Width);
            return Columns[i].X + (x - Columns[i].X) * (at - Columns[i].At) / Math.Max(1, to - Columns[i].At);
        }
        return Lead;
    }
}

/// <summary>
/// Lays a song's staves out in bars and pages, measured in spaces between two lines of a staff.
/// </summary>
internal sealed class ScoreLayout(SongScore score, IReadOnlyList<ScorePart> parts)
{
    public const double HeadWidth = 1.18, AccidentalWidth = 1.1, MeterWidth = 2.6, ClefWidth = 3.6;

    private readonly Dictionary<int, ScoreBar> _bars = [];

    public SongScore Score { get; } = score;

    public IReadOnlyList<ScoreStaff> Staves { get; } = [.. parts.SelectMany(p => p.Staves)];

    public IReadOnlyList<ScorePart> Parts { get; } = parts;

    /// <summary>What each line of a page starts with: the clef and the key.</summary>
    public double HeaderWidth => ClefWidth + Math.Abs(Score.Key.Fifths) * 1.0 + 1.4;

    public ScoreBar Bar(int number) => _bars.TryGetValue(number, out ScoreBar? bar) ? bar : _bars[number] = Build(number);

    private ScoreBar Build(int number)
    {
        ScoreCell[] cells = [.. Staves.Select(staff => Cell(staff, number))];
        bool meter = number == 1 || Score.Bars.MeterOf(number) != Score.Bars.MeterOf(number - 1);
        int length = Score.Bars.MeterOf(number).Length;

        ScoreSign[] signs = [.. cells.SelectMany(c => c.Signs)];
        int[] ats = [.. signs.Select(s => s.Item.At).Distinct().Order()];
        double Before(int at) => signs.Where(s => s.Item.At == at).Max(s => s.AccidentalColumns * AccidentalWidth
                                                                 + (s.Heads.Any(h => h.Aside < 0) ? HeadWidth : 0));

        double x = (meter ? MeterWidth : 0) + 1.2 + (ats.Length > 0 ? Before(ats[0]) : 0), lead = x;
        var columns = new List<(int, double)>();
        for (int i = 0; i < ats.Length; i++)
        {
            columns.Add((ats[i], x));
            int steps = (i + 1 < ats.Length ? ats[i + 1] : length) - ats[i];
            bool aside = signs.Any(s => s.Item.At == ats[i] && s.Heads.Any(h => h.Aside > 0));
            x += HeadWidth + (aside ? HeadWidth : 0) + 0.4 + 0.9 * Math.Log2(Math.Max(6, steps) / 6.0)
                 + (i + 1 < ats.Length ? Before(ats[i + 1]) : 0);
        }
        return new ScoreBar(number, cells, columns, meter, lead, Math.Max(x + 0.4, 6));
    }

    /// <summary>The first bar of the page a bar is on, and of the one after, on pages of a width.</summary>
    /// <remarks>Counted from the start of the song, so that a bar is always on the same page.</remarks>
    public (int First, int Next) PageOf(int bar, double width)
    {
        if (_width != width) (_width, _pages) = (width, [1]);
        while (_pages[^1] <= Math.Min(bar, Score.Bars.Bars))
        {
            int next = _pages[^1];
            double left = width - HeaderWidth;
            do left -= Bar(next++).Width;
            while (next <= Score.Bars.Bars && Bar(next).Width <= left);
            _pages.Add(next);
        }
        int page = _pages.FindLastIndex(first => first <= Math.Min(bar, Score.Bars.Bars));
        return (_pages[page], _pages[page + 1]);
    }

    private double _width;
    private List<int> _pages = [1];

    private ScoreCell Cell(ScoreStaff staff, int number)
    {
        (int length, int beats) = Score.Bars.MeterOf(number);
        int beat = SongScore.BeatOf(length, beats);

        // What an accidental has made of a line or space lasts to the end of the bar.
        var altered = new Dictionary<int, int>();
        var groups = new List<IReadOnlyList<ScoreSign>>();
        var beamed = new List<ScoreItem>();

        void End()
        {
            if (beamed.Count == 0) return;
            List<(ScoreNote Note, int Height)>[] chords =
                [.. beamed.Select(item => item.Notes.Select(n => (n, staff.Clef.HeightOf(Score.Key.Write(n.Pitch)))).ToList())];
            int[] heights = [.. chords.SelectMany(c => c.Select(n => n.Height))];
            bool up = heights.Length > 0 && heights.Max() - 4 < 4 - heights.Min();
            groups.Add([.. beamed.Select((item, i) => new ScoreSign(item, Heads(item, chords[i], up), up))]);
            beamed.Clear();
        }

        IReadOnlyList<ScoreHead> Heads(ScoreItem item, List<(ScoreNote Note, int Height)> chord, bool up)
        {
            long start = Score.Bars.StepOf(number) + item.At;
            var accidentals = new Dictionary<int, (int Alter, int Column)>();
            var columns = new List<int>();
            for (int i = chord.Count - 1; i >= 0; i--)
            {
                (ScoreNote note, int height) = chord[i];
                // Tied over the bar line, it has been said already.
                if (note.From < start) continue;
                WrittenPitch written = Score.Key.Write(note.Pitch);
                int now = altered.TryGetValue(written.Place, out int said) ? said : Score.Key.AlterOf(written.Place % 7);
                if (now == written.Alter) continue;
                altered[written.Place] = written.Alter;

                int column = columns.FindIndex(last => last - height >= 6);
                if (column < 0) (column, columns) = (columns.Count, [.. columns, height]);
                else columns[column] = height;
                accidentals[i] = (written.Alter, column);
            }

            var aside = new int[chord.Count];
            if (up)
            {
                for (int i = 1; i < chord.Count; i++)
                    if (chord[i].Height - chord[i - 1].Height <= 1 && aside[i - 1] == 0) aside[i] = 1;
            }
            else
            {
                for (int i = chord.Count - 2; i >= 0; i--)
                    if (chord[i + 1].Height - chord[i].Height <= 1 && aside[i + 1] == 0) aside[i] = -1;
            }
            return [.. chord.Select((n, i) => accidentals.TryGetValue(i, out (int Alter, int Column) a)
                ? new ScoreHead(n.Note, n.Height, a.Alter, a.Column, aside[i])
                : new ScoreHead(n.Note, n.Height, null, 0, aside[i]))];
        }

        foreach (ScoreItem item in staff.Bars[number - 1])
        {
            bool joins = !item.IsRest && item.Value.Flags > 0;
            if (beamed.Count > 0 && (!joins || beamed[0].At / beat != item.At / beat)) End();
            beamed.Add(item);
            if (!joins) End();
        }
        End();
        return new ScoreCell(groups);
    }
}

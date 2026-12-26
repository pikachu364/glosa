using System.Text;
using Glosa.Core.Smf;

namespace Glosa.Core.Text;

/// <summary>Words sung at one time, usually a syllable or a character.</summary>
/// <param name="Ruby">The reading written small over the words, or empty.</param>
public readonly record struct LyricPiece(long TimeUs, string Text, string Ruby);

/// <summary>
/// The lyrics inside a song, from its lyric events (<c>FF 05</c>), laid out in lines.
/// </summary>
/// <remarks>
/// Written the way the MIDI Association's recommended practice for lyric events has it: a
/// carriage return ends a line and a line feed a paragraph, <c>[...]</c> is the reading of
/// the words before it, and <c>{...}</c> holds the language or the title, which are not sung.
/// A backslash makes the character after it an ordinary one; <c>\r</c> and <c>\n</c> stand
/// for the two codes. Songs that break lines with a <c>/</c> or a <c>\</c> in front of the
/// first word, as karaoke files do, are read too.
///
/// Only lyric events are looked at. Text events, which Recomposer's comments become, hold
/// notes on the setting up of the module as often as words, and nothing tells the two apart.
/// </remarks>
public sealed class SongLyrics
{
    /// <summary>
    /// For a song that never says where a line ends: the rest that ends one, and how wide one
    /// may get, in half-width characters.
    /// </summary>
    private const long RestUs = 2_000_000;
    private const int LineColumns = 36;

    private readonly long[] _times;

    private SongLyrics(IReadOnlyList<IReadOnlyList<LyricPiece>> lines)
    {
        Lines = lines;
        _times = [.. lines.SelectMany(line => line).Select(piece => piece.TimeUs)];
    }

    /// <summary>The lines in the order they are sung, none of them empty.</summary>
    public IReadOnlyList<IReadOnlyList<LyricPiece>> Lines { get; }

    /// <summary>How many pieces have been sung, or begun, at a time in the song.</summary>
    public int SungAt(long timeUs)
    {
        int low = 0, high = _times.Length;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_times[middle] <= timeUs) low = middle + 1;
            else high = middle;
        }
        return low;
    }

    /// <summary>The lyrics of a song, or null when it has none.</summary>
    /// <remarks>
    /// One track's: a song may carry the same words again on another, or a second voice's,
    /// and mixed together neither could be read. The one with the most is taken.
    /// </remarks>
    public static SongLyrics? Read(MidiSequence song)
    {
        var tracks = new Dictionary<int, List<MidiEvent>>();
        foreach (MidiEvent e in song.Events)
        {
            if (e.Kind != MidiEventKind.Meta || e.MetaType != MetaType.Lyric) continue;
            if (!tracks.TryGetValue(e.Track, out List<MidiEvent>? events)) tracks[e.Track] = events = [];
            events.Add(e);
        }

        SongLyrics? best = null;
        foreach ((_, List<MidiEvent> events) in tracks.OrderBy(t => t.Key))
        {
            // The encoding is told from all of it: one syllable is too little to go by.
            var bytes = new List<byte>();
            foreach (MidiEvent e in events) bytes.AddRange(song.GetData(e));
            bool utf8 = DocumentText.IsUtf8([.. bytes]);

            var reading = new Reading();
            foreach (MidiEvent e in events)
            {
                ReadOnlySpan<byte> data = song.GetData(e);
                reading.Take(e.TimeUs, utf8 ? Encoding.UTF8.GetString(data) : Cp932.Decode(data));
            }

            List<IReadOnlyList<LyricPiece>> lines = reading.Finish();
            if (lines.Count > 0 && (best is null || lines.Sum(l => l.Count) > best._times.Length))
                best = new SongLyrics(lines);
        }
        return best;
    }

    /// <summary>How many half-width characters a text takes up.</summary>
    private static int Columns(string text) => text.Sum(c => c < 0x80 || c is >= '｡' and <= 'ﾟ' ? 1 : 2);

    /// <summary>Gathers pieces into lines as the events are read.</summary>
    private sealed class Reading
    {
        private readonly List<IReadOnlyList<LyricPiece>> _lines = [];
        private readonly StringBuilder _text = new();
        private List<LyricPiece> _line = [];
        private bool _breaks;

        public void Take(long timeUs, string words)
        {
            for (int i = 0; i < words.Length; i++)
            {
                char c = words[i];
                switch (c)
                {
                    case '\\' when i + 1 < words.Length && words[i + 1] is '\\' or '[' or ']' or '{' or '}':
                        _text.Append(words[++i]);
                        break;
                    case '\\' when i + 1 < words.Length && words[i + 1] is 'r' or 'n' && i + 2 == words.Length:
                        i++;
                        Break(timeUs);
                        break;
                    case '\r' or '\n':
                    case '\\' or '/' when i == 0:
                        Break(timeUs);
                        break;
                    case '{' when words.IndexOf('}', i) is > 0 and var end:
                        i = end;
                        break;
                    case '[' when words.IndexOf(']', i) is > 0 and var end:
                        Reads(timeUs, words[(i + 1)..end]);
                        i = end;
                        break;
                    default:
                        if (!char.IsControl(c)) _text.Append(c);
                        break;
                }
            }
            Flush(timeUs);
        }

        public List<IReadOnlyList<LyricPiece>> Finish()
        {
            EndLine();
            return _breaks ? _lines : [.. _lines.SelectMany(Divide)];
        }

        private void Break(long timeUs)
        {
            Flush(timeUs);
            // One in front of the first words parts nothing from nothing.
            if (_line.Count > 0) _breaks = true;
            EndLine();
        }

        private void EndLine()
        {
            if (_line.Any(piece => !string.IsNullOrWhiteSpace(piece.Text))) _lines.Add(_line);
            _line = [];
        }

        private void Flush(long timeUs)
        {
            if (_text.Length > 0) _line.Add(new LyricPiece(timeUs, _text.ToString(), string.Empty));
            _text.Clear();
        }

        /// <summary>Puts a reading over the words just before it: the kanji, not the kana in front of them.</summary>
        private void Reads(long timeUs, string ruby)
        {
            if (_text.Length == 0)
            {
                // Sent after its words, in an event of its own.
                if (_line.Count > 0 && _line[^1].Ruby.Length == 0) _line[^1] = _line[^1] with { Ruby = ruby };
                return;
            }

            string text = _text.ToString();
            int from = text.Length;
            while (from > 0 && !IsKana(text[from - 1])) from--;
            if (from == text.Length) from = 0;

            _text.Length = from;
            Flush(timeUs);
            _line.Add(new LyricPiece(timeUs, text[from..], ruby));
            _text.Clear();
        }

        private static bool IsKana(char c) => c is >= '\u3041' and <= '\u30FF' or ' ' or '\u3000';

        private static IEnumerable<IReadOnlyList<LyricPiece>> Divide(IReadOnlyList<LyricPiece> line)
        {
            var part = new List<LyricPiece>();
            int columns = 0;
            foreach (LyricPiece piece in line)
            {
                int width = Columns(piece.Text);

                // Western words come in syllables, with a space at an end of the word.
                bool between = part.Count > 0
                    && (part[^1].Text[^1] >= 0x80 || char.IsWhiteSpace(part[^1].Text[^1])
                        || char.IsWhiteSpace(piece.Text[0]));
                if (part.Count > 0 && (piece.TimeUs - part[^1].TimeUs >= RestUs
                                       || (columns + width > LineColumns && between)))
                {
                    yield return part;
                    part = [];
                    columns = 0;
                }
                part.Add(piece);
                columns += width;
            }
            if (part.Any(piece => !string.IsNullOrWhiteSpace(piece.Text))) yield return part;
        }
    }
}

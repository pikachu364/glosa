using System.Globalization;
using Glosa.Core.Archives;
using Glosa.Core.Smf;
using Glosa.Core.Text;

namespace Glosa.Core.Wrd;

/// <summary>
/// The words and pictures that go with a song, worked out against its clock.
/// </summary>
/// <remarks>
/// The file is run once, as it is read, to give every change to the screen its time; after
/// that the screen is brought to a time by making the changes up to it. Going back starts
/// over from a clear screen, so a seek either way ends at what playing there would show.
///
/// How a line passes the time was settled by setting real files against the notes of their
/// songs: a line that does not end in <c>;</c> takes one beat of <c>@WMODE</c> as it stood
/// when the line began, and one that only waits (<c>@WAIT</c>, <c>@REST</c>) takes none.
///
/// Commands this does not know are passed over. <c>@EXEC</c> is one on purpose: a song must
/// not be able to start a program.
/// </remarks>
public sealed class WrdShow
{
    /// <summary>How many steps a fade takes: as many as a colour has levels.</summary>
    private const int FadeSteps = 16;

    /// <summary>How long each of those is when no speed is given: about one refresh of the screen.</summary>
    private const long FadeStepUs = 17_700;

    /// <summary>The furthest a file may count, so a slip in one cannot overflow the sums.</summary>
    private const int MaxBar = 1_000_000;

    private readonly (long TimeUs, Action<WrdScreen> Change)[] _changes;
    private int _next;
    private long _timeUs;

    private WrdShow(IEnumerable<(long TimeUs, Action<WrdScreen> Change)> changes)
    {
        // Stable: changes at one time stay in the order the file made them.
        _changes = [.. changes.OrderBy(c => c.TimeUs)];
        MoveTo(0);
    }

    public WrdScreen Screen { get; } = new();

    /// <summary>Brings the screen to how it is at a time in the song.</summary>
    public void MoveTo(long timeUs)
    {
        if (timeUs < _timeUs)
        {
            Screen.Reset();
            _next = 0;
        }
        _timeUs = timeUs;
        while (_next < _changes.Length && _changes[_next].TimeUs <= timeUs) _changes[_next++].Change(Screen);
    }

    /// <summary>
    /// Finds what goes with a song: the <c>.wrd</c> and the <c>.mag</c> of its name beside it,
    /// inside the same archive for a song that is in one. Null when there is neither.
    /// </summary>
    /// <param name="problem">Told of each picture that could not be read or is not there.</param>
    public static WrdShow? Load(string songPath, MidiSequence song, Action<string>? problem = null)
    {
        string? script = null;
        MagImage? cover = null;
        string name = Path.GetFileNameWithoutExtension(songPath);
        IReadOnlyList<string> beside = FilesBeside(songPath);

        if (Find(beside, name + ".wrd") is { } wrd)
        {
            try
            {
                script = DocumentText.Decode(SongStore.ReadAllBytes(wrd));
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                problem?.Invoke($"{Path.GetFileName(wrd)}: {ex.Message}");
            }
        }
        if (Find(beside, name + ".mag") is not null) cover = Picture(name + ".mag");

        return script is null && cover is null ? null : Build(script ?? string.Empty, song, Picture, cover);

        MagImage? Picture(string wanted)
        {
            // Only the name: a file from who knows where does not get to say which folder.
            string file = wanted[(wanted.LastIndexOfAny(['\\', '/', ':']) + 1)..];
            if (Find(beside, file) is not { } path)
            {
                problem?.Invoke($"{file}: {Strings.WrdPictureMissing}");
                return null;
            }
            try
            {
                return MagImage.Read(SongStore.ReadAllBytes(path));
            }
            catch (Exception ex) when (IsUnreadable(ex))
            {
                problem?.Invoke($"{file}: {ex.Message}");
                return null;
            }
        }
    }

    private static bool IsUnreadable(Exception ex)
        => ex is IOException or InvalidDataException or UnauthorizedAccessException;

    /// <summary>
    /// The files in the song's folder, or in its folder inside an archive.
    /// </summary>
    /// <remarks>
    /// Listed rather than asked for by name: the names come from MS-DOS, where case did not
    /// matter, and on Linux it does.
    /// </remarks>
    private static IReadOnlyList<string> FilesBeside(string songPath)
    {
        string folder = Path.GetDirectoryName(Path.GetFullPath(songPath)) ?? string.Empty;
        string archive = SongStore.FileOf(Path.GetFullPath(songPath));
        try
        {
            if (archive == Path.GetFullPath(songPath))
                return [.. Directory.EnumerateFiles(folder)];
            return [.. SongStore.List(archive).Select(entry => SongStore.Combine(archive, entry))
                                .Where(path => string.Equals(Path.GetDirectoryName(path), folder,
                                                             StringComparison.OrdinalIgnoreCase))];
        }
        catch (Exception ex) when (IsUnreadable(ex))
        {
            return [];
        }
    }

    private static string? Find(IReadOnlyList<string> files, string name)
        => files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));

    /// <param name="pictures">Reads a picture by the name the file gives it; null when it cannot.</param>
    /// <param name="cover">The picture of the song's own name, on show from the start.</param>
    public static WrdShow Build(string script, MidiSequence song, Func<string, MagImage?> pictures,
                                MagImage? cover = null)
    {
        var run = new Run(new BarMap(song), pictures);
        if (cover is not null) run.Do(screen => screen.Draw(cover));
        foreach (WrdLine line in WrdScript.Parse(script)) run.Line(line);
        return new WrdShow(run.Changes);
    }

    /// <summary>A file being run: where it has got to, and the changes it has made.</summary>
    private sealed class Run(BarMap bars, Func<string, MagImage?> pictures)
    {
        private readonly Dictionary<string, MagImage?> _pictures = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>How far the song has gone, in steps.</summary>
        private long _step;

        /// <summary>Set once the file has asked to wait for the song to end.</summary>
        private bool _ended;

        /// <summary>The beat in MIDI clocks, 24 to a quarter note; 0 is a line to a bar.</summary>
        private int _clocks;
        private bool _byCharacter;
        private int _offset;
        private int _fades;

        public List<(long TimeUs, Action<WrdScreen> Change)> Changes { get; } = [];

        private long NowUs => _ended ? bars.EndUs : bars.TimeOf(_step);

        public void Do(Action<WrdScreen> change) => Changes.Add((NowUs, change));

        public void Line(WrdLine line)
        {
            int clocks = _clocks;
            bool byCharacter = _byCharacter, waited = false;
            foreach (WrdCommand command in line.Commands) waited |= Command(command);

            if (line.Text is { } text)
            {
                if (byCharacter) Spell(text, clocks);
                else if (text.Length > 0) Show(text);
                if (!line.Continues) Do(screen => screen.NewLine());

                // Spelled out, the words have already taken their time.
                if (byCharacter && text.Length > 0) return;
            }

            if (!line.Continues && !(waited && line.Text is null)) Pass(clocks);
        }

        /// <summary>Lets one beat go by.</summary>
        private void Pass(int clocks)
            => _step = clocks > 0 ? _step + clocks * 2 : bars.StepOf(bars.BarAt(_step) + 1);

        /// <summary>
        /// Shows words a character to a beat. <c>_</c> is a beat of nothing, what is between
        /// two <c>|</c> comes at once, and <c>\</c> takes the next character as it is.
        /// </summary>
        private void Spell(string text, int clocks)
        {
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] == '|')
                {
                    int close = text.IndexOf('|', i + 1);
                    if (close < 0) close = text.Length;
                    Show(text[(i + 1)..close]);
                    i = close;
                }
                else if (text[i] != '_')
                {
                    if (text[i] == '\\' && i + 1 < text.Length) i++;
                    Show(text[i].ToString());
                }
                Pass(clocks);
            }
        }

        /// <summary>Shows words, minding escape sequences written straight into them.</summary>
        private void Show(string text)
        {
            while (text.IndexOf("\x1B[", StringComparison.Ordinal) is >= 0 and var escape)
            {
                int end = escape + 2;
                while (end < text.Length && !char.IsAsciiLetter(text[end])) end++;
                if (end >= text.Length) break;

                string before = text[..escape], sequence = text[(escape + 2)..(end + 1)];
                Do(screen =>
                {
                    screen.Write(before);
                    screen.Escape(sequence);
                });
                text = text[(end + 1)..];
            }
            if (text.Length > 0) Do(screen => screen.Write(text));
        }

        /// <summary>Runs a command; true when it waits.</summary>
        private bool Command(WrdCommand c)
        {
            switch (c.Name)
            {
                case "WMODE":
                    int n = Math.Clamp(c.Number(0), 0, 255);
                    _clocks = n == 0 ? 0 : n + 1;
                    if (c.Optional(1) is { } mode) _byCharacter = mode == 1;
                    break;
                case "OFFSET": _offset = Math.Clamp(c.Number(0), -MaxBar, MaxBar); break;
                case "WAIT":
                    WaitFor(Math.Clamp(c.Number(0), 0, MaxBar) + _offset, c.Number(1));
                    return true;
                case "REST":
                    WaitFor(bars.BarAt(_step) + Math.Clamp(c.Number(0), 0, MaxBar), c.Number(1));
                    return true;
                case "END":
                    _ended = true;
                    return true;

                case "LOCATE": Do(s => s.Locate(c.Number(0, 1), c.Number(1, 1))); break;
                case "COLOR":
                    foreach (string code in c.Arguments)
                        if (int.TryParse(code, out int attribute)) Do(s => s.SetAttribute(attribute));
                    break;
                case "ESC": Do(s => s.Escape(string.Join(';', c.Arguments))); break;
                case "TON": Do(s => s.ShowText(c.Number(0, 1) != 0)); break;
                case "TCLS":
                    Do(s => s.ClearText(c.Number(0, 1), c.Number(1, 1), c.Number(2, WrdScreen.Columns),
                                        c.Number(3, WrdScreen.Rows), WrdScreen.Filler(c.Number(4), c.Number(5, ' '))));
                    break;
                case "SCROLL":
                    Do(s => s.Scroll(c.Number(0, 1), c.Number(1, 1), c.Number(2, WrdScreen.Columns),
                                     c.Number(3, WrdScreen.Rows), c.Number(4),
                                     WrdScreen.Filler(c.Number(5), c.Number(6, ' '))));
                    break;

                case "GINIT":
                    Do(s =>
                    {
                        s.ShowGraphics(true);
                        s.SelectPages(0, 0);
                    });
                    break;
                case "GON": Do(s => s.ShowGraphics(c.Number(0, 1) != 0)); break;
                case "GCLS": Do(s => s.ClearGraphics(c.Number(0))); break;
                case "GSCREEN": Do(s => s.SelectPages(c.Optional(0), c.Optional(1))); break;
                case "GLINE":
                    Do(s => s.DrawLine(c.Number(0), c.Number(1), c.Number(2), c.Number(3),
                                       c.Number(4), c.Number(5), c.Number(6)));
                    break;
                case "MAG":
                    string file = c.Text(0);
                    if (!_pictures.TryGetValue(file, out MagImage? image)) _pictures[file] = image = pictures(file);
                    if (image is not null)
                        Do(s => s.Draw(image, c.Optional(1), c.Optional(2), c.Number(3, 1), c.Number(4)));
                    break;
                case "PAL": SetPalette(c); break;
                case "PALREV": Do(s => s.ReversePalette(c.Number(0))); break;
                case "FADE": Fade(c); break;
            }
            return false;
        }

        /// <summary>A step is counted from the start of its bar. A place already past is no wait.</summary>
        private void WaitFor(int bar, int step)
            => _step = Math.Max(_step, bars.StepOf(bar) + Math.Clamp(step, 0, MaxBar));

        private void SetPalette(WrdCommand c)
        {
            bool numbered = c.Text(0).StartsWith('#');
            int number = numbered && int.TryParse(c.Text(0).AsSpan(1), out int named) ? named : 0;
            var colours = new List<ushort>(16);
            foreach (string rgb in c.Arguments.Skip(numbered ? 1 : 0))
            {
                if (!ushort.TryParse(rgb, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                                     out ushort colour)) return;
                colours.Add((ushort)(colour & 0xFFF));
            }
            Do(s => s.SetPalette(number, colours));
        }

        /// <summary>
        /// A fade goes on while the lines after it run. Its speed is the steps between one
        /// change of the colours and the next; 0 is all at once.
        /// </summary>
        private void Fade(WrdCommand c)
        {
            int fade = ++_fades, from = c.Number(0), to = c.Number(1);
            int? speed = c.Optional(2);
            Do(s => s.BeginFade(fade, from, to));
            for (int i = speed == 0 ? FadeSteps : 0; i <= FadeSteps; i++)
            {
                int at = i;
                long timeUs = speed is { } steps && !_ended
                    ? bars.TimeOf(_step + (long)Math.Clamp(steps, 0, 255) * (speed == 0 ? 0 : i))
                    : NowUs + (speed == 0 ? 0 : i * FadeStepUs);
                Changes.Add((timeUs, s => s.Fade(fade, at, FadeSteps)));
            }
        }
    }
}

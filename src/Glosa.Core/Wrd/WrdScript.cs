namespace Glosa.Core.Wrd;

/// <summary>A command: its name in capitals, and what was in the brackets.</summary>
public sealed record WrdCommand(string Name, IReadOnlyList<string> Arguments)
{
    /// <summary>An argument as a number, or <paramref name="missing"/> when it is left out or is not one.</summary>
    public int Number(int index, int missing = 0)
        => index < Arguments.Count && int.TryParse(Arguments[index], out int value) ? value : missing;

    /// <summary>An argument as a number, or null when it is left out or is not one.</summary>
    public int? Optional(int index)
        => index < Arguments.Count && int.TryParse(Arguments[index], out int value) ? value : null;

    public string Text(int index) => index < Arguments.Count ? Arguments[index] : string.Empty;
}

/// <summary>
/// One line of a WRD file: the commands it opens with, then what it shows.
/// </summary>
/// <param name="Text">What to show, or null when the line shows nothing.</param>
/// <param name="Continues">The line ends in <c>;</c>: the next one follows at once, on the same row.</param>
public sealed record WrdLine(IReadOnlyList<WrdCommand> Commands, string? Text, bool Continues);

/// <summary>
/// A WRD file taken apart into lines: the words of a song and the commands that show them.
/// </summary>
public static class WrdScript
{
    public static IReadOnlyList<WrdLine> Parse(string text)
    {
        // An MS-DOS editor may leave its end-of-file mark at the end.
        int end = text.IndexOf('\x1A');
        if (end >= 0) text = text[..end];

        string[] lines = text.ReplaceLineEndings("\n").Split('\n');
        int count = lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
        return [.. lines.Take(count).Select(ParseLine)];
    }

    private static WrdLine ParseLine(string line)
    {
        string trimmed = line.TrimEnd(' ', '\t');
        bool continues = trimmed.EndsWith(';');
        if (continues) line = trimmed[..^1];

        var commands = new List<WrdCommand>();
        int at = 0;
        while (true)
        {
            // Between commands there may be blanks and semicolons. Blanks before anything
            // else belong to the words, which are often set in with them.
            int next = at;
            while (next < line.Length && line[next] is ' ' or '\t' or ';') next++;
            if (next < line.Length && line[next] == '@')
            {
                if (ParseCommand(line, ref next) is { } command) commands.Add(command);
                at = next;
                continue;
            }

            if (commands.Count > 0 || at > 0)
                while (at < line.Length && line[at] == ';') at++;
            string rest = line[at..];

            // Nothing after a command is no words; an empty line of its own is an empty row.
            bool words = at == 0 ? rest.Length > 0 || !continues : rest.AsSpan().Trim(' ').Length > 0;
            return new WrdLine(commands, words ? rest : null, continues);
        }
    }

    /// <summary>
    /// Reads the command at <paramref name="at"/> and moves past it. Null for an <c>@</c> that
    /// is not one, which on a line of its own only passes the time.
    /// </summary>
    private static WrdCommand? ParseCommand(string line, ref int at)
    {
        int name = ++at;
        while (at < line.Length && char.IsAsciiLetter(line[at])) at++;
        string called = line[name..at].ToUpperInvariant();
        if (called.Length == 0 || at >= line.Length || line[at] != '(') return null;

        int close = line.IndexOf(')', at);
        string inside = close < 0 ? line[(at + 1)..] : line[(at + 1)..close];
        at = close < 0 ? line.Length : close + 1;
        return new WrdCommand(called, [.. inside.Split(',', ';').Select(a => a.Trim())]);
    }
}

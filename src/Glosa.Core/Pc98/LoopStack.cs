namespace Glosa.Core.Pc98;

/// <summary>The loops a track is inside of.</summary>
/// <param name="endless">How many times a loop marked endless plays.</param>
internal sealed class LoopStack(int endless)
{
    private const int MaxNest = 16;
    private readonly Stack<(int Start, int Left)> _loops = new();

    /// <param name="next">Where the event after the loop's start mark is.</param>
    public void Start(int next)
    {
        if (_loops.Count < MaxNest) _loops.Push((next, 0));
    }

    /// <summary>Where to go on from after the end mark of a loop.</summary>
    /// <param name="count">How many times the loop plays; zero is for ever.</param>
    /// <param name="next">Where the event after the end mark is.</param>
    public int End(int count, int next)
    {
        if (!_loops.TryPop(out var loop)) return next;
        int left = (loop.Left > 0 ? loop.Left : count > 0 ? count : endless) - 1;
        if (left == 0) return next;
        _loops.Push((loop.Start, left));
        return loop.Start;
    }
}

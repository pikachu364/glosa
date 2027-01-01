namespace Glosa.App.Controls;

/// <summary>
/// How a meter's needle moves with a part's notes: up as one is struck, there while it is
/// held, and back once it is let go.
/// </summary>
/// <remarks>
/// It says what the display's level meter does (<see cref="Glosa.App.Controls.LcdPanel"/>), so
/// that the two agree, only smoothly and with notes too short for the other to show.
/// </remarks>
public sealed class NeedleMotion
{
    /// <summary>
    /// The least a part that can be heard shows: the first mark of the scale. The level meter
    /// lights a dot for one however soft.
    /// </summary>
    public const double Least = 12.7;

    /// <summary>
    /// How long, in milliseconds, each move takes to cover about two thirds of its way: the
    /// needle to where it is sent, and a note let go.
    /// </summary>
    /// <remarks>Longer for a note let go, and the needle never gets down between two drum beats.</remarks>
    private const double SwingMs = 45, ReleasedMs = 80;

    /// <summary>Nearer to rest than this, the needle is at rest.</summary>
    private const double Rest = 0.25;

    private double _aim;
    private double _needle;

    /// <param name="struck">The level of the loudest note struck since the last move, or zero.</param>
    /// <param name="held">The level of the loudest note held now, or zero.</param>
    /// <param name="elapsedMs">Milliseconds since the last move.</param>
    /// <returns>Where the needle is now, on the scale of the levels.</returns>
    public double Move(double struck, double held, double elapsedMs)
    {
        (struck, held) = (Shown(struck), Shown(held));
        _aim = held + (_aim - held) * Math.Exp(-elapsedMs / ReleasedMs);
        _aim = Math.Max(_aim, Math.Max(struck, held));

        _needle = _aim + (_needle - _aim) * Math.Exp(-elapsedMs / SwingMs);
        if (_aim < Rest && _needle < Rest) _aim = _needle = 0;
        return _needle;
    }

    private static double Shown(double level) => level > 0 ? Math.Max(level, Least) : 0;
}

namespace Glosa.App.Controls;

/// <summary>
/// How a meter's needle moves with a part's notes: up at once as one is struck, then slowly
/// back, as far as the notes still held keep it.
/// </summary>
/// <remarks>
/// A part's level says how hard its notes were struck and nothing of how they die away
/// (<see cref="Glosa.Core.Emulation.DisplayPart.Level"/>), so a needle put straight on it
/// would stand still through a held chord and drop dead at its end.
/// </remarks>
public sealed class NeedleMotion
{
    /// <summary>How much of its level a held note keeps the needle at.</summary>
    public const double Sustain = 0.6;

    /// <summary>
    /// How long, in milliseconds, each move takes to cover about two thirds of its way: the
    /// needle to where it is sent, a held note dying away, and one let go.
    /// </summary>
    private const double SwingMs = 45, HeldMs = 600, ReleasedMs = 250;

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
        double floor = held * Sustain;
        _aim = floor + (_aim - floor) * Math.Exp(-elapsedMs / (held > 0 ? HeldMs : ReleasedMs));
        _aim = Math.Max(_aim, Math.Max(struck, floor));

        _needle = _aim + (_needle - _aim) * Math.Exp(-elapsedMs / SwingMs);
        if (_aim < Rest && _needle < Rest) _aim = _needle = 0;
        return _needle;
    }
}

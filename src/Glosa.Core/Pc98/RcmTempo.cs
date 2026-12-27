namespace Glosa.Core.Pc98;

/// <summary>The gradual tempo changes MCP and SEQ data share.</summary>
internal static class RcmTempo
{
    public static TempoSpeed Speed(int graduation)
        => graduation == 0 ? default : new TempoSpeed(graduation, 96 * Math.Min(graduation, 9) + 288);
}

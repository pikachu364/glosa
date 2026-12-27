using Glosa.Core.Smf;

namespace Glosa.Core.Emulation;

/// <summary>The level of General MIDI a song asks for.</summary>
public static class GmLevel
{
    /// <summary>
    /// 1 or 2 when the song turns General MIDI on (<c>F0 7E dev 09 01|03 F7</c>), the higher when
    /// it does both, or 0. Songs for other standards do it too, before their own reset.
    /// </summary>
    public static int Of(MidiSequence song)
    {
        int level = 0;
        foreach (MidiEvent e in song.Events)
        {
            if (e.Kind != MidiEventKind.SysEx) continue;
            ReadOnlySpan<byte> data = song.GetData(e);
            if (data.Length < 6 || data[0] != 0xF0 || data[1] != 0x7E || data[3] != 0x09) continue;
            if (data[4] == 0x03) return 2;
            if (data[4] == 0x01) level = 1;
        }
        return level;
    }
}

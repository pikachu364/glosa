using Glosa.Core.Playback;

namespace Glosa.Core.Emulation;

/// <summary>
/// Follows which tone each part of the connected module is on, for the performance monitor
/// to call it what the module does.
/// </summary>
/// <remarks>
/// Sits behind the emulation layer, so it sees the song as converted for the module and not
/// as written, which is what <see cref="PanelState"/> has. Nothing is changed on the way
/// through.
///
/// A bank only counts once a program change follows it, as on the machine. The parts are
/// written on the playback thread and read by the monitor, like the panel.
/// </remarks>
public sealed class ToneTracker : IEventSink
{
    /// <summary>MIDI channel of each GS part block: block 0 is the rhythm part on channel 10.</summary>
    private static readonly int[] BlockToChannel = [9, 0, 1, 2, 3, 4, 5, 6, 7, 8, 10, 11, 12, 13, 14, 15];

    private readonly IEventSink _output;
    private readonly PanelState _panel;
    private readonly byte _toneMap;
    private readonly Part[] _parts = new Part[IEventSink.PortCount * 16];

    private ToneNames? _names;
    private bool _startsGs;
    private byte _startsOnVoiceMap;
    private bool _gs;
    private byte _voiceMap;

    /// <param name="panel">Says which part listens to which channel (<see cref="PanelState.PartReceive"/>).</param>
    /// <param name="toneMap">The map the emulation layer keeps a Sound Canvas on, or 0.</param>
    internal ToneTracker(IEventSink output, PanelState panel, byte toneMap)
    {
        _output = output;
        _panel = panel;
        _toneMap = toneMap;
        for (int i = 0; i < _parts.Length; i++) _parts[i] = new Part();
        Reset();
    }

    private sealed class Part
    {
        public byte BankMsb;
        public byte BankLsb;

        /// <summary>TONE MAP-0 NUMBER: the map a CC#32 of 0 means. A reset leaves it.</summary>
        public byte Map0;

        public bool Rhythm;

        // The tone in force: the bank as it was when the program change came.
        public byte ToneMsb;
        public byte ToneLsb;
        public byte Program;
        public bool Selected;

        public void Select(byte program)
        {
            ToneMsb = BankMsb;
            ToneLsb = BankLsb;
            Program = program;
            Selected = true;
        }

        public void Reset(bool rhythm)
        {
            BankMsb = BankLsb = ToneMsb = ToneLsb = Program = 0;
            Selected = false;
            Rhythm = rhythm;
        }
    }

    /// <summary>
    /// Names the parts after a module's own tones, or after General MIDI's where
    /// <paramref name="names"/> is null.
    /// </summary>
    /// <param name="gs">Whether the player's reset puts an MU in its TG300B mode.</param>
    /// <param name="voiceMap">The Voice Map the player puts an MU on.</param>
    public void Use(ToneNames? names, bool gs, byte voiceMap)
    {
        _names = names;
        _startsGs = gs;
        _startsOnVoiceMap = voiceMap;
        Reset();
    }

    /// <summary>The name of the tone a part is on, or null when the module has no names.</summary>
    public string? Label(int port, int channel)
    {
        if (_names is not { } names) return null;
        Part part = _parts[port * 16 + channel];
        byte map = part.Map0 != 0 ? part.Map0 : _toneMap;
        return names.Label(new PartTone(part.ToneMsb, part.ToneLsb, part.Program, part.Rhythm, part.Selected),
                           new ToneMode(_gs, _voiceMap, map), channel);
    }

    /// <summary>Back to how the player's initialisation leaves the module.</summary>
    internal void Reset()
    {
        _gs = _startsGs;
        _voiceMap = _startsOnVoiceMap;
        foreach (Part part in _parts) part.Map0 = 0;
        ResetParts();
    }

    private void ResetParts()
    {
        for (int i = 0; i < _parts.Length; i++) _parts[i].Reset(rhythm: i % 16 == 9);
    }

    public void SendShort(int port, uint packedMessage)
    {
        if (_names is not null) Follow(port, packedMessage);
        _output.SendShort(port, packedMessage);
    }

    public void SendLong(int port, ReadOnlySpan<byte> sysEx)
    {
        if (_names is { } names) Watch(names.Family, port, sysEx);
        _output.SendLong(port, sysEx);
    }

    public void WaitUntilSent(int port) => _output.WaitUntilSent(port);

    public bool IsCable(int port) => _output.IsCable(port);

    private void Follow(int port, uint message)
    {
        uint kind = message & 0xF0;
        uint number = message >> 8 & 0x7F;
        if (kind != 0xC0 && !(kind == 0xB0 && number is 0x00 or 0x20)) return;

        // On ports A and B the message goes to the parts listening for it, as the panel has it.
        int source = port << 4 | (int)(message & 0x0F);
        if (source >= PanelState.ModuleParts)
        {
            Apply(_parts[source], message);
            return;
        }
        for (int i = 0; i < PanelState.ModuleParts; i++)
            if (_panel.PartReceive[i] == source) Apply(_parts[i], message);
    }

    private static void Apply(Part part, uint message)
    {
        byte data1 = (byte)(message >> 8 & 0x7F);
        byte data2 = (byte)(message >> 16 & 0x7F);
        if ((message & 0xF0) == 0xC0) part.Select(data1);
        else if (data1 == 0) part.BankMsb = data2;
        else part.BankLsb = data2;
    }

    /// <summary>Follows the exclusives that reset the machine or pick a part's tone.</summary>
    private void Watch(ToneFamily family, int port, ReadOnlySpan<byte> data)
    {
        // The CM-64 knows none of these.
        if (family == ToneFamily.Cm64 || data.Length < 6 || data[0] != 0xF0) return;

        // GM System On, and GM2's: F0 7E dev 09 01|03 F7.
        if (data[1] == 0x7E && data[3] == 0x09 && data[4] is 0x01 or 0x03)
        {
            _gs = false;
            ResetParts();
            return;
        }

        int end = data.IndexOf((byte)0xF7);
        if (end < 0) end = data.Length;

        // A GS DT1: F0 41 dev 42 12 address(3) data... sum F7.
        if (data.Length >= 11 && data[1] == 0x41 && data[3] == 0x42 && data[4] == 0x12)
        {
            int address = data[5] << 16 | data[6] << 8 | data[7];
            // GS Reset, and the SC-88's System Mode Set, which resets as well.
            if (address is 0x40007F or 0x00007F)
            {
                _gs = true;
                ResetParts();
                return;
            }
            for (int i = 8; i < end - 1; i++) WriteGs(port, address + i - 8, data[i]);
            return;
        }

        if (family != ToneFamily.Mu || data.Length < 9 || data[1] != 0x43 || (data[2] & 0xF0) != 0x10)
            return;

        int parameter = data[4] << 16 | data[5] << 8 | data[6];

        // Voice Map: F0 43 1n 49 00 00 12 vv F7.
        if (data[3] == 0x49 && parameter == 0x000012)
        {
            _voiceMap = data[7];
        }
        // XG System On, and All Parameter Reset.
        else if (data[3] == 0x4C && parameter is 0x00007E or 0x00007F)
        {
            _gs = false;
            ResetParts();
        }
        else if (data[3] == 0x4C)
        {
            for (int i = 7; i < end; i++) WriteXg(port, parameter + i - 7, data[i]);
        }
    }

    private void WriteGs(int port, int address, byte value)
    {
        // 50 xx xx is the other part group: port B's parts.
        int group = address >> 16;
        if (group == 0x50 && port < 2) port = 1;
        else if (group != 0x40) return;

        Part part = _parts[port * 16 + BlockToChannel[address >> 8 & 0x0F]];
        switch (address & 0x00F0FF)
        {
            case 0x001000: part.BankMsb = value; break;       // TONE NUMBER, CC#0
            case 0x001001: part.Select(value); break;         // TONE NUMBER, program
            case 0x001015: part.Rhythm = value != 0; break;   // USE FOR RHYTHM PART
            case 0x004000: part.BankLsb = value; break;       // TONE MAP NUMBER (= CC#32)
            case 0x004001: part.Map0 = value; break;          // TONE MAP-0 NUMBER
        }
    }

    private void WriteXg(int port, int address, byte value)
    {
        // Multi part: 08 nn xx, where the parts of port B are 10 and up.
        int number = address >> 8 & 0xFF;
        if (address >> 16 != 0x08 || number >= PanelState.ModuleParts) return;

        Part part = _parts[port < 2 ? number : port * 16 + (number & 0x0F)];
        switch (address & 0xFF)
        {
            case 0x01: part.BankMsb = value; break;
            case 0x02: part.BankLsb = value; break;
            case 0x03: part.Select(value); break;
            case 0x07: part.Rhythm = value != 0; break;       // PART MODE
        }
    }
}

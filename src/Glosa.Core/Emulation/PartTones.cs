using Glosa.Core.Playback;

namespace Glosa.Core.Emulation;

/// <summary>A tone or a drum set of the connected module, to put a part on.</summary>
/// <param name="BankMsb">CC#0 to send in front of the program change, or null where none is to be.</param>
/// <param name="BankLsb">CC#32, sent along with <paramref name="BankMsb"/>.</param>
/// <param name="Bank">The bank as a person is told it: empty for the capital one.</param>
public sealed record ToneChoice(byte? BankMsb, byte BankLsb, byte Program, string Name, string Bank, bool Rhythm)
{
    /// <summary>The program as the modules count it, from 1.</summary>
    public string Number => $"{Program + 1:000}";
}

/// <summary>
/// The tones the listener has picked by hand, by the port and channel they are sent on.
/// </summary>
/// <remarks>
/// A tone picked stays, whatever the song goes on to ask for, until it is let go of or another
/// song is loaded. Outlives the emulation layer, as <see cref="PartVolumes"/> does.
///
/// Set on the UI thread and read on the one that sends, so everything is under one lock.
/// </remarks>
public sealed class PartTones
{
    private sealed class Slot
    {
        public ToneChoice? Picked;

        /// <summary>Changed by hand, and the module has not been told.</summary>
        public bool Waiting;

        /// <summary>The module may have lost the tone: tell it before the next note.</summary>
        public bool Due;

        /// <summary>The tone picked that the module was last put on.</summary>
        public ToneChoice? Moved;
    }

    private readonly Lock _gate = new();

    /// <summary>Whether any slot may be <see cref="Slot.Waiting"/>: looked at all the time.</summary>
    private volatile bool _waiting;

    private readonly Slot[] _slots =
        [.. Enumerable.Range(0, IEventSink.PortCount * 16).Select(_ => new Slot())];

    private string? _module;

    /// <summary>Puts a channel on a tone, or gives it back to the song when null.</summary>
    public void Pick(int port, int channel, ToneChoice? tone)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            if (slot.Picked == tone) return;
            slot.Picked = tone;
            slot.Waiting = _waiting = true;
        }
    }

    /// <summary>The tone picked for a channel, or null where the song decides.</summary>
    public ToneChoice? Picked(int port, int channel)
    {
        lock (_gate) return _slots[port * 16 + channel].Picked;
    }

    /// <summary>Gives every channel back to the song, for another one. Sends nothing.</summary>
    public void Clear()
    {
        lock (_gate)
            foreach (Slot slot in _slots)
            {
                slot.Picked = null;
                slot.Waiting = slot.Due = false;
            }
    }

    /// <summary>Says which module is connected: the tones of one are not those of another.</summary>
    internal void For(string? module)
    {
        if (_module != module) Clear();
        _module = module;
    }

    /// <summary>The module may have been put back to tones of its own (<see cref="PartVolumes.Doubt"/>).</summary>
    internal void Doubt()
    {
        lock (_gate)
            foreach (Slot slot in _slots) slot.Due |= slot.Picked is not null;
    }

    /// <summary>Whether a tone picked has to go out ahead of a note on this channel.</summary>
    internal bool IsDue(int port, int channel)
    {
        lock (_gate) return _slots[port * 16 + channel] is { Due: true } or { Waiting: true };
    }

    /// <summary>The first channel changed by hand that the module has not been told of.</summary>
    internal (int Port, int Channel)? FirstWaiting()
    {
        if (!_waiting) return null;
        lock (_gate)
        {
            int at = Array.FindIndex(_slots, slot => slot.Waiting);
            _waiting = at >= 0;
            return at < 0 ? null : (at / 16, at % 16);
        }
    }

    /// <summary>The tone to put a channel on now, or null for the song's own.</summary>
    internal ToneChoice? Take(int port, int channel)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            slot.Waiting = slot.Due = false;
            return slot.Moved = slot.Picked;
        }
    }

    /// <summary>
    /// The channels the module was left on a tone picked by hand, for putting them back. What
    /// is still picked goes out again before the next note.
    /// </summary>
    public IReadOnlyList<(int Port, int Channel, ToneChoice Tone)> TakeMoved()
    {
        lock (_gate)
        {
            var moved = new List<(int, int, ToneChoice)>();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Moved is not { } tone) continue;
                _slots[i].Moved = null;
                _slots[i].Due = _slots[i].Picked is not null;
                moved.Add((i / 16, i % 16, tone));
            }
            return moved;
        }
    }
}

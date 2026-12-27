using Glosa.Core.Playback;

namespace Glosa.Core.Emulation;

/// <summary>
/// The volumes the listener has set by hand, by the port and channel they are sent on.
/// </summary>
/// <remarks>
/// A volume set by hand stands in for every CC#7 the song sends there, until it is let go of
/// or another song is loaded. Outlives the emulation layer, which is built anew for each song.
///
/// Set on the UI thread and read on the one that sends, so everything is under one lock.
/// </remarks>
public sealed class PartVolumes
{
    /// <summary>What a module's part is at when nothing has said otherwise.</summary>
    public const int Default = 100;

    private const int None = -1;

    private sealed class Slot
    {
        public int Held = None;

        /// <summary>Changed by hand, and the module has not been told.</summary>
        public bool Waiting;

        /// <summary>The module may have lost the volume held: tell it before the next note.</summary>
        public bool Due;

        /// <summary>The module was last told a volume set by hand.</summary>
        public bool Moved;
    }

    private readonly Lock _gate = new();

    /// <summary>Whether any slot may be <see cref="Slot.Waiting"/>: looked at all the time.</summary>
    private volatile bool _waiting;

    private readonly Slot[] _slots =
        [.. Enumerable.Range(0, IEventSink.PortCount * 16).Select(_ => new Slot())];

    /// <summary>The volume held on a channel, or null where the song decides.</summary>
    public int? Held(int port, int channel)
    {
        lock (_gate) return _slots[port * 16 + channel].Held is >= 0 and int held ? held : null;
    }

    /// <summary>Holds a channel at <paramref name="volume"/>, or with null gives it back to the song.</summary>
    public void Hold(int port, int channel, int? volume)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            int held = volume is { } value ? Math.Clamp(value, 0, 127) : None;
            if (slot.Held == held) return;
            slot.Held = held;
            slot.Waiting = _waiting = true;
        }
    }

    /// <summary>Gives every channel back to the song, for another one. Sends nothing.</summary>
    public void Clear()
    {
        lock (_gate)
            foreach (Slot slot in _slots)
            {
                slot.Held = None;
                slot.Waiting = slot.Due = false;
            }
    }

    /// <summary>
    /// The module may have been put back to volumes of its own: every volume held is sent
    /// again before the next note on its channel.
    /// </summary>
    /// <remarks>
    /// Not at once: a module takes nothing for a while after a reset, and it is the song that
    /// leaves the time for it.
    /// </remarks>
    internal void Doubt()
    {
        lock (_gate)
            foreach (Slot slot in _slots) slot.Due |= slot.Held >= 0;
    }

    /// <summary>The volume to send in place of the song's own <paramref name="volume"/>.</summary>
    internal int InPlaceOf(int port, int channel, int volume)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            slot.Waiting = slot.Due = false;
            slot.Moved = slot.Held >= 0;
            return slot.Moved ? slot.Held : volume;
        }
    }

    /// <summary>Whether a volume held has to go out ahead of a note on this channel.</summary>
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

    /// <summary>
    /// The channels the module was left on a volume set by hand, for putting them back to
    /// <see cref="Default"/>. What is still held goes out again before the next note.
    /// </summary>
    public IReadOnlyList<(int Port, int Channel)> TakeMoved()
    {
        lock (_gate)
        {
            var moved = new List<(int, int)>();
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Moved) continue;
                _slots[i].Moved = false;
                _slots[i].Due = _slots[i].Held >= 0;
                moved.Add((i / 16, i % 16));
            }
            return moved;
        }
    }
}

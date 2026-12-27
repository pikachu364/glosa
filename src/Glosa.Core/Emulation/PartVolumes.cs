using Glosa.Core.Playback;

namespace Glosa.Core.Emulation;

/// <summary>
/// The volumes the listener has set by hand, by the port and channel they are sent on.
/// </summary>
/// <remarks>
/// A volume set by hand sets a proportion: where the song goes on to change its own, the part
/// follows, as much softer or louder as it was made. A part that is fixed (<see cref="Fix"/>)
/// stays at its number instead. Either way until it is let go of or another song is loaded. Outlives the emulation layer, which is built anew for each song.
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
        /// <summary>The volume set by hand.</summary>
        public int Held = None;

        /// <summary>The song's volume when it was, which <see cref="Held"/> is a proportion of.</summary>
        public int Song;

        /// <summary>Whether it stays at <see cref="Frozen"/>, whatever the song does.</summary>
        public bool Fixed;

        public int Frozen;

        /// <summary>Whether the song's own volume does not go through as it is.</summary>
        public bool Ours => Fixed || Held >= 0;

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

    /// <summary>
    /// Fixes a channel at the volume it is at now, set by hand or not, or lets it go again: to
    /// its proportion to the song's when it was set by hand, else to the song's own.
    /// </summary>
    /// <param name="song">The volume the song has the channel at.</param>
    public void Fix(int port, int channel, bool on, int song)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            if (slot.Fixed == on) return;
            if (on) slot.Frozen = slot.Held < 0 ? song : InProportion(slot, song);
            slot.Fixed = on;
            slot.Waiting = _waiting = true;
        }
    }

    /// <summary>Whether a channel is fixed (<see cref="Fix"/>).</summary>
    public bool IsFixed(int port, int channel)
    {
        lock (_gate) return _slots[port * 16 + channel].Fixed;
    }

    /// <summary>
    /// The volume a channel set by hand or fixed is at while the song has it at <paramref name="song"/>,
    /// or null where the song decides.
    /// </summary>
    public int? Held(int port, int channel, int song)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            return slot.Ours ? At(slot, song) : null;
        }
    }

    /// <summary>Sets a channel to <paramref name="volume"/> while the song has it at <paramref name="song"/>.</summary>
    public void Hold(int port, int channel, int volume, int song)
    {
        volume = Math.Clamp(volume, 0, 127);
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            if (slot.Held == volume && slot.Song == song && slot.Frozen == volume) return;
            slot.Held = slot.Frozen = volume;
            slot.Song = song;
            slot.Waiting = _waiting = true;
        }
    }

    /// <summary>Gives a channel back to the song, fixed or not.</summary>
    public void Release(int port, int channel)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            if (!slot.Ours) return;
            slot.Held = None;
            slot.Fixed = false;
            slot.Waiting = _waiting = true;
        }
    }

    private static int At(Slot slot, int song) => slot.Fixed ? slot.Frozen : InProportion(slot, song);

    /// <remarks>
    /// Set while the song had the part silent, there is nothing to be a proportion of: it is at
    /// what was set for as long as that lasts, and then counts as set against <see cref="Default"/>.
    /// </remarks>
    private static int InProportion(Slot slot, int song)
    {
        if (song == slot.Song) return slot.Held;
        int of = slot.Song > 0 ? slot.Song : Default;
        return Math.Min(127, (song * slot.Held + of / 2) / of);
    }

    /// <summary>Gives every channel back to the song, for another one. Sends nothing.</summary>
    public void Clear()
    {
        lock (_gate)
            foreach (Slot slot in _slots)
            {
                slot.Held = None;
                slot.Fixed = false;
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
            foreach (Slot slot in _slots) slot.Due |= slot.Ours;
    }

    /// <summary>The volume to send in place of the song's own <paramref name="volume"/>.</summary>
    internal int InPlaceOf(int port, int channel, int volume)
    {
        lock (_gate)
        {
            Slot slot = _slots[port * 16 + channel];
            slot.Waiting = slot.Due = false;
            slot.Moved = slot.Ours;
            return slot.Moved ? At(slot, volume) : volume;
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
                _slots[i].Due = _slots[i].Ours;
                moved.Add((i / 16, i % 16));
            }
            return moved;
        }
    }
}

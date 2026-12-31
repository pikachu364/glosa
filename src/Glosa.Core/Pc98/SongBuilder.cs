using System.Numerics;

namespace Glosa.Core.Pc98;

/// <summary>The share of a gradual tempo change covered in each tick, as a fraction.</summary>
internal readonly record struct TempoSpeed(int Share, int Whole);

/// <summary>Gathers what a sequencer's own song data says and writes it as an SMF.</summary>
/// <remarks>
/// These sequencers write a note as a key, the step to the next event and a gate time, so
/// note ends are worked out here. A key struck while the same track still holds it is not
/// struck again: it carries on for the new gate, which is how they tie notes.
/// </remarks>
internal sealed class SongBuilder(int ticksPerQuarter, int tempo, int maxTempo)
{
    private const int MinTempo = 10;

    private readonly record struct Message(long Tick, int Order, byte[] Bytes);
    private readonly record struct TempoChange(long Tick, int Tempo, TempoSpeed Speed);

    private readonly List<Message> _conductor = [];
    private readonly List<TempoChange> _tempi = [];
    private readonly List<Part> _parts = [];

    /// <summary>What one more event costs is taken from this, so runaway loops stop.</summary>
    private int _steps = 2_000_000;

    /// <summary>
    /// What the system exclusive messages may come to, in bytes. A song calls for one by
    /// number, so a small file can ask for a long one thousands of times over.
    /// </summary>
    private int _exclusiveBytes = 16 * 1024 * 1024;

    public void Step()
    {
        if (--_steps < 0) throw new InvalidDataException(Strings.RcpLoopTooLarge);
    }

    public void Title(ReadOnlySpan<byte> text)
    {
        text = Clean(text);
        if (text.Length > 0) _conductor.Add(new Message(0, 0, Meta(0x03, text)));
    }

    public void Meter(long tick, int numerator, int denominator)
    {
        if (numerator is < 1 or > 32 || denominator is < 1 or > 64 || !BitOperations.IsPow2(denominator)) return;
        _conductor.Add(new Message(tick, 0,
            Meta(0x58, [(byte)numerator, (byte)BitOperations.Log2((uint)denominator), 24, 8])));
    }

    /// <summary>Sets the tempo in quarter notes a minute.</summary>
    /// <param name="speed">How gradually; at once when left out.</param>
    public void Tempo(long tick, int value, TempoSpeed speed = default)
        => _tempi.Add(new TempoChange(tick, Math.Clamp(value, MinTempo, maxTempo), speed));

    /// <summary>Sets a tempo given in 64ths of the song's own.</summary>
    public void ScaledTempo(long tick, int value, TempoSpeed speed = default)
        => Tempo(tick, (tempo * value + 32) / 64, speed);

    /// <param name="channel">0-15, and 16-31 for the second port.</param>
    /// <param name="muted">Whether only its length and tempo changes count.</param>
    public Part AddPart(int channel, ReadOnlySpan<byte> name, bool muted = false)
    {
        var part = new Part(this, channel, Clean(name).ToArray(), muted);
        _parts.Add(part);
        return part;
    }

    /// <summary>One track of the song, written at its own pace.</summary>
    internal sealed class Part(SongBuilder song, int channel, byte[] name, bool muted)
    {
        private const int EndOrder = 0, EventOrder = 1;

        private readonly record struct Held(byte Status, byte Key, long End);

        private readonly List<Held> _held = [];
        private readonly int _firstChannel = channel;

        public List<(long Tick, int Order, int Port, byte[] Bytes)> Events { get; } = [];
        public byte[] Name => name;
        public int FirstChannel => _firstChannel;

        /// <summary>The channel now in effect.</summary>
        public int Channel { get; private set; } = channel;

        public long Now { get; private set; }

        public void Wait(int ticks)
        {
            song.Step();
            Now += ticks;
        }

        /// <summary>Moves to another channel of the same port, letting go of held notes.</summary>
        public void MoveTo(int channel)
        {
            Finish(long.MaxValue, Now);
            Channel = Channel & 0x10 | channel & 0x0F;
        }

        public void Send(int kind, params ReadOnlySpan<byte> values)
        {
            var bytes = new byte[values.Length + 1];
            bytes[0] = (byte)(kind & 0xF0 | Channel & 0x0F);
            for (int i = 0; i < values.Length; i++) bytes[i + 1] = (byte)(values[i] & 0x7F);
            Add(Now, EventOrder, bytes);
        }

        public void SysEx(ReadOnlySpan<byte> body)
        {
            if (muted) return;
            if ((song._exclusiveBytes -= body.Length) < 0)
                throw new InvalidDataException(Strings.SequencerTooLarge);

            using var bytes = new MemoryStream();
            bytes.WriteByte(0xF0);
            WriteLength(bytes, body.Length + 1);
            bytes.Write(body);
            bytes.WriteByte(0xF7);
            Add(Now, EventOrder, bytes.ToArray());
        }

        /// <summary>A Roland "data set" message: device and model, then address and data.</summary>
        public void Roland(int device, int model, params ReadOnlySpan<byte> addressAndData)
            => WithChecksum([0x41, (byte)device, (byte)model, 0x12], addressAndData);

        /// <summary>A message whose checksum covers <paramref name="summed"/>.</summary>
        public void WithChecksum(ReadOnlySpan<byte> head, ReadOnlySpan<byte> summed)
        {
            var body = new byte[head.Length + summed.Length + 1];
            head.CopyTo(body);
            int sum = 0;
            for (int i = 0; i < summed.Length; i++)
                sum += body[head.Length + i] = (byte)(summed[i] & 0x7F);
            body[^1] = (byte)(-sum & 0x7F);
            for (int i = 0; i < head.Length; i++) body[i] &= 0x7F;
            SysEx(body);
        }

        /// <summary>Goes to a tick, for data that says when rather than how much later.</summary>
        public void MoveTime(long tick) => Now = Math.Max(Now, tick);

        /// <summary>Plays a note whose end is its own, with no tying.</summary>
        public void Struck(int key, int gate, int velocity)
        {
            byte status = (byte)(0x90 | Channel & 0x0F);
            Add(Now, EventOrder, [status, (byte)key, (byte)Math.Min(velocity, 127)]);
            _held.Add(new Held(status, (byte)key, Now + gate));
        }

        public void Note(int key, int gate, int velocity)
        {
            Finish(Now, Now);
            byte status = (byte)(0x90 | Channel & 0x0F);
            int held = _held.FindIndex(note => note.Key == key);
            if (held >= 0)
            {
                _held[held] = _held[held] with { End = Now + gate };
                return;
            }
            Struck(key & 0x7F, gate, velocity);
        }

        private void Add(long tick, int order, byte[] bytes)
        {
            if (!muted) Events.Add((tick, order, Channel >> 4 & 1, bytes));
        }

        /// <summary>Ends the notes due by <paramref name="due"/>, none later than <paramref name="latest"/>.</summary>
        public void Finish(long due, long latest)
        {
            for (int i = 0; i < _held.Count;)
            {
                Held note = _held[i];
                if (note.End > due) { i++; continue; }
                Add(Math.Min(note.End, latest), EndOrder, [note.Status, note.Key, 0]);
                _held.RemoveAt(i);
            }
        }
    }

    public byte[] Build()
    {
        long end = _parts.Count == 0 ? 0 : _parts.Max(part => part.Now);
        foreach (Part part in _parts) part.Finish(long.MaxValue, end);
        // A song of nothing but system exclusives sets up a module, so it counts.
        if (_parts.All(part => part.Events.Count == 0))
            throw new InvalidDataException(Strings.SequencerNoNotes);

        WriteTempi(end);
        var tracks = new List<List<Message>> { _conductor };

        // Tracks that share a channel are written as one, so that where one's note ends just
        // as another's begins, the end still goes first.
        foreach (var group in _parts.Where(part => part.Events.Count > 0).GroupBy(part => part.FirstChannel))
        {
            var track = new List<Message>();
            byte[]? name = group.Select(part => part.Name).FirstOrDefault(text => text.Length > 0);
            if (name is not null) track.Add(new Message(0, -1, Meta(0x03, name)));

            int port = 0;
            foreach (var e in group.SelectMany(part => part.Events).OrderBy(e => e.Tick).ThenBy(e => e.Order))
            {
                if (e.Port != port) track.Add(new Message(e.Tick, 0, Meta(0x21, [(byte)(port = e.Port)])));
                track.Add(new Message(e.Tick, 0, e.Bytes));
            }
            tracks.Add(track);
        }

        using var output = new MemoryStream();
        output.Write("MThd"u8);
        Write32(output, 6);
        output.Write([0, 1, (byte)(tracks.Count >> 8), (byte)tracks.Count,
                      (byte)(ticksPerQuarter >> 8), (byte)ticksPerQuarter]);
        for (int i = 0; i < tracks.Count; i++) WriteTrack(output, tracks[i], i == 0 ? end : 0);
        return output.ToArray();
    }

    private void WriteTempi(long end)
    {
        int current = Math.Max(tempo, MinTempo);
        AddTempo(0, current);

        TempoChange[] changes = [.. _tempi.OrderBy(change => change.Tick)];
        for (int i = 0; i < changes.Length; i++)
        {
            TempoChange change = changes[i];
            if (change.Speed.Share <= 0)
            {
                if (change.Tempo != current) AddTempo(change.Tick, change.Tempo);
                current = change.Tempo;
                continue;
            }

            // A gradual change runs until it arrives, or the next change takes over.
            long until = i + 1 < changes.Length ? changes[i + 1].Tick : end;
            int from = current, difference = change.Tempo - from;
            for (long tick = change.Tick + 1; tick <= until && current != change.Tempo; tick++)
            {
                long covered = Math.Min((tick - change.Tick) * change.Speed.Share, change.Speed.Whole);
                int now = from + (int)(difference * covered / change.Speed.Whole);
                if (now != current) AddTempo(tick, now);
                current = now;
            }
        }
    }

    private void AddTempo(long tick, int value)
    {
        int us = 60_000_000 / value;
        _conductor.Add(new Message(tick, 1, Meta(0x51, [(byte)(us >> 16), (byte)(us >> 8), (byte)us])));
    }

    /// <summary>Fixed-length text without what follows its zero, or the spaces that pad it.</summary>
    private static ReadOnlySpan<byte> Clean(ReadOnlySpan<byte> text)
    {
        int zero = text.IndexOf((byte)0);
        return (zero < 0 ? text : text[..zero]).Trim((byte)' ');
    }

    private static byte[] Meta(byte type, ReadOnlySpan<byte> data) => [0xFF, type, (byte)data.Length, .. data];

    private static void WriteTrack(Stream output, List<Message> messages, long end)
    {
        using var body = new MemoryStream();
        long previous = 0;
        foreach (Message message in messages.OrderBy(m => m.Tick).ThenBy(m => m.Order))
        {
            WriteLength(body, message.Tick - previous);
            body.Write(message.Bytes);
            previous = message.Tick;
        }
        WriteLength(body, Math.Max(0, end - previous));
        body.Write([0xFF, 0x2F, 0]);
        output.Write("MTrk"u8);
        Write32(output, (int)body.Length);
        body.WriteTo(output);
    }

    private static void Write32(Stream output, int value)
        => output.Write([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);

    private static void WriteLength(Stream output, long value)
    {
        for (int shift = 21; shift > 0; shift -= 7)
            if (value >> shift != 0) output.WriteByte((byte)(value >> shift & 0x7F | 0x80));
        output.WriteByte((byte)(value & 0x7F));
    }
}

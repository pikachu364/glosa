using CommunityToolkit.Mvvm.ComponentModel;
using Glosa.App.Controls;
using Glosa.Core.Emulation;

namespace Glosa.App.ViewModels;

/// <summary>
/// One part in the performance monitor: what the song has done to it. The volume can be
/// set by hand as well.
/// </summary>
public sealed partial class PartRowViewModel : ViewModelBase
{
    private readonly DisplayPart _part;
    private readonly PanelState _panel;
    private readonly PartVolumes _volumes;
    private readonly ToneTracker _tones;
    private bool _refreshing;

    public PartRowViewModel(int port, int channel, PanelState panel, PartVolumes volumes, ToneTracker tones)
    {
        Port = port;
        Channel = channel;
        _panel = panel;
        _part = panel.Part(port, channel);
        _volumes = volumes;
        _tones = tones;
        Refresh();
    }

    public int Port { get; }

    public int Channel { get; }

    public string Label => $"{PortLetter(Port)}{Channel + 1:00}";

    public static string PortLetter(int port) => ((char)('A' + port)).ToString();

    /// <summary>Whether the part is drums.</summary>
    public bool IsRhythm => _part.Rhythm;

    public byte[] Notes => _part.ShownNotes;

    public byte[] Velocity => _part.NoteVelocity;

    /// <summary>The tone the part is on: the one picked by hand, or the song's.</summary>
    [ObservableProperty]
    public partial string Instrument { get; set; } = string.Empty;

    /// <summary>Whether the tone was picked by hand.</summary>
    [ObservableProperty]
    public partial bool ToneHeld { get; set; }

    /// <summary>
    /// The module's own name for the tone the song has the part on, or General MIDI's for what
    /// the song asks.
    /// </summary>
    public string SongTone => _tones.Label(Port, Channel)
        ?? GeneralMidi.PartLabel(_part.BankMsb, _part.BankLsb, _part.Program, _part.Rhythm);

    public string Module => _tones.Module;

    public IReadOnlyList<ToneChoice> Tones => _tones.Choices(Port, Channel);

    public ToneChoice? PickedTone => _tones.Picked(Port, Channel);

    /// <summary>Puts the part on a tone whatever the song asks for, or back on the song's when null.</summary>
    public void PickTone(ToneChoice? tone)
    {
        _tones.Pick(Port, Channel, tone);
        ShowTone();
    }

    private void ShowTone()
    {
        ToneChoice? picked = PickedTone;
        Instrument = picked?.Name ?? SongTone;
        ToneHeld = picked is not null;
    }

    /// <summary>
    /// The volume the part is at. Set from the monitor, it stands in for the song's, as
    /// <see cref="PartVolumes"/> has it, until <see cref="FollowSong"/> or another song.
    /// </summary>
    /// <remarks>
    /// Not a whole number, so that a slider dragged finely keeps its place between two. Goes to
    /// the channel the part listens to, so parts sharing one move together.
    /// </remarks>
    [ObservableProperty]
    public partial double Volume { get; set; }

    /// <summary>Whether <see cref="Volume"/> stays at its number, whatever the song does.</summary>
    [ObservableProperty]
    public partial bool VolumeFixed { get; set; }

    partial void OnVolumeFixedChanged(bool value)
    {
        if (_refreshing || _panel.Source(Port, Channel) is not var (port, channel)) return;
        _volumes.Fix(port, channel, value, _panel.VolumeOn(port, channel));
        ShowVolume();
    }

    /// <summary>Whether <see cref="Volume"/> was set by hand, or fixed.</summary>
    [ObservableProperty]
    public partial bool VolumeHeld { get; set; }

    partial void OnVolumeChanged(double value)
    {
        if (_refreshing || _panel.Source(Port, Channel) is not var (port, channel)) return;
        _volumes.Hold(port, channel, Whole(value), _panel.VolumeOn(port, channel));
        VolumeHeld = true;
    }

    /// <summary>Gives the volume back to the song.</summary>
    public void FollowSong()
    {
        if (_panel.Source(Port, Channel) is var (port, channel)) _volumes.Release(port, channel);
        ShowVolume();
    }

    private void ShowVolume()
    {
        int? held = _panel.Source(Port, Channel) is var (port, channel)
            ? _volumes.Held(port, channel, _panel.VolumeOn(port, channel)) : null;
        VolumeHeld = held is not null;
        int volume = held ?? _part.VolumeInForce;

        _refreshing = true;
        if (Whole(Volume) != volume) Volume = volume;
        VolumeFixed = _panel.Source(Port, Channel) is var (at, on) && _volumes.IsFixed(at, on);
        _refreshing = false;
    }

    private readonly NeedleMotion _motion = new();

    /// <summary>Where the part's meter points, 0 to 127.</summary>
    [ObservableProperty]
    public partial double Needle { get; set; }

    /// <summary>Moves <see cref="Needle"/> on by <paramref name="elapsedMs"/> milliseconds.</summary>
    /// <remarks>
    /// The meter is beside the slider, so it goes by the volume shown there, at once.
    /// </remarks>
    public void MoveNeedle(int elapsedMs)
    {
        double volume = Whole(VolumeHeld ? Volume : _part.VolumeInForce) / 127.0;
        double At(int level) => level * volume;
        Needle = _motion.Move(At(_part.TakeStruck()), At(_panel.FullLevelOf(_part)), elapsedMs);
    }

    private int _keysShown;

    /// <summary>Has the keyboard drawn again if a key on it has moved.</summary>
    public void MoveKeys()
    {
        if (_keysShown == _part.ShownRevision) return;
        _keysShown = _part.ShownRevision;
        Revision++;
    }

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);

    [ObservableProperty]
    public partial int Pan { get; set; } = 0x40;

    [ObservableProperty]
    public partial int Expression { get; set; }

    [ObservableProperty]
    public partial int Sounding { get; set; }

    [ObservableProperty]
    public partial int ReverbSend { get; set; }

    [ObservableProperty]
    public partial int ChorusSend { get; set; }

    [ObservableProperty]
    public partial bool Rhythm { get; set; }

    [ObservableProperty]
    public partial int Revision { get; set; }

    /// <summary>
    /// Fades the parts the song never touches. They stay on the list, as a module shows all
    /// sixteen whether or not they are in use.
    /// </summary>
    public double RowOpacity =>
        _part.NotesPlayed > 0 || _part.Volume > 0 || _part.Program > 0 ? 1.0 : 0.4;

    public void Refresh()
    {
        ShowTone();
        ShowVolume();
        Pan = _part.Panpot;
        Expression = _part.Expression;
        Sounding = _part.Sounding;
        ReverbSend = _part.ReverbSend;
        ChorusSend = _part.ChorusSend;
        Rhythm = _part.Rhythm;

        Revision++;
        OnPropertyChanged(nameof(RowOpacity));
    }
}

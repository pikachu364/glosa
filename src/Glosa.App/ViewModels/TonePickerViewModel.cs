using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Glosa.Core.Emulation;

namespace Glosa.App.ViewModels;

/// <summary>The list a part's tone is picked from. What is picked is heard at once.</summary>
public sealed partial class TonePickerViewModel : ViewModelBase
{
    private readonly PartRowViewModel _part;
    private readonly IReadOnlyList<ToneChoice> _all;

    /// <summary>The tone in force, which the arrow keys go on from: picked, or the song's.</summary>
    private ToneChoice? _at;

    private bool _filling;

    public TonePickerViewModel(PartRowViewModel part)
    {
        _part = part;
        _all = part.Tones;
        Shown = _all;
        SongTone = string.Format(Strings.MonitorToneSong, part.SongTone);
        Title = string.Format(part.Rhythm ? Strings.MonitorDrumsOf : Strings.MonitorToneOf, part.Label, part.Module);
        _at = part.PickedTone ?? SongsOwn();
        Fill();
    }

    public string Title { get; }

    public string SongTone { get; }

    [ObservableProperty]
    public partial string Find { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<ToneChoice> Shown { get; set; }

    /// <summary>The line marked: the tone picked by hand, where it is on the list.</summary>
    [ObservableProperty]
    public partial ToneChoice? Marked { get; set; }

    /// <summary>The line to have in sight.</summary>
    public ToneChoice? InSight => _at is { } at && Shown.Contains(at) ? at : Shown.FirstOrDefault();

    partial void OnFindChanged(string value) => Fill();

    partial void OnMarkedChanged(ToneChoice? value)
    {
        if (_filling || value is null) return;
        _at = value;
        _part.PickTone(value);
    }

    /// <summary>Puts the part on the tone <paramref name="lines"/> further down the list.</summary>
    public void Step(int lines)
    {
        if (Shown.Count == 0) return;
        int at = _at is { } tone ? Shown.ToList().IndexOf(tone) : -1;
        Marked = Shown[at < 0 ? 0 : Math.Clamp(at + lines, 0, Shown.Count - 1)];
    }

    public void FollowSong()
    {
        _part.PickTone(null);
        _at = SongsOwn();
        Mark();
    }

    private ToneChoice? SongsOwn() => _all.FirstOrDefault(tone => tone.Name == _part.SongTone);

    private void Fill()
    {
        string find = Find.Normalize(NormalizationForm.FormKC).Trim();
        _filling = true;
        Shown = find.Length == 0 ? _all : [.. _all.Where(tone => Fits(tone, find))];
        _filling = false;
        Mark();
    }

    /// <summary>A number is the program's, and may be part of a name as well (TR-808).</summary>
    private static bool Fits(ToneChoice tone, string find)
        => tone.Name.Contains(find, StringComparison.OrdinalIgnoreCase)
           || int.TryParse(find, out int number) && number == tone.Program + 1;

    private void Mark()
    {
        _filling = true;
        Marked = _part.PickedTone is { } picked && Shown.Contains(picked) ? picked : null;
        _filling = false;
    }
}

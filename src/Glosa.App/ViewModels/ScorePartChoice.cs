using CommunityToolkit.Mvvm.ComponentModel;
using Glosa.Core.Notation;

namespace Glosa.App.ViewModels;

/// <summary>A part of the song that can be shown as sheet music, and whether it is.</summary>
public sealed partial class ScorePartChoice(ScorePart part, bool isShown, Action changed) : ViewModelBase
{
    public ScorePart Part { get; } = part;

    public string Label { get; } = $"{PartRowViewModel.PortLetter(part.Port)}{part.Channel + 1:00}";

    /// <summary>The tone the part is on, as the monitor names it.</summary>
    [ObservableProperty]
    public partial string Tone { get; set; } = string.Empty;

    /// <summary>Whether the part has pitches: one the song has made into drums does not.</summary>
    [ObservableProperty]
    public partial bool IsMelodic { get; set; } = true;

    [ObservableProperty]
    public partial bool IsShown { get; set; } = isShown;

    partial void OnIsShownChanged(bool value) => changed();

    partial void OnIsMelodicChanged(bool value) => changed();

    public void Refresh(PartRowViewModel row) => (Tone, IsMelodic) = (row.Instrument, !row.IsRhythm);
}

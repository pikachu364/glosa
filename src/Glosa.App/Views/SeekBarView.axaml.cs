using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Glosa.App.ViewModels;

namespace Glosa.App.Views;

/// <summary>The bar that shows where the song is and moves it.</summary>
public partial class SeekBarView : UserControl
{
    public SeekBarView() => AvaloniaXamlLoader.Load(this);

    private MainViewModel? Model => DataContext as MainViewModel;

    /// <summary>
    /// Holds a seek back until the thumb is let go.
    /// </summary>
    /// <remarks>
    /// Seeking to every point a drag passes over would push that much of the song down the
    /// cable, so the drag moves only the reading and the seek happens once, on release.
    ///
    /// Told from the pointer rather than from the value, which the display tick writes too.
    /// Tunnelling, because the slider handles the press itself.
    /// </remarks>
    private void OnSeekBarLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Slider bar) return;

        // Removed first: the handler would otherwise be added again on every reload.
        bar.RemoveHandler(PointerPressedEvent, OnSeekPressed);
        bar.RemoveHandler(PointerReleasedEvent, OnSeekReleased);
        bar.RemoveHandler(PointerCaptureLostEvent, OnSeekCaptureLost);
        bar.RemoveHandler(KeyDownEvent, OnSeekKeyDown);
        bar.RemoveHandler(KeyUpEvent, OnSeekKeyUp);

        bar.AddHandler(PointerPressedEvent, OnSeekPressed, RoutingStrategies.Tunnel);
        bar.AddHandler(PointerReleasedEvent, OnSeekReleased, RoutingStrategies.Tunnel);
        bar.AddHandler(PointerCaptureLostEvent, OnSeekCaptureLost, RoutingStrategies.Tunnel);
        bar.AddHandler(KeyDownEvent, OnSeekKeyDown, RoutingStrategies.Tunnel);
        bar.AddHandler(KeyUpEvent, OnSeekKeyUp, RoutingStrategies.Tunnel);
    }

    private void OnSeekPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Model is { } model) model.Scrubbing = true;
    }

    private void OnSeekReleased(object? sender, PointerReleasedEventArgs e) => TakeSeek();

    /// <summary>The drag ending some other way than by letting go, which counts the same.</summary>
    private void OnSeekCaptureLost(object? sender, PointerCaptureLostEventArgs e) => TakeSeek();

    /// <summary>
    /// Moves the seek bar with the arrow keys, which also has to end in a seek.
    /// </summary>
    /// <remarks>
    /// The slider moves its own value on a key; without this the tick would simply put the
    /// thumb back where playback is, and the key would look broken.
    /// </remarks>
    private void OnSeekKeyDown(object? sender, KeyEventArgs e)
    {
        if (Model is { } model) model.Scrubbing = true;
    }

    private void OnSeekKeyUp(object? sender, KeyEventArgs e) => TakeSeek();

    private void TakeSeek()
    {
        if (Model is not { Scrubbing: true } model) return;

        model.Scrubbing = false;
        model.SeekToThumb();
    }
}

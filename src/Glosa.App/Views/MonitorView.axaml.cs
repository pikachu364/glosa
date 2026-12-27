using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.VisualTree;
using Glosa.App.ViewModels;

namespace Glosa.App.Views;

public partial class MonitorView : UserControl
{
    /// <summary>The room sixteen parts take at their own size.</summary>
    private static readonly Size Natural = new(700, 500);

    private readonly LayoutTransformControl _zoom;

    public MonitorView()
    {
        AvaloniaXamlLoader.Load(this);
        _zoom = this.FindControl<LayoutTransformControl>("Zoom")!;
        SizeChanged += (_, e) => Fit(e.NewSize);
        AddHandler(PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
    }

    /// <summary>A double click on a part's slider gives its volume back to the song.</summary>
    /// <remarks>
    /// Seen here rather than as DoubleTapped, which is not raised when the first click has
    /// brought the thumb under the pointer: the second is then on something else.
    /// </remarks>
    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 2 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            || (e.Source as Visual)?.FindAncestorOfType<Slider>(includeSelf: true)?.DataContext
               is not PartRowViewModel part) return;
        part.FollowSong();
        e.Handled = true;
    }

    private void Fit(Size room)
    {
        double zoom = ZoomFor(room);
        if (_zoom.LayoutTransform is ScaleTransform now && now.ScaleX == zoom) return;
        _zoom.LayoutTransform = zoom == 1 ? null : new ScaleTransform(zoom, zoom);
    }

    /// <summary>
    /// How much larger than their own size the parts are shown: as much as leaves sixteen of
    /// them in sight, and never smaller, as they scroll.
    /// </summary>
    internal static double ZoomFor(Size room)
        => Math.Max(1, Math.Min(room.Width / Natural.Width, room.Height / Natural.Height));
}

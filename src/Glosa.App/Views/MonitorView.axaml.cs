using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Glosa.App.ViewModels;

namespace Glosa.App.Views;

public partial class MonitorView : UserControl
{
    /// <summary>The room sixteen parts take at their own size.</summary>
    private static readonly Size Natural = new(700, 500);

    /// <summary>What is above the parts when they are meters, the least a meter's box takes and what is between two.</summary>
    private const double MetersTop = 38, LeastMeterHeight = 200, MeterGap = 4;

    /// <summary>A box as tall as this has a fader longer than there is any use for.</summary>
    private const double MostMeterHeight = 300;

    private const int PartsPerPort = 16, MetersAcross = 8;

    public static readonly StyledProperty<double> MeterHeightProperty =
        AvaloniaProperty.Register<MonitorView, double>(nameof(MeterHeight), LeastMeterHeight);

    private readonly LayoutTransformControl _zoom;
    private readonly ScrollViewer _scroll;
    private readonly ItemsControl _rows, _ports;

    /// <summary>The port whose parts the list was put at the top of, or null when it is elsewhere.</summary>
    private int? _placed = 0;

    public MonitorView()
    {
        AvaloniaXamlLoader.Load(this);
        _zoom = this.FindControl<LayoutTransformControl>("Zoom")!;
        _scroll = this.FindControl<ScrollViewer>("Scroll")!;
        _rows = this.FindControl<ItemsControl>("Rows")!;
        _ports = this.FindControl<ItemsControl>("PortButtons")!;
        SizeChanged += (_, e) => Fit(e.NewSize);
        _rows.ItemsView.CollectionChanged += (_, _) => Fit(Bounds.Size);
        _scroll.ScrollChanged += OnScrolled;
        _ports.ContainerPrepared += (_, _) => Dispatcher.UIThread.Post(MarkPort, DispatcherPriority.Loaded);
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

    /// <summary>Opens the list of tones under the name of the part's.</summary>
    private void OnTone(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PartRowViewModel { Tones.Count: > 0 } part } name) return;
        var picker = new TonePickerView { DataContext = new TonePickerViewModel(part) };
        var list = new Flyout { Content = picker, Placement = PlacementMode.BottomEdgeAlignedLeft };
        picker.Done += list.Hide;
        list.ShowAt(name);
    }

    /// <summary>How tall a part's box is, its margins left out, when the parts are meters.</summary>
    public double MeterHeight
    {
        get => GetValue(MeterHeightProperty);
        set => SetValue(MeterHeightProperty, value);
    }

    private void OnPort(object? sender, RoutedEventArgs e)
    {
        int port = _ports.IndexFromContainer(((Control)sender!).FindAncestorOfType<ContentPresenter>()!);
        _placed = port;
        Place();
    }

    private void Place()
    {
        if (_placed is { } port && TopOf(port) is { } top) _scroll.Offset = new Vector(_scroll.Offset.X, top);
    }

    /// <summary>
    /// Keeps a port's parts at the top when the lines change height under them, as with the
    /// size of the window.
    /// </summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentDelta != default || e.ViewportDelta != default)
        {
            Place();
        }
        else
        {
            double end = _scroll.Extent.Height - _scroll.Viewport.Height;
            _placed = null;
            for (int port = 0; port * PartsPerPort < _rows.ItemCount; port++)
                if (TopOf(port) is { } top && Math.Abs(Math.Min(top, end) - _scroll.Offset.Y) < 1) _placed = port;
        }
        MarkPort();
    }

    /// <summary>How far down the list a port's parts start.</summary>
    private double? TopOf(int port)
        => _rows.ContainerFromIndex(port * PartsPerPort)?.TranslatePoint(default, _rows)?.Y;

    /// <summary>Marks the button of the port most of what is in sight belongs to.</summary>
    private void MarkPort()
    {
        double middle = _scroll.Offset.Y + _scroll.Viewport.Height / 2;
        int here = 0;
        for (int port = 1; port < _ports.ItemCount; port++)
            if (TopOf(port) <= middle) here = port;
        for (int port = 0; port < _ports.ItemCount; port++)
            _ports.ContainerFromIndex(port)?.FindDescendantOfType<Button>()?.Classes.Set("here", port == here);
    }

    private void Fit(Size room)
    {
        double zoom = ZoomFor(room);
        MeterHeight = MeterHeightFor(room.Height / zoom - MetersTop, _rows.ItemCount / MetersAcross);
        if (_zoom.LayoutTransform is ScaleTransform now && now.ScaleX == zoom) return;
        _zoom.LayoutTransform = zoom == 1 ? null : new ScaleTransform(zoom, zoom);
    }

    /// <summary>
    /// How tall to make a meter's box so that whole lines of them fill <paramref name="height"/>:
    /// as many lines as go in it, two at least.
    /// </summary>
    internal static double MeterHeightFor(double height, int lines)
    {
        int shown = Math.Clamp((int)(height / (LeastMeterHeight + MeterGap)), 2, Math.Max(2, lines));
        return Math.Clamp(Math.Floor(height / shown) - MeterGap, LeastMeterHeight, MostMeterHeight);
    }

    /// <summary>
    /// How much larger than their own size the parts are shown: as much as leaves sixteen of
    /// them in sight, and never smaller, as they scroll.
    /// </summary>
    internal static double ZoomFor(Size room)
        => Math.Max(1, Math.Min(room.Width / Natural.Width, room.Height / Natural.Height));
}

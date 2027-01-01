using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Glosa.App.ViewModels;

namespace Glosa.App.Views;

/// <summary>The list that opens from a part's tone on the monitor.</summary>
public partial class TonePickerView : UserControl
{
    /// <summary>How many lines Page Up and Page Down go.</summary>
    private const int Page = 10;

    private readonly ListBox _list;

    public TonePickerView()
    {
        AvaloniaXamlLoader.Load(this);
        _list = this.FindControl<ListBox>("List")!;
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        this.FindControl<TextBox>("FindBox")!.TextChanged += (_, _) => Dispatcher.UIThread.Post(Show);
        Loaded += (_, _) =>
        {
            this.FindControl<TextBox>("FindBox")!.Focus();
            Show();
        };
    }

    /// <summary>Raised when the list is done with.</summary>
    public event Action? Done;

    private void Show()
    {
        if (DataContext is TonePickerViewModel { InSight: { } tone }) _list.ScrollIntoView(tone);
    }

    private void OnSong(object? sender, RoutedEventArgs e)
    {
        (DataContext as TonePickerViewModel)?.FollowSong();
        Show();
    }

    /// <summary>The arrows go through the tones from the box as well, so that one can type and then listen.</summary>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        int step = e.Key switch { Key.Down => 1, Key.Up => -1, Key.PageDown => Page, Key.PageUp => -Page, _ => 0 };
        if (step != 0)
        {
            (DataContext as TonePickerViewModel)?.Step(step);
            Show();
        }
        else if (e.Key == Key.Enter && e.Source is not Button)
        {
            Done?.Invoke();
        }
        else
        {
            return;
        }
        e.Handled = true;
    }
}

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Glosa.App.ViewModels;

namespace Glosa.App.Views;

/// <summary>The audio plugins' master volume.</summary>
public partial class MasterVolumeView : UserControl
{
    public MasterVolumeView() => AvaloniaXamlLoader.Load(this);

    private void OnMasterVolumeDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is MainViewModel model) model.MasterVolume = 0;
    }
}

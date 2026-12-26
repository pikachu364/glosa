using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Glosa.App.Views;

/// <summary>The words and pictures that go with the song.</summary>
public partial class WrdView : UserControl
{
    public WrdView() => AvaloniaXamlLoader.Load(this);
}

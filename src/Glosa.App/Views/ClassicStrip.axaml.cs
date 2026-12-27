using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Glosa.App.Views;

/// <summary>
/// The bottom of the classic layout: the display, what is playing, the transport, and the
/// buttons that choose what is shown above it.
/// </summary>
public partial class ClassicStrip : UserControl
{
    public ClassicStrip() => AvaloniaXamlLoader.Load(this);
}

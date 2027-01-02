using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Glosa.App.Views;

/// <summary>The song as sheet music, with the parts to show chosen above it.</summary>
public partial class ScoreView : UserControl
{
    public ScoreView() => AvaloniaXamlLoader.Load(this);
}

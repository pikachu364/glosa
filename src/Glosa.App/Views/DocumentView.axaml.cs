using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Glosa.App.Views;

/// <summary>The documents that came with the song.</summary>
public partial class DocumentView : UserControl
{
    public DocumentView()
    {
        AvaloniaXamlLoader.Load(this);

        // Another document is read from its top, not from where the last one was left.
        TextBox body = this.FindControl<TextBox>("Body")!;
        body.TextChanged += (_, _) =>
        {
            body.ClearSelection();
            body.CaretIndex = 0;
        };
    }
}

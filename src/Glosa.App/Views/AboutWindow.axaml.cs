using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
#if BRACK
using Brack;
using Glosa.App.Services;
#endif

namespace Glosa.App.Views;

/// <summary>
/// Which glosa this is: its version, its license and where it comes from.
/// </summary>
public partial class AboutWindow : Window
{
    private const string HomePage = "https://github.com/pikachu364/glosa";
    private const string OriginalPage = "https://github.com/hsshss/glosa";

    public AboutWindow()
    {
        AvaloniaXamlLoader.Load(this);

        this.FindControl<TextBlock>("Version")!.Text = string.Format(Strings.AboutVersion, BuildVersion());

        Link("Home", HomePage);
        Link("Original", OriginalPage);

        this.FindControl<SelectableTextBlock>("Runtime")!.Text = AudioPlugins() +
            $"{RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription} " +
            $"({RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()})";
    }

    /// <summary>Has a link show the address it goes to.</summary>
    private void Link(string name, string address)
    {
        var link = this.FindControl<HyperlinkButton>(name)!;
        link.Content = address;
        link.NavigateUri = new Uri(address);
    }

    /// <summary>
    /// Which Brack hosts the audio plugins, or why none does, on a line of its own; nothing in a
    /// build without it.
    /// </summary>
    private static string AudioPlugins()
    {
#if BRACK
        return (Backends.AudioPlugins is not null
            ? $"{BrackLibrary.VersionString} (API {BrackLibrary.ApiVersion})"
            : $"Brack: {Backends.BrackUnavailable}") + Environment.NewLine;
#else
        return string.Empty;
#endif
    }

    /// <summary>
    /// The version the build was given (a release's is its tag), and the commit it was built
    /// from where the build knew it: "1.2.0 (1eae798)".
    /// </summary>
    /// <remarks>
    /// The SDK appends the full commit to the informational version after a "+"; seven
    /// characters are what git itself shows.
    /// </remarks>
    private static string BuildVersion()
    {
        string informational = typeof(AboutWindow).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        int plus = informational.IndexOf('+');
        if (plus < 0) return informational;

        string commit = informational[(plus + 1)..];
        return $"{informational[..plus]} ({commit[..Math.Min(7, commit.Length)]})";
    }

    /// <summary>Esc closes the window, there being no button to press.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape) return;

        Close();
        e.Handled = true;
    }
}

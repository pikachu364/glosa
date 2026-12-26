namespace Glosa.App.ViewModels;

/// <summary>A document beside the song, listed by its file name.</summary>
public sealed record DocumentChoice(string Path)
{
    public override string ToString() => System.IO.Path.GetFileName(Path);
}

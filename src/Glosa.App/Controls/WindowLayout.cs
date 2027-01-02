namespace Glosa.App.Controls;

/// <summary>How the main window is laid out.</summary>
public enum WindowLayout
{
    /// <summary>The transport and the display above the playlists.</summary>
    Standard,

    /// <summary>
    /// The display, what is playing and the transport along the bottom, and above them one
    /// <see cref="MainPane"/> at a time.
    /// </summary>
    Classic,
}

/// <summary>What the classic layout shows above its bottom strip.</summary>
public enum MainPane { List, Monitor, Score, Karaoke, Document }

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Why a Viewer background image is not drawn; the previews then show the navy.</summary>
internal enum ViewerBackdropImageProblem
{
    /// <summary>Nothing wrong.</summary>
    None,

    /// <summary>The file is not there (the copy was deleted, or the stored name is not one the app writes).</summary>
    Missing,

    /// <summary>Not a PNG, JPEG or BMP file by its extension.</summary>
    Format,

    /// <summary>Over 32 MiB on disk or over 8,192 pixels on a side.</summary>
    TooLarge,

    /// <summary>The decoder refused it.</summary>
    Unreadable,

    /// <summary>The file was read, but the background pass could not draw it (logged once per attempt).</summary>
    DrawFailed
}

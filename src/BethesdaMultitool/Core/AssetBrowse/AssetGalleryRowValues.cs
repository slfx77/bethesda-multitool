namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What one gallery row shows, held as values rather than display text, so the Details sort orders sizes, dates,
///     dimensions and durations by quantity. The GUI builds it from the node and from what that row's tile has already
///     received from the thumbnail loader. A null value is unknown, because the loader has not reached the row yet or
///     because nothing produces that value for the asset's kind, and sorts after every known value.
/// </summary>
/// <param name="Name">The file name.</param>
/// <param name="TypeText">The Type column's text: the kind caption in the display language.</param>
/// <param name="Size">The size the source reports.</param>
/// <param name="ModifiedUtc">The last write time the source states, or null for an archive entry.</param>
/// <param name="Image">The decoded size and frame count the loader published, or null before or without one.</param>
/// <param name="Duration">A movie's running time from the loader, or null before or without one.</param>
/// <param name="SourceText">The Source column's text; empty when the node carries no source label.</param>
/// <param name="FolderText">The Folder column's text; empty at the source root.</param>
/// <param name="FormatText">
///     The Format column's text (<see cref="AssetConsoleFormats.Text" />); empty when the header census has not read the
///     file yet or cannot read it from its first bytes.
/// </param>
internal readonly record struct AssetGalleryRowValues(
    string Name,
    string TypeText,
    long Size,
    DateTime? ModifiedUtc,
    AssetImageInfo? Image,
    TimeSpan? Duration,
    string SourceText,
    string FolderText = "",
    string FormatText = "")
{
    /// <summary>
    ///     The name's extension without its dot, the Type column's tie-break; empty when the name has none. Each read
    ///     makes a new string, so <see cref="AssetGallerySort.Order{T}" /> reads it once per row, never per comparison,
    ///     and <see cref="AssetGalleryOrderIndex" /> once per row of a listing.
    /// </summary>
    internal string Extension
    {
        get
        {
            var name = Name ?? string.Empty;
            var dot = name.LastIndexOf('.');
            return dot < 0 || dot == name.Length - 1 ? string.Empty : name[(dot + 1)..];
        }
    }
}

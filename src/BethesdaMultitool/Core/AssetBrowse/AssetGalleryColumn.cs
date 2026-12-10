namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One column of the asset gallery's Details view. The declaration order is the display order:
///     <see cref="AssetGalleryColumns.All" /> repeats it and <see cref="AssetGalleryColumns.Place" /> indexes its result
///     by each column's value, so a new column is added at the position it is shown in.
/// </summary>
internal enum AssetGalleryColumn
{
    /// <summary>The file name, with the export check and the realized thumbnail beside it.</summary>
    Name,

    /// <summary>The source-relative path of the folder holding the file; shown while subfolders are included.</summary>
    Folder,

    /// <summary>The last write time a loose source states; an archive entry has none.</summary>
    Modified,

    /// <summary>The kind caption the gallery tile shows, such as Texture or Sprite.</summary>
    Type,

    /// <summary>
    ///     A NIF model's console or PC form, or a DDX texture's kind, read from the file's first bytes by the header census
    ///     (<see cref="AssetConsoleFormatCensus" />).
    /// </summary>
    Format,

    /// <summary>The size the source reports: on disk for a loose file, the stored size for an archive entry.</summary>
    Size,

    /// <summary>The decoded first frame's stored width and height, for pictures and playable movies.</summary>
    Dimensions,

    /// <summary>The decoded frame count, for pictures and playable movies.</summary>
    Frames,

    /// <summary>A playable movie's running time.</summary>
    Duration,

    /// <summary>The layer of a layered source that supplies the file: its archive or its loose folder.</summary>
    Source
}

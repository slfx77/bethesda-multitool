namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Decides which Details columns the asset gallery shows and which of them an asset can fill, names every column for
///     settings and resources, and places the row template's cells for a column set. Free of WinUI types so the column
///     set is unit-testable; the GUI applies the result to its header and rows.
///     <para>
///         Every value a column shows but one is one the browser already has: the size, date and source label the tree
///         builder copied from the VFS listing, and what the gallery's thumbnail loader publishes for a tile (a picture's
///         or movie's <see cref="AssetImageInfo" />, a movie's duration). A kind the loader does not inspect (audio,
///         models, text, maps) fills only the columns every file has, plus Format for a NIF or DDX.
///     </para>
///     <para>
///         <see cref="AssetGalleryColumn.Format" /> is the one column whose values come from a read: the header census
///         (<see cref="AssetConsoleFormatCensus" />) reads each NIF's and DDX's first bytes and publishes the values,
///         never this class or the thumbnail loader. Whether a file can fill it is decided by its name
///         (<see cref="AssetConsoleFormats.IsCandidate" />), so <see cref="ForSource" /> still opens no file.
///     </para>
///     <para>
///         The set is chosen per SOURCE, not per folder: a column appears when some file in the opened source can fill
///         it, so the header stays put while the user moves between folders. <see cref="AssetGalleryColumn.Modified" />
///         appears only when the source states dates (a loose folder does, an archive does not) and
///         <see cref="AssetGalleryColumn.Source" /> only when the files come from more than one layer.
///         <see cref="AssetGalleryColumn.Folder" /> is the listing's, not a file's: <see cref="ForScope" /> adds it
///         while the gallery includes subfolders.
///     </para>
/// </summary>
internal static class AssetGalleryColumns
{
    /// <summary>Every column in display order, which is the enum's declaration order.</summary>
    internal static IReadOnlyList<AssetGalleryColumn> All { get; } = Array.AsReadOnly(Enum.GetValues<AssetGalleryColumn>());

    /// <summary>The columns every file fills, which are also the columns shown before a source is open.</summary>
    internal static IReadOnlyList<AssetGalleryColumn> Always { get; } =
        Array.AsReadOnly(new[] { AssetGalleryColumn.Name, AssetGalleryColumn.Type, AssetGalleryColumn.Size });

    /// <summary>The invariant identity of a column: the persisted sort's column and the Tag of its header and cell.</summary>
    /// <param name="column">A defined column.</param>
    /// <returns>A lower-case ASCII word.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The column is not defined.</exception>
    internal static string Id(AssetGalleryColumn column) => column switch
    {
        AssetGalleryColumn.Name => "name",
        AssetGalleryColumn.Folder => "folder",
        AssetGalleryColumn.Modified => "modified",
        AssetGalleryColumn.Type => "type",
        AssetGalleryColumn.Format => "format",
        AssetGalleryColumn.Size => "size",
        AssetGalleryColumn.Dimensions => "dimensions",
        AssetGalleryColumn.Frames => "frames",
        AssetGalleryColumn.Duration => "duration",
        AssetGalleryColumn.Source => "source",
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "Not a Details column.")
    };

    /// <summary>Reads a column identity exactly as <see cref="Id" /> writes it; any other spelling is rejected.</summary>
    /// <param name="id">The candidate identity, compared ordinally.</param>
    /// <param name="column">The named column, or the first column when the identity names none.</param>
    /// <returns>Whether the identity names a column.</returns>
    internal static bool TryParseId(string? id, out AssetGalleryColumn column)
    {
        foreach (var candidate in All)
        {
            if (string.Equals(Id(candidate), id, StringComparison.Ordinal))
            {
                column = candidate;
                return true;
            }
        }

        column = default;
        return false;
    }

    /// <summary>The resource prefix of a column's header caption, bound to the caption TextBlock's <c>.Text</c>.</summary>
    /// <param name="column">A defined column.</param>
    /// <returns>The <c>AssetDetails_*</c> prefix.</returns>
    internal static string HeaderUid(AssetGalleryColumn column) => "AssetDetails_" + Validate(column).ToString();

    /// <summary>The resource prefix of a column's header button: its automation name and its tooltip.</summary>
    /// <param name="column">A defined column.</param>
    /// <returns>The <c>AssetDetails_Sort*</c> prefix.</returns>
    internal static string SortUid(AssetGalleryColumn column) => "AssetDetails_Sort" + Validate(column).ToString();

    /// <summary>Whether one asset can fill one column, from its kind and from what its source states.</summary>
    /// <param name="column">A defined column.</param>
    /// <param name="node">Any node; folders are never gallery rows but answer by the same rules.</param>
    /// <returns>
    ///     True for name, type and size; for the date when the source stated one; for dimensions and frames when the
    ///     thumbnail loader decodes the asset (a picture, or a movie this build plays); for duration when it is such a
    ///     movie; for the format when it is a NIF model or a DDX texture, by name; for the source when the node carries a
    ///     source label. Never for the folder column, which belongs to the listing, not to a file:
    ///     <see cref="ForScope" /> adds it.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The column is not defined.</exception>
    internal static bool CanFill(AssetGalleryColumn column, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return column switch
        {
            AssetGalleryColumn.Name or AssetGalleryColumn.Type or AssetGalleryColumn.Size => true,
            AssetGalleryColumn.Folder => false,
            AssetGalleryColumn.Format => AssetConsoleFormats.IsCandidate(node),
            AssetGalleryColumn.Modified => node.LastWriteTimeUtc is not null,
            AssetGalleryColumn.Dimensions or AssetGalleryColumn.Frames => AssetThumbnailSource.CanRender(node),
            AssetGalleryColumn.Duration => AssetVideoPosterSource.CanRender(node),
            AssetGalleryColumn.Source => node.Source.Length > 0,
            _ => throw new ArgumentOutOfRangeException(nameof(column), column, "Not a Details column.")
        };
    }

    /// <summary>The columns one asset can fill, in display order: its kind's columns plus what its source states.</summary>
    /// <param name="node">The asset.</param>
    /// <returns>The fillable columns, always starting with name.</returns>
    internal static IReadOnlyList<AssetGalleryColumn> Fillable(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        var columns = new List<AssetGalleryColumn>(All.Count);
        foreach (var column in All)
        {
            if (CanFill(column, node))
            {
                columns.Add(column);
            }
        }

        return columns.AsReadOnly();
    }

    /// <summary>
    ///     The columns the gallery shows for one opened source, in display order: name, type and size always; every
    ///     kind-specific or dated column some file under <paramref name="root" /> can fill; and the source column only
    ///     when the files carry more than one distinct source label. The walk is iterative.
    /// </summary>
    /// <param name="root">The opened source's tree root.</param>
    /// <returns>The column set for the whole source.</returns>
    internal static IReadOnlyList<AssetGalleryColumn> ForSource(AssetNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var shown = new bool[All.Count];
        foreach (var column in Always)
        {
            shown[(int)column] = true;
        }

        string? firstSource = null;
        var layered = false;
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }

            if (node.Kind == AssetNodeKind.Folder)
            {
                continue;
            }

            foreach (var column in All)
            {
                if (column != AssetGalleryColumn.Source && !shown[(int)column] && CanFill(column, node))
                {
                    shown[(int)column] = true;
                }
            }

            if (node.Source.Length == 0)
            {
                continue;
            }

            firstSource ??= node.Source;
            layered |= !string.Equals(firstSource, node.Source, StringComparison.Ordinal);
        }

        shown[(int)AssetGalleryColumn.Source] = layered;
        return Array.AsReadOnly(All.Where(column => shown[(int)column]).ToArray());
    }

    /// <summary>
    ///     The columns a scope shows: the source's set, plus <see cref="AssetGalleryColumn.Folder" /> in its display
    ///     place while subfolders are included and the SCOPE has a subfolder
    ///     (<see cref="AssetGalleryRecursion.AppliesTo" />): in a folder without one every row's folder would be the
    ///     same. The column's value stays the source-relative path.
    /// </summary>
    /// <param name="sourceColumns">The source's set, from <see cref="ForSource" />.</param>
    /// <param name="scope">The gallery's scope: a folder, a plugin whose actors are listed, or null before one.</param>
    /// <param name="recursive">Whether the gallery includes subfolders.</param>
    /// <returns>The set to show, in display order; the source's own set when no folder column is added.</returns>
    internal static IReadOnlyList<AssetGalleryColumn> ForScope(IReadOnlyList<AssetGalleryColumn> sourceColumns,
        AssetNode? scope, bool recursive)
    {
        ArgumentNullException.ThrowIfNull(sourceColumns);
        if (!recursive || !AssetGalleryRecursion.AppliesTo(scope) ||
            sourceColumns.Contains(AssetGalleryColumn.Folder))
        {
            return sourceColumns;
        }

        return Array.AsReadOnly(All.Where(column =>
            column == AssetGalleryColumn.Folder || sourceColumns.Contains(column)).ToArray());
    }

    /// <summary>
    ///     Keep the file name, kind and size together at the start of Details. Optional metadata remains in its
    ///     original relative order and is available by horizontally scrolling the same table.
    /// </summary>
    /// <param name="shown">The visible source and scope columns.</param>
    /// <returns>The same column set, with the three primary file fields first.</returns>
    internal static IReadOnlyList<AssetGalleryColumn> OrderForDetails(IReadOnlyList<AssetGalleryColumn> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return Array.AsReadOnly(Always.Where(shown.Contains).Concat(shown.Where(column => !Always.Contains(column)))
            .ToArray());
    }

    /// <summary>
    ///     Where each template cell goes for a column set: indexed by column value, the grid column the cell occupies,
    ///     or -1 when the column is hidden.
    /// </summary>
    /// <param name="shown">The shown columns in their display order; each at most once.</param>
    /// <returns>One slot per defined column.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A shown column is not defined.</exception>
    /// <exception cref="ArgumentException">A column is shown twice.</exception>
    internal static int[] Place(IReadOnlyList<AssetGalleryColumn> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        var placement = new int[All.Count];
        Array.Fill(placement, -1);
        for (var index = 0; index < shown.Count; index++)
        {
            var column = Validate(shown[index]);
            if (placement[(int)column] >= 0)
            {
                throw new ArgumentException("A column can be shown only once.", nameof(shown));
            }

            placement[(int)column] = index;
        }

        return placement;
    }

    /// <summary>Rejects an undefined column before it reaches a resource key or an array index.</summary>
    /// <param name="column">The candidate column.</param>
    /// <returns>The same column.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The column is not defined.</exception>
    private static AssetGalleryColumn Validate(AssetGalleryColumn column) =>
        Enum.IsDefined(column) ? column : throw new ArgumentOutOfRangeException(nameof(column), column, "Not a Details column.");
}

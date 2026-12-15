namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     A data folder's sources by name, for the search that follows a renamed or moved asset. Every source is listed,
///     also one that an earlier source of the same path hides.
/// </summary>
internal sealed class AssetNameLists
{
    private readonly Dictionary<string, List<AssetSource>> _byBasename =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Entries keyed by last directory token (lowercase). Used by the resolver's
    ///     substring-suffix pass to cheaply gather "candidates in the same folder as the
    ///     request" without walking every indexed entry per query. Catches the common
    ///     case where a final-build mesh got a prefix added in its filename but stayed
    ///     in the same folder — e.g. <c>rubble\ibeam02.nif</c> ↔ <c>rubble\c_ibeam02.nif</c>.
    /// </summary>
    private readonly Dictionary<string, List<AssetSource>> _byLastDirectory =
        new(StringComparer.Ordinal);

    /// <summary>
    ///     Filename-without-extension reduced to lowercase letters/digits only — every
    ///     space, underscore, dash, and apostrophe is dropped. Lets the resolver catch
    ///     renames between the prototype and final FNV that only changed separator style
    ///     (e.g. <c>monorailplatform.nif</c> ↔ <c>monorail_platform.nif</c>, or
    ///     <c>Lucky38Sign.nif</c> ↔ <c>lucky_38_sign.nif</c>).
    /// </summary>
    private readonly Dictionary<string, List<AssetSource>> _byLooseBasename =
        new(StringComparer.Ordinal);

    internal AssetNameLists(IReadOnlyList<AssetSource> sources)
    {
        foreach (var source in sources)
        {
            Add(source.NormalizedPath, source);
        }
    }

    internal IReadOnlyList<AssetSource> ByBasename(string basename) =>
        _byBasename.TryGetValue(basename, out var list) ? list : [];

    internal IReadOnlyList<AssetSource> ByLooseBasename(string looseBasename) =>
        _byLooseBasename.TryGetValue(looseBasename, out var list) ? list : [];

    internal IReadOnlyList<AssetSource> ByLastDirectory(string lastDirectory) =>
        _byLastDirectory.TryGetValue(lastDirectory, out var list) ? list : [];

    private void Add(string normalizedPath, AssetSource source)
    {
        // Basename index always accumulates: every candidate is visible to the fuzzy resolver.
        var basename = AssetPathRules.GetVirtualFileName(normalizedPath);
        if (string.IsNullOrEmpty(basename))
        {
            return;
        }

        if (!_byBasename.TryGetValue(basename, out var list))
        {
            list = [];
            _byBasename[basename] = list;
        }

        list.Add(source);

        // Loose-basename index — same accumulation strategy. Skip when normalization
        // leaves nothing (e.g. a filename consisting purely of separators).
        var loose = AssetPathRules.ComputeLooseBasename(basename);
        if (loose.Length == 0)
        {
            return;
        }

        if (!_byLooseBasename.TryGetValue(loose, out var looseList))
        {
            looseList = [];
            _byLooseBasename[loose] = looseList;
        }

        looseList.Add(source);

        // When the basename carries a leading/trailing 'nv' token (the FNV namespace
        // affix), ALSO index the asset under the stripped form so lookups for the
        // un-namespaced variant can find it (e.g. request `slot.nif` finds candidate
        // `nv_slot.nif` indexed under both `nvslot` and `slot`). The request side has its
        // own nv-strip pass in DataFolderResolver — together they cover both directions.
        var looseNoNv = AssetPathRules.ComputeLooseBasenameWithoutNvAffix(basename);
        if (looseNoNv.Length > 0 && !string.Equals(looseNoNv, loose, StringComparison.Ordinal))
        {
            if (!_byLooseBasename.TryGetValue(looseNoNv, out var looseNoNvList))
            {
                looseNoNvList = [];
                _byLooseBasename[looseNoNv] = looseNoNvList;
            }

            looseNoNvList.Add(source);
        }

        // Last-directory index: bucket by the immediate parent folder (lowercased).
        var lastSep = normalizedPath.LastIndexOf('\\');
        if (lastSep <= 0)
        {
            return;
        }

        var dirEnd = lastSep;
        var dirStart = normalizedPath.LastIndexOf('\\', dirEnd - 1) + 1;
        var lastDir = normalizedPath.Substring(dirStart, dirEnd - dirStart);
        if (lastDir.Length == 0)
        {
            return;
        }

        if (!_byLastDirectory.TryGetValue(lastDir, out var dirList))
        {
            dirList = [];
            _byLastDirectory[lastDir] = dirList;
        }

        dirList.Add(source);
    }
}

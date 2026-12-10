namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The checks a source gets by default when its header census ends, as Model Tools and the DDX to DDS Converter
///     checked exactly the convertible files after their scan: every console model and DDX texture of the whole source
///     (<see cref="AssetConsoleFormats.NeedsConversion" />), in tree order. The search box and the type filter do not
///     apply; this is the source's default, not a command over the files shown.
///     <para>
///         Nothing is checked by default once the person has a say: while any file is checked, or after any check
///         changed since the source was attached (the person checked or unchecked something, even back to none). A PC
///         source has no console file, so nothing is checked there either.
///     </para>
/// </summary>
internal static class AssetConsoleDefaultChecks
{
    /// <summary>The files to check by default, or none.</summary>
    /// <param name="census">The source's finished header census.</param>
    /// <param name="candidates">The source's NIF models and DDX textures in tree order (the census's candidates).</param>
    /// <param name="selectedCount">How many files are checked now.</param>
    /// <param name="touched">Whether any check changed since the source was attached.</param>
    /// <returns>The console models and DDX textures in tree order, or an empty list.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static IReadOnlyList<AssetNode> Decide(AssetConsoleFormatCensus census, IEnumerable<AssetNode> candidates,
        int selectedCount, bool touched)
    {
        ArgumentNullException.ThrowIfNull(census);
        ArgumentNullException.ThrowIfNull(candidates);
        if (touched || selectedCount != 0)
        {
            return [];
        }

        var picks = new List<AssetNode>();
        foreach (var node in candidates)
        {
            if (AssetConsoleFormats.NeedsConversion(census.FormatOf(node)))
            {
                picks.Add(node);
            }
        }

        return picks.AsReadOnly();
    }
}

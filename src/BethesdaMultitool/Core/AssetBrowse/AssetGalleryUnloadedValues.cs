namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The Details values of a listed node whose tile has not been made: exactly what a new tile reports, since the
///     loader has published nothing for it (no picture size, no duration). Each kind's caption and each source
///     label's last segment are worked out once per instance, so ordering a large listing allocates no text per row.
/// </summary>
internal sealed class AssetGalleryUnloadedValues
{
    private readonly Dictionary<string, string> _sources = new(StringComparer.Ordinal);
    private readonly Func<AssetNodeKind, string> _typeText;
    private readonly Dictionary<AssetNodeKind, string> _types = [];

    /// <summary>Uses the display catalog's kind caption, as a tile's Type column does.</summary>
    /// <param name="typeText">The caption of a kind in the display language.</param>
    internal AssetGalleryUnloadedValues(Func<AssetNodeKind, string> typeText)
    {
        ArgumentNullException.ThrowIfNull(typeText);
        _typeText = typeText;
    }

    /// <summary>The values a new tile of <paramref name="node" /> reports.</summary>
    /// <param name="node">A listed node.</param>
    /// <returns>Its row values.</returns>
    internal AssetGalleryRowValues For(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!_types.TryGetValue(node.Kind, out var type))
        {
            type = _typeText(node.Kind);
            _types.Add(node.Kind, type);
        }

        if (!_sources.TryGetValue(node.Source, out var source))
        {
            source = AssetGalleryCells.Source(node.Source);
            _sources.Add(node.Source, source);
        }

        return new AssetGalleryRowValues(node.Name, type, node.Size, node.LastWriteTimeUtc, null, null, source,
            AssetGalleryCells.Folder(node));
    }
}

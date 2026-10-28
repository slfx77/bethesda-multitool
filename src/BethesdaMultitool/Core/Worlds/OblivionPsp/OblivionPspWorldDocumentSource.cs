using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP world source as the Shared world viewer host loads it: <see cref="OblivionPspWorldSource" />'s catalog,
///     and each entry's map and scene wrapped in their presentations with the Oblivion PSP inspection text
///     (<see cref="OblivionPspWorldInspection" />). Registered for <c>BethesdaGame.OblivionPsp</c> in
///     <see cref="ClassicWorldAdapters" />, with <see cref="HiddenLayerSets" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />, the geometry and the zone's parts loaded
///     with the scene (each drawn placement its own instance) and its models through the scene's content provider, and a
///     geometry-free framing scene for catalog thumbnails (<see cref="LoadSceneFramingAsync" />). The wrapped source reads
///     nothing until the catalog loads, and <see cref="Open" /> only checks that the install root (a directory or a disc
///     image) exists.
/// </remarks>
internal sealed class OblivionPspWorldDocumentSource : IClassicWorldDocumentSource, IClassicWorldThumbnailIdentitySource,
    IClassicWorldSceneFramingSource
{
    /// <summary>Virtual paths use backslashes (0x5C); a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = [(char)0x5C, '/'];

    private OblivionPspWorldDocumentSource(OblivionPspWorldSource source)
    {
        Source = source;
    }

    /// <summary>
    ///     The layer sets an Oblivion PSP scene opens with turned off: <c>scene.editor</c>
    ///     (<see cref="OblivionPspWorldModelBuilder.EditorLayerSet" />), which holds the placed objects the game hides at load
    ///     (system command 4 non-zero, or a CSceneObject command 0 of 0: 22, 22 and 40 containers in 2007-1-31, 2007-2-1 and
    ///     2007-4-27). The Shared world view draws default-off sets, so the adapter turns it off; Layers can turn it on. The
    ///     2D map's top view also hides <c>scene.ceilings</c> (<see cref="OblivionPspTopView" />), which the 3D view draws.
    /// </summary>
    public static IReadOnlyList<string> HiddenLayerSets { get; } = [OblivionPspWorldModelBuilder.EditorLayerSet];

    /// <summary>The wrapped Oblivion PSP world source.</summary>
    internal OblivionPspWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over an Oblivion PSP UMD: an extracted tree (the install root the classic locator detects, the
    ///     directory holding <c>PSP_GAME\PARAM.SFO</c> and <c>PSP_GAME\USRDIR\GR.ARC</c>) or the image that is the install
    ///     (a <c>.iso</c>, or the <c>.chd</c> the corpus stores, as the disc probe names it and Explore opens it).
    /// </summary>
    /// <param name="root">The install root: the tree's directory or the image.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    public static OblivionPspWorldDocumentSource Open(string root, long generation)
    {
        return new OblivionPspWorldDocumentSource(OblivionPspWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed pack entry opens: an entry of <c>GR.ARC</c> (<c>...\GR.ARC\Rhalta_2</c>) opens the zone
    ///     of its name, and the June 2006 build's loose dictionary <c>...\GR.ARC\1_1_Prison.txd</c> opens <c>1_1_Prison</c>;
    ///     null for anything outside the pack. An entry that is not a zone (a weapon set, the boot sequence) names an
    ///     identity the catalog does not hold, which the host ignores.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var segments = assetPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2 || !string.Equals(segments[^2], OblivionPspWorldInstall.PackFileName,
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return ZoneOfEntry(segments[^1]);
    }

    /// <summary>
    ///     <see cref="EntryForAsset" /> for an Assets tree leaf with its layer source: a build tree mounts GR.ARC at the tree
    ///     root, so its members' paths carry no pack segment (<c>Rhalta_2</c>, <c>Delta.txd</c>) and the leaf's source
    ///     names the pack instead. A path with no separator whose layer source's file name is GR.ARC opens the zone of its
    ///     name (a June 2006 style <c>NAME.txd</c> its zone); any other path maps as <see cref="EntryForAsset" /> does. Like
    ///     it, this names an identity for every pack member, zone or not, so the catalog decides.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <param name="layerSource">The layer that supplies the asset (the pack's path for a pack member), or null.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForLayeredAsset(string assetPath, string? layerSource)
    {
        if (EntryForAsset(assetPath) is { } entry)
        {
            return entry;
        }

        if (layerSource is null || assetPath.IndexOfAny(PathSeparators) >= 0)
        {
            return null;
        }

        var layerName = layerSource[(layerSource.LastIndexOfAny(PathSeparators) + 1)..];
        return string.Equals(layerName, OblivionPspWorldInstall.PackFileName, StringComparison.OrdinalIgnoreCase)
            ? ZoneOfEntry(assetPath)
            : null;
    }

    /// <summary>The zone a pack entry's name opens: the name, without a loose dictionary's extension; null when blank.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns>The entry identity, or null.</returns>
    private static string? ZoneOfEntry(string name)
    {
        var zone = name.EndsWith(OblivionPspWorldInstall.DictionaryExtension, StringComparison.OrdinalIgnoreCase)
            ? name[..^OblivionPspWorldInstall.DictionaryExtension.Length]
            : name;
        return string.IsNullOrWhiteSpace(zone) ? null : OblivionPspWorldIds.Zone(zone);
    }

    /// <inheritdoc />
    public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        return Source.LoadCatalogAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var map = await Source.LoadMapAsync(entry, cancellationToken).ConfigureAwait(false);
        if (map is null)
        {
            return null;
        }

        var catalog = Source.CatalogResult ??
                      throw new InvalidOperationException("The Oblivion PSP catalog has not been loaded.");
        return OblivionPspWorldInspection.MapPresentation(entry, map, catalog);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : OblivionPspWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneFramingAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneFramingAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : OblivionPspWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public ValueTask<ThumbnailCacheKey?> GetThumbnailKeyAsync(WorldEntry entry,
        CancellationToken token = default) => Source.GetThumbnailKeyAsync(entry, token);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

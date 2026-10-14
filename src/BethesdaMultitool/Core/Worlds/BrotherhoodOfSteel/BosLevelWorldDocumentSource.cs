using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel world source as the Shared world viewer host loads it: <see cref="BosLevelWorldSource" />'s
///     catalog, and each entry's map and scene wrapped in their presentations with the inspection text
///     (<see cref="BosLevelWorldInspection" />). Registered for Fallout: Brotherhood of Steel in
///     <see cref="ClassicWorldAdapters" />, with <see cref="HiddenLayerSets" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />, and the geometry loaded later through the
///     scene's content provider. The map presentation names its materialized marker bridge explicitly, so its descriptions
///     and the host's selection use one numbering; the scene presentation names no element bridge. The wrapped source
///     reads nothing until the catalog loads, and <see cref="Open" /> only checks that the root exists.
/// </remarks>
internal sealed class BosLevelWorldDocumentSource : IClassicWorldDocumentSource
{
    private BosLevelWorldDocumentSource(BosLevelWorldSource source)
    {
        Source = source;
    }

    /// <summary>
    ///     The layer sets a Brotherhood of Steel scene opens with turned off: the scene reader's collision terraces,
    ///     <c>scene.collision</c> (<see cref="BosLevelWorldSceneBuilder.CollisionLayerSet" />). The world view draws
    ///     default-off sets, and the terraces, drawn, would z-fight every floor and paint the obstruction samples red; the
    ///     viewer's Layers settings turn them on.
    /// </summary>
    public static IReadOnlyList<string> HiddenLayerSets { get; } = [BosLevelWorldSceneBuilder.CollisionLayerSet];

    /// <summary>The wrapped Brotherhood of Steel world source.</summary>
    internal BosLevelWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over a Brotherhood of Steel install (the install root the classic locator detects: the PS2 build
    ///     folder or the Xbox <c>extracted</c> folder, or the disc image Explore opened).
    /// </summary>
    /// <param name="root">The install root.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    public static BosLevelWorldDocumentSource Open(string root, long generation)
    {
        return new BosLevelWorldDocumentSource(BosLevelWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Brotherhood of Steel file opens: a level's <c>.DDF</c> or its level <c>.CLP</c> opens
    ///     the level (<see cref="BosLevelWorldIds.ForAsset" />); null for any other file.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        return BosLevelWorldIds.ForAsset(assetPath);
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
        return map is null ? null : BosLevelWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public async ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var scene = await Source.LoadSceneAsync(entry, cancellationToken).ConfigureAwait(false);
        return scene is null ? null : BosLevelWorldInspection.ScenePresentation(entry, scene);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

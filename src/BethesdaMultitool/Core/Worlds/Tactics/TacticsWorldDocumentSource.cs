using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     The Fallout Tactics world source as the Shared world viewer host loads it (slice S6, 2D only):
///     <see cref="TacticsWorldSource" />'s catalog, and each entry's map wrapped in its presentation with the Fallout Tactics
///     inspection text (<see cref="TacticsWorldInspection" />). Registered for Fallout Tactics in
///     <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation, stale
///     and foreign entries refused with <see cref="ArgumentException" />. A scene load checks its entry and returns null: no
///     entry offers a 3D view. The map presentation names its materialized marker bridge explicitly, so its descriptions and
///     the host's selection use one numbering. The wrapped source reads nothing until the catalog loads, and
///     <see cref="Open" /> only checks that the directory exists.
/// </remarks>
internal sealed class TacticsWorldDocumentSource : IClassicWorldDocumentSource
{
    private TacticsWorldDocumentSource(TacticsWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Fallout Tactics world source.</summary>
    internal TacticsWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over a Fallout Tactics install (the install root the classic locator detects, the directory
    ///     holding <c>BOS.exe</c> and <c>core</c>).
    /// </summary>
    /// <param name="root">The install root.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static TacticsWorldDocumentSource Open(string root, long generation)
    {
        return new TacticsWorldDocumentSource(TacticsWorldSource.Open(root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed Fallout Tactics file opens: a mission (<c>.mis</c>, at its virtual path in the install's
    ///     mount, as Explore's Assets tree shows it) opens the copy the game loads for that path
    ///     (<c>tactics/mission/PATH</c>); null for any other file, such as a save, a tile, an archive or the campaign.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        return TacticsWorldInstall.IsMissionPath(assetPath) ? TacticsWorldIds.Mission(assetPath) : null;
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
        return map is null ? null : TacticsWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Source.Validate(entry);
        return ValueTask.FromResult<WorldScenePresentation?>(null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

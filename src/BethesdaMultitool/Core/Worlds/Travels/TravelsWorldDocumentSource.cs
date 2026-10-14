using BethesdaMultitool.Core.Formats.Classic;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar world source as the Shared world viewer host loads it (2D only):
///     <see cref="TravelsWorldSource" />'s catalog, and the layout map every entry opens wrapped in its presentation
///     with the inspection text (<see cref="TravelsWorldInspection" />). Registered for <c>BethesdaGame.Stormhold</c>
///     and <c>BethesdaGame.Dawnstar</c> in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />. The map presentation names its
///     materialized marker bridge explicitly, so its descriptions and the host's selection use one numbering. A scene
///     request checks its entry and returns null: both games' profiles are two-dimensional and no entry offers a 3D
///     view. The wrapped source reads nothing until the catalog loads, and opening only checks that the path exists.
/// </remarks>
internal sealed class TravelsWorldDocumentSource : IClassicWorldDocumentSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private TravelsWorldDocumentSource(TravelsWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped world source.</summary>
    internal TravelsWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>
    ///     Opens the source over a Stormhold install, the path the classic locator detected: the MIDlet JAR itself (a
    ///     JAR carrying <c>ESGame.class</c>, <c>charin.dat</c> and <c>monsterfilenamesin.dat</c>, Explore's
    ///     <c>AssetBrowseSession.TryOpenGameArchive</c>), or the directory it was unpacked into
    ///     (<c>AssetBrowseSession.TryOpenGameRoot</c>). <c>ClassicWorldMapPane</c> hands either through as the
    ///     session's <c>SourcePath</c>.
    /// </summary>
    /// <param name="root">The JAR or the directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldDocumentSource OpenStormhold(string root, long generation)
    {
        return new TravelsWorldDocumentSource(TravelsWorldSource.Open(TravelsWorldGame.Stormhold, root, generation));
    }

    /// <summary>
    ///     Opens the source over a Dawnstar install: the MIDlet JAR (carrying <c>ESGame.class</c>, <c>datfiles.lmp</c>
    ///     and <c>imgfiles.lmp</c>) or the directory it was unpacked into.
    /// </summary>
    /// <param name="root">The JAR or the directory.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldDocumentSource OpenDawnstar(string root, long generation)
    {
        return new TravelsWorldDocumentSource(TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed file opens: <c>geomin.dat</c> (the map graph) and <c>dungnamesin.dat</c>
    ///     (Stormhold's map names) the layout (<c>travels/dungeons</c>), whatever their case or folder (an unpacked
    ///     Dawnstar mounts <c>datfiles.lmp</c>'s members under it); null for any other file, the lump itself included,
    ///     which holds every table.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        return name.Equals(TravelsRecordSynthesizer.DungeonFile, StringComparison.OrdinalIgnoreCase) ||
               name.Equals(TravelsRecordSynthesizer.DungeonNameFile, StringComparison.OrdinalIgnoreCase)
            ? TravelsWorldIds.Layout
            : null;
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
        return map is null ? null : TravelsWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        Source.CheckSceneEntry(entry);
        return ValueTask.FromResult<WorldScenePresentation?>(null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

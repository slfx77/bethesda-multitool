using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>
///     The Fallout 1 and Fallout 2 world source as the Shared world viewer host loads it (slice S6, two-dimensional):
///     <see cref="FalloutWorldSource" />'s catalog, and each entry's map wrapped in its presentation with the Fallout
///     inspection (<see cref="FalloutWorldInspection" />). Registered for both games in <see cref="ClassicWorldAdapters" />.
/// </summary>
/// <remarks>
///     Everything else is the wrapped source's: one decode path, loads one at a time on the thread pool, cancellation,
///     stale and foreign entries refused with <see cref="ArgumentException" />. The map presentation names its element
///     bridge (markers, then the drawn tiles) and its inspection provider explicitly, so its descriptions and the host's
///     selection use one numbering. No entry offers a scene; a scene request checks the entry and returns null. The wrapped
///     source reads nothing until the catalog loads, and opening only checks that the install root exists.
/// </remarks>
internal sealed class FalloutWorldDocumentSource : IClassicWorldDocumentSource
{
    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private FalloutWorldDocumentSource(FalloutWorldSource source)
    {
        Source = source;
    }

    /// <summary>The wrapped Fallout world source.</summary>
    internal FalloutWorldSource Source { get; }

    /// <inheritdoc />
    public long CurrentGeneration => Source.CurrentGeneration;

    /// <summary>Opens the source over a Fallout 1 install (the directory holding MASTER.DAT, CRITTER.DAT and DATA).</summary>
    /// <param name="root">The install root.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static FalloutWorldDocumentSource OpenFallout1(string root, long generation)
    {
        return new FalloutWorldDocumentSource(FalloutWorldSource.Open(BethesdaGame.Fallout1, root, generation));
    }

    /// <summary>Opens the source over a Fallout 2 install (the directory holding master.dat, critter.dat and data).</summary>
    /// <param name="root">The install root.</param>
    /// <param name="generation">The nonnegative source generation.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static FalloutWorldDocumentSource OpenFallout2(string root, long generation)
    {
        return new FalloutWorldDocumentSource(FalloutWorldSource.Open(BethesdaGame.Fallout2, root, generation));
    }

    /// <summary>
    ///     The catalog entry a browsed file opens: a <c>.MAP</c> its map (<c>fallout/map/STEM</c>, which opens the map's
    ///     default elevation); null for any other file, a save's <c>.SAV</c> sidecar included.
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The entry identity, or null.</returns>
    /// <exception cref="ArgumentNullException">The path is null.</exception>
    public static string? EntryForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var name = assetPath[(assetPath.LastIndexOfAny(PathSeparators) + 1)..];
        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length];
        if (string.IsNullOrWhiteSpace(stem) ||
            !extension.Equals(FalloutWorldInstall.MapExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return FalloutWorldIds.Map(stem);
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
        return map is null ? null : FalloutWorldInspection.MapPresentation(entry, map);
    }

    /// <inheritdoc />
    public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        Source.RequireEntry(entry);
        return ValueTask.FromResult<WorldScenePresentation?>(null);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return Source.DisposeAsync();
    }
}

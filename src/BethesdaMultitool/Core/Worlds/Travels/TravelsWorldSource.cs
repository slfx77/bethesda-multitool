using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar adapter of the one world viewer (2D only): the catalog of an install's maps (the 37
///     rows of <c>geomin.dat</c>, in the MIDlet JAR or the directory it was unpacked into) and the one layout map every
///     entry opens: each map where the engine's edge rule puts it, its floor plan, its links, doorways and name
///     (<see cref="TravelsWorldMapBuilder" />), in the layout's frame (<see cref="TravelsWorldFrame" />). There is no
///     scene: both games are two-dimensional here.
/// </summary>
/// <remarks>
///     <para>
///         <b>What the games are.</b> Stormhold and Dawnstar draw a first-person view that steps cell by cell and turns
///         by a quarter (the sprites ship in near, mid and far sizes; the compass letter is drawn from the player's
///         facing), over maps that hold no 3D geometry. The maps' cells, which that view draws, are not in any data
///         file: the games generate them, and <see cref="TravelsWorldInteriors" /> rebuilds their walls by the same
///         rules (not their monsters or items). The adapter offers one view: a 2D layout that draws each map's floor
///         plan (<see cref="TravelsWorldMapBuilder" />).
///     </para>
///     <para>
///         <b>One decode path.</b> The tables are read by <see cref="TravelsWorldInstall" /> through the method the
///         games' records are built from, and placed by <see cref="Formats.Travels.TravelsDungeonLayout" />; no new
///         parser. Every multi-byte field is BIG-endian (Java <c>DataInputStream</c>).
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the path's existence;
///         <see cref="LoadCatalogAsync" /> reads the tables once and builds the catalog once; the first map load
///         generates every map's interior (kept with the document, one set per source) and builds the layout document,
///         which every later load returns. Loads run one at a time on the thread pool and observe cancellation. The
///         source holds no open file. It is immutable for its <see cref="CurrentGeneration" />; a host that reloads
///         the install opens a new source with a new generation.
///     </para>
/// </remarks>
internal sealed class TravelsWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile TravelsWorldCatalogResult? _catalog;
    private bool _disposed;
    private TravelsWorldMapResult? _map;

    private TravelsWorldSource(TravelsWorldGame game, string root, long generation)
    {
        Game = game;
        Root = root;
        CurrentGeneration = generation;
    }

    /// <summary>The game.</summary>
    public TravelsWorldGame Game { get; }

    /// <summary>The install: the JAR's full path, or the full path of the directory it was unpacked into.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>
    ///     The built catalog with what it opens, or null before <see cref="LoadCatalogAsync" /> completes.
    /// </summary>
    internal TravelsWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="root">
    ///     The MIDlet JAR (the install root Explore detects for a JAR, <c>AssetBrowseSession.TryOpenGameArchive</c>),
    ///     or the directory it was unpacked into (<c>AssetBrowseSession.TryOpenGameRoot</c>).
    /// </param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="FileNotFoundException">Neither a file nor a directory exists at the path.</exception>
    public static TravelsWorldSource Open(TravelsWorldGame game, string root, long generation = 0)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!File.Exists(full) && !Directory.Exists(full))
        {
            throw new FileNotFoundException("The " + game.Title + " install (a JAR or the directory it was unpacked " +
                                            "into) does not exist: " + root, full);
        }

        return new TravelsWorldSource(game, full, generation);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with what it opens.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<TravelsWorldCatalogResult> LoadCatalogResultAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_catalog is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() =>
            {
                var data = TravelsWorldInstall.Read(Game, Root);
                cancellationToken.ThrowIfCancellationRequested();
                return TravelsWorldCatalogBuilder.Build(data, CurrentGeneration);
            }, cancellationToken).ConfigureAwait(false);
            _catalog = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Loads the layout map an entry of the loaded catalog opens.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<TravelsWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var (catalog, own) = Resolve(entry);
        if (!own.HasMap2D || catalog.Layout is not { IsPlaced: true } layout)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_map is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() =>
            {
                var interiors = TravelsWorldInteriors.Build(Game, layout.Graph, cancellationToken);
                return TravelsWorldMapBuilder.Build(catalog.Data, layout, catalog.Labels, interiors, this,
                    CurrentGeneration);
            }, cancellationToken).ConfigureAwait(false);
            _map = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Checks an entry as <see cref="LoadMapAsync" /> does, for a scene request: Stormhold and Dawnstar are
    ///     two-dimensional here, so no entry offers a 3D view and a valid entry simply has none.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    public void CheckSceneEntry(WorldEntry entry)
    {
        _ = Resolve(entry);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _map = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The loaded catalog an entry belongs to, and the catalog's own copy of the entry.</summary>
    private (TravelsWorldCatalogResult Catalog, WorldEntry Entry) Resolve(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (_catalog is not { } catalog || !catalog.Catalog.TryGetEntry(entry.Id, out var own))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return (catalog, own);
    }
}

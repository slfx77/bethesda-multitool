using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>
///     The Fallout 1 and Fallout 2 adapter of the one world viewer (slice S6, two-dimensional): the catalog of an install's
///     maps grouped by area with their elevations as children, and per elevation its map document (the classic 2D pane's
///     pictures in the game's screen frame, the tile lattice, the decoded objects and the header's start).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Every file is read through the install's layered mount (<see cref="FalloutWorldInstall" />),
///         every map by <see cref="Formats.Fallout.FalloutMapFile" /> with the install's prototypes, every picture by
///         <see cref="Rendering.Level2D.FalloutMapLevel2DSource" />; the game's map table, the only data no reader had parsed,
///         by <see cref="FalloutWorldMapTable" />.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> checks the root's existence and reads nothing;
///         <see cref="LoadCatalogAsync" /> mounts the install, reads the map table and summarizes every map once; a map's
///         document is built when it loads. Loads run one at a time on the thread pool and observe cancellation. The source is
///         immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new source. Disposal
///         waits for a load in progress, then releases the mount's archive handles.
///     </para>
///     <para>
///         <b>No scenes.</b> Both games are two-dimensional (<c>GameProfile.WorldDimensions</c>): no entry offers Scene3D,
///         and a scene request only checks the entry (<see cref="RequireEntry" />).
///     </para>
/// </remarks>
internal sealed class FalloutWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile FalloutWorldCatalogResult? _catalog;
    private bool _disposed;
    private FalloutWorldInstall? _install;
    private FalloutWorldPrototypes? _prototypes;

    private FalloutWorldSource(BethesdaGame game, string root, long generation)
    {
        Game = game;
        Root = root;
        CurrentGeneration = generation;
    }

    /// <summary>The game: Fallout 1 or Fallout 2.</summary>
    public BethesdaGame Game { get; }

    /// <summary>The install root.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal FalloutWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    /// <param name="root">The install root the classic locator detected.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The game is neither Fallout 1 nor Fallout 2, or the generation is negative.</exception>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    public static FalloutWorldSource Open(BethesdaGame game, string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        if (game is not (BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
        {
            throw new ArgumentOutOfRangeException(nameof(game), game, "The Fallout world adapter serves Fallout 1 and 2.");
        }

        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The " + game + " install does not exist: " + root);
        }

        return new FalloutWorldSource(game, full, generation);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with every entry's target.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<FalloutWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= FalloutWorldInstall.Open(Game, Root);
                _prototypes ??= new FalloutWorldPrototypes(install);
                return FalloutWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
            _catalog = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>What an entry of the loaded catalog opens, or why it opens nothing.</summary>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="target">The target when the entry is in the loaded catalog.</param>
    /// <returns>False before the catalog loads, or for an identity it does not hold.</returns>
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out FalloutWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Loads the map of an entry of the loaded catalog.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<FalloutWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var target = Resolve(entry);
        if (!entry.HasMap2D || target.Map is not { } map)
        {
            return null;
        }

        return await RunAsync(token =>
        {
            var install = _install ?? throw new InvalidOperationException("The Fallout world catalog has not been loaded.");
            var prototypes = _prototypes ?? throw new InvalidOperationException("The Fallout world catalog has not been loaded.");
            var catalog = _catalog ?? throw new InvalidOperationException("The Fallout world catalog has not been loaded.");
            return FalloutWorldMapBuilder.Build(map, target.Elevation, install, prototypes, catalog.Table, this,
                CurrentGeneration, token);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks that an entry belongs to the loaded catalog (a scene request; a Fallout map has no scene).</summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="ObjectDisposedException">The source is disposed.</exception>
    public void RequireEntry(WorldEntry entry)
    {
        _ = Resolve(entry);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _install?.Dispose();
            _install = null;
            _prototypes = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private FalloutWorldTarget Resolve(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (!TryGetTarget(entry.Id, out var target))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return target;
    }

    private async ValueTask<T> RunAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}

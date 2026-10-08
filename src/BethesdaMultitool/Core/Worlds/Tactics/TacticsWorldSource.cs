using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     The Fallout Tactics adapter of the one world viewer (slice S6, 2D only): the catalog of an install's missions, and
///     per mission its map document (the classic 2D pane's pictures, the region lattice, the world zones and the placed
///     entities as structured markers, and the legend) in the frame of <see cref="TacticsWorldFrame" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> The install is the mount Explore and the record source use
///         (<see cref="TacticsWorldInstall" />); every mission is read by <see cref="TacticsMissionFile" /> and
///         <see cref="TacticsMissionWorld" />; the pictures are the classic pane's
///         (<c>TacticsMissionLevel2DSource</c>), its tiles resolved through the same mount. No new parser.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> mounts the install, reads and parses every mission once and keeps only a summary
///         of each; a map load reads its mission again from the layer holding it. Loads run one at a time on the thread pool
///         and observe cancellation. The source owns the mount and releases it on disposal; it is immutable for its
///         <see cref="CurrentGeneration" />, and a host that reloads the install opens a new source.
///     </para>
///     <para>
///         <b>Two dimensions.</b> No entry offers a 3D view: Fallout Tactics is a two-dimensional game
///         (<c>GameProfile.WorldDimensions</c>); the document source's scene load only checks the entry
///         (<see cref="Validate" />) and returns null.
///     </para>
/// </remarks>
internal sealed class TacticsWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile TacticsWorldCatalogResult? _catalog;
    private bool _disposed;
    private TacticsWorldInstall? _install;

    private TacticsWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
    }

    /// <summary>The install root (the directory holding <c>BOS.exe</c> and <c>core</c>).</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>Opens a source over a Fallout Tactics install; nothing is read until the catalog loads.</summary>
    /// <param name="root">The install root the classic locator detects.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static TacticsWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Fallout Tactics install directory does not exist: " + root);
        }

        return new TacticsWorldSource(full, generation);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with every entry's target.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled or failed build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<TacticsWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= TacticsWorldInstall.Open(Root);
                return TacticsWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out TacticsWorldTarget? target)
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
    /// <exception cref="InvalidDataException">The mission no longer reads as it did when the catalog was built.</exception>
    public async ValueTask<TacticsWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var mission = Resolve(entry, WorldCapabilities.Map2D);
        if (mission is null)
        {
            return null;
        }

        return await RunAsync(token => BuildMap(mission, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Checks an entry as every load does (this generation, the loaded catalog, the source not disposed); a scene load
    ///     does nothing more, since no Fallout Tactics entry offers a 3D view.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="ObjectDisposedException">The source was disposed.</exception>
    public void Validate(WorldEntry entry)
    {
        _ = Resolve(entry, WorldCapabilities.None);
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
        }
        finally
        {
            _gate.Release();
        }
    }

    private TacticsWorldMission? Resolve(WorldEntry entry, WorldCapabilities capability)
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

        return (entry.Capabilities & capability) == 0 ? null : target.Mission;
    }

    /// <summary>Reads the mission again from its own layer, parses it and builds its map.</summary>
    private TacticsWorldMapResult BuildMap(TacticsWorldMission mission, CancellationToken cancellationToken)
    {
        var install = _install ??
                      throw new InvalidOperationException("The Fallout Tactics world catalog has not been loaded.");
        var bytes = install.Read(mission.File) ??
                    throw new InvalidDataException(mission.File.Source + " no longer reads from its layer.");
        var file = TacticsMissionFile.Parse(bytes, mission.File.Source);
        var world = TacticsMissionWorld.Parse(file);
        cancellationToken.ThrowIfCancellationRequested();
        return TacticsWorldMapBuilder.Build(mission, world, install.ReadMounted, this, CurrentGeneration,
            cancellationToken);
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

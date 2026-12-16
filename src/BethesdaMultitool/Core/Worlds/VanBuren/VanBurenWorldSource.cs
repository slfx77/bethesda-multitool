using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     The levels of one Van Buren install, their top views and their 3D scenes. Work runs one piece at a time behind a
///     gate; a level and its pictures are kept for the two levels used last.
/// </summary>
internal sealed class VanBurenWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    /// <summary>How many read levels are kept.</summary>
    public const int CachedLevels = 2;

    /// <summary>How many built pictures are kept: both states of the buildings of one level.</summary>
    public const int CachedSurfaceSets = 2;

    private readonly Lock _disposeLock = new();

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<VanBurenWorldLevel> _levels = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly string _root;
    private readonly LinkedList<(string Id, VanBurenWorldRoofs Roofs, TopDownSurfaceSet Set)> _surfaceSets = new();
    private readonly HashSet<TopDownTileSource> _tileSources = [];
    private volatile VanBurenWorldCatalogResult? _catalog;
    private volatile bool _disposed;
    private Task? _disposeTask;
    private VanBurenWorldInstall? _install;

    private VanBurenWorldSource(string root, long generation)
    {
        _root = root;
        CurrentGeneration = generation;
    }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>Opens a source; nothing is read before the catalog loads.</summary>
    /// <param name="root">The install folder.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The source.</returns>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public static VanBurenWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        return Directory.Exists(full)
            ? new VanBurenWorldSource(full, generation)
            : throw new DirectoryNotFoundException("The Van Buren install does not exist: " + root);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await RunAsync(token => _catalog ??= VanBurenWorldCatalogBuilder.Build(
            _install ??= VanBurenWorldInstall.Open(_root), CurrentGeneration, token), cancellationToken)
            .ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Checks that an entry is one of this source's loaded catalog.</summary>
    /// <param name="entry">The entry.</param>
    /// <exception cref="ArgumentException">The entry belongs to another source or generation.</exception>
    public void Validate(WorldEntry entry)
    {
        _ = Resolve(entry);
    }

    /// <summary>The map of one level.</summary>
    /// <param name="entry">The level's entry.</param>
    /// <param name="cancellationToken">Cancels the load, and retires the map's tiles once it is loaded.</param>
    /// <returns>The map, or null for an entry without one.</returns>
    public async ValueTask<VanBurenWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (Resolve(entry) is not { } file)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var level = Level(file, token);
            if (level.Scene is null)
            {
                return VanBurenWorldMapBuilder.Build(level, this, CurrentGeneration, null, token);
            }

            var ladder = VanBurenWorldTopView.Ladder(level);
            var tiles = new VanBurenWorldMapTiles(
                NewTiles(file, VanBurenWorldRoofs.Lifted, false, ladder, cancellationToken),
                NewTiles(file, VanBurenWorldRoofs.On, false, ladder, cancellationToken),
                NewTiles(file, VanBurenWorldRoofs.Lifted, true, ladder, cancellationToken));
            try
            {
                lock (_disposeLock)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _tileSources.UnionWith(tiles.All);
                }

                foreach (var source in tiles.All)
                {
                    source.RetireWithEntry(RemoveRetiredTiles);
                }

                return VanBurenWorldMapBuilder.Build(level, this, CurrentGeneration, tiles, token);
            }
            catch (Exception original)
            {
                var failures = await RetireAsync(tiles.All).ConfigureAwait(false);
                if (failures.Count != 0)
                {
                    failures.Insert(0, original);
                    throw new AggregateException("Van Buren map preparation and retirement failed.", failures);
                }

                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The 3D scene of one level; its models load later, through the scene's content provider.</summary>
    /// <param name="entry">The level's entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null for a level without one.</returns>
    public async ValueTask<VanBurenWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        if (Resolve(entry) is not { Scene: not null } file)
        {
            return null;
        }

        return await RunAsync(token =>
        {
            var level = Level(file, token);
            return VanBurenWorldSceneBuilder.Build(level, level.Objects(Install, token),
                new VanBurenWorldSceneContent(this));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A model of a 3D scene.</summary>
    /// <param name="key">The key: a level's id for its geometry, or <see cref="VanBurenWorldIds.Object" />'s.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The model, or null for a key this install does not serve.</returns>
    public async ValueTask<ModelDocument?> LoadModelAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!VanBurenWorldIds.TryModelKey(key, out var id, out var model, out var entity) ||
            !TryGetLevel(id, out var file) || file.Scene is null)
        {
            return null;
        }

        return await RunAsync(token =>
        {
            var level = Level(file, token);
            if (model is null)
            {
                return VanBurenWorldSceneModel.Level(level, level.Pictures(Install, token), token);
            }

            return level.LightOn(entity) is { } light && Install.ReadPlaced(model) is { } placed
                ? VanBurenWorldSceneModel.Object(placed, key, light, Install.ReadTexture, token)
                : null;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The surfaces of one picture of a level, and the level.</summary>
    /// <param name="file">The level.</param>
    /// <param name="roofs">The buildings' state.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surfaces.</returns>
    /// <exception cref="ArgumentException">The level has no scene.</exception>
    internal async Task<TopDownSurfaceSet> LoadSurfacesAsync(VanBurenWorldLevelFile file, VanBurenWorldRoofs roofs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        return await RunAsync(token =>
        {
            var id = VanBurenWorldIds.Level(file.Stem);
            for (var node = _surfaceSets.First; node is not null; node = node.Next)
            {
                if (node.Value.Roofs == roofs && string.Equals(node.Value.Id, id, StringComparison.Ordinal))
                {
                    _surfaceSets.Remove(node);
                    _surfaceSets.AddFirst(node);
                    return node.Value.Set;
                }
            }

            var level = Level(file, token);
            var set = VanBurenWorldTopView.Build(level, level.Pictures(Install, token), roofs,
                VanBurenWorldTopView.Ladder(level), token);
            _surfaceSets.AddFirst((id, roofs, set));
            while (_surfaceSets.Count > CachedSurfaceSets)
            {
                _surfaceSets.RemoveLast();
            }

            return set;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The level an entry opens.</summary>
    /// <param name="entryId">The entry id.</param>
    /// <param name="file">The level.</param>
    /// <returns>Whether the loaded catalog holds it.</returns>
    internal bool TryGetLevel(string entryId, [NotNullWhen(true)] out VanBurenWorldLevelFile? file)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        file = null;
        return _catalog is { } catalog && catalog.Levels.TryGetValue(entryId, out file);
    }

    /// <summary>Reads a level, as the map does.</summary>
    /// <param name="file">The level.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The level.</returns>
    internal ValueTask<VanBurenWorldLevel> LoadLevelAsync(VanBurenWorldLevelFile file,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        return RunAsync(token => Level(file, token), cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        lock (_disposeLock)
        {
            _disposed = true; // Admission closes before cancellation, task publication or any await.
            if (_disposeTask is null || _disposeTask.IsFaulted || _disposeTask.IsCanceled)
            {
                _disposeTask = DisposeCoreAsync();
            }

            return new ValueTask(_disposeTask);
        }
    }

    private VanBurenWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Van Buren world catalog has not been loaded.");

    private static async Task<List<Exception>> RetireAsync(IReadOnlyList<TopDownTileSource> tiles)
    {
        List<Exception> failures = [];
        foreach (var source in tiles)
        {
            try
            {
                await source.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }

        return failures;
    }

    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); // Publish the attempt before invoking cancellation or owner callbacks.
        List<Exception> failures = [];
        try
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            failures.Add(failure);
        }

        TopDownTileSource[] tiles;
        lock (_disposeLock)
        {
            tiles = [.. _tileSources];
        }

        // A tile source's lazy build needs the gate: never wait for one while holding it.
        failures.AddRange(await RetireAsync(tiles).ConfigureAwait(false));
        if (failures.Count != 0)
        {
            throw new AggregateException("Van Buren tile retirement failed.", failures);
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _levels.Clear();
            _surfaceSets.Clear();
            _install = null;
            _lifetime.Dispose();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void RemoveRetiredTiles(TopDownTileSource tiles)
    {
        lock (_disposeLock)
        {
            _tileSources.Remove(tiles);
        }
    }

    private TopDownTileSource NewTiles(VanBurenWorldLevelFile file, VanBurenWorldRoofs roofs, bool heights,
        TopDownLevelLadder ladder, CancellationToken entryLifetime)
    {
        return new TopDownTileSource(ladder, buildToken => LoadSurfacesAsync(file, roofs, buildToken),
            CurrentGeneration, entryLifetime: entryLifetime, ownerLifetime: _lifetime.Token,
            paint: heights ? TopDownPaint.Height : TopDownPaint.Surface,
            ramp: heights ? static set => TopDownHeightRamp.Of(set) : null);
    }

    private VanBurenWorldLevelFile? Resolve(WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (_catalog is not { } catalog || !catalog.Catalog.TryGetEntry(entry.Id, out _))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return catalog.Levels.GetValueOrDefault(entry.Id);
    }

    private VanBurenWorldLevel Level(VanBurenWorldLevelFile file, CancellationToken cancellationToken)
    {
        for (var node = _levels.First; node is not null; node = node.Next)
        {
            if (ReferenceEquals(node.Value.File, file))
            {
                _levels.Remove(node);
                _levels.AddFirst(node);
                return node.Value;
            }
        }

        var level = VanBurenWorldLevel.Load(Install, file, cancellationToken);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    private ValueTask<T> RunAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        return RunTaskAsync(token => Task.FromResult(work(token)), cancellationToken);
    }

    private async ValueTask<T> RunTaskAsync<T>(Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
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

using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Fallout: Brotherhood of Steel adapter of the one world viewer: the catalog of an install's levels (either disc:
///     the PS2 build folder or disc image, the Xbox <c>extracted</c> folder or disc image), and per level its map document
///     (the textured top view, the vertex lighting, the height and the game's own automap as one exclusive group of raster
///     layers, the level's starts and its placed objects and actors as markers, <see cref="BosLevelWorldMapBuilder" />)
///     and its scene document (one instance per part of the scene reader's level: the world, every placed object, actor
///     and drawn held weapon, and the ground, the markers sharing the objects' and actors' identities; the start pose, the
///     walk and the engine's floor search and wall sweep as the collision, <see cref="BosLevelWorldSceneBuilder" />), in
///     one frame (<see cref="BosLevelWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Levels are found by the S1 locator and their files read by the BoS format readers
///         (<c>Core/Formats/BrotherhoodOfSteel</c>: the level file, the string database, the clump, the world, the placement
///         list); the start, the ground and the walls come from the S1 loader's world (<see cref="BosLevelWorldLevel" />)
///         and the engine's floor search and wall sweep over its ground tables; 2D is the automap that world holds, decoded
///         by <see cref="BosAutomap" /> (the one decode path for both consoles), beside the top view of the very scene
///         document the 3D view draws (<see cref="BosLevelWorldTopView" />, through <see cref="WorldTopDown" />); 3D is the scene reader <see cref="BosLevelSceneModelReader" /> (<c>bmt.bos.level</c>, owner ruling
///         D2) over the level file, its clumps resolved by the <c>scene</c> command's companion source
///         (<see cref="BosLevelSceneCompanionSource" />), exactly as <c>scene info</c> and the Assets preview read a level.
///         No new parser.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the root's existence;
///         <see cref="LoadCatalogAsync" /> opens the install (mounting a disc image), reads every level's file and string
///         database once (and, on a loose tree, its level clump's header and table) and builds the catalog once. Loads run one
///         at a time on the thread pool, observe cancellation, and keep the last <see cref="CachedLevels" /> loaded levels.
///         The source is immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new
///         source with a new generation.
///     </para>
///     <para>
///         <b>Parts</b> (bos-level-instances, design 3.B.4). A level is read once, through the scene reader's parts
///         (<see cref="BosLevelSceneModelReader.ReadParts" />, Preview: decoded textures), into the one-entry
///         <c>_parts</c> cache (<see cref="BosLevelWorldParts" />: the part documents by model key, the scene's instances and
///         the element table, which <see cref="BosLevelWorldLevel.Elements" /> then also carries for the map's markers). A
///         scene load reads the parts before it builds the scene (the scene needs every placement's transform and
///         document), so the work the presenter's first model load did moves to the scene load and the presenter's model
///         loads, one per distinct model key, hit the cache; a level the scene reader refuses now fails the scene load with
///         the reader's reason (no retail level: LAB_1 and PS2 LAB_2B still fail Shared's budgets later, in the presenter).
///         The bare level identity still resolves to the composed level document (the reader's <c>Read</c>, a fresh read
///         kept in its own one-entry cache, <c>_composed</c>): no view asks for it.
///     </para>
///     <para>
///         <b>Top view</b> (bos-map-layers, design 3.A.6). A map load creates three lazy tile sources over the level's
///         ladder (<see cref="BosLevelWorldTopView.Ladder" />) and reads no model; the first tile a view asks for builds a
///         surface set inside the gate, from the cached parts (the textured and height pictures: the world, ground and
///         placed-object instances, <see cref="BosLevelWorldTopView.Scene" />, so the 2D and the 3D view read a level once
///         between them) or the cached lighting document (<see cref="BosLevelWorldTopView.LightingScene" />), never through
///         <see cref="Content" />, whose loads wait on the same gate. The last <see cref="CachedSurfaceSets" /> sets
///         are kept by level and picture (the height layer renders the textured set). The tile sources need no input lease:
///         a build reads the install under the gate, and disposal retires every tile source (awaiting its build) before it
///         takes the gate and releases the install; a render reads only its immutable set. Costs (stated, measured at
///         integration, 4.A.8; review D-22): the cached parts are a second copy of the level beside the presenter's own
///         composition, and a first build or a scene load holds the gate for a whole level read, so the other loads wait
///         behind it.
///     </para>
///     <para>
///         <b>Cost.</b> The catalog reads at most 1 MiB of level file and 1 MiB of string database a level (retail: 54 levels,
///         at most 260,096 and 16,384 bytes). A scene load reads the level file and the level clump (on a loose tree its
///         header, table, world and placement list; on a disc image the clump whole, at most 5,824,512 bytes). The model,
///         loaded once per level by the presenter, is the scene reader's own read: on a loose tree the clumps by header, table
///         and section, on a disc image each clump whole within 64 MiB (the largest retail <c>_T</c> clump is 38,250,496
///         bytes, Xbox CRB_1a); the document stays within the reader's budgets of 4 Mi vertices and 128 Mi texels (retail
///         at most 762,806 vertices, PS2 LAB_2B, and 51,196,863 texels, PS2 LAB_1; <c>BosLevelSceneMemory</c>). A map load
///         reads what a scene load reads (the same cached level) and decodes the automap from the world in memory (at most
///         995 x 851 texels, PS2 LAB_2B: 3.4 MB of RGBA, held twice while the raster is built). The walk
///         reads nothing: its collision queries the loaded world's ground tables in memory, a floor search gathering at
///         most 63 records and scanning at most 14 x 14 samples of each, a sweep at most 255 records over the samples
///         along its path.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="BosLevelWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c> wraps,
///         <see cref="LoadSceneAsync" /> the scene document a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class BosLevelWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    /// <summary>How many loaded levels are kept (a level holds its world section, at most 3,269,344 bytes on retail).</summary>
    public const int CachedLevels = 4;

    /// <summary>How many top-view surface sets are kept (one level's textured and lighting sets).</summary>
    public const int CachedSurfaceSets = 2;

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<BosLevelWorldLevel> _levels = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Lock _disposeLock = new();
    private readonly HashSet<TopDownTileSource> _tileSources = [];
    private readonly LinkedList<(string Id, BosLevelWorldTopViewPaint Paint, TopDownSurfaceSet Set)> _surfaceSets = new();
    private volatile BosLevelWorldCatalogResult? _catalog;
    private volatile bool _disposed;
    private Task? _disposeTask;
    private (string Id, ModelDocument Model)? _composed;
    private BosLevelWorldInstall? _install;
    private (string Id, ModelDocument Model)? _lighting;
    private BosLevelWorldParts? _parts;

    private BosLevelWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
        Content = new BosLevelWorldSceneContent(this);
    }

    /// <summary>The install root: a directory or a disc image.</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal BosLevelWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an install; nothing is read until the catalog loads.</summary>
    /// <param name="root">The install root: a directory (the PS2 build folder, the Xbox <c>extracted</c> folder) or a disc image.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    public static BosLevelWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full) && !File.Exists(full))
        {
            throw new DirectoryNotFoundException("The Brotherhood of Steel install does not exist: " + root);
        }

        return new BosLevelWorldSource(full, generation);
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
    internal async ValueTask<BosLevelWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= BosLevelWorldInstall.Open(Root);
                return BosLevelWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out BosLevelWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>
    ///     Loads the map of an entry of the loaded catalog: the level's raster layers (the top view, the lighting and the
    ///     height as lazy tile sources over its ladder, and the automap) and starts (<see cref="BosLevelWorldMapBuilder" />)
    ///     over the same loaded level its scene uses; no model is read (see the type remarks).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load, and is the map entry's lifetime: its cancellation retires the tile sources.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="NotSupportedException">
    ///     The level does not load (a disc image's level without a world: Xbox LAB_2b), or its automap does not decode (the
    ///     decoder's reason).
    /// </exception>
    public async ValueTask<BosLevelWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var summary = Resolve(entry, WorldCapabilities.Map2D);
        if (summary is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var level = Level(summary, token);
            var (automap, placement) = BosLevelWorldMapBuilder.ReadAutomap(level);
            var ladder = BosLevelWorldTopView.Ladder(placement);
            var platform = level.World.Platform;
            var tiles = new BosLevelWorldMapTiles(
                NewTiles(summary, BosLevelWorldTopViewPaint.Textured, ladder, platform, cancellationToken),
                NewTiles(summary, BosLevelWorldTopViewPaint.Lighting, ladder, platform, cancellationToken),
                NewTiles(summary, BosLevelWorldTopViewPaint.Height, ladder, platform, cancellationToken));
            try
            {
                lock (_disposeLock)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    foreach (var source in tiles.All)
                    {
                        _tileSources.Add(source);
                    }
                }

                foreach (var source in tiles.All)
                {
                    source.RetireWithEntry(RemoveRetiredTiles);
                }

                return BosLevelWorldMapBuilder.Build(level, automap, placement, this, CurrentGeneration, tiles, token);
            }
            catch (Exception original)
            {
                List<Exception> failures = [];
                foreach (var source in tiles.All)
                {
                    try
                    {
                        await source.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (Exception cleanup)
                    {
                        failures.Add(cleanup);
                    }
                }

                if (failures.Count != 0)
                {
                    failures.Insert(0, original);
                    throw new AggregateException("Brotherhood of Steel map preparation and retirement failed.",
                        failures);
                }

                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     What <c>classic map export</c> renders a level from (bos-map-layers, design 3.A.9): the loaded level, its automap,
    ///     where the automap lies and the ladder the map's tile sources use, so the CLI's pictures are the tiles' levels.
    /// </summary>
    /// <param name="summary">A level of the loaded catalog with a scene.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The export's inputs.</returns>
    /// <exception cref="NotSupportedException">The level does not load, or its automap does not decode.</exception>
    internal async ValueTask<BosLevelWorldMapExport> PrepareExportAsync(BosLevelWorldSummary summary,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return await RunAsync(token =>
        {
            var level = Level(summary, token);
            var (automap, placement) = BosLevelWorldMapBuilder.ReadAutomap(level);
            return new BosLevelWorldMapExport(summary, level, automap, placement, BosLevelWorldTopView.Ladder(placement));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     A level's top-view surface set for one picture (see the type remarks): built inside the gate from the cached
    ///     parts (<see cref="BosLevelWorldTopViewPaint.Textured" />, which the height layer also renders: the world, ground
    ///     and placed-object instances, actors and held weapons left out) or the cached lighting document
    ///     (<see cref="BosLevelWorldTopViewPaint.Lighting" />: the world part alone), kept among the last
    ///     <see cref="CachedSurfaceSets" />.
    /// </summary>
    /// <param name="summary">The level.</param>
    /// <param name="paint">The picture.</param>
    /// <param name="ladder">The level's ladder (<see cref="BosLevelWorldTopView.Ladder" />).</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The set.</returns>
    /// <exception cref="InvalidDataException">The model did not load or lower (its reason).</exception>
    internal async Task<TopDownSurfaceSet> LoadSurfacesAsync(BosLevelWorldSummary summary,
        BosLevelWorldTopViewPaint paint, TopDownLevelLadder ladder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(ladder);
        var picture = paint == BosLevelWorldTopViewPaint.Lighting
            ? BosLevelWorldTopViewPaint.Lighting
            : BosLevelWorldTopViewPaint.Textured;
        return await RunTaskAsync(async token =>
        {
            for (var node = _surfaceSets.First; node is not null; node = node.Next)
            {
                if (node.Value.Paint != picture || !string.Equals(node.Value.Id, summary.Id, StringComparison.Ordinal))
                {
                    continue;
                }

                var cached = node.Value;
                _surfaceSets.Remove(node);
                _surfaceSets.AddFirst(cached);
                return cached.Set;
            }

            var level = Level(summary, token);
            var worldKey = BosLevelWorldIds.WorldModel(summary.Id);
            // Already inside the source gate. Never call Content.LoadModelAsync or LoadModelAsync here.
            TopDownSurfaceSet set;
            if (picture == BosLevelWorldTopViewPaint.Lighting)
            {
                set = await WorldTopDown.BuildAsync(BosLevelWorldTopView.LightingScene(level),
                    (key, readToken) => string.Equals(key, worldKey, StringComparison.Ordinal)
                        ? new ValueTask<ModelDocument?>(CachedLightingAsync(summary, readToken))
                        : ValueTask.FromResult<ModelDocument?>(null),
                    BosLevelWorldTopView.Options(ladder), token).ConfigureAwait(false);
            }
            else
            {
                var parts = await CachedPartsAsync(summary, level, token).ConfigureAwait(false);
                var scene = BosLevelWorldSceneBuilder.Build(level, Content, parts);
                set = await WorldTopDown.BuildAsync(BosLevelWorldTopView.Scene(scene),
                    (key, _) => ValueTask.FromResult<ModelDocument?>(parts.Documents.GetValueOrDefault(key)),
                    BosLevelWorldTopView.Options(ladder), token).ConfigureAwait(false);
            }

            token.ThrowIfCancellationRequested();
            if (set.Census.FailedInstances.Count > 0)
            {
                throw new InvalidDataException(string.Join("; ",
                    set.Census.FailedInstances.Select(static failure => failure.Reason)));
            }

            _surfaceSets.AddFirst((summary.Id, picture, set));
            while (_surfaceSets.Count > CachedSurfaceSets)
            {
                _surfaceSets.RemoveLast();
            }

            return set;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog: the level and its parts (see the type remarks), one instance
    ///     per part; the geometry the presenter draws loads later, through <see cref="Content" />, from the cached parts.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="NotSupportedException">
    ///     The level does not load (a disc image's level without a world: Xbox LAB_2b), or the scene reader refuses it (its
    ///     own reason).
    /// </exception>
    public async ValueTask<BosLevelWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var summary = Resolve(entry, WorldCapabilities.Scene3D);
        if (summary is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var level = Level(summary, token);
            var parts = await CachedPartsAsync(summary, level, token).ConfigureAwait(false);
            return BosLevelWorldSceneBuilder.Build(level, Content, parts);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a level of the loaded catalog, the input of its scene document.</summary>
    /// <param name="levelId">A level identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold as a level with a scene.</returns>
    internal async ValueTask<BosLevelWorldLevel?> LoadLevelAsync(string levelId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(levelId);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(levelId, out var summary) || !summary.HasScene)
        {
            return null;
        }

        return await RunAsync(token => Level(summary, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names (<see cref="BosLevelWorldIds" />): a part key
    ///     (<c>&lt;level&gt;#world</c>, <c>#ground</c>, <c>#object/...</c>) resolves to the cached parts' document, read with
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />) through the one-entry parts cache the scene and the top
    ///     view share; the bare level identity resolves to the scene reader's composition of the level, read afresh into its
    ///     own one-entry cache.
    /// </summary>
    /// <param name="modelKey">A level identity, or a part key of one.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    ///     The model, or null for a key whose level the loaded catalog does not hold as a level with a scene, or a part key
    ///     the level's parts do not hold.
    /// </returns>
    /// <exception cref="NotSupportedException">The scene reader refuses the level (its own reason).</exception>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        var levelId = BosLevelWorldIds.LevelOfModel(modelKey);
        if (_catalog is not { } catalog || !catalog.Levels.TryGetValue(levelId, out var summary) || !summary.HasScene)
        {
            return null;
        }

        if (levelId.Length == modelKey.Length)
        {
            return await RunTaskAsync(token => CachedComposedAsync(summary, token), cancellationToken)
                .ConfigureAwait(false);
        }

        return await RunTaskAsync<ModelDocument?>(async token =>
        {
            var parts = await CachedPartsAsync(summary, Level(summary, token), token).ConfigureAwait(false);
            return parts.Documents.GetValueOrDefault(modelKey);
        }, cancellationToken).ConfigureAwait(false);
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

    private void RemoveRetiredTiles(TopDownTileSource tiles)
    {
        lock (_disposeLock)
        {
            _tileSources.Remove(tiles);
        }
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

        if (failures.Count != 0)
        {
            throw new AggregateException("Brotherhood of Steel tile retirement failed.", failures);
        }

        BosLevelWorldInstall? install;
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _levels.Clear();
            _surfaceSets.Clear();
            _parts = null;
            _composed = null;
            _lighting = null;
            install = _install;
            _install = null;
            _lifetime.Dispose();
        }
        finally
        {
            _gate.Release();
        }

        if (install is not null)
        {
            await install.DisposeAsync().ConfigureAwait(false);
        }
    }

    private BosLevelWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Brotherhood of Steel world catalog has not been loaded.");

    private BosLevelWorldSummary? Resolve(WorldEntry entry, WorldCapabilities capability)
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

        return (entry.Capabilities & capability) == 0 ? null : target.Level;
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

    /// <summary>A loaded level, from the cache of the last few.</summary>
    /// <remarks>Called inside the gate.</remarks>
    private BosLevelWorldLevel Level(BosLevelWorldSummary summary, CancellationToken cancellationToken)
    {
        for (var node = _levels.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.Summary.Id, summary.Id, StringComparison.Ordinal))
            {
                _levels.Remove(node);
                _levels.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var level = BosLevelWorldLevel.Load(Install, summary, cancellationToken);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    /// <summary>
    ///     A map's tile source for one picture (see the type remarks), its build the source's cached surface set; the
    ///     textured picture of an Xbox level shown through the Xbox's display gamma ramp
    ///     (<see cref="BosLevelWorldTopView.DisplayRamp" />), the lighting and height pictures never.
    /// </summary>
    private TopDownTileSource NewTiles(BosLevelWorldSummary summary, BosLevelWorldTopViewPaint paint,
        TopDownLevelLadder ladder, BosPlatform platform, CancellationToken entryLifetime)
    {
        var heights = paint == BosLevelWorldTopViewPaint.Height;
        Func<TopDownSurfaceSet, TopDownHeightRamp>? ramp = heights ? BosLevelWorldTopView.HeightRamp : null;
        var display = paint == BosLevelWorldTopViewPaint.Textured ? BosLevelWorldTopView.DisplayRamp(platform) : null;
        return new TopDownTileSource(ladder, buildToken => LoadSurfacesAsync(summary, paint, ladder, buildToken),
            CurrentGeneration, entryLifetime: entryLifetime, ownerLifetime: _lifetime.Token,
            paint: heights ? TopDownPaint.Height : TopDownPaint.Surface, ramp: ramp, display: display);
    }

    /// <summary>
    ///     The level's parts from the one-entry cache, read on a miss (inside the gate; see the type remarks); the level
    ///     carries their element table afterwards (<see cref="BosLevelWorldLevel.Elements" />).
    /// </summary>
    private async Task<BosLevelWorldParts> CachedPartsAsync(BosLevelWorldSummary summary, BosLevelWorldLevel level,
        CancellationToken token)
    {
        if (_parts is { } cached && string.Equals(cached.LevelId, summary.Id, StringComparison.Ordinal))
        {
            level.Elements = cached.Elements;
            return cached;
        }

        _parts = null;
        var read = await ReadAsync(summary, ModelReadPurpose.Preview,
            static (reader, item, context, readToken) => reader.ReadParts(item, context, readToken), token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var parts = BosLevelWorldParts.From(summary.Id, read, token);
        _parts = parts;
        level.Elements = parts.Elements;
        return parts;
    }

    /// <summary>The level's composed document from its one-entry cache, read on a miss (inside the gate).</summary>
    private async Task<ModelDocument?> CachedComposedAsync(BosLevelWorldSummary summary, CancellationToken token)
    {
        if (_composed is { } cached && string.Equals(cached.Id, summary.Id, StringComparison.Ordinal))
        {
            return cached.Model;
        }

        _composed = null;
        var model = await ReadAsync(summary, ModelReadPurpose.Preview,
            static (reader, item, context, readToken) => reader.Read(item, context, readToken).Document, token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        _composed = (summary.Id, model);
        return model;
    }

    /// <summary>The level's lighting document from its one-entry cache, read on a miss (inside the gate).</summary>
    private async Task<ModelDocument?> CachedLightingAsync(BosLevelWorldSummary summary, CancellationToken token)
    {
        if (_lighting is { } cached && string.Equals(cached.Id, summary.Id, StringComparison.Ordinal))
        {
            return cached.Model;
        }

        _lighting = null;
        var model = await ReadAsync(summary, ModelReadPurpose.Inspection,
            static (reader, item, context, readToken) => reader.ReadWorldLighting(item, context, readToken), token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        _lighting = (summary.Id, model);
        return model;
    }

    /// <summary>
    ///     Reads one level through the scene reader: the level file as the install's item (<see cref="BosLevelWorldInstall.CreateLevelItem" />),
    ///     its clumps through the <c>scene</c> command's companion source with no extra data root, and a fresh cache scope,
    ///     with the given purpose: the parts or the composed level with decoded textures
    ///     (<see cref="ModelReadPurpose.Preview" />), or the world's lighting surface alone, which decodes no pixel
    ///     (<see cref="ModelReadPurpose.Inspection" />). What the read returns outlives the read's companions and cache.
    /// </summary>
    private async Task<T> ReadAsync<T>(BosLevelWorldSummary summary, ModelReadPurpose purpose,
        Func<BosLevelSceneModelReader, ModelSourceItem, ModelReadContext, CancellationToken, T> read,
        CancellationToken cancellationToken)
    {
        var install = Install;
        var directory = summary.Directory;
        var bytes = install.ReadBounded(directory.DataFilePath, BosLevelWorldInstall.MaximumDataFileBytes,
                        out var reason) ??
                    throw new NotSupportedException(reason);
        var item = install.CreateLevelItem(directory, bytes.LongLength);
        var companions = new BosLevelSceneCompanionSource([]);
        await using (companions.ConfigureAwait(false))
        {
            var cache = BethesdaModelRegistration.CreateCache();
            try
            {
                using var input = new MemoryStream(bytes, false);
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                    companions.ResolveAsync, purpose);
                return read(new BosLevelSceneModelReader(), item, context, cancellationToken);
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}

/// <summary>What <c>classic map export</c> renders a Brotherhood of Steel level from (<see cref="BosLevelWorldSource.PrepareExportAsync" />).</summary>
/// <param name="Summary">The level.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Automap">Its decoded automap.</param>
/// <param name="Placement">Where the automap lies.</param>
/// <param name="Ladder">The top view's ladder, the one the map's tile sources use.</param>
internal sealed record BosLevelWorldMapExport(
    BosLevelWorldSummary Summary,
    BosLevelWorldLevel Level,
    BosAutomap Automap,
    BosAutomapPlacement Placement,
    TopDownLevelLadder Ladder);

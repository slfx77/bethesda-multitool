using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP adapter of the one world viewer: the catalog of a UMD's zones (the pack entries whose class
///     registry declares a <c>CZone</c>), the UMD an extracted tree or the image itself
///     (<see cref="OblivionPspWorldInstall" />), and per zone its map document (the top view of its scene, the stored-color
///     picture and the placed entities as markers) and its scene document (the render world and sky domes as instance 0,
///     each drawn placement as its own instance, the start pose), sharing one frame (<see cref="OblivionPspWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> The pack is <see cref="OblivionPspArchive" />, an entry's content
///         <see cref="OblivionPspEntryContent" />, the world <see cref="RwWorldReader" /> and the rasters
///         <see cref="RwPspTextureDictionaryReader" /> and <see cref="RwPspTexture" />;
///         the map's pictures and the scene's models are all built from one loaded geometry
///         (<see cref="OblivionPspWorldGeometry" />), the last of which is kept for the other view, with the zone's parts
///         (<see cref="OblivionPspZoneModelParts" />) and its top view's surfaces. Textures bind through each zone's chain
///         (<see cref="OblivionPspTextureChain" />); <see cref="Open(string, long)" /> recognizes the packs whose
///         persistent streams are read by <see cref="OblivionPspPersistentStreamTable.Retail" />.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open(string, long)" /> touches nothing but the root's existence;
///         <see cref="LoadCatalogAsync" /> parses the pack's tables (an image is mounted then, and held open until the
///         source is disposed), reads every zone entry once (one at a time) and builds the catalog once. Loads run one at
///         a time on the thread pool and observe cancellation and the source's lifetime. The source is immutable for its
///         <see cref="CurrentGeneration" />; a host that reloads the install opens a new source. A map's top view is a lazy
///         <see cref="TopDownTileSource" />: <see cref="LoadMapAsync" /> builds none of it; its first tile builds the zone's
///         parts and surfaces once (under the source's gate, never through <see cref="Content" />), and disposal retires
///         every tile source before the install is released. The surfaces hold decoded pixels only, never the mounted
///         image, so the tile source takes no input lease (design review N-3).
///     </para>
///     <para>
///         <b>Scene loads read the geometry</b> (psp-map-and-picking): the instance list needs the placements, so
///         <see cref="LoadSceneAsync" /> loads the zone's geometry and builds its parts; an entry that no longer reads (its
///         bytes changed since the catalog read them) now fails the scene load itself with
///         <see cref="InvalidDataException" />, where before only its model failed (design review S-9). A catalog thumbnail
///         names its capture by the geometry-free framing scene (<see cref="LoadSceneFramingAsync" />) and loads the scene
///         only on a cache miss (design review M-1).
///     </para>
///     <para>
///         <b>Drawn</b>: the render world with the zone's world lights baked into its vertex colors
///         (<see cref="OblivionPspWorldLights" />), and the placed objects (doors, containers, static, solid and scene objects
///         and the effect objects of <c>rwID_RWS</c> resources; <see cref="OblivionPspPlacedObjectSet" />), each drawn
///         placement its own scene instance carrying its entity marker's identity, the ones the game hides at load in the
///         default-off <c>scene.editor</c> layer set (<see cref="OblivionPspWorldDocumentSource.HiddenLayerSets" />), and the
///         sky domes as Shared's camera-centered sky; the 2D map's default picture is the top view of that scene
///         (<see cref="OblivionPspTopView" />). <b>Not drawn yet</b>: fog, particles, the MatFX dual passes, the
///         <c>CZoneCollision</c> world as walk collision and the AI navigation mesh.
///     </para>
/// </remarks>
internal sealed class OblivionPspWorldSource : IWorldCatalogSource, IClassicWorldThumbnailIdentitySource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _disposeLock = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly CancellationToken _lifetimeToken;
    private readonly HashSet<TopDownTileSource> _tileSources = [];
    private volatile OblivionPspWorldCatalogResult? _catalog;
    private volatile bool _disposed;
    private Task? _disposeTask;
    private OblivionPspWorldGeometry? _geometry;
    private int _geometryLoads;
    private OblivionPspWorldInstall? _install;
    private OblivionPspZoneModelParts? _parts;
    private int _partBuilds;
    private readonly OblivionPspPersistentStreamTable _streams;
    private (OblivionPspWorldZone Zone, TopDownSurfaceSet Set)? _surfaces;
    private int _surfaceBuilds;

    private OblivionPspWorldSource(string root, long generation, OblivionPspPersistentStreamTable streams)
    {
        Root = root;
        CurrentGeneration = generation;
        _streams = streams;
        _lifetimeToken = _lifetime.Token;
        Content = new OblivionPspWorldSceneContent(this);
    }

    /// <summary>The install root (the extracted UMD tree's directory, or the UMD image).</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model keys through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal OblivionPspWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>How many times a zone's geometry was loaded (a cache miss), for tests of what a load reads.</summary>
    internal int GeometryLoadCount => Volatile.Read(ref _geometryLoads);

    /// <summary>How many times a zone's parts were built, for tests of what a load builds.</summary>
    internal int PartBuildCount => Volatile.Read(ref _partBuilds);

    /// <summary>How many times a top view's surfaces were built, for tests of the lazy tile source.</summary>
    internal int SurfaceBuildCount => Volatile.Read(ref _surfaceBuilds);

    /// <summary>Opens a source over an install root; nothing is read until the catalog loads.</summary>
    /// <param name="root">
    ///     The extracted UMD tree (the directory holding <c>PSP_GAME</c>), or the UMD image that is the install (a
    ///     <c>.iso</c>, or the <c>.chd</c> the corpus stores), which <see cref="OblivionPspWorldInstall.Open" /> checks.
    /// </param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    public static OblivionPspWorldSource Open(string root, long generation = 0)
    {
        return Open(root, generation, OblivionPspPersistentStreamTable.Retail);
    }

    /// <summary>
    ///     Opens a source whose pack is recognized by <paramref name="streams" /> instead of the retail table (tests build
    ///     their own); nothing is read until the catalog loads.
    /// </summary>
    /// <param name="root">The install root (see <see cref="Open(string, long)" />).</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <param name="streams">The builds whose persistent stream lists are read.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    internal static OblivionPspWorldSource Open(string root, long generation, OblivionPspPersistentStreamTable streams)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        ArgumentNullException.ThrowIfNull(streams);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full) && !File.Exists(full))
        {
            throw new DirectoryNotFoundException("The Oblivion PSP install root does not exist: " + root);
        }

        return new OblivionPspWorldSource(full, generation, streams);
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
    internal async ValueTask<OblivionPspWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= OblivionPspWorldInstall.Open(Root);
                return OblivionPspWorldCatalogBuilder.Build(install, CurrentGeneration, _streams, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out OblivionPspWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Builds the same top-view surfaces as the map's lazy tile source, for portable PNG export.</summary>
    /// <param name="entry">The exact entry of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the gated build.</param>
    /// <returns>The source-owned set; the caller keeps this source alive until rendering finishes.</returns>
    /// <exception cref="InvalidOperationException">The entry offers no map.</exception>
    internal Task<TopDownSurfaceSet> BuildTopViewAsync(WorldEntry entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var zone = Resolve(entry, WorldCapabilities.Map2D) ??
                   throw new InvalidOperationException(entry.Id + " offers no Oblivion PSP map.");
        return LoadSurfacesAsync(zone, cancellationToken);
    }

    /// <summary>
    ///     Loads the map of an entry of the loaded catalog: the stored-color picture and the markers at once, the top view
    ///     as a lazy tile source (see the type remarks).
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load, and is the map entry's lifetime for its top view.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<OblivionPspWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Map2D);
        if (zone is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var geometry = Geometry(zone, token);
            var tiles = new TopDownTileSource(OblivionPspTopView.Ladder(Footprint(zone)),
                buildToken => LoadSurfacesAsync(zone, buildToken), CurrentGeneration,
                entryLifetime: cancellationToken, ownerLifetime: _lifetimeToken);
            try
            {
                lock (_disposeLock)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _tileSources.Add(tiles);
                }

                tiles.RetireWithEntry(RemoveRetiredTiles);
                return OblivionPspWorldMapBuilder.Build(geometry, this, CurrentGeneration, tiles, token);
            }
            catch (Exception original)
            {
                try
                {
                    await tiles.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception cleanup)
                {
                    throw new AggregateException("Oblivion PSP map preparation and retirement failed.", original,
                        cleanup);
                }

                throw;
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog: the zone's geometry and parts load with it (see the type
    ///     remarks); the models load later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    /// <exception cref="InvalidDataException">The zone's entry changed since the catalog read it and no longer reads.</exception>
    public async ValueTask<OblivionPspWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(token => OblivionPspWorldSceneBuilder.Build(Parts(zone, token), Content),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the framing scene of an entry (<see cref="OblivionPspWorldSceneBuilder.BuildFraming" />): instance 0
    ///     alone, reading no geometry, its start pose, bounds, walk metrics and background the full scene's.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The framing scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<OblivionPspWorldSceneResult?> LoadSceneFramingAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(_ => OblivionPspWorldSceneBuilder.BuildFraming(zone, Content), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a model key names: the whole-zone document for a zone identity
    ///     (<see cref="OblivionPspWorldIds.Zone" />, built afresh on every call, as the export lane and tools read it), or a
    ///     part of the zone's split scene (<see cref="OblivionPspWorldIds.TryParsePart" />, from the cached parts).
    /// </summary>
    /// <param name="modelKey">A zone identity or a zone part's key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    ///     The model, or null for a key the loaded catalog does not hold as a zone with a view, or a part the zone does not
    ///     hold (an ordinal that places nothing, another zone's resource).
    /// </returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog)
        {
            return null;
        }

        if (OblivionPspWorldIds.TryParseZone(modelKey, out var key))
        {
            if (!catalog.Zones.TryGetValue(key, out var whole) || !whole.HasView)
            {
                return null;
            }

            return await RunAsync(token => OblivionPspWorldModelBuilder.Build(Geometry(whole, token),
                SourceIdentity(whole), token), cancellationToken).ConfigureAwait(false);
        }

        if (!OblivionPspWorldIds.TryParsePart(modelKey, out var zoneKey) ||
            !catalog.Zones.TryGetValue(zoneKey, out var zone) || !zone.HasView)
        {
            return null;
        }

        return await RunAsync(token => Parts(zone, token).TryGetModel(modelKey, out var model) ? model : null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a zone's geometry for a test or a tool, through the same cache the views use.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The geometry, or null when the entry offers no view.</returns>
    internal async ValueTask<OblivionPspWorldGeometry?> LoadGeometryAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        return zone is null
            ? null
            : await RunAsync(token => Geometry(zone, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a zone's parts for a test or a tool, through the same cache the views use.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The parts, or null when the entry offers no view.</returns>
    internal async ValueTask<OblivionPspZoneModelParts?> LoadPartsAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        return zone is null
            ? null
            : await RunAsync(token => Parts(zone, token), cancellationToken).ConfigureAwait(false);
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

        // A tile source's lazy build takes _gate. Never wait for one while holding that gate.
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
            throw new AggregateException("Oblivion PSP tile retirement failed.", failures);
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _surfaces = null;
            _parts = null;
            _geometry = null;
            _install?.Dispose();
            _install = null;
            _lifetime.Dispose();
        }
        finally
        {
            _gate.Release();
        }
    }

    private OblivionPspWorldZone? Resolve(WorldEntry entry, WorldCapabilities capability)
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

        return (entry.Capabilities & capability) == 0 ? null : target.Zone;
    }

    /// <summary>The zone's geometry: the cached one when it is this zone's, else loaded (under the gate).</summary>
    private OblivionPspWorldGeometry Geometry(OblivionPspWorldZone zone, CancellationToken cancellationToken)
    {
        if (_geometry is { } cached && ReferenceEquals(cached.Zone, zone))
        {
            return cached;
        }

        var install = _install ?? throw new InvalidOperationException("The Oblivion PSP catalog has not been loaded.");
        var catalog = _catalog ?? throw new InvalidOperationException("The Oblivion PSP catalog has not been loaded.");
        var loaded = LoadGeometry(install, catalog, zone, cancellationToken);
        Interlocked.Increment(ref _geometryLoads);
        _geometry = loaded;
        return loaded;
    }

    /// <summary>The zone's parts: the cached ones when they are this zone's, else built from its geometry (under the gate).</summary>
    private OblivionPspZoneModelParts Parts(OblivionPspWorldZone zone, CancellationToken cancellationToken)
    {
        if (_parts is { } cached && ReferenceEquals(cached.Zone, zone))
        {
            return cached;
        }

        var built = OblivionPspZoneModelParts.Build(Geometry(zone, cancellationToken), SourceIdentity(zone),
            cancellationToken);
        Interlocked.Increment(ref _partBuilds);
        _parts = built;
        return built;
    }

    /// <summary>
    ///     A zone's top-view surfaces: the cached set when it is this zone's, else built over its split scene, each model
    ///     read from the parts (under the gate: never <see cref="Content" /> or <see cref="LoadModelAsync" />, whose loads
    ///     wait on it). Any failed instance refuses the whole top view (none fails in retail): a failed world part here,
    ///     with a message naming the zone, any other failed instance in <see cref="TopDownTileSource" />, which refuses a
    ///     set whose census lists a failure; the tile source shows either message.
    /// </summary>
    private async Task<TopDownSurfaceSet> LoadSurfacesAsync(OblivionPspWorldZone zone, CancellationToken cancellationToken)
    {
        return await RunTaskAsync(async token =>
        {
            if (_surfaces is { } cached && ReferenceEquals(cached.Zone, zone))
            {
                return cached.Set;
            }

            Interlocked.Increment(ref _surfaceBuilds);
            var parts = Parts(zone, token);
            var scene = OblivionPspWorldSceneBuilder.Build(parts, Content).Document;
            var set = await OblivionPspTopView.BuildAsync(scene, parts, Footprint(zone), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var world = set.Census.FailedInstances
                .Where(failure => string.Equals(failure.ModelKey, parts.WorldKey, StringComparison.Ordinal))
                .Select(static failure => failure.Reason).ToArray();
            if (world.Length > 0)
            {
                throw new InvalidDataException("The top view of " + zone.EntryName + " cannot draw its world: " +
                                               string.Join("; ", world));
            }

            _surfaces = (zone, set);
            return set;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A zone's footprint from above (<see cref="OblivionPspWorldFrame.Footprint" /> of its world's bounds).</summary>
    private static MapRectangle Footprint(OblivionPspWorldZone zone)
    {
        var world = zone.World ?? throw new InvalidOperationException("The zone offers no world: " + zone.Refusal);
        return OblivionPspWorldFrame.Footprint(world.Inf, world.Sup);
    }

    /// <summary>
    ///     Loads a zone's geometry as the views load it: its pack's persistent dictionaries and the pack-wide index of the
    ///     zones holding each raster name, so the texture chain binds as it does here. The scene reader's zone source
    ///     (<c>OblivionPspZoneSource</c>, psp-zone-export) loads through it too.
    /// </summary>
    /// <param name="install">The opened install.</param>
    /// <param name="catalog">The install's catalog.</param>
    /// <param name="zone">A zone of that catalog, with a view.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <returns>The geometry.</returns>
    internal static OblivionPspWorldGeometry LoadGeometry(OblivionPspWorldInstall install,
        OblivionPspWorldCatalogResult catalog, OblivionPspWorldZone zone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(zone);
        return OblivionPspWorldGeometry.Load(install, zone, catalog.Persistent,
            name => catalog.Elsewhere(name, zone.EntryName), cancellationToken);
    }

    /// <summary>
    ///     A zone document's source identity: the pack's path (<see cref="OblivionPspWorldInstall.PackPath" />), <c>#</c>
    ///     and the zone's entry name.
    /// </summary>
    /// <param name="install">The opened install.</param>
    /// <param name="zone">The zone.</param>
    /// <returns>The identity.</returns>
    internal static string SourceIdentity(OblivionPspWorldInstall install, OblivionPspWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(zone);
        return install.PackPath + "#" + zone.EntryName;
    }

    /// <inheritdoc />
    public async ValueTask<ThumbnailCacheKey?> GetThumbnailKeyAsync(WorldEntry entry,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(_ => OblivionPspWorldThumbnailIdentity.Create(
            _install?.PackPath ?? throw new InvalidOperationException("The install has not been opened."),
            zone, _catalog?.Persistent ?? throw new InvalidOperationException("The catalog has not been loaded.")),
            token).ConfigureAwait(false);
    }

    private string SourceIdentity(OblivionPspWorldZone zone)
    {
        // The install is open whenever a catalog exists, which every caller requires; the root stands in otherwise.
        return _install is { } install ? SourceIdentity(install, zone) : Root + "#" + zone.EntryName;
    }

    private async ValueTask<T> RunAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        await _gate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(lifetime.Token), lifetime.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask<T> RunTaskAsync<T>(Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken);
        await _gate.WaitAsync(lifetime.Token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(lifetime.Token), lifetime.Token).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }
}

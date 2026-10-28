using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP adapter of the one world viewer: the catalog of a UMD's zones (the pack entries whose class
///     registry declares a <c>CZone</c>), the UMD an extracted tree or the image itself
///     (<see cref="OblivionPspWorldInstall" />), and per zone its map document (the render world from above and the placed
///     entities as markers) and its scene document (the render world's model by key, the start pose), sharing one frame
///     (<see cref="OblivionPspWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> The pack is <see cref="OblivionPspArchive" />, an entry's content
///         <see cref="OblivionPspEntryContent" />, the world <see cref="RwWorldReader" /> and the rasters
///         <see cref="RwPspTextureDictionaryReader" /> and <see cref="RwPspTexture" />;
///         the map's picture and the scene's model are both built from one loaded geometry
///         (<see cref="OblivionPspWorldGeometry" />), the last of which is kept for the other view. Textures bind through
///         each zone's chain (<see cref="OblivionPspTextureChain" />); <see cref="Open(string, long)" /> recognizes the
///         packs whose persistent streams are read by <see cref="OblivionPspPersistentStreamTable.Retail" />.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open(string, long)" /> touches nothing but the root's existence;
///         <see cref="LoadCatalogAsync" /> parses the pack's tables (an image is mounted then, and held open until the
///         source is disposed), reads every zone entry once (one at a time) and builds the catalog once. Loads run one at
///         a time on the thread pool and observe cancellation. The source is immutable for its
///         <see cref="CurrentGeneration" />; a host that reloads the install opens a new source.
///     </para>
///     <para>
///         <b>Drawn</b>: the render world with the zone's world lights baked into its vertex colors
///         (<see cref="OblivionPspWorldLights" />), and the placed objects (doors, containers, static, solid and scene objects
///         and the effect objects of <c>rwID_RWS</c> resources; <see cref="OblivionPspPlacedObjectSet" />) in the same model,
///         the ones the game hides at load in the default-off <c>scene.editor</c> layer set
///         (<see cref="OblivionPspWorldDocumentSource.HiddenLayerSets" />), and the sky domes as Shared's camera-centered
///         sky. <b>Not drawn yet</b>: fog, particles, the MatFX dual passes, the <c>CZoneCollision</c> world as walk
///         collision and the AI navigation mesh.
///     </para>
/// </remarks>
internal sealed class OblivionPspWorldSource : IWorldCatalogSource, IClassicWorldThumbnailIdentitySource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile OblivionPspWorldCatalogResult? _catalog;
    private bool _disposed;
    private OblivionPspWorldGeometry? _geometry;
    private OblivionPspWorldInstall? _install;
    private readonly OblivionPspPersistentStreamTable _streams;

    private OblivionPspWorldSource(string root, long generation, OblivionPspPersistentStreamTable streams)
    {
        Root = root;
        CurrentGeneration = generation;
        _streams = streams;
        Content = new OblivionPspWorldSceneContent(this);
    }

    /// <summary>The install root (the extracted UMD tree's directory, or the UMD image).</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal OblivionPspWorldCatalogResult? CatalogResult => _catalog;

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

    /// <summary>Loads the map of an entry of the loaded catalog.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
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

        return await RunAsync(token => OblivionPspWorldMapBuilder.Build(Geometry(zone, token), this,
            CurrentGeneration, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<OblivionPspWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(_ => OblivionPspWorldSceneBuilder.Build(zone, Content), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Builds the model document a scene's model key names: the zone's render world.</summary>
    /// <param name="modelKey">A zone identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a zone with a view.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !OblivionPspWorldIds.TryParseZone(modelKey, out var key) ||
            !catalog.Zones.TryGetValue(key, out var zone) || !zone.HasView)
        {
            return null;
        }

        return await RunAsync(token => OblivionPspWorldModelBuilder.Build(Geometry(zone, token),
            SourceIdentity(zone), token), cancellationToken).ConfigureAwait(false);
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

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _geometry = null;
            _install?.Dispose();
            _install = null;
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
        _geometry = loaded;
        return loaded;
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

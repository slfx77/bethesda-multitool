using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The Shadowkey adapter of the one world viewer (slice S6): the catalog of a Shadowkey application directory's zones,
///     and per zone its map document (the grid's rasters, structured placement, trigger and path markers, legend, cell
///     grid) and its scene document (the zone reader's composed geometry by key, the start pose), sharing one frame
///     (<see cref="ShadowkeyWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Every zone file is read by the BMT Shadowkey readers (<c>Core/Formats/Travels/Shadowkey</c>,
///         <see cref="ShadowkeyWorldZone" />); the rasters are the game-colored floor plan
///         (<c>ShadowkeyZoneFloorPlan</c>, reading the zone's <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c>) and the classic 2D
///         pane's diagnostic layers (<c>ShadowkeyZoneLevel2DSource</c>); and 3D is the zone reader
///         <see cref="ShadowkeyZoneModelReader" />
///         (<c>bmt.shadowkey.zone</c>) over the zone's <c>.zmp</c> as an item of a folder source over the application
///         directory, its companions resolved by Shared's within-source resolver (the files beside it), exactly as
///         <c>mesh info &lt;zone&gt;.zmp</c> reads a zone (<c>BethesdaModelWorkflow.IsSiblingCompanionInput</c>). No new
///         parser.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads every zone's small files once and builds the catalog once; both views of a
///         zone read those parsed tables back. Loads run one at a time on the thread pool and observe cancellation. The source
///         is immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new source with a
///         new generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="ShadowkeyWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c>
///         wraps, and <see cref="LoadSceneAsync" /> the scene document a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class ShadowkeyWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ShadowkeyWorldCatalogResult? _catalog;
    private bool _disposed;
    private ShadowkeyWorldInstall? _install;

    private ShadowkeyWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
        Content = new ShadowkeyWorldSceneContent(this);
    }

    /// <summary>The Shadowkey application directory (<c>system\apps\6R51</c>).</summary>
    public string Root { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal ShadowkeyWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over a Shadowkey application directory; nothing is read until the catalog loads.</summary>
    /// <param name="root">The directory holding <c>6R51.APP</c>, the zone files and the packs.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static ShadowkeyWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Shadowkey application directory does not exist: " + root);
        }

        return new ShadowkeyWorldSource(full, generation);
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
    internal async ValueTask<ShadowkeyWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= ShadowkeyWorldInstall.Open(Root);
                return ShadowkeyWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out ShadowkeyWorldTarget? target)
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
    public async ValueTask<ShadowkeyWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Map2D);
        if (zone is null)
        {
            return null;
        }

        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        return await RunAsync(token => ShadowkeyWorldMapBuilder.Build(zone, install, this, CurrentGeneration, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<ShadowkeyWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(_ => ShadowkeyWorldSceneBuilder.Build(zone, Content), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names: the zone's composition by the zone reader, with decoded
    ///     textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    /// <param name="modelKey">A zone identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a zone with a 3D view.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !ShadowkeyWorldIds.TryParseZone(modelKey, out var key) ||
            !catalog.Zones.TryGetValue(key, out var zone) || !zone.HasScene)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(zone, token), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private ShadowkeyWorldZone? Resolve(WorldEntry entry, WorldCapabilities capability)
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

    /// <summary>
    ///     Reads one zone through the zone reader: the zone's <c>.zmp</c> as the item of a folder source over the application
    ///     directory, Shared's within-source companion resolution (the <c>.zmp</c>'s siblings), and a fresh cache scope.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(ShadowkeyWorldZone zone, CancellationToken cancellationToken)
    {
        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        var name = zone.GridFileName ?? throw new InvalidOperationException("The zone has no grid file.");
        var path = install.Find(name) ?? throw new FileNotFoundException("The install no longer holds " + name + ".");
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var folder = new FolderAssetSource(Root);
        await using (folder.ConfigureAwait(false))
        {
            var entry = new AssetEntry(new AssetReference(folder.Id, Path.GetFileName(path)), bytes.Length,
                Provenance: path);
            var item = new ModelSourceItem(folder, entry);
            var cache = BethesdaModelRegistration.CreateCache();
            try
            {
                using var input = new MemoryStream(bytes, false);
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null, null,
                    ModelReadPurpose.Preview);
                return new ShadowkeyZoneModelReader().Read(item, context, cancellationToken).Document;
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}

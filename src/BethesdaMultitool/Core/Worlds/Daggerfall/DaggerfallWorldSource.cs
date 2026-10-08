using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall adapter of the one world viewer (slice S6): the catalog of a Daggerfall install's world map, regions,
///     locations and dungeons, the world map document (WOODS.WLD, CLIMATE.PAK and POLITIC.PAK rasters, one structured
///     marker per location) and, per dungeon, its map document (RDB block grid and object markers) and scene document (the
///     dungeon scene reader's composed geometry by key, the start pose), the two sharing one frame
///     (<see cref="DaggerfallWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> MAPS.BSA parses through <see cref="DaggerfallMapsFile" />, the heightmap through
///         <see cref="DaggerfallWoodsFile" />, the overlays through <see cref="DaggerfallPakFile" /> and draws through
///         <c>DaggerfallMapLevel2DSource</c> (the classic pane's and <c>classic map export</c>'s pixels); a dungeon is the
///         record the MAPS.BSA dungeon container serves (<see cref="DaggerfallDungeonSource" />, as <c>scene info MAPS.BSA -e
///         "Region/Name"</c> addresses it), parsed by <see cref="DaggerfallDungeonRecord" />, its blocks resolved by
///         <see cref="DaggerfallSceneBlocks.Place" /> through the classic companions over the data directory
///         (<see cref="ClassicModelCompanions" />: BLOCKS.BSA, ARCH3D.BSA, TEXTURE.nnn and ART_PAL.COL, each bounded by the
///         1 MiB <c>scene info</c> charges a Daggerfall companion, <see cref="BethesdaSceneWorkflow.CompanionEntryBytes" />),
///         and its 3D geometry is the dungeon scene reader's (<see cref="DaggerfallDungeonSceneModelReader" />,
///         <c>bmt.daggerfall.dungeon</c>, owner ruling D2) over the same record and companions.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads MAPS.BSA once and builds the catalog from it alone (no block, raster or scene
///         is read for the catalog). The world map is built on its first load and kept; the dungeon container and the
///         companions open on the first dungeon load and stay open until disposal; the last four loaded dungeons are kept.
///         Loads run one at a time on the thread pool and observe cancellation. The source is immutable for its
///         <see cref="CurrentGeneration" />; a host that reloads the install opens a new source with a new generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="DaggerfallWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>.
///     </para>
/// </remarks>
internal sealed class DaggerfallWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    private const int CachedLevels = 4;

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<DaggerfallDungeonLevel> _levels = new();
    private volatile DaggerfallWorldCatalogResult? _catalog;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private DaggerfallDungeonSource? _dungeons;
    private DaggerfallWorldInstall? _install;
    private DaggerfallWorldMapResult? _worldMap;

    private DaggerfallWorldSource(string installRoot, long generation)
    {
        InstallRoot = installRoot;
        CurrentGeneration = generation;
        Content = new DaggerfallWorldSceneContent(this);
    }

    /// <summary>The install root (the directory holding ARENA2, or ARENA2 itself).</summary>
    public string InstallRoot { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every dungeon scene of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal DaggerfallWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over a Daggerfall install; nothing is read until the catalog loads.</summary>
    /// <param name="installRoot">The directory holding ARENA2 (what the classic locator detects), or ARENA2 itself.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static DaggerfallWorldSource Open(string installRoot, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(installRoot);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Daggerfall install directory does not exist: " + installRoot);
        }

        return new DaggerfallWorldSource(full, generation);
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
    /// <exception cref="FileNotFoundException">The install holds no MAPS.BSA.</exception>
    internal async ValueTask<DaggerfallWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= DaggerfallWorldInstall.Locate(InstallRoot);
                var maps = DaggerfallMapsFile.Open(Require(install, DaggerfallWorldInstall.MapsArchiveName));
                return DaggerfallWorldCatalogBuilder.Build(maps, CurrentGeneration, cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out DaggerfallWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Loads the map presentation of an entry of the loaded catalog: the world map or a dungeon map.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The presentation, or null when the entry offers no map.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Map2D);
        if (document is null)
        {
            return null;
        }

        if (document.Kind == DaggerfallWorldDocumentKind.World)
        {
            var world = await RunAsync(WorldMap, cancellationToken).ConfigureAwait(false);
            return DaggerfallWorldInspection.MapPresentation(entry, world);
        }

        var dungeon = await RunTaskAsync(async token => DaggerfallDungeonMapBuilder.Build(
            await LevelAsync(document, token).ConfigureAwait(false), this, CurrentGeneration, token),
            cancellationToken).ConfigureAwait(false);
        return DaggerfallWorldInspection.MapPresentation(entry, dungeon);
    }

    /// <summary>
    ///     Loads the scene of a dungeon entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<DaggerfallDungeonSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Scene3D);
        if (document is not { Kind: DaggerfallWorldDocumentKind.Dungeon })
        {
            return null;
        }

        return await RunTaskAsync(async token => DaggerfallDungeonSceneBuilder.Build(
            await LevelAsync(document, token).ConfigureAwait(false), Content), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds (once) and returns the world map.</summary>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The world map.</returns>
    /// <exception cref="InvalidOperationException">The catalog has not been loaded.</exception>
    internal ValueTask<DaggerfallWorldMapResult> LoadWorldMapAsync(CancellationToken cancellationToken = default)
    {
        return RunAsync(WorldMap, cancellationToken);
    }

    /// <summary>Loads a dungeon document's level (record and resolved blocks), the input of both of its views.</summary>
    /// <param name="documentId">A dungeon document identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold as a dungeon.</returns>
    internal async ValueTask<DaggerfallDungeonLevel?> LoadLevelAsync(string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(documentId, out var document) ||
            document.Kind != DaggerfallWorldDocumentKind.Dungeon)
        {
            return null;
        }

        return await RunTaskAsync(token => LevelAsync(document, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names: the dungeon's composition by the dungeon scene reader, with
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    /// <param name="modelKey">A dungeon identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a dungeon with a 3D view.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !DaggerfallWorldIds.TryParseDungeon(modelKey, out _, out _) ||
            !catalog.Documents.TryGetValue(modelKey, out var document) ||
            document.Kind != DaggerfallWorldDocumentKind.Dungeon)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(document, token), cancellationToken).ConfigureAwait(false);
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
            _levels.Clear();
            _worldMap = null;
            if (_dungeons is not null)
            {
                await _dungeons.DisposeAsync().ConfigureAwait(false);
                _dungeons = null;
            }

            if (_companions is not null)
            {
                await _companions.DisposeAsync().ConfigureAwait(false);
                _companions = null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private DaggerfallWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Daggerfall world catalog has not been loaded.");

    private DaggerfallWorldCatalogResult Catalog =>
        _catalog ?? throw new InvalidOperationException("The Daggerfall world catalog has not been loaded.");

    private static string Require(DaggerfallWorldInstall install, string fileName)
    {
        return install.FindFile(fileName) ??
               throw new FileNotFoundException("The Daggerfall install holds no " + fileName + " in " +
                                               install.DataRoot + ".", Path.Combine(install.DataRoot, fileName));
    }

    private DaggerfallWorldDocument? Resolve(WorldEntry entry, WorldCapabilities capability)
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

        return (entry.Capabilities & capability) == 0 ? null : target.Document;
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

    /// <summary>The world map, built on first use from MAPS.BSA and the three raster files.</summary>
    private DaggerfallWorldMapResult WorldMap(CancellationToken cancellationToken)
    {
        if (_worldMap is { } cached)
        {
            return cached;
        }

        var catalog = Catalog;
        var (woods, woodsReason) = ReadRaster(DaggerfallWorldInstall.WoodsFileName,
            static (bytes, name) => DaggerfallWoodsFile.Parse(bytes, name));
        cancellationToken.ThrowIfCancellationRequested();
        var (climate, climateReason) = ReadRaster(DaggerfallWorldInstall.ClimateFileName,
            static (bytes, name) => DaggerfallPakFile.Parse(bytes, name));
        var (politic, politicReason) = ReadRaster(DaggerfallWorldInstall.PoliticFileName,
            static (bytes, name) => DaggerfallPakFile.Parse(bytes, name));
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = new DaggerfallWorldMapInputs(catalog.Maps, woods, woodsReason, climate, climateReason, politic,
            politicReason);
        var built = DaggerfallWorldMapBuilder.Build(inputs, this, CurrentGeneration, cancellationToken);
        _worldMap = built;
        return built;
    }

    /// <summary>A raster file of the data directory parsed, or why it is not drawn.</summary>
    private (T? Parsed, string? Reason) ReadRaster<T>(string fileName, Func<byte[], string, T> parse)
        where T : class
    {
        if (Install.FindFile(fileName) is not { } path)
        {
            return (null, "the install holds no " + fileName);
        }

        try
        {
            return (parse(File.ReadAllBytes(path), Path.GetFileName(path)), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, Path.GetFileName(path) + " does not read: " + error.Message);
        }
    }

    /// <summary>A loaded dungeon, from the cache of the last few (see <see cref="DaggerfallDungeonLevel" />).</summary>
    private async Task<DaggerfallDungeonLevel> LevelAsync(DaggerfallWorldDocument document,
        CancellationToken cancellationToken)
    {
        for (var node = _levels.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.Document.Id, document.Id, StringComparison.Ordinal))
            {
                _levels.Remove(node);
                _levels.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var catalog = Catalog;
        var region = catalog.Region(document.Region);
        var location = catalog.Location(document.Region, document.LocationIndex) ??
                       throw new InvalidOperationException("MAPS.BSA holds no location for " + document.Id + ".");
        var item = DungeonItem(region, location);
        byte[] bytes;
        var input = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
        await using (input.ConfigureAwait(false))
        {
            bytes = Bs6SceneModelReader.ReadBounded(input, DaggerfallDungeonSceneFormat.MaximumSourceBytes,
                cancellationToken);
        }

        if (!DaggerfallDungeonRecord.TryParse(bytes, out var record, out var reason))
        {
            throw new InvalidDataException("The dungeon record " + item.Reference.Path + " does not parse: " + reason +
                                           ".");
        }

        var blocks = DaggerfallSceneBlocks.Place(item, record, Companions().ResolveAsync, cancellationToken);
        var level = new DaggerfallDungeonLevel(document, region, location, item.Reference.Path, record, blocks);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    /// <summary>
    ///     A location's dungeon record as the MAPS.BSA dungeon container serves it: the first record of the region's
    ///     MAPDITEM table keyed by the location's exterior id, the one <see cref="DaggerfallMapsFile" /> attached.
    /// </summary>
    private ModelSourceItem DungeonItem(DaggerfallRegion region, DaggerfallLocation location)
    {
        var dungeons = _dungeons ??= DaggerfallDungeonSource.TryOpen(Require(Install,
                                         DaggerfallWorldInstall.MapsArchiveName)) ??
                                     throw new InvalidDataException(
                                         "MAPS.BSA does not open as the dungeon scene reader's container (its directory " +
                                         "is not the 248 region tables).");
        var entry = dungeons.FindEntry(region.Index, location.LocationId) ??
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"MAPDITEM.{region.Index:D3} keys no dungeon record by the exterior location id {location.LocationId} of '{location.Name}'."));
        return new ModelSourceItem(dungeons, entry);
    }

    private ClassicModelCompanions Companions()
    {
        return _companions ??=
            ClassicModelCompanions.OpenDataRoots([Install.DataRoot], Bs6SceneMemory.MeshCompanionAllowance);
    }

    /// <summary>
    ///     Reads one dungeon through the dungeon scene reader: the record the container serves as the item, the classic
    ///     companions over the data directory, and a fresh cache scope, as <c>scene info</c> reads it.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(DaggerfallWorldDocument document,
        CancellationToken cancellationToken)
    {
        var catalog = Catalog;
        var region = catalog.Region(document.Region);
        var location = catalog.Location(document.Region, document.LocationIndex) ??
                       throw new InvalidOperationException("MAPS.BSA holds no location for " + document.Id + ".");
        var item = DungeonItem(region, location);
        var companions = Companions();
        var input = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
        await using (input.ConfigureAwait(false))
        {
            var cache = BethesdaSceneRegistration.CreateCache();
            try
            {
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                    companions.ResolveAsync, ModelReadPurpose.Preview);
                return new DaggerfallDungeonSceneModelReader().Read(item, context, cancellationToken).Document;
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}

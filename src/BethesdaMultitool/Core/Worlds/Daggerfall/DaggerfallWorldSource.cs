using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall adapter of the one world viewer (slice S6): the catalog of a Daggerfall install's world map, regions,
///     locations, exteriors and dungeons, the world map document (WOODS.WLD, CLIMATE.PAK and POLITIC.PAK rasters, one
///     structured marker per location, in the travel map's dot colors from FMAP_PAL.COL,
///     <see cref="DaggerfallTravelMapColors" />); per exterior, its map document (the composed automap, the RMB block grid
///     and one marker per sub-block) and scene document (one instance per block of the RMB scene reader's block document, the
///     start pose), the two sharing one frame (<see cref="DaggerfallExteriorFrame" />); and per dungeon, its map document
///     (RDB block grid and object markers) and scene document (the dungeon scene reader's composed geometry by key, the
///     start pose), the two sharing one frame (<see cref="DaggerfallWorldFrame" />); and per location, its wilderness: the
///     terrain FALL.EXE keeps resident after a fast travel there (<see cref="DaggerfallWildernessLevel" />), its map document
///     (the textured top view of its scene, the pixels, plateaus and locations) and scene document (the ground, the scenery
///     chunks and the town's blocks on its plateau, the engine's ground collision, the sky), the two sharing one frame
///     (<see cref="DaggerfallWildernessFrame" />).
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
///         <c>bmt.daggerfall.dungeon</c>, owner ruling D2) over the same record and companions. An exterior's block names
///         and grid follow FALL.EXE (<see cref="DaggerfallExteriorLayout" />, RE-30), its blocks are read as the RMB scene
///         reader reads a location's (<see cref="DaggerfallRmbSceneBlocks.Resolve" /> through the same companions), and a
///         block's 3D geometry is the RMB scene reader's document of that block
///         (<see cref="DaggerfallRmbSceneModelReader" />, <c>bmt.daggerfall.rmb</c>) under the location's climate set, read
///         from CLIMATE.PAK as FALL.EXE reads it (<see cref="DaggerfallRmbClimate.PakCell" />, RE-31; the presentation default
///         when the install holds no readable CLIMATE.PAK) and with the slot's ground shift (the northmost row of a location
///         with 8 block rows, <see cref="DaggerfallExteriorSceneBuilder.GroundShifted" />), keyed by that set, that shift
///         and the block's entry name. The exterior map's game automap layer draws through PAL.RAW
///         (<see cref="DaggerfallPalRaw" />), read once; without a readable PAL.RAW an exterior map has no such layer and
///         opens on its diagnostic automap (<see cref="GamePaletteUnavailableReason" />). A dungeon scene's frame clear is
///         the same PAL.RAW's entry 0xDF, or retail's color without one
///         (<see cref="DaggerfallDungeonSceneBuilder.FrameClear" />). An exterior scene's background is its sky as FALL.EXE
///         draws it (<see cref="DaggerfallSkyBackground" />): the default moment (<see cref="DaggerfallSkyState.Recommended" />,
///         owner decision O1, 2026-10-26) under the location's climate, read through the same PAL.RAW and the sky's own
///         files (<see cref="DaggerfallWorldSky" />: the state's SKYnn.DAT at its time step, HAZE.000, NIGHTSKY.COL and the
///         NITEnnI0.IMG files, each read once); declined with the reason when the install cannot give it. An exterior's
///         climate set is the one FALL.EXE's sub_88A68 picks at that moment (<see cref="DaggerfallRmbClimate.AtMoment" />,
///         owner decision O-W4: winter for climate classes 1, 3 and 5).
///     </para>
///     <para>
///         <b>Wildernesses.</b> A wilderness is built from WOODS.WLD's records and REGFLAT.BIN's nature tables (each read
///         whole once and kept), CLIMATE.PAK at the arrival pixel (the set at the default moment), the location's region
///         table (the MAPTABLE the travel code loads for its target, review WR-01) and the location's exterior blocks (the
///         city stamp) by <see cref="DaggerfallTerrainArrival" /> under scenario S0 (owner decision O-W2); its ground and its
///         sixteen scenery chunks are built from the level the first time a view asks, read for a one-entry WOODS.WLD
///         occurrence (<see cref="DaggerfallWildernessAssetSource" />) through the same companions with a fresh cache scope,
///         and kept with the level; its city blocks are the RMB scene reader's block documents read objects only. Its model
///         keys name their location, so a key asked for after its level left the cache rebuilds the level (review WR-06).
///         The 2D map's top view is a <see cref="TopDownTileSource" /> whose lazy build runs inside this source's gate and
///         reads the level's ground and the objects-only blocks through gate-free internals, never
///         <see cref="LoadModelAsync" /> (review WR-04); it needs no input lease, because the build reads the companions
///         under the gate, which disposal takes only after every tile source is retired, and a tile's render reads only the
///         built surfaces.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads MAPS.BSA and BLOCKS.BSA's directory once and builds the catalog from them
///         (no block payload, raster or scene is read for the catalog). The world map is built on its first load and kept;
///         the dungeon container and the companions open on the first dungeon or exterior load and stay open until
///         disposal; the last four loaded dungeons, the last four loaded exteriors and the last four loaded wildernesses are
///         kept. Loads run one at a time on the thread pool and observe cancellation. The source is immutable for its
///         <see cref="CurrentGeneration" />; a host that reloads the install opens a new source with a new generation.
///         Disposal (Arena's order, review WR-04) closes admission, cancels the source's lifetime, retires every tile source
///         and only then takes the gate to release the caches, the dungeon container and the companions: a lazy top-view
///         build waits on the gate, so the gate is never held while a build is awaited.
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
    private readonly LinkedList<DaggerfallExteriorLevel> _exteriors = new();
    private readonly LinkedList<DaggerfallDungeonLevel> _levels = new();
    private readonly LinkedList<DaggerfallWildernessLevel> _wildernesses = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _disposeLock = new();
    private readonly HashSet<TopDownTileSource> _tileSources = [];
    private readonly DaggerfallWorldSky _sky = new();
    private volatile DaggerfallWorldCatalogResult? _catalog;
    private ClassicModelCompanions? _companions;
    private DaggerfallPakFile? _climatePak;
    private bool _climatePakRead;
    private string? _climatePakReason;
    private volatile bool _disposed;
    private Task? _disposeTask;
    private DaggerfallDungeonSource? _dungeons;
    private ModelSourceItem? _exteriorOwner;
    private Palette? _gamePalette;
    private bool _gamePaletteRead;
    private DaggerfallWorldInstall? _install;
    private Dictionary<int, (DaggerfallRegion Region, DaggerfallLocation Location)>? _locationsByPixel;
    private DaggerfallRegFlatFile? _regFlat;
    private bool _regFlatRead;
    private string? _regFlatReason;
    private ModelSourceItem? _wildernessOwner;
    private DaggerfallWoodsFile? _woods;
    private bool _woodsRead;
    private string? _woodsReason;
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

    /// <summary>
    ///     Why exterior maps carry no game automap layer, exterior scenes no sky and a dungeon's frame clear takes retail's
    ///     color (the install holds no readable PAL.RAW), or null (known once an exterior map, an exterior scene or a dungeon
    ///     scene has loaded).
    /// </summary>
    public string? GamePaletteUnavailableReason { get; private set; }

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

    /// <summary>
    ///     Builds the catalog once (see the type remarks) and returns it with every entry's target. A missing or unreadable
    ///     BLOCKS.BSA does not fail the catalog: every exterior is listed with no view and the reason.
    /// </summary>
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
                var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Require(install, DaggerfallWorldInstall.MapsArchiveName));
                var (blocks, blocksReason) = ReadBlockDirectory(install);
                return DaggerfallWorldCatalogBuilder.Build(maps, CurrentGeneration, blocks, blocksReason,
                    WildernessReason(install), cancellationToken);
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

    /// <summary>Loads the map presentation of an entry of the loaded catalog: the world map, an exterior map or a dungeon map.</summary>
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

        if (document.Kind == DaggerfallWorldDocumentKind.Exterior)
        {
            var exterior = await RunAsync(token => ExteriorMap(document, token), cancellationToken)
                .ConfigureAwait(false);
            return DaggerfallWorldInspection.MapPresentation(entry, exterior);
        }

        if (document.Kind == DaggerfallWorldDocumentKind.Wilderness)
        {
            var wilderness = await RunTaskAsync(token => WildernessMapAsync(document, cancellationToken, token),
                cancellationToken).ConfigureAwait(false);
            return DaggerfallWorldInspection.MapPresentation(entry, wilderness);
        }

        var dungeon = await RunTaskAsync(async token => DaggerfallDungeonMapBuilder.Build(
            await LevelAsync(document, token).ConfigureAwait(false), this, CurrentGeneration, token),
            cancellationToken).ConfigureAwait(false);
        return DaggerfallWorldInspection.MapPresentation(entry, dungeon);
    }

    /// <summary>
    ///     Loads the scene of a dungeon entry of the loaded catalog, its frame clear from PAL.RAW (read once); its geometry
    ///     loads later, through <see cref="Content" />.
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

        return await RunTaskAsync(async token =>
        {
            var level = await LevelAsync(document, token).ConfigureAwait(false);
            var frameClear = DaggerfallDungeonSceneBuilder.FrameClear(GamePalette(), GamePaletteUnavailableReason);
            return DaggerfallDungeonSceneBuilder.Build(level, Content, frameClear);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an exterior entry of the loaded catalog, its sky from the install (see the type remarks); its
    ///     blocks' geometry loads later, through <see cref="Content" />, one model key per block.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers no exterior scene.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<DaggerfallExteriorSceneResult?> LoadExteriorSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Scene3D);
        if (document is not { Kind: DaggerfallWorldDocumentKind.Exterior })
        {
            return null;
        }

        return await RunAsync(token =>
        {
            var level = Exterior(document, token);
            var (sky, reason) = _sky.Load(Install, GamePalette(), GamePaletteUnavailableReason,
                DaggerfallSkyState.Recommended(level.Climate.Climate));
            return DaggerfallExteriorSceneBuilder.Build(level, Content, sky, reason);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of a wilderness entry of the loaded catalog (see the type remarks), its sky as the exteriors'
    ///     (the default moment under the arrival's climate); its ground, scenery and city blocks load later, through
    ///     <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers no wilderness scene.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<DaggerfallWildernessSceneResult?> LoadWildernessSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Scene3D);
        if (document is not { Kind: DaggerfallWorldDocumentKind.Wilderness })
        {
            return null;
        }

        return await RunAsync(token =>
        {
            var level = Wilderness(document, token);
            var (sky, reason) = _sky.Load(Install, GamePalette(), GamePaletteUnavailableReason,
                level.Scenario.SkyState(level.Climate.Climate));
            return DaggerfallWildernessSceneBuilder.Build(level, Content, sky, reason);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a wilderness document's level (the resident terrain after the arrival), the input of both its views.</summary>
    /// <param name="documentId">A wilderness document identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold as a wilderness.</returns>
    internal async ValueTask<DaggerfallWildernessLevel?> LoadWildernessAsync(string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(documentId, out var document) ||
            document.Kind != DaggerfallWorldDocumentKind.Wilderness)
        {
            return null;
        }

        return await RunAsync(token => Wilderness(document, token), cancellationToken).ConfigureAwait(false);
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

    /// <summary>Loads an exterior document's level (layout and blocks), the input of both of its views.</summary>
    /// <param name="documentId">An exterior document identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold as an exterior.</returns>
    internal async ValueTask<DaggerfallExteriorLevel?> LoadExteriorAsync(string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(documentId, out var document) ||
            document.Kind != DaggerfallWorldDocumentKind.Exterior)
        {
            return null;
        }

        return await RunAsync(token => Exterior(document, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names, with decoded textures (<see cref="ModelReadPurpose.Preview" />):
    ///     for a dungeon identity the dungeon's composition by the dungeon scene reader; for an exterior block's key
    ///     (<see cref="DaggerfallWorldIds.BlockModel" />) that one block read by the RMB scene reader under the key's climate
    ///     set and ground shift, as <c>scene info BLOCKS.BSA -e NAME.RMB</c> reads it under the default set, unshifted. A
    ///     block document depends on the location placing it only through that set and that shift. For an objects-only
    ///     block key (<see cref="DaggerfallWorldIds.BlockObjectsModel" />) the block read objects only; for a wilderness key
    ///     (<see cref="DaggerfallWorldIds.TryParseWildernessModel" />) its ground or one of its scenery chunks, its level
    ///     rebuilt from the key when it left the cache, null when the key's scenario or climate set is not the level's.
    /// </summary>
    /// <param name="modelKey">A dungeon identity, an exterior block's key, an objects-only block's key or a wilderness key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    ///     The model, or null for a key the loaded catalog does not hold (a dungeon without a 3D view, or a block BLOCKS.BSA's
    ///     directory does not list), and for a block the companions do not resolve to exactly one entry.
    /// </returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is { } blocksCatalog &&
            DaggerfallWorldIds.TryParseBlockModel(modelKey, out var entryName, out var climate, out var groundShifted))
        {
            return blocksCatalog.Blocks?.Contains(entryName) == true
                ? await RunTaskAsync(token => ReadBlockModelAsync(entryName, climate, groundShifted, false, token),
                    cancellationToken).ConfigureAwait(false)
                : null;
        }

        if (_catalog is { } objectsCatalog &&
            DaggerfallWorldIds.TryParseBlockObjectsModel(modelKey, out var objectsEntry, out var objectsClimate))
        {
            return objectsCatalog.Blocks?.Contains(objectsEntry) == true
                ? await RunTaskAsync(token => ReadBlockModelAsync(objectsEntry, objectsClimate, false, true, token),
                    cancellationToken).ConfigureAwait(false)
                : null;
        }

        if (_catalog is { } wildernessCatalog && DaggerfallWorldIds.TryParseWildernessModel(modelKey, out var region,
                out var index, out var scenarioToken, out var wildernessClimate, out var chunk))
        {
            return wildernessCatalog.Documents.TryGetValue(DaggerfallWorldIds.Wilderness(region, index),
                       out var wildernessDocument) &&
                   wildernessDocument.Kind == DaggerfallWorldDocumentKind.Wilderness
                ? await RunTaskAsync(token => WildernessModelAsync(wildernessDocument, scenarioToken, wildernessClimate,
                    chunk, token), cancellationToken).ConfigureAwait(false)
                : null;
        }

        if (_catalog is not { } catalog || !DaggerfallWorldIds.TryParseDungeon(modelKey, out _, out _) ||
            !catalog.Documents.TryGetValue(modelKey, out var document) ||
            document.Kind != DaggerfallWorldDocumentKind.Dungeon)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(document, token), cancellationToken).ConfigureAwait(false);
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

    /// <summary>
    ///     Retires the tile sources before the gate (a lazy top-view build waits on the gate, so the gate is never held while
    ///     a build is awaited), then releases the caches, the dungeon container and the companions under the gate.
    /// </summary>
    private async Task DisposeCoreAsync()
    {
        await Task.Yield(); // Publish the attempt before invoking cancellation or owner callbacks.
        List<Exception> failures = [];
        try
        {
            await _lifetime.CancelAsync().ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            failures.Add(failure);
        }

        TopDownTileSource[] tiles;
        lock (_disposeLock)
        {
            tiles = [.. _tileSources];
        }

        foreach (var source in tiles)
        {
            try
            {
                await source.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                failures.Add(failure);
            }
        }

        if (failures.Count != 0)
        {
            throw new AggregateException("Daggerfall tile retirement failed.", failures);
        }

        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _levels.Clear();
            _exteriors.Clear();
            _wildernesses.Clear();
            _sky.Clear();
            _worldMap = null;
            _climatePak = null;
            _woods = null;
            _regFlat = null;
            _locationsByPixel = null;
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

            _lifetime.Dispose();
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

    /// <summary>BLOCKS.BSA's directory, or why it is not available (the catalog lists exteriors either way).</summary>
    private static (DaggerfallRmbBlockDirectory? Directory, string? Reason) ReadBlockDirectory(
        DaggerfallWorldInstall install)
    {
        if (install.FindFile(DaggerfallBlocksFile.FileName) is not { } path)
        {
            return (null, "the install holds no " + DaggerfallBlocksFile.FileName);
        }

        try
        {
            return (DaggerfallRmbBlockDirectory.Open(path), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, Path.GetFileName(path) + " does not read: " + error.Message);
        }
    }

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

    /// <summary>The world map, built on first use from MAPS.BSA, the three raster files and FMAP_PAL.COL.</summary>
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
        var (travelPalette, travelPaletteReason) = ReadRaster(DaggerfallWorldInstall.TravelMapPaletteFileName,
            static (bytes, _) => DaggerfallTravelMapPalette.Parse(bytes));
        cancellationToken.ThrowIfCancellationRequested();
        var inputs = new DaggerfallWorldMapInputs(catalog.Maps, woods, woodsReason, climate, climateReason, politic,
            politicReason)
        {
            TravelPalette = travelPalette,
            TravelPaletteReason = travelPaletteReason
        };
        var built = DaggerfallWorldMapBuilder.Build(inputs, this, CurrentGeneration, cancellationToken);
        _worldMap = built;
        return built;
    }

    /// <summary>
    ///     An exterior's map: its level, drawn in PAL.RAW's colors where the game shows them, and why it is not when the
    ///     install holds no readable PAL.RAW (<see cref="GamePaletteUnavailableReason" />, known once PAL.RAW was read).
    /// </summary>
    private DaggerfallExteriorMapResult ExteriorMap(DaggerfallWorldDocument document, CancellationToken cancellationToken)
    {
        var level = Exterior(document, cancellationToken);
        var gamePalette = GamePalette();
        return DaggerfallExteriorMapBuilder.Build(level, this, CurrentGeneration, gamePalette,
            GamePaletteUnavailableReason, cancellationToken);
    }

    /// <summary>PAL.RAW, read on first use; null when the install holds none readable.</summary>
    private Palette? GamePalette()
    {
        if (!_gamePaletteRead)
        {
            (_gamePalette, GamePaletteUnavailableReason) = ReadRaster(DaggerfallPalRaw.FileName,
                static (bytes, name) => DaggerfallPalRaw.Parse(bytes, name));
            _gamePaletteRead = true;
        }

        return _gamePalette;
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

    /// <summary>
    ///     A loaded exterior, from the cache of the last few (see <see cref="DaggerfallExteriorLevel" />): its layout from the
    ///     catalog's MAPS.BSA and BLOCKS.BSA directory, each distinct block read once through the companions.
    /// </summary>
    private DaggerfallExteriorLevel Exterior(DaggerfallWorldDocument document, CancellationToken cancellationToken)
    {
        for (var node = _exteriors.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.Document.Id, document.Id, StringComparison.Ordinal))
            {
                _exteriors.Remove(node);
                _exteriors.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var catalog = Catalog;
        var region = catalog.Region(document.Region);
        var location = catalog.Location(document.Region, document.LocationIndex) ??
                       throw new InvalidOperationException("MAPS.BSA holds no location for " + document.Id + ".");
        var (climate, climateSource) = ExteriorClimate(location);
        var level = DaggerfallExteriorLevel.Load(document, region, location, catalog.Exterior(location),
            ExteriorOwner(), Companions().ResolveAsync, cancellationToken) with
        {
            Climate = climate,
            ClimateSource = climateSource
        };
        _exteriors.AddFirst(level);
        while (_exteriors.Count > CachedLevels)
        {
            _exteriors.RemoveLast();
        }

        return level;
    }

    /// <summary>
    ///     A location's climate set as FALL.EXE reads it (RE-31): the CLIMATE.PAK value at the location's origin
    ///     (<see cref="DaggerfallRmbClimate.PakCell" />), in the variant FALL.EXE's sub_88A68 picks at the default moment
    ///     (noon of day 363, clear weather; owner decisions O1 and O-W4: winter for climate classes 1, 3 and 5); the
    ///     presentation default climate 231 at that moment when the install holds no readable CLIMATE.PAK or the cell holds
    ///     no climate value. CLIMATE.PAK is read once.
    /// </summary>
    private (DaggerfallRmbClimate Climate, string Source) ExteriorClimate(DaggerfallLocation location)
    {
        return ClimateAt(location.WorldX, location.WorldY, "the location's origin", DaggerfallSkyState.Recommended);
    }

    /// <summary>
    ///     The climate set at an engine position at a moment (see <see cref="ExteriorClimate" />), and where it came from. The
    ///     variant is the moment's own (<see cref="DaggerfallSkyState.GroundVariant" />): the caller passes the sky state its
    ///     view draws, so the sky, the ground and the nature always share one moment (design W18).
    /// </summary>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <param name="where">What the position is, for the source text.</param>
    /// <param name="moment">The sky state of the view's moment under a climate value.</param>
    private (DaggerfallRmbClimate Climate, string Source) ClimateAt(int x, int z, string where,
        Func<int, DaggerfallSkyState> moment)
    {
        if (!_climatePakRead)
        {
            (_climatePak, _climatePakReason) = ReadRaster(DaggerfallWorldInstall.ClimateFileName,
                static (bytes, name) => DaggerfallPakFile.Parse(bytes, name));
            _climatePakRead = true;
        }

        var momentDefault = new DaggerfallRmbClimate(DaggerfallRmbClimate.DefaultClimate,
            moment(DaggerfallRmbClimate.DefaultClimate).GroundVariant);
        if (_climatePak is not { } pak)
        {
            return (momentDefault, "the presentation default climate 231 at the default moment (" + _climatePakReason + ")");
        }

        var culture = CultureInfo.InvariantCulture;
        var (column, row) = DaggerfallRmbClimate.PakCell(x, z);
        if (DaggerfallRmbClimate.TryFromPak(pak, x, z, DaggerfallRmbGroundVariant.Dry, out var climate, out var value))
        {
            return (new DaggerfallRmbClimate(climate.Climate, moment(climate.Climate).GroundVariant), string.Create(culture,
                $"CLIMATE.PAK value {value} at column {column}, row {row}, FALL.EXE's lookup at {where}; the variant sub_88A68 picks at the default moment (noon of day 363, clear weather: owner decisions O1 and O-W4)"));
        }

        return (momentDefault, string.Create(culture,
            $"the presentation default climate 231 at the default moment (CLIMATE.PAK holds {value} at column {column}, row {row}, not a climate value)"));
    }

    /// <summary>The occurrence exterior blocks resolve for (<see cref="DaggerfallExteriorAssetSource" />).</summary>
    private ModelSourceItem ExteriorOwner()
    {
        return _exteriorOwner ??= DaggerfallExteriorAssetSource.Owner();
    }

    /// <summary>
    ///     Reads one exterior block through the RMB scene reader under a climate set and ground shift, whole or objects only
    ///     (a wilderness's city block): the block's BLOCKS.BSA entry as the classic companions serve it as the item, the same
    ///     companions for its meshes and textures, and a fresh cache scope. Gate-free: its callers hold the gate.
    /// </summary>
    private async Task<ModelDocument?> ReadBlockModelAsync(string entryName, DaggerfallRmbClimate climate,
        bool groundShifted, bool objectsOnly, CancellationToken cancellationToken)
    {
        var companions = Companions();
        var found = await companions.ResolveAsync(ExteriorOwner(), entryName, cancellationToken).ConfigureAwait(false);
        if (found.Count != 1)
        {
            return null;
        }

        var item = found[0];
        var input = await item.OpenReadAsync(cancellationToken).ConfigureAwait(false);
        await using (input.ConfigureAwait(false))
        {
            var cache = BethesdaSceneRegistration.CreateCache();
            try
            {
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                    companions.ResolveAsync, ModelReadPurpose.Preview);
                return new DaggerfallRmbSceneModelReader(climate, groundShifted, objectsOnly)
                    .Read(item, context, cancellationToken).Document;
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>Why the install cannot build a wilderness (no WOODS.WLD or no REGFLAT.BIN, checked by name), or null.</summary>
    private static string? WildernessReason(DaggerfallWorldInstall install)
    {
        if (install.FindFile(DaggerfallWorldInstall.WoodsFileName) is null)
        {
            return "the install holds no " + DaggerfallWorldInstall.WoodsFileName;
        }

        return install.FindFile(DaggerfallWorldInstall.RegFlatFileName) is null
            ? "the install holds no " + DaggerfallWorldInstall.RegFlatFileName
            : null;
    }

    /// <summary>
    ///     A loaded wilderness, from the cache of the last few (see <see cref="DaggerfallWildernessLevel" />): the location's
    ///     arrival under scenario S0 at the default moment, built from WOODS.WLD, REGFLAT.BIN, CLIMATE.PAK, the location's
    ///     region table and its exterior's blocks.
    /// </summary>
    private DaggerfallWildernessLevel Wilderness(DaggerfallWorldDocument document, CancellationToken cancellationToken)
    {
        for (var node = _wildernesses.First; node is not null; node = node.Next)
        {
            if (string.Equals(node.Value.Document.Id, document.Id, StringComparison.Ordinal))
            {
                _wildernesses.Remove(node);
                _wildernesses.AddFirst(node);
                return node.Value;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var catalog = Catalog;
        var region = catalog.Region(document.Region);
        var location = catalog.Location(document.Region, document.LocationIndex) ??
                       throw new InvalidOperationException("MAPS.BSA holds no location for " + document.Id + ".");
        var woods = Woods() ?? throw new InvalidOperationException(
            "The Daggerfall wilderness cannot be built: " + _woodsReason + ".");
        var regFlat = RegFlat() ?? throw new InvalidOperationException(
            "The Daggerfall wilderness cannot be built: " + _regFlatReason + ".");
        DaggerfallExteriorLevel? exterior = null;
        if (catalog.Documents.TryGetValue(DaggerfallWorldIds.Exterior(document.Region, document.LocationIndex),
                out var exteriorDocument) && exteriorDocument.Kind == DaggerfallWorldDocumentKind.Exterior)
        {
            exterior = Exterior(exteriorDocument, cancellationToken);
        }

        var scenario = DaggerfallWildernessScenario.Recommended(location.MapPixelX, location.MapPixelY);
        var arrivalX = scenario.ArrivalColumn * DaggerfallTerrainTables.PixelUnits + DaggerfallTerrainTables.PixelUnits / 2;
        var arrivalZ = (DaggerfallWoodsFile.Height - scenario.ArrivalRow) * DaggerfallTerrainTables.PixelUnits -
                       DaggerfallTerrainTables.PixelUnits / 2;
        var (climate, climateSource) = ClimateAt(arrivalX, arrivalZ, "the arrival pixel's center", scenario.SkyState);
        cancellationToken.ThrowIfCancellationRequested();
        var level = DaggerfallWildernessLevel.Load(document, region, location, exterior, scenario, climate,
            climateSource, woods, regFlat, cancellationToken);
        _wildernesses.AddFirst(level);
        while (_wildernesses.Count > CachedLevels)
        {
            _wildernesses.RemoveLast();
        }

        return level;
    }

    /// <summary>WOODS.WLD, read whole and parsed once; null with the reason when the install holds none readable.</summary>
    private DaggerfallWoodsFile? Woods()
    {
        if (!_woodsRead)
        {
            (_woods, _woodsReason) = ReadRaster(DaggerfallWorldInstall.WoodsFileName,
                static (bytes, name) => DaggerfallWoodsFile.Parse(bytes, name));
            _woodsRead = true;
        }

        return _woods;
    }

    /// <summary>REGFLAT.BIN, parsed once; null with the reason when the install holds none readable.</summary>
    private DaggerfallRegFlatFile? RegFlat()
    {
        if (!_regFlatRead)
        {
            (_regFlat, _regFlatReason) = ReadRaster(DaggerfallWorldInstall.RegFlatFileName,
                static (bytes, name) => DaggerfallRegFlatFile.Parse(bytes, name));
            _regFlatRead = true;
        }

        return _regFlat;
    }

    /// <summary>The occurrence a wilderness's documents are read for (<see cref="DaggerfallWildernessAssetSource" />).</summary>
    private ModelSourceItem WildernessOwner()
    {
        return _wildernessOwner ??= DaggerfallWildernessAssetSource.Owner();
    }

    /// <summary>Every location whose pixel lies in a wilderness's resident block, with its region, in region then table order.</summary>
    private List<(DaggerfallRegion Region, DaggerfallLocation Location)> LocationsInBlock(DaggerfallWildernessLevel level)
    {
        _locationsByPixel ??= Catalog.Maps.Regions
            .SelectMany(static region => region.Locations.Select(location => (Region: region, Location: location)))
            .GroupBy(static pair => pair.Location.WorldPixelId)
            .ToDictionary(static group => group.Key, static group => group.First());
        var found = new List<(DaggerfallRegion Region, DaggerfallLocation Location)>();
        foreach (var pixel in level.Maps.Resident.Order())
        {
            if (_locationsByPixel.TryGetValue(pixel, out var pair))
            {
                found.Add(pair);
            }
        }

        return found;
    }

    /// <summary>
    ///     A wilderness's map (see the type remarks), its top view a tile source retired with the entry or the source; it
    ///     runs under the gate.
    /// </summary>
    private async Task<DaggerfallWildernessMapResult> WildernessMapAsync(DaggerfallWorldDocument document,
        CancellationToken entryLifetime, CancellationToken cancellationToken)
    {
        var level = Wilderness(document, cancellationToken);
        var tiles = new TopDownTileSource(DaggerfallWildernessTopView.Ladder(),
            buildToken => LoadWildernessSurfacesAsync(document, buildToken), CurrentGeneration,
            entryLifetime: entryLifetime, ownerLifetime: _lifetime.Token);
        try
        {
            lock (_disposeLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _tileSources.Add(tiles);
            }

            tiles.RetireWithEntry(RemoveRetiredTiles);
            return DaggerfallWildernessMapBuilder.Build(level, LocationsInBlock(level), this, CurrentGeneration, tiles);
        }
        catch (Exception original)
        {
            try
            {
                await tiles.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException("Daggerfall wilderness map preparation and retirement failed.", original,
                    cleanup);
            }

            throw;
        }
    }

    /// <summary>
    ///     The top view's surfaces (<see cref="DaggerfallWildernessTopView" />), built inside the gate. Already inside the
    ///     gate: never call <see cref="LoadModelAsync" /> or the content provider here.
    /// </summary>
    private async Task<TopDownSurfaceSet> LoadWildernessSurfacesAsync(DaggerfallWorldDocument document,
        CancellationToken cancellationToken)
    {
        return await RunTaskAsync(async token =>
        {
            var level = Wilderness(document, token);
            return await DaggerfallWildernessTopView.BuildAsync(level,
                (key, readToken) => new ValueTask<ModelDocument?>(TopViewModelAsync(level, key, readToken)),
                token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A model of a wilderness's top-view scene, read gate-free: its ground or an objects-only city block.</summary>
    private async Task<ModelDocument?> TopViewModelAsync(DaggerfallWildernessLevel level, string key,
        CancellationToken cancellationToken)
    {
        if (DaggerfallWorldIds.TryParseWildernessModel(key, out _, out _, out _, out _, out var chunk) && chunk < 0)
        {
            return (await WildernessGroundAsync(level, cancellationToken).ConfigureAwait(false)).Document;
        }

        return DaggerfallWorldIds.TryParseBlockObjectsModel(key, out var entryName, out var climate)
            ? await ReadBlockModelAsync(entryName, climate, false, true, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>
    ///     A wilderness model key's document (review WR-06): its level, rebuilt when it left the cache, then its ground or one
    ///     of its scenery chunks; null when the key's scenario or climate set is not the level's (a stale key).
    /// </summary>
    private async Task<ModelDocument?> WildernessModelAsync(DaggerfallWorldDocument document, string scenarioToken,
        DaggerfallRmbClimate climate, int chunk, CancellationToken cancellationToken)
    {
        var level = Wilderness(document, cancellationToken);
        if (!string.Equals(level.Scenario.Token, scenarioToken, StringComparison.Ordinal) ||
            !level.Climate.Equals(climate))
        {
            return null;
        }

        if (chunk < 0)
        {
            return (await WildernessGroundAsync(level, cancellationToken).ConfigureAwait(false)).Document;
        }

        return (await WildernessSceneryAsync(level, cancellationToken).ConfigureAwait(false)).Chunks[chunk];
    }

    /// <summary>A wilderness's ground document, built once and kept with the level (gate-free: its callers hold the gate).</summary>
    private async Task<DaggerfallWildernessGroundResult> WildernessGroundAsync(DaggerfallWildernessLevel level,
        CancellationToken cancellationToken)
    {
        if (level.Ground is { } cached)
        {
            return cached;
        }

        var ground = await ReadWildernessAsync(level, (owner, context, token) => DaggerfallWildernessGround.Build(owner,
            context, XnGineTextureCodec.Instance, level.Maps, level.Climate.GroundArchive, level.Name + " ground",
            DaggerfallWildernessInspection.GroundRow(level), token), cancellationToken).ConfigureAwait(false);
        level.Ground = ground;
        return ground;
    }

    /// <summary>A wilderness's scenery chunks, built once and kept with the level (gate-free: its callers hold the gate).</summary>
    private async Task<DaggerfallWildernessSceneryResult> WildernessSceneryAsync(DaggerfallWildernessLevel level,
        CancellationToken cancellationToken)
    {
        if (level.Scenery is { } cached)
        {
            return cached;
        }

        var scenery = await ReadWildernessAsync(level, (owner, context, token) => DaggerfallWildernessScenery.Build(owner,
            context, XnGineTextureCodec.Instance, level.Maps, level.Climate.NatureArchive, level.Name,
            DaggerfallWildernessInspection.SceneryRow(level), token), cancellationToken).ConfigureAwait(false);
        level.Scenery = scenery;
        return scenery;
    }

    /// <summary>
    ///     Runs a wilderness document build in a read context (review WR-07): the one-entry WOODS.WLD occurrence as the item,
    ///     an empty input (the occurrence is never read), the classic companions for the TEXTURE files and ART_PAL.COL, a
    ///     fresh cache scope disposed after the build, decoded textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    private async Task<T> ReadWildernessAsync<T>(DaggerfallWildernessLevel level,
        Func<ModelSourceItem, ModelReadContext, CancellationToken, T> build, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        var companions = Companions();
        var owner = WildernessOwner();
        var input = new MemoryStream(Array.Empty<byte>(), false);
        await using (input.ConfigureAwait(false))
        {
            var cache = BethesdaSceneRegistration.CreateCache();
            try
            {
                var context = new ModelReadContext(owner, input, cache, ModelNativeDetail.Metadata, null,
                    companions.ResolveAsync, ModelReadPurpose.Preview);
                return build(owner, context, cancellationToken);
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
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

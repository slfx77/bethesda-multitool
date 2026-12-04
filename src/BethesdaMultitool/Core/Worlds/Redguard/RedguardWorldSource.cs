using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The Redguard adapter of the one world viewer (slice S6, the first family after Arena): the catalog of a Redguard
///     install's maps and WORLD.INI worlds, and per entry its map document (terrain rasters, structured RGM markers,
///     legend, WLD cell grid) and its scene document (the scene reader's individual placements by key, the start pose and
///     Cyrus's walk, <see cref="RedguardWalkMotion" />), sharing one frame (<see cref="RedguardWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> WORLD.INI parses through <see cref="RedguardWorldIni" /> and each map's companion plan
///         through <see cref="RedguardSceneCompanionPlan" /> (the scene reader's own, from the same bytes), maps through
///         <see cref="RedguardRgmFile" />, terrains through <see cref="RedguardWldFile" />, texture sets through
///         <see cref="DaggerfallTextureFile" /> and palettes through <see cref="Palette.LoadDaggerfallCol" />, the rasters are
///         <c>classic map export</c>'s (<c>RedguardWldRasterizer</c>), and 3D is the scene reader
///         <see cref="RedguardSceneModelReader" /> (<c>bmt.redguard.rgm</c>, owner ruling D2) with the classic companions
///         over the data root (<see cref="ClassicModelCompanions" />: WORLD.INI, the map's ROB and loose .3DC, TEXTURE
///         files, SHADE tables and palettes in <c>3dart</c>, the WLD in <c>maps</c>), each companion bounded as
///         <c>scene info</c> bounds a Redguard companion (<see cref="RedguardSceneMemory.CompanionEntryBytes" />). The
///         reader shades the terrain under the document's own WORLD.INI world, as RG.EXE shades the scape
///         (<see cref="RedguardWorldTerrainLight" />, B6), so each document of a map has its own model key; once a palette
///         light publisher is attached (<see cref="AttachPaletteLights" />, Explore &gt; Maps and the capture), the terrain
///         is drawn by Shared palette light programs with the world's haze, and each read publishes its environment. Each level
///         also carries its world's sky as RG.EXE draws it (<see cref="RedguardWorldSky" />: SYSTEM.INI through RG.EXE's
///         own integer reader, the sky through <see cref="RedguardGxaFile" />, its HAZE table through
///         <see cref="RedguardShadeTable" />, the palette through <see cref="Palette.LoadDaggerfallCol" />).
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads WORLD.INI and every map once (the maps through the RGM reader, for their
///         counts, framing and refusals) and builds the catalog once. Loads run one at a time on the thread pool, observe
///         cancellation, and keep the last four loaded levels, one map's drawable parts, the last parsed map and terrain,
///         every texture set and palette read, and every sky input read. The source is immutable for its <see cref="CurrentGeneration" />; a
///         host that reloads the install opens a new source with a new generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="RedguardWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c>
///         wraps, and <see cref="LoadSceneAsync" /> the scene document a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class RedguardWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    private const int CachedLevels = 4;

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<RedguardWorldLevel> _levels = new();
    private readonly Dictionary<string, (Palette? Palette, string? Name)> _palettes =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (DaggerfallTextureFile? Textures, string? Name, string? Reason)> _textures =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly RedguardWorldSky _sky = new();
    private volatile RedguardWorldCatalogResult? _catalog;
    private volatile Action<ScenePaletteLightEnvironment>? _paletteLights;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private RedguardWorldInstall? _install;
    private (string Stem, RedguardRgmFile Map)? _lastMap;
    private (string Path, RedguardWldFile? Terrain, string? Reason)? _lastTerrain;
    private RedguardWorldParts? _parts;

    private RedguardWorldSource(string dataRoot, long generation)
    {
        DataRoot = dataRoot;
        CurrentGeneration = generation;
        Content = new RedguardWorldSceneContent(this);
    }

    /// <summary>The Redguard data directory (the one holding WORLD.INI).</summary>
    public string DataRoot { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal RedguardWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Whether a palette light publisher is attached, so the terrain is drawn by palette light programs.</summary>
    internal bool DrawsPaletteLights => _paletteLights is not null;

    /// <summary>
    ///     Attaches the publisher every later terrain read registers its palette light environment through
    ///     (<see cref="RedguardSceneTerrainLight.PublishPaletteLight" />); the first attachment wins.
    /// </summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
    /// <exception cref="ArgumentNullException">The publisher is null.</exception>
    /// <exception cref="InvalidOperationException">Another publisher is already attached.</exception>
    internal void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
    {
        ArgumentNullException.ThrowIfNull(publish);
        if (Interlocked.CompareExchange(ref _paletteLights, publish, null) is { } attached &&
            !ReferenceEquals(attached, publish))
        {
            throw new InvalidOperationException("The Redguard world source already publishes its palette lights.");
        }
    }

    /// <summary>Opens a source over a Redguard data directory; nothing is read until the catalog loads.</summary>
    /// <param name="dataRoot">The directory holding WORLD.INI, <c>maps</c> and <c>3dart</c>.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static RedguardWorldSource Open(string dataRoot, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(dataRoot);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Redguard data directory does not exist: " + dataRoot);
        }

        return new RedguardWorldSource(full, generation);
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
    internal async ValueTask<RedguardWorldCatalogResult> LoadCatalogResultAsync(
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
                var install = _install ??= RedguardWorldInstall.Open(DataRoot);
                return RedguardWorldCatalogBuilder.Build(install, install.ReadRegistry(), CurrentGeneration,
                    cancellationToken);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out RedguardWorldTarget? target)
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
    public async ValueTask<RedguardWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Map2D);
        if (document is null)
        {
            return null;
        }

        return await RunAsync(token => RedguardWorldMapBuilder.Build(Level(document, token), this,
            CurrentGeneration, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog and resolves its drawable rows. Their shared documents are
    ///     then available by internal part keys through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<RedguardWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Scene3D);
        if (document is null)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
        {
            var level = Level(document, token);
            var parts = await PartsAsync(document, token).ConfigureAwait(false);
            return RedguardWorldSceneBuilder.Build(level, Content, parts);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a document's level (map, world, terrain, surface art), the input of both of its views.</summary>
    /// <param name="documentId">A document identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold.</returns>
    internal async ValueTask<RedguardWorldLevel?> LoadLevelAsync(string documentId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(documentId, out var document))
        {
            return null;
        }

        return await RunAsync(token => Level(document, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Resolves a scene's internal part key or reads the unchanged external whole-map key through the scene reader, with
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />) and the terrain shaded under the document's WORLD.INI
    ///     world (<see cref="RedguardWorldTerrainLight" />).
    /// </summary>
    /// <param name="modelKey">A document identity (<see cref="RedguardWorldDocument.ModelKey" />) or its internal part key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold as a document of a map with a 3D view.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        var partSeparator = modelKey.IndexOf("#part/", StringComparison.Ordinal);
        if (partSeparator >= 0)
        {
            if (_catalog is not { } partCatalog ||
                !partCatalog.Documents.TryGetValue(modelKey[..partSeparator], out var owner))
            {
                return null;
            }
            return await RunTaskAsync<ModelDocument?>(async token =>
            {
                var parts = await PartsAsync(owner, token).ConfigureAwait(false);
                return parts.TryGetModel(modelKey, out var model) ? model : null;
            }, cancellationToken).ConfigureAwait(false);
        }
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(modelKey, out var document) ||
            !catalog.Maps.TryGetValue(document.Stem, out var map) || !map.HasScene)
        {
            return null;
        }

        return await RunTaskAsync(async token =>
            (await ReadModelPartsAsync(map, document, token).ConfigureAwait(false)).Document,
            cancellationToken).ConfigureAwait(false);
    }

    private RedguardSceneTerrainLight? TerrainLight(RedguardWorldDocument document, RedguardWorldMapSummary map)
    {
        var light = RedguardWorldTerrainLight.Request(document, map);
        return light is not null && _paletteLights is { } publish ? light with { PublishPaletteLight = publish } : light;
    }

    /// <summary>Retains only one map's shared parts, rebuilding an older scene's keys under the same source gate.</summary>
    private async Task<RedguardWorldParts> PartsAsync(RedguardWorldDocument document, CancellationToken token)
    {
        if (_parts is { } cached && string.Equals(cached.DocumentKey, document.ModelKey, StringComparison.Ordinal))
        {
            return cached;
        }
        var level = Level(document, token);
        var read = await ReadModelPartsAsync(level.Map, document, token).ConfigureAwait(false);
        var parts = RedguardWorldParts.Build(level, read.Document, read.Placements, read.Parts, token);
        token.ThrowIfCancellationRequested();
        _parts = parts;
        return parts;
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
            _palettes.Clear();
            _textures.Clear();
            _sky.Clear();
            _lastMap = null;
            _lastTerrain = null;
            _parts = null;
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

    private RedguardWorldInstall Install =>
        _install ?? throw new InvalidOperationException("The Redguard world catalog has not been loaded.");

    private RedguardWorldDocument? Resolve(WorldEntry entry, WorldCapabilities capability)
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

    /// <summary>A loaded level, from the cache of the last few.</summary>
    private RedguardWorldLevel Level(RedguardWorldDocument document, CancellationToken cancellationToken)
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
        var catalog = _catalog ?? throw new InvalidOperationException("The Redguard world catalog has not been loaded.");
        var map = catalog.Maps[document.Stem];
        var rgm = ParsedMap(map);
        var world = document.WorldIndex is { } index
            ? catalog.Registry.Worlds.FirstOrDefault(candidate => candidate.Index == index)
            : null;
        var startWorld = catalog.Registry.StartWorld;
        int? startMarker = world is not null && startWorld is not null && startWorld.Index == world.Index
            ? catalog.Registry.StartMarker
            : null;
        RedguardWldFile? terrain = null;
        string? terrainName = null, terrainReason = null;
        if (map.TerrainPath is { } terrainPath)
        {
            terrainName = Path.GetFileName(terrainPath);
            (terrain, terrainReason) = ParsedTerrain(terrainPath);
        }
        else if (map.Plan.TerrainCandidate is { } candidate && !map.Plan.TerrainIsOptional)
        {
            terrainReason = "the install does not hold " + candidate;
        }

        cancellationToken.ThrowIfCancellationRequested();
        RedguardWorldSurfaceArt? art = null;
        string? artReason = null;
        if (terrain is not null)
        {
            (art, artReason) = SurfaceArt(terrain, world, map);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (sky, skyReason) = _sky.Load(Install, world);
        var level = new RedguardWorldLevel(document, map, rgm, world, startMarker, terrain, terrainName,
            terrainReason, art, artReason, sky, skyReason);
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    /// <summary>A parsed map, the last one kept: a map's documents (its worlds) are usually opened together.</summary>
    private RedguardRgmFile ParsedMap(RedguardWorldMapSummary map)
    {
        if (_lastMap is { } last && string.Equals(last.Stem, map.Stem, StringComparison.Ordinal))
        {
            return last.Map;
        }

        if (!File.Exists(map.File.FullPath))
        {
            throw new FileNotFoundException("The Redguard install no longer holds " + map.File.FileName + ".",
                map.File.FullPath);
        }

        var parsed = RedguardRgmFile.Parse(File.ReadAllBytes(map.File.FullPath), map.File.FileName);
        _lastMap = (map.Stem, parsed);
        return parsed;
    }

    /// <summary>A parsed terrain, the last one kept (ISLAND.WLD serves ISLAND and EXTPALAC), or why it does not parse.</summary>
    private (RedguardWldFile? Terrain, string? Reason) ParsedTerrain(string path)
    {
        if (_lastTerrain is { } last && string.Equals(last.Path, path, StringComparison.Ordinal))
        {
            return (last.Terrain, last.Reason);
        }

        RedguardWldFile? terrain = null;
        string? reason = null;
        try
        {
            terrain = RedguardWldFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                          or NotSupportedException)
        {
            reason = Path.GetFileName(path) + " does not read as a stored WLD: " + error.Message;
        }

        _lastTerrain = (path, terrain, reason);
        return (terrain, reason);
    }

    /// <summary>
    ///     The texture set and palette a terrain's surface is drawn through: the tile's set (TEXTURE.302 on retail) and the
    ///     first palette that reads of the document's world's WORLD.INI palette and the scene reader's plan candidates.
    /// </summary>
    private (RedguardWorldSurfaceArt? Art, string? Reason) SurfaceArt(RedguardWldFile terrain, RedguardWorld? world,
        RedguardWorldMapSummary map)
    {
        var textureName = "TEXTURE." + terrain.TextureSet.ToString("D3", CultureInfo.InvariantCulture);
        var textures = ReadTextures(textureName);
        if (textures.Textures is not { } set || textures.Name is not { } setName)
        {
            return (null, textures.Reason);
        }

        var candidates = new List<string>(4);
        if (world?.PalettePath is { } declared)
        {
            candidates.Add(RedguardWorldInstall.Basename(declared));
        }

        candidates.AddRange(map.Plan.PaletteCandidates);
        foreach (var name in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var (palette, paletteName) = ReadPalette(name);
            if (palette is not null && paletteName is not null)
            {
                return (new RedguardWorldSurfaceArt(set, palette, setName, paletteName), null);
            }
        }

        return (null, "no palette of " + string.Join(", ", candidates.Distinct(StringComparer.OrdinalIgnoreCase)) +
                      " reads");
    }

    private (DaggerfallTextureFile? Textures, string? Name, string? Reason) ReadTextures(string name)
    {
        if (_textures.TryGetValue(name, out var cached))
        {
            return cached;
        }

        (DaggerfallTextureFile?, string?, string?) result;
        var path = Install.FindArtFile(name);
        if (path is null)
        {
            result = (null, null, "the install holds no " + name);
        }
        else
        {
            try
            {
                result = (DaggerfallTextureFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path)),
                    Path.GetFileName(path), null);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                              or NotSupportedException)
            {
                result = (null, null, name + " does not read: " + error.Message);
            }
        }

        _textures[name] = result;
        return result;
    }

    private (Palette? Palette, string? Name) ReadPalette(string name)
    {
        if (_palettes.TryGetValue(name, out var cached))
        {
            return cached;
        }

        (Palette?, string?) result = (null, null);
        if (Install.FindArtFile(name) is { } path)
        {
            try
            {
                result = (Palette.LoadDaggerfallCol(File.ReadAllBytes(path)), Path.GetFileName(path));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                                              or ArgumentException)
            {
                result = (null, null);
            }
        }

        _palettes[name] = result;
        return result;
    }

    /// <summary>
    ///     Reads one map through the Redguard scene reader: the map's own file as the item (a folder source over
    ///     <c>maps</c>), the classic companions over the data root, a fresh cache scope, and the terrain light of the
    ///     document it is read for (none for an unregistered map or a map without terrain).
    /// </summary>
    private async Task<(ModelDocument Document, IReadOnlyList<ModelScenePlacement> Placements, RedguardSceneParts Parts)> ReadModelPartsAsync(
        RedguardWorldMapSummary map, RedguardWorldDocument document,
        CancellationToken cancellationToken)
    {
        var companions = _companions ??=
            ClassicModelCompanions.OpenDataRoots([DataRoot], RedguardSceneMemory.CompanionEntryBytes);
        // An FXART ROB and all its loose 3DCs belong to one bank. Common files (RGM, WLD, WORLD.INI)
        // still come from the selected game root, including the demo's split distribution.
        var fxDirectory = map.FxArtDirectory;
        await using var fxCompanions = fxDirectory is null ? null :
            ClassicModelCompanions.OpenDataRoots([fxDirectory], RedguardSceneMemory.CompanionEntryBytes);
        using var fxFiles = fxDirectory is null ? null : new LooseFileSystem(fxDirectory);
        var world = map.Registrations.FirstOrDefault(value => value.Index == document.WorldIndex);
        var fxArt = fxFiles is null ? null : new RedguardFxSceneArt(fxFiles, world?.PalettePath);
        var light = TerrainLight(document, map);

        ValueTask<IReadOnlyList<ModelSourceItem>> Resolve(ModelSourceItem owner, string name, CancellationToken token)
        {
            var hardwareMesh = name.EndsWith(".ROB", StringComparison.OrdinalIgnoreCase) ||
                               name.EndsWith(".3DC", StringComparison.OrdinalIgnoreCase);
            return hardwareMesh && fxCompanions is not null
                ? fxCompanions.ResolveAsync(owner, name, token)
                : companions.ResolveAsync(owner, name, token);
        }

        var bytes = await File.ReadAllBytesAsync(map.File.FullPath, cancellationToken).ConfigureAwait(false);
        var folder = new FolderAssetSource(Path.GetDirectoryName(map.File.FullPath) ??
                                           throw new FileNotFoundException("The map has no folder.",
                                               map.File.FullPath));
        await using (folder.ConfigureAwait(false))
        {
            var entry = new AssetEntry(new AssetReference(folder.Id, map.File.FileName), bytes.Length,
                Provenance: map.File.FullPath);
            var item = new ModelSourceItem(folder, entry);
            var cache = BethesdaModelRegistration.CreateCache();
            try
            {
                using var input = new MemoryStream(bytes, false);
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                    Resolve, ModelReadPurpose.Preview);
                var reader = light is null ? new RedguardSceneModelReader() : new RedguardSceneModelReader(light);
                var result = reader.ReadWithPlacements(item, context, cancellationToken, out var placements, out var parts, fxArt);
                return (result.Document, placements, parts);
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}

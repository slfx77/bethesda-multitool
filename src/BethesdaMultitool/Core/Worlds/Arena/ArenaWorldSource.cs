using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The Arena adapter of the one world viewer (slice S2): the catalog of an Arena install's maps, wilderness chunks and
///     CITYDATA locations, and per entry its map document (rasters, structured markers, legend, voxel grid) and its scene
///     document (the scene readers' geometry by key, the start pose, walk collision), sharing one frame
///     (<see cref="ArenaWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Maps parse through <see cref="ArenaMifFile" /> (the catalog through the scene reader's
///         structure walk, which decodes no plane), chunks through <see cref="ArenaRmdFile" />, files through
///         <see cref="ArenaLevelLibrary" /> (loose first, then GLOBAL.BSA), cities and wilderness windows through
///         <see cref="ArenaWorldGenerator" />, and 3D through the Arena scene readers: a map level through
///         <see cref="ArenaSceneReading" /> with <see cref="ArenaMifSceneModelReader.CreateInputs" /> for that one level, a chunk
///         through <see cref="ArenaRmdSceneModelReader" />, and a generated level through the same shared read with the
///         generator's planes. The rasters are the existing 2D path's (<see cref="ArenaWorldMapBuilder" />), each voxel in its
///         texture's average color through the library (<see cref="ArenaLibraryMapTextures" />).
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing; <see cref="LoadCatalogAsync" /> opens the
///         generator (ACD.EXE first, then A.EXE) or, when no measured executable is present, the library alone, and builds
///         the catalog once. Loads run one at a time on the thread pool (the library's archive reader and the generator's
///         caches are not thread-safe), observe cancellation, and keep the last four loaded levels and generated cities.
///         The source is immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new
///         source with a new generation.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="ArenaWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c> as an <c>IWorldDocumentSource</c>: <see cref="LoadMapAsync" /> returns the map document a
///         <c>WorldMapPresentation</c> wraps, and <see cref="LoadSceneAsync" /> the scene document a
///         <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class ArenaWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    /// <summary>The wilderness window a city entry's wilderness child opens (217B:0122).</summary>
    public const int WildernessCorner = ArenaWorldGenerator.DefaultWindowCorner;

    /// <summary>The format identity of a generated level's model document.</summary>
    public const string GeneratedFormatId = "bmt.arena.generated";

    /// <summary>The native row a generated level's model document carries.</summary>
    public const string GeneratedRowKind = "bmt.arena.generated.level";

    private const int CachedLevels = 4;
    private const int CachedCities = 4;

    private readonly LinkedList<(int Province, int Local, ArenaGeneratedCity City)> _cities = new();

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<ArenaWorldLevel> _levels = new();
    private volatile ArenaWorldCatalogResult? _catalog;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private (string Name, ArenaMifFile Map)? _lastMap;
    private ArenaLevelLibrary? _library;
    private ArenaWorldGenerator? _world;

    private ArenaWorldSource(string dataRoot, long generation)
    {
        DataRoot = dataRoot;
        CurrentGeneration = generation;
        Content = new ArenaWorldSceneContent(this);
    }

    /// <summary>The ARENA data directory.</summary>
    public string DataRoot { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model keys through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>Why the city generator could not be opened, or null (known once the catalog has loaded).</summary>
    public string? GeneratorUnavailableReason { get; private set; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal ArenaWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>Opens a source over an ARENA data directory; nothing is read until the catalog loads.</summary>
    /// <param name="dataRoot">The ARENA directory (GLOBAL.BSA, the maps, CITYDATA.00, the executables).</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static ArenaWorldSource Open(string dataRoot, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(dataRoot);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Arena data directory does not exist: " + dataRoot);
        }

        return new ArenaWorldSource(full, generation);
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
    internal async ValueTask<ArenaWorldCatalogResult> LoadCatalogResultAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_catalog is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() => BuildCatalog(cancellationToken), cancellationToken).ConfigureAwait(false);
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
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out ArenaWorldTarget? target)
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
    public async ValueTask<ArenaWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Map2D);
        if (document is null)
        {
            return null;
        }

        return await RunAsync(token => ArenaWorldMapBuilder.Build(Level(document, token), this, CurrentGeneration,
            new ArenaLibraryMapTextures(Library)), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<WorldSceneDocument?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var document = Resolve(entry, WorldCapabilities.Scene3D);
        if (document is null)
        {
            return null;
        }

        return await RunAsync(token => ArenaWorldSceneBuilder.Build(Level(document, token), Content),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads a document's level (planes, .INF, placements), the input of both of its views.</summary>
    /// <param name="documentId">A document identity of the loaded catalog.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The level, or null for an identity the catalog does not hold.</returns>
    internal async ValueTask<ArenaWorldLevel?> LoadLevelAsync(string documentId,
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
    ///     Builds the model document a scene's model key names, through the Arena scene readers (see the type remarks), with
    ///     decoded textures (<see cref="ModelReadPurpose.Preview" />).
    /// </summary>
    /// <param name="modelKey">A document identity.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The model, or null for a key the loaded catalog does not hold.</returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog || !catalog.Documents.TryGetValue(modelKey, out var document))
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
            _cities.Clear();
            _lastMap = null;
            _world?.Dispose();
            _world = null;
            _library?.Dispose();
            _library = null;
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

    private ArenaLevelLibrary Library => _world?.Library ?? _library ??
        throw new InvalidOperationException("The Arena world catalog has not been loaded.");

    private ArenaWorldGenerator World => _world ??
        throw new InvalidOperationException("The Arena city generator is unavailable: " + GeneratorUnavailableReason);

    private ArenaWorldDocument? Resolve(WorldEntry entry, WorldCapabilities capability)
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

    private ArenaWorldCatalogResult BuildCatalog(CancellationToken cancellationToken)
    {
        EnsureOpened();
        ArenaCityDataFile? cityData = null;
        if (_world is null && Library.ReadFile(ArenaWorldGenerator.CityDataName, out _) is { } bytes)
        {
            try
            {
                cityData = ArenaCityDataFile.Parse(bytes, ArenaWorldGenerator.CityDataName);
            }
            catch (InvalidDataException)
            {
                // A malformed CITYDATA.00 lists no location: the World map group is omitted.
                cityData = null;
            }
        }

        return ArenaWorldCatalogBuilder.Build(Library, _world, GeneratorUnavailableReason, cityData,
            CurrentGeneration, cancellationToken);
    }

    /// <summary>Opens the generator, or the library alone when the generator cannot open.</summary>
    private void EnsureOpened()
    {
        if (_world is not null || _library is not null)
        {
            return;
        }

        try
        {
            _world = ArenaWorldGenerator.Open(DataRoot);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or InvalidDataException
                                          or UnauthorizedAccessException or ArgumentException)
        {
            GeneratorUnavailableReason = error.Message;
            _library = ArenaLevelLibrary.Open(DataRoot);
        }
    }

    /// <summary>A loaded level, from the cache of the last few.</summary>
    private ArenaWorldLevel Level(ArenaWorldDocument document, CancellationToken cancellationToken)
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
        var level = document.Kind switch
        {
            ArenaWorldDocumentKind.MifLevel => LoadMifLevel(document),
            ArenaWorldDocumentKind.RmdChunk => LoadChunk(document),
            ArenaWorldDocumentKind.City => LoadCity(document),
            _ => LoadWilderness(document)
        };
        _levels.AddFirst(level);
        while (_levels.Count > CachedLevels)
        {
            _levels.RemoveLast();
        }

        return level;
    }

    private ArenaWorldLevel LoadMifLevel(ArenaWorldDocument document)
    {
        var fileName = document.FileName ?? throw new InvalidOperationException("A map level names its file.");
        var map = Map(fileName);
        if (document.LevelIndex >= map.Levels.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{fileName}' carries {map.Levels.Count} level(s), not level {document.LevelIndex}."));
        }

        var level = map.Levels[document.LevelIndex];
        var kind = ArenaLevelLibrary.KindOf(level);
        var infName = ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null);
        var (inf, textures, reason) = ResolveInf(infName);
        var starts = document.LevelIndex == ArenaLevelPreview.PreviewLevelIndex(map)
            ? map.StartPoints
            : Array.Empty<ArenaMifStartPoint>();
        return new ArenaWorldLevel(document, ArenaLevelPlanes.FromMifLevel(level), kind, infName, inf, textures,
            reason, level, starts, Array.Empty<ArenaWorldCityDoor>()) { WaterLines = WaterLinesOf(textures) };
    }

    private ArenaWorldLevel LoadChunk(ArenaWorldDocument document)
    {
        var fileName = document.FileName ?? throw new InvalidOperationException("A wilderness chunk names its file.");
        var chunk = ArenaRmdFile.Parse(ReadRequired(fileName), fileName);
        var infName = ArenaLevelLibrary.InfFileName(null, ArenaMapKind.Wilderness, null);
        var (inf, textures, reason) = ResolveInf(infName);
        return new ArenaWorldLevel(document, ArenaLevelPlanes.FromRmd(chunk), ArenaMapKind.Wilderness, infName, inf,
            textures, reason, null, Array.Empty<ArenaMifStartPoint>(), Array.Empty<ArenaWorldCityDoor>())
        {
            WaterLines = WaterLinesOf(textures)
        };
    }

    private ArenaWorldLevel LoadCity(ArenaWorldDocument document)
    {
        var city = City(document.Province, document.Local);
        var generated = city.ToLevel();
        var infName = ArenaLevelLibrary.InfFileName(generated.InfName, generated.Kind, null);
        var (inf, textures, reason) = ResolveInf(infName);
        IReadOnlyList<ArenaMifStartPoint> starts = Array.Empty<ArenaMifStartPoint>();
        if (Library.ReadFile(city.Template.SkeletonName, out _) is { } skeleton)
        {
            starts = ArenaMifFile.Parse(skeleton, city.Template.SkeletonName).StartPoints;
        }

        return new ArenaWorldLevel(document, generated.Planes, generated.Kind, infName, inf, textures, reason, null,
            starts, CityDoors(city, generated.Planes.Width, generated.Planes.Depth)) { WaterLines = WaterLinesOf(textures) };
    }

    private ArenaWorldLevel LoadWilderness(ArenaWorldDocument document)
    {
        var city = City(document.Province, document.Local);
        var generated = World.WildernessLevel(city, WildernessCorner, WildernessCorner);
        var infName = ArenaLevelLibrary.InfFileName(generated.InfName, generated.Kind, null);
        var (inf, textures, reason) = ResolveInf(infName);
        return new ArenaWorldLevel(document, generated.Planes, generated.Kind, infName, inf, textures, reason, null,
            Array.Empty<ArenaMifStartPoint>(), Array.Empty<ArenaWorldCityDoor>()) { WaterLines = WaterLinesOf(textures) };
    }

    /// <summary>A parsed map, the last one kept: the levels of one map are usually opened together.</summary>
    private ArenaMifFile Map(string fileName)
    {
        if (_lastMap is { } last && string.Equals(last.Name, fileName, StringComparison.OrdinalIgnoreCase))
        {
            return last.Map;
        }

        var map = ArenaMifFile.Parse(ReadRequired(fileName), fileName);
        _lastMap = (fileName, map);
        return map;
    }

    /// <summary>A generated city, from the cache of the last few.</summary>
    private ArenaGeneratedCity City(int province, int local)
    {
        for (var node = _cities.First; node is not null; node = node.Next)
        {
            if (node.Value.Province == province && node.Value.Local == local)
            {
                _cities.Remove(node);
                _cities.AddFirst(node);
                return node.Value.City;
            }
        }

        var slot = World.Cities.CityData.Provinces[province].Locations[local];
        var city = World.GenerateCity(new ArenaWorldLocation(province, local, slot.Name, slot.Kind));
        _cities.AddFirst((province, local, city));
        while (_cities.Count > CachedCities)
        {
            _cities.RemoveLast();
        }

        return city;
    }

    private (ArenaInfFile? Inf, ArenaInfVoxelTextures? Textures, string? Reason) ResolveInf(string name)
    {
        try
        {
            var inf = Library.ResolveInf(name);
            return inf is null
                ? (null, null, "the install has no " + name)
                : (inf, ArenaInfVoxelTextures.FromInf(inf), null);
        }
        catch (InvalidDataException error)
        {
            return (null, null, name + " does not parse: " + error.Message);
        }
    }

    /// <summary>The water lines of a level's chasms, read the way the scene readers read them; full depth without an index.</summary>
    private ArenaChasmWaterLines WaterLinesOf(ArenaInfVoxelTextures? textures)
    {
        return textures is null ? ArenaChasmWaterLines.FullDepth : Library.WaterLinesFor(textures);
    }

    private byte[] ReadRequired(string fileName)
    {
        return Library.ReadFile(fileName, out _) ??
               throw new FileNotFoundException("The Arena install no longer holds " + fileName + ".", fileName);
    }

    private async Task<ModelDocument?> ReadModelAsync(ArenaWorldDocument document,
        CancellationToken cancellationToken)
    {
        switch (document.Kind)
        {
            case ArenaWorldDocumentKind.MifLevel:
            {
                var fileName = document.FileName ?? throw new InvalidOperationException("A map level names its file.");
                var bytes = ReadRequired(fileName);
                var source = ArenaMifSceneSource.Read(bytes, fileName, cancellationToken);
                return await ReadWithAsync(fileName, bytes, (item, context) =>
                {
                    var aware = ArenaSceneReading.WithCancellationAwareResolver(context);
                    var inputs = ArenaMifSceneModelReader.CreateInputs(source, fileName, item.Reference,
                        aware.NativeDetail, document.LevelIndex);
                    return ArenaSceneReading.Read(item, aware, ArenaSceneTextureCodec.Instance, inputs,
                        cancellationToken).Document;
                }).ConfigureAwait(false);
            }
            case ArenaWorldDocumentKind.RmdChunk:
            {
                var fileName = document.FileName ??
                               throw new InvalidOperationException("A wilderness chunk names its file.");
                var bytes = ReadRequired(fileName);
                return await ReadWithAsync(fileName, bytes,
                        (item, context) => new ArenaRmdSceneModelReader().Read(item, context, cancellationToken).Document)
                    .ConfigureAwait(false);
            }
            default:
            {
                var level = Level(document, cancellationToken);
                var bytes = PlaneBytes(level.Planes);
                var family = document.Kind == ArenaWorldDocumentKind.City ? "city" : "wilderness";
                var path = string.Create(CultureInfo.InvariantCulture,
                    $"generated/{family}-{document.Province}-{document.Local}");
                return await ReadWithAsync(path, bytes, (item, context) =>
                {
                    var aware = ArenaSceneReading.WithCancellationAwareResolver(context);
                    return ArenaSceneReading.Read(item, aware, ArenaSceneTextureCodec.Instance,
                        GeneratedInputs(level, bytes), cancellationToken).Document;
                }).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    ///     Runs one scene read over bytes the source holds: a one-entry asset source, the classic companions over the data
    ///     directory (.INF, images and PAL.COL loose first, then GLOBAL.BSA, each bounded as <c>scene info</c> bounds an
    ///     Arena companion), and a fresh cache scope.
    /// </summary>
    private async Task<ModelDocument> ReadWithAsync(string path, byte[] bytes,
        Func<ModelSourceItem, ModelReadContext, ModelDocument> read)
    {
        var companions = _companions ??=
            ClassicModelCompanions.OpenDataRoots([DataRoot], Bs6SceneMemory.MeshCompanionAllowance);
        var asset = new ArenaWorldAssetSource(path, bytes);
        var item = new ModelSourceItem(asset, asset.Entry);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            using var input = new MemoryStream(bytes, false);
            var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null,
                companions.ResolveAsync, ModelReadPurpose.Preview);
            return read(item, context);
        }
        finally
        {
            await cache.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The shared read's inputs for a generated level: one level, no map markers, its own native row.</summary>
    private static ArenaSceneInputs GeneratedInputs(ArenaWorldLevel level, byte[] planeBytes)
    {
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(planeBytes));
        var document = level.Document;
        var payload = new JsonObject
        {
            ["document"] = document.Id,
            ["kind"] = document.Kind.ToString(),
            ["province"] = document.Province,
            ["local"] = document.Local,
            ["inf"] = level.InfName,
            ["width"] = level.Planes.Width,
            ["depth"] = level.Planes.Depth,
            ["planesSha256"] = sha256,
            ["rule"] = "generated by ArenaWorldGenerator from the executable's tables and the install's files; the " +
                       "planes are FLOR, MAP1 and MAP2 in file convention, little-endian words, in that order"
        };
        var row = new SceneNativeState(new SceneElementRef(SceneElementKind.Document), GeneratedRowKind, 1,
            payload.ToJsonString());
        var sceneLevel = new ArenaSceneLevel(0, document.Label, level.Planes, level.Kind, level.InfName, null);
        return new ArenaSceneInputs(GeneratedFormatId, document.Label, sha256, level.Planes.Width, [sceneLevel], 0,
            null, row, []);
    }

    /// <summary>A level's three planes as little-endian words, FLOR then MAP1 then MAP2.</summary>
    private static byte[] PlaneBytes(ArenaLevelPlanes planes)
    {
        var bytes = new byte[(planes.Floor.Length + planes.Map1.Length + planes.Map2.Length) * 2];
        var offset = 0;
        foreach (var plane in new[] { planes.Floor, planes.Map1, planes.Map2 })
        {
            foreach (var word in plane)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), word);
                offset += 2;
            }
        }

        return bytes;
    }

    /// <summary>A generated city's doors on its level, labeled from its building tables.</summary>
    private static List<ArenaWorldCityDoor> CityDoors(ArenaGeneratedCity city, int width, int depth)
    {
        var names = new Dictionary<(int Column, int Row), string>();
        var buildings = city.Buildings;
        Name(names, buildings.Taverns, buildings.Counts.Taverns, city.TavernNames);
        Name(names, buildings.EquipmentStores, buildings.Counts.EquipmentStores, city.EquipmentTemplates);
        Name(names, buildings.Temples, buildings.Counts.Temples, city.TempleNames);
        var doors = new List<ArenaWorldCityDoor>();
        foreach (var door in city.Doors)
        {
            if (door.Column >= width || door.Row >= depth)
            {
                continue;
            }

            names.TryGetValue((door.Column, door.Row), out var name);
            doors.Add(new ArenaWorldCityDoor(door.Column, door.Row, door.Action, DoorLabel(door, name)));
        }

        return doors;
    }

    /// <summary>Names the first <paramref name="count" /> records, the ones the game keeps (1194:3FE1, 4007, 402D).</summary>
    private static void Name(Dictionary<(int Column, int Row), string> names, IReadOnlyList<ArenaBuildingRecord> records,
        int count, IReadOnlyList<string> labels)
    {
        var named = Math.Min(count, Math.Min(records.Count, labels.Count));
        for (var index = 0; index < named; index++)
        {
            names.TryAdd((records[index].Column, records[index].Row), labels[index]);
        }
    }

    /// <summary>A door's label: the building kind its handler opens, its name, and the interior map.</summary>
    private static string DoorLabel(ArenaCityDoor door, string? name)
    {
        return door.Action switch
        {
            ArenaDoorAction.LeaveCity => "City gate",
            ArenaDoorAction.None => string.Create(CultureInfo.InvariantCulture,
                $"Door (MENU entry {door.MenuIndex} has no handler)"),
            _ => BuildingKind(door.MenuType) + (name is null ? string.Empty : " '" + name + "'") +
                 (door.InteriorName is null ? string.Empty : " (" + door.InteriorName.ToUpperInvariant() + ")")
        };
    }

    /// <summary>
    ///     The building a city handler's menu type opens (the handler table <see cref="ArenaCityDoors" /> reads, v1.07
    ///     DGROUP:898B: 6 equipment, 4 tavern, 7 mages guild, 5 temple, 2 house, 3 noble house, 1 palace).
    /// </summary>
    private static string BuildingKind(int? menuType)
    {
        return menuType switch
        {
            ArenaCityDoors.PalaceMenuType => "Palace",
            2 => "House",
            3 => "Noble house",
            4 => "Tavern",
            5 => "Temple",
            6 => "Equipment store",
            7 => "Mages guild",
            _ => "Interior"
        };
    }
}

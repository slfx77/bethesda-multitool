using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Vfs;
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
///         <see cref="ArenaLevelLibrary" /> (loose first, then GLOBAL.BSA), cities and wilderness windows (the default one
///         and every listed one, <see cref="ArenaWorldWildernessWindows" />, each at its own corner) through
///         <see cref="ArenaWorldGenerator" />, random dungeons through <see cref="ArenaRandomDungeonGenerator" /> over
///         RANDOM1.MIF as the game opens it (<see cref="ArenaRandomDungeonChunks" />: loose, else GLOBAL.BSA), and 3D through
///         the Arena scene readers: a map level through
///         <see cref="ArenaSceneReading" /> with <see cref="ArenaMifSceneModelReader.CreateInputs" /> for that one level, a chunk
///         through <see cref="ArenaRmdSceneModelReader" />, and a generated level through the same shared read with the
///         generator's planes. The rasters are the existing 2D path's (<see cref="ArenaWorldMapBuilder" />), each voxel in its
///         texture's average color through the library (<see cref="ArenaLibraryMapTextures" />), and the game's automap layer
///         draws through AUTOMAP.IMG's palette (<see cref="ArenaAutomapPalette" />), read from the library once (loose, else
///         GLOBAL.BSA); without it a map has no such layer (<see cref="AutomapUnavailableReason" />).
///     </para>
///     <para>
///         <b>A directory or a disc image.</b> The data root is the ARENA directory or the disc image whose root holds it
///         (the Arena v1.07 CD as its <c>.chd</c>, <c>.iso</c> or <c>.cue</c>): the library and the scene readers'
///         companions both read an image as the directory it holds (<see cref="ImageDataRoot" />), so the catalog, maps,
///         scenes and models of an image are those of the directory it unpacks to.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing; <see cref="LoadCatalogAsync" /> opens the
///         library once and the generator over it (ACD.EXE first, then A.EXE) or, when no measured executable is present,
///         keeps the library alone, reads
///         RANDOM1.MIF (loose, else GLOBAL.BSA), and builds the catalog once. Loads run one at a time on the thread pool (the library's archive
///         reader and the generator's caches are not thread-safe), observe cancellation, and keep the last four loaded
///         levels, generated cities and generated random dungeons.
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

    /// <summary>The format identity of a generated level's model document (<see cref="ArenaSceneDocuments" />).</summary>
    public const string GeneratedFormatId = ArenaSceneDocuments.GeneratedFormatId;

    /// <summary>The native row a generated level's model document carries.</summary>
    public const string GeneratedRowKind = ArenaSceneDocuments.GeneratedRowKind;

    /// <summary>
    ///     The diagnostic a random dungeon level's model document carries: what was generated, from what, and what is not
    ///     (the quest variant, the monster spawner).
    /// </summary>
    public const string RandomDungeonDiagnostic = ArenaSceneDocuments.RandomDungeonDiagnostic;

    private const int CachedLevels = 4;
    private const int CachedCities = 4;
    private const int CachedDungeons = 4;

    private readonly LinkedList<(int Province, int Local, ArenaGeneratedCity City)> _cities = new();
    private readonly LinkedList<(ArenaRandomDungeonKind Kind, uint Seed, ArenaRandomDungeon Dungeon)> _dungeons = new();

    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly LinkedList<ArenaWorldLevel> _levels = new();
    private ArenaAutomapPalette? _automapPalette;
    private bool _automapPaletteRead;
    private volatile ArenaWorldCatalogResult? _catalog;
    private ArenaCityDataFile? _cityData;
    private ClassicModelCompanions? _companions;
    private bool _disposed;
    private (string Name, ArenaMifFile Map)? _lastMap;
    private ArenaLevelLibrary? _library;
    private ArenaRandomDungeonChunks? _randomChunks;
    private ArenaWorldGenerator? _world;

    private ArenaWorldSource(string dataRoot, long generation)
    {
        DataRoot = dataRoot;
        CurrentGeneration = generation;
        Content = new ArenaWorldSceneContent(this);
    }

    /// <summary>The ARENA data directory, or the disc image whose root holds it (full path).</summary>
    public string DataRoot { get; }

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model keys through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>Why the city generator could not be opened, or null (known once the catalog has loaded).</summary>
    public string? GeneratorUnavailableReason { get; private set; }

    /// <summary>
    ///     Why random dungeons cannot be generated (the install holds no readable RANDOM1.MIF, loose or in GLOBAL.BSA), or
    ///     null (known once the catalog has loaded).
    /// </summary>
    public string? RandomDungeonsUnavailableReason { get; private set; }

    /// <summary>
    ///     Why the maps carry no game automap layer (the install holds no readable AUTOMAP.IMG), or null (known once a map has
    ///     loaded).
    /// </summary>
    public string? AutomapUnavailableReason { get; private set; }

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal ArenaWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>
    ///     Opens a source over an ARENA data directory, or over the disc image whose root holds it; nothing is read until the
    ///     catalog loads, so a file that is no image the archive readers open fails there, as an unreadable GLOBAL.BSA does.
    /// </summary>
    /// <param name="dataRoot">
    ///     The ARENA directory (GLOBAL.BSA, the maps, CITYDATA.00, the executables), or the disc image (see the type
    ///     remarks).
    /// </param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">Neither a directory nor a file exists at the data root.</exception>
    public static ArenaWorldSource Open(string dataRoot, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(dataRoot);
        if (!Directory.Exists(full) && !File.Exists(full))
        {
            throw new DirectoryNotFoundException(
                "The Arena data directory (or the disc image holding it) does not exist: " + dataRoot);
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
            new ArenaLibraryMapTextures(Library), AutomapPalette()), cancellationToken).ConfigureAwait(false);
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
            _dungeons.Clear();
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

        _cityData = _world?.Cities.CityData ?? cityData;
        _randomChunks = ArenaRandomDungeonChunks.TryRead(Library, out var randomReason);
        RandomDungeonsUnavailableReason = randomReason;
        return ArenaWorldCatalogBuilder.Build(Library, _world, GeneratorUnavailableReason, cityData, randomReason,
            CurrentGeneration, cancellationToken);
    }

    /// <summary>
    ///     Opens the library once (for a disc image, one mount), then the generator over it, or keeps the library alone when
    ///     the generator cannot open. A library that does not open (an unreadable GLOBAL.BSA, a file that is no image) fails
    ///     the catalog load.
    /// </summary>
    private void EnsureOpened()
    {
        if (_world is not null || _library is not null)
        {
            return;
        }

        var library = ArenaLevelLibrary.Open(DataRoot);
        try
        {
            _world = ArenaWorldGenerator.Open(library);
        }
        catch (Exception error) when (error is IOException or NotSupportedException or InvalidDataException
                                          or UnauthorizedAccessException or ArgumentException)
        {
            GeneratorUnavailableReason = error.Message;
            _library = library;
        }
        catch
        {
            library.Dispose();
            throw;
        }
    }

    /// <summary>AUTOMAP.IMG's palette, read from the library on first use; null when the install holds none readable.</summary>
    private ArenaAutomapPalette? AutomapPalette()
    {
        if (!_automapPaletteRead)
        {
            _automapPalette = ArenaAutomapPalette.TryRead(Library, out var reason);
            AutomapUnavailableReason = reason;
            _automapPaletteRead = true;
        }

        return _automapPalette;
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
            ArenaWorldDocumentKind.RandomDungeon or ArenaWorldDocumentKind.WildernessDungeon => LoadRandomDungeon(document),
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

        var doors = ArenaWorldDoorLabels.City(city, generated.Planes.Width, generated.Planes.Depth,
            World.Cities.NameGenerator);
        return new ArenaWorldLevel(document, generated.Planes, generated.Kind, infName, inf, textures, reason, null,
            starts, doors) { WaterLines = WaterLinesOf(textures) };
    }

    /// <summary>
    ///     A wilderness window at its document's corner (the default (31, 31) or a listed one), assembled as the game
    ///     assembles it (<see cref="ArenaWildernessWindow.Assemble" />, which refuses a window read outside the grid; the
    ///     catalog lists such a window with no view). Its taverns and temples are named by their cells
    ///     (<see cref="ArenaWorldDoorLabels.Wilderness" />) and its dungeon doors name the dungeon behind them and where the
    ///     catalog opens it (<see cref="ArenaWorldWildernessWindows.DungeonDoors" />).
    /// </summary>
    private ArenaWorldLevel LoadWilderness(ArenaWorldDocument document)
    {
        var city = City(document.Province, document.Local);
        var (x, y) = document.Window ?? (WildernessCorner, WildernessCorner);
        var generated = World.WildernessLevel(city, x, y);
        var infName = ArenaLevelLibrary.InfFileName(generated.InfName, generated.Kind, null);
        var (inf, textures, reason) = ResolveInf(infName);
        var doors = ArenaWorldDoorLabels.Wilderness(generated.Planes, inf, x, y, World.Tables.NamePools);
        doors.AddRange(ArenaWorldWildernessWindows.DungeonDoors(generated.Planes, inf, x, y,
            ArenaWildernessDungeonSeed.CityWord(city.Record), city.Name,
            (chunkX, chunkY) => OpensWildernessDungeon(document.Province, document.Local, chunkX, chunkY)));
        return new ArenaWorldLevel(document, generated.Planes, generated.Kind, infName, inf, textures, reason, null,
            Array.Empty<ArenaMifStartPoint>(), doors) { WaterLines = WaterLinesOf(textures) };
    }

    /// <summary>Whether the loaded catalog lists an entry opening the dungeon behind a city's wilderness door in a chunk.</summary>
    private bool OpensWildernessDungeon(int province, int local, int chunkX, int chunkY)
    {
        return _catalog is { } catalog &&
               catalog.Targets.TryGetValue(ArenaWorldIds.LocationWildernessDungeon(province, local, chunkX, chunkY),
                   out var target) &&
               target.Document is not null;
    }

    /// <summary>
    ///     One level of a generated random dungeon, in the form a parsed map level takes
    ///     (<see cref="ArenaRandomDungeonLevel.ToMifLevel" />): an interior textured through RD1.INF, its LOCK, TRIG and TARG
    ///     lists shown as a map level's are, and as its start point the arrival south of its up stair (level 0's is the
    ///     game's own start, 0000:2978).
    /// </summary>
    private ArenaWorldLevel LoadRandomDungeon(ArenaWorldDocument document)
    {
        var dungeon = RandomDungeon(document);
        if (document.LevelIndex >= dungeon.Levels.Count)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{document.Label}' has {dungeon.Levels.Count} level(s), not level {document.LevelIndex}."));
        }

        var level = dungeon.Levels[document.LevelIndex];
        var infName = ArenaLevelLibrary.InfFileName(ArenaRandomDungeonGenerator.InfName, ArenaMapKind.Interior, null);
        var (inf, textures, reason) = ResolveInf(infName);
        return new ArenaWorldLevel(document, level.Planes, ArenaMapKind.Interior, infName, inf, textures, reason,
            level.ToMifLevel(), [dungeon.Layout.Arrival(level.Index)], Array.Empty<ArenaWorldCityDoor>())
        {
            WaterLines = WaterLinesOf(textures)
        };
    }

    /// <summary>A generated random dungeon, from the cache of the last few (keyed by kind and seed, one dungeon per seed).</summary>
    private ArenaRandomDungeon RandomDungeon(ArenaWorldDocument document)
    {
        var chunks = _randomChunks ??
                     throw new InvalidOperationException("Random dungeons are unavailable: " + RandomDungeonsUnavailableReason);
        var (kind, seed) = DungeonSeed(document);
        for (var node = _dungeons.First; node is not null; node = node.Next)
        {
            if (node.Value.Kind == kind && node.Value.Seed == seed)
            {
                _dungeons.Remove(node);
                _dungeons.AddFirst(node);
                return node.Value.Dungeon;
            }
        }

        var dungeon = ArenaRandomDungeonGenerator.Generate(seed, kind, chunks);
        _dungeons.AddFirst((kind, seed, dungeon));
        while (_dungeons.Count > CachedDungeons)
        {
            _dungeons.RemoveLast();
        }

        return dungeon;
    }

    /// <summary>
    ///     A random dungeon document's seed: a named dungeon's from its CITYDATA position (1194:3B0C), a wilderness one's from
    ///     its city's record and the window its door is entered from (0000:0DF2).
    /// </summary>
    private (ArenaRandomDungeonKind Kind, uint Seed) DungeonSeed(ArenaWorldDocument document)
    {
        if (document.Kind == ArenaWorldDocumentKind.RandomDungeon)
        {
            var cityData = _cityData ??
                           throw new InvalidOperationException("The Arena install's CITYDATA.00 is unavailable.");
            var slot = cityData.Provinces[document.Province].Locations[document.Local];
            return (ArenaRandomDungeonKind.Named, ArenaDungeonSeed.Seed(slot.X, slot.Y, document.Province));
        }

        var (x, y) = document.Window ?? throw new InvalidOperationException("A wilderness dungeon names its window.");
        var record = World.Cities.Record(document.Province, document.Local);
        return (ArenaRandomDungeonKind.Wilderness,
            ArenaWildernessDungeonSeed.Seed(ArenaWildernessDungeonSeed.CityWord(record), x, y));
    }

    /// <summary>
    ///     What a random dungeon's seed was computed from, for its document's row: a named dungeon's CITYDATA position, a
    ///     wilderness one's city record dword and window.
    /// </summary>
    private JsonObject SeedInputs(ArenaWorldDocument document)
    {
        if (document.Kind == ArenaWorldDocumentKind.RandomDungeon)
        {
            var cityData = _cityData ??
                           throw new InvalidOperationException("The Arena install's CITYDATA.00 is unavailable.");
            var slot = cityData.Provinces[document.Province].Locations[document.Local];
            return new JsonObject
            {
                ["rule"] = "1194:3B0C over the CITYDATA position",
                ["x"] = slot.X,
                ["y"] = slot.Y
            };
        }

        var record = World.Cities.Record(document.Province, document.Local);
        return new JsonObject
        {
            ["rule"] = "0000:0DF2 over the city record's +0x34 dword and the window",
            ["cityWord"] = ArenaWildernessDungeonSeed.CityWord(record).ToString("X8", CultureInfo.InvariantCulture),
            ["window"] = document.Window is { } window ? new JsonArray(window.X, window.Y) : null
        };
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

    /// <summary>
    ///     The Preview scene read of a document (<see cref="ArenaSceneDocuments" />, the read the top view shares): a map
    ///     level or a chunk over the bytes the library holds, a generated level over its planes, each through the classic
    ///     companions over the data root (.INF, images and PAL.COL loose first, then GLOBAL.BSA, each bounded as
    ///     <c>scene info</c> bounds an Arena companion; a disc image is mounted by the companions as the directory it holds,
    ///     by the rule the library follows, <see cref="ImageDataRoot" />).
    /// </summary>
    private async Task<ModelDocument?> ReadModelAsync(ArenaWorldDocument document,
        CancellationToken cancellationToken)
    {
        var companions = _companions ??=
            ClassicModelCompanions.OpenDataRoots([DataRoot], Bs6SceneMemory.MeshCompanionAllowance);
        switch (document.Kind)
        {
            case ArenaWorldDocumentKind.MifLevel:
            {
                var fileName = document.FileName ?? throw new InvalidOperationException("A map level names its file.");
                var bytes = ReadRequired(fileName);
                var read = await ArenaSceneDocuments.ReadMifLevelAsync(companions, Occurrence(fileName, bytes), fileName,
                    bytes, document.LevelIndex, cancellationToken).ConfigureAwait(false);
                return read.Document;
            }
            case ArenaWorldDocumentKind.RmdChunk:
            {
                var fileName = document.FileName ??
                               throw new InvalidOperationException("A wilderness chunk names its file.");
                var bytes = ReadRequired(fileName);
                var read = await ArenaSceneDocuments.ReadRmdChunkAsync(companions, Occurrence(fileName, bytes), fileName,
                    bytes, cancellationToken).ConfigureAwait(false);
                return read.Document;
            }
            case ArenaWorldDocumentKind.RandomDungeon:
            case ArenaWorldDocumentKind.WildernessDungeon:
            {
                var level = Level(document, cancellationToken);
                var dungeon = RandomDungeon(document);
                var bytes = ArenaSceneDocuments.PlaneBytes(level.Planes);
                var path = document.Window is { } window
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"generated/wilderness-dungeon-{document.Province}-{document.Local}-{window.X}-{window.Y}-" +
                        $"L{document.LevelIndex:D2}")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"generated/random-dungeon-{document.Province}-{document.Local}-L{document.LevelIndex:D2}");
                var seedInputs = SeedInputs(document);
                var read = await ArenaSceneDocuments.ReadRandomDungeonAsync(companions, Occurrence(path, bytes), bytes,
                    Generated(level), dungeon, seedInputs, cancellationToken).ConfigureAwait(false);
                return read.Document;
            }
            default:
            {
                var level = Level(document, cancellationToken);
                var bytes = ArenaSceneDocuments.PlaneBytes(level.Planes);
                var path = document.Kind == ArenaWorldDocumentKind.City
                    ? string.Create(CultureInfo.InvariantCulture, $"generated/city-{document.Province}-{document.Local}")
                    : WildernessPath(document);
                var read = await ArenaSceneDocuments.ReadGeneratedAsync(companions, Occurrence(path, bytes), bytes,
                    Generated(level), cancellationToken).ConfigureAwait(false);
                return read.Document;
            }
        }
    }

    /// <summary>The one-entry occurrence a scene read names over bytes the source holds.</summary>
    private static ModelSourceItem Occurrence(string path, byte[] bytes)
    {
        var asset = new ArenaWorldAssetSource(path, bytes);
        return new ModelSourceItem(asset, asset.Entry);
    }

    /// <summary>A generated level as its scene read names it: the document's identity, kind, slot, window and label.</summary>
    private static ArenaSceneGeneratedLevel Generated(ArenaWorldLevel level)
    {
        var document = level.Document;
        return new ArenaSceneGeneratedLevel(document.Id, document.Kind.ToString(), document.Province, document.Local,
            document.Window, document.LevelIndex, document.Label, level.InfName, level.Planes, level.Kind,
            level.MifLevel);
    }

    /// <summary>
    ///     The asset path a wilderness window's scene read names: the city and, for any window but the default one, its
    ///     corner (the default keeps the path it has always had).
    /// </summary>
    private static string WildernessPath(ArenaWorldDocument document)
    {
        var path = string.Create(CultureInfo.InvariantCulture, $"generated/wilderness-{document.Province}-{document.Local}");
        if (document.Window is not { } window || window == (WildernessCorner, WildernessCorner))
        {
            return path;
        }

        return path + string.Create(CultureInfo.InvariantCulture, $"-{window.X}-{window.Y}");
    }
}

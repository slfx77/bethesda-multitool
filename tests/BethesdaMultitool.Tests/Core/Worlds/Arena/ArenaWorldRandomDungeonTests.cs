using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Random dungeons through the Arena world source over a synthetic install (<see cref="ArenaWorldTestData.CreateInstall" />,
///     no executable): a loose synthetic RANDOM1.MIF (<see cref="ArenaRandomDungeonTestData" />, 32 chunks) and province 0
///     local 34 moved to the retail position (138, 36), whose seed 0xFB7FEEBF gives two levels from chunks 11 and 13, then
///     21 and 22, with stairs [2, 0, 0, 2] (fixed vectors of the verified rule set). A named random dungeon needs no
///     executable, so it opens here although the cities do not. The fallback tests add a GLOBAL.BSA carrying a second
///     revision of the file (every MAP1 word XOR <see cref="ArchivedXor" />), so the words show which file was read.
/// </summary>
public sealed class ArenaWorldRandomDungeonTests
{
    private const string Entry = "arena/location/0:34";
    private const string LevelZero = "arena/dungeon/0:34/L00";
    private const string LevelOne = "arena/dungeon/0:34/L01";

    /// <summary>The bits flipped in every MAP1 word of the synthetic archived revision.</summary>
    private const ushort ArchivedXor = 0x4000;

    private static readonly string[] LevelEntries = ["arena/location/0:34/L00", "arena/location/0:34/L01"];
    private static readonly string[] LevelLabels = ["Level 0", "Level 1"];

    /// <summary>
    ///     The slot's entry opens level 0 with both levels as children, the form a multi-level map takes; a one-level slot
    ///     (province 3, seed 0xFFFFFF9F) opens its only level and has no child; the detail states the seed and the size.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEachRandomDungeonWithItsLevels()
    {
        using var install = CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Null(source.RandomDungeonsUnavailableReason);
        Assert.NotNull(source.GeneratorUnavailableReason);
        Assert.True(catalog.TryGetEntry(Entry, out var entry));
        Assert.True(entry.HasMap2D && entry.HasScene3D);
        Assert.Equal(WorldEntryKind.Interior, entry.Kind);
        // Location 34 is the province's first of fourteen; its two levels are named, not a bare count after a comma.
        Assert.Equal("Random dungeon 1 of 14, 2 levels", entry.Label);
        Assert.Null(entry.ContentCount);
        Assert.StartsWith("Random dungeon, seed 0xFB7FEEBF, 2 level(s) of 64 x 32 voxels", entry.Detail, StringComparison.Ordinal);
        Assert.Equal(LevelEntries, catalog.GetChildren(Entry).Select(static child => child.Id));
        Assert.Equal(LevelLabels, catalog.GetChildren(Entry).Select(static child => child.Label));
        Assert.True(source.TryGetTarget(Entry, out var target));
        Assert.Equal(LevelZero, target.Document?.Id);
        Assert.Equal(LevelZero, entry.Coordinates?.WorldId);
        Assert.True(source.TryGetTarget(LevelEntries[1], out var second));
        Assert.Equal(LevelOne, second.Document?.Id);

        Assert.True(catalog.TryGetEntry("arena/location/3:40", out var single));
        Assert.True(single.HasMap2D && single.HasScene3D);
        Assert.Equal("Random dungeon 7 of 14", single.Label);
        Assert.Null(single.ContentCount);
        Assert.Empty(catalog.GetChildren(single.Id));
        Assert.True(source.TryGetTarget(single.Id, out var singleTarget));
        Assert.Equal("arena/dungeon/3:40/L00", singleTarget.Document?.Id);
        Assert.Equal(8 * 14, catalog.Entries.Count(static e => e.Label.StartsWith("Random dungeon", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     Each level loads as an interior textured through RD1.INF (absent here, so its reason is kept), in the form a map
    ///     level takes: 64 x 32, no MAP2, chunk 11 then chunk 13 (chunk 21, then 22, on level 1), the up and down stairs, the
    ///     0x7800 ring, its TARG offset per chunk, and its start south of the up stair.
    /// </summary>
    [Fact]
    public async Task Levels_AreAssembledAsTheGameAssemblesThem()
    {
        using var install = CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var first = await source.LoadLevelAsync(LevelZero, token);
        var second = await source.LoadLevelAsync(LevelOne, token);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(ArenaMapKind.Interior, first.Kind);
        Assert.Equal(ArenaRandomDungeonGenerator.InfName, first.InfName);
        Assert.NotNull(first.InfReason);
        Assert.Equal((64, 32), (first.Planes.Width, first.Planes.Depth));
        Assert.Empty(first.Planes.Map2);
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(11, 1, 1), At(first.Planes.Map1, 1, 1));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(13, 1, 1), At(first.Planes.Map1, 33, 1));
        Assert.Equal(ArenaRandomDungeonGenerator.UpStairWord, At(first.Planes.Map1, 42, 10));
        Assert.Equal(ArenaRandomDungeonGenerator.DownStairWord, At(first.Planes.Map1, 10, 10));
        Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(first.Planes.Map1, 0, 0));
        Assert.Equal(ArenaRandomDungeonGenerator.BorderWord, At(first.Planes.Map1, 63, 31));
        Assert.NotNull(first.MifLevel);
        Assert.Equal(new[] { new ArenaMifTarget(11, 1), new ArenaMifTarget(45, 1) }, first.MifLevel.Targets);
        Assert.Equal(new ArenaMifStartPoint(5440, 1472), Assert.Single(first.StartPoints));

        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(21, 1, 1), At(second.Planes.Map1, 1, 1));
        Assert.Equal(ArenaRandomDungeonGenerator.UpStairWord, At(second.Planes.Map1, 10, 10));
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(22, 10, 10), At(second.Planes.Map1, 42, 10));
        Assert.Equal(new ArenaMifStartPoint(1344, 1472), Assert.Single(second.StartPoints));
    }

    /// <summary>
    ///     The map and the scene share the level's frame: a deferred tiled top view of 64 x 32 voxels (slice A3) with no MAP2 story (a random dungeon is an interior, whose MAP2 the 3D view never draws), the
    ///     start marker at the native start (map x = 128 x 64 - 5440), the two TARG markers; the scene's one instance is keyed
    ///     by the document.
    /// </summary>
    [Fact]
    public async Task MapAndScene_OpenLevelZero()
    {
        using var install = CreateInstall();
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(Entry, out var entry));

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        Assert.Equal(new MapRectangle(0, 0, 128 * 64, 128 * 32), map.Document.Bounds);
        Assert.Contains(map.Document.Layers, static layer => layer.Id == ArenaTopView.TopLayerId);
        Assert.NotNull(map.TopView);
        Assert.Equal(0, source.ModelReadCount);
        Assert.Empty(map.Document.Layers.Single(static layer => layer.Id == ArenaTopView.TopLayerId).Rasters);
        var tile = await map.TopView.LoadTileAsync(new MapTileKey(0, 0, 0), token);
        Assert.NotNull(tile);
        Assert.Equal((512, 512), (tile.Image.Width, tile.Image.Height));
        Assert.Equal(1, source.SurfaceBuildCount);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        var start = Assert.Single(markers, static marker => marker.CategoryIndex == ArenaWorldLegend.Start);
        Assert.Equal(new MapPoint(128 * 64 - 5440, 1472), start.Position);
        Assert.Equal(2, markers.Count(static marker => marker.CategoryIndex == ArenaWorldLegend.Target));
        Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates));
        Assert.Equal(LevelZero, Assert.Single(scene.Instances).ModelKey);
        Assert.NotNull(scene.StartPose);
    }

    /// <summary>
    ///     The model states its provenance: the generated row names the rules with their addresses (ReverseEngineered), the
    ///     seed, the picks, the loose RANDOM1.MIF's residency and SHA-256, that it is no quest's target and that the spawner
    ///     is not synthesized; the random dungeon diagnostic says the same.
    /// </summary>
    [Fact]
    public async Task Model_StatesTheRulesTheInputsAndWhatIsNotGenerated()
    {
        var random1 = ArenaRandomDungeonTestData.Random1(32);
        using var install = CreateInstall(random1);
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.Content.LoadModelAsync(LevelZero, token);

        Assert.NotNull(model);
        var row = Assert.Single(model.NativeStates, static state => state.Kind == ArenaWorldSource.GeneratedRowKind);
        Assert.Contains("\"provenance\":\"ReverseEngineered\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("0000:299F", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("\"seed\":\"FB7FEEBF\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("\"chunks\":[11,13]", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(random1)), row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("\"residency\":\"loose\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("\"questTarget\":false", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains("spawner is not synthesized", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(model.Diagnostics, static d => d.Code == ArenaWorldSource.RandomDungeonDiagnostic);
    }

    /// <summary>
    ///     With no loose RANDOM1.MIF the dungeons open from the GLOBAL.BSA entry, the game's fallback (0000:6B26, then
    ///     0000:692E): the level carries the archived revision's words, and the model's row and diagnostic state residency
    ///     GLOBAL.BSA, the fallback, and that file's SHA-256.
    /// </summary>
    [Fact]
    public async Task NoLooseRandom1_FallsBackToTheArchivedEntry()
    {
        var archived = ArenaRandomDungeonTestData.Random1(32, ArchivedXor);
        using var install = CreateInstall();
        File.Delete(Path.Combine(install.Root, ArenaRandomDungeonChunks.FileName));
        install.Write(ArenaLevelLibrary.GlobalArchiveName,
            ArenaSceneTestData.GlobalBsa((ArenaRandomDungeonChunks.FileName, archived)));
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Null(source.RandomDungeonsUnavailableReason);
        Assert.True(catalog.TryGetEntry(Entry, out var entry));
        Assert.True(entry.HasMap2D && entry.HasScene3D);
        var level = await source.LoadLevelAsync(LevelZero, token);
        Assert.NotNull(level);
        Assert.Equal((ushort)(ArenaRandomDungeonTestData.Map1Word(11, 1, 1) ^ ArchivedXor), At(level.Planes.Map1, 1, 1));
        var model = await source.Content.LoadModelAsync(LevelZero, token);
        Assert.NotNull(model);
        var row = Assert.Single(model.NativeStates, static state => state.Kind == ArenaWorldSource.GeneratedRowKind);
        Assert.Contains("\"residency\":\"GLOBAL.BSA\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(archived)), row.PayloadJson, StringComparison.Ordinal);
        var diagnostic = Assert.Single(model.Diagnostics, static d => d.Code == ArenaWorldSource.RandomDungeonDiagnostic);
        Assert.Contains("falls back", diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     With both a loose RANDOM1.MIF and an archived one the loose file wins, as 0000:6B26's first open does: the level
    ///     carries the loose words, and the row states residency loose and the loose file's SHA-256, never the archive's.
    /// </summary>
    [Fact]
    public async Task LooseAndArchivedRandom1_TheLooseFileWins()
    {
        var loose = ArenaRandomDungeonTestData.Random1(32);
        var archived = ArenaRandomDungeonTestData.Random1(32, ArchivedXor);
        using var install = CreateInstall(loose);
        install.Write(ArenaLevelLibrary.GlobalArchiveName,
            ArenaSceneTestData.GlobalBsa((ArenaRandomDungeonChunks.FileName, archived)));
        await using var source = ArenaWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var level = await source.LoadLevelAsync(LevelZero, token);
        var model = await source.Content.LoadModelAsync(LevelZero, token);

        Assert.Null(source.RandomDungeonsUnavailableReason);
        Assert.NotNull(level);
        Assert.Equal(ArenaRandomDungeonTestData.Map1Word(11, 1, 1), At(level.Planes.Map1, 1, 1));
        Assert.NotNull(model);
        var row = Assert.Single(model.NativeStates, static state => state.Kind == ArenaWorldSource.GeneratedRowKind);
        Assert.Contains("\"residency\":\"loose\"", row.PayloadJson, StringComparison.Ordinal);
        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(loose)), row.PayloadJson, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToHexStringLower(SHA256.HashData(archived)), row.PayloadJson, StringComparison.Ordinal);
        var diagnostic = Assert.Single(model.Diagnostics, static d => d.Code == ArenaWorldSource.RandomDungeonDiagnostic);
        Assert.DoesNotContain("falls back", diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)),
            StringComparison.Ordinal);
    }

    /// <summary>With RANDOM1.MIF neither loose nor in GLOBAL.BSA every random dungeon is listed with no view and the reason.</summary>
    [Fact]
    public async Task NoRandom1Anywhere_ListsTheDungeonsWithTheReason()
    {
        using var install = CreateInstall();
        File.Delete(Path.Combine(install.Root, ArenaRandomDungeonChunks.FileName));
        await using var source = ArenaWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(source.RandomDungeonsUnavailableReason);
        Assert.Contains(ArenaLevelLibrary.GlobalArchiveName, source.RandomDungeonsUnavailableReason, StringComparison.Ordinal);
        Assert.True(catalog.TryGetEntry(Entry, out var entry));
        Assert.Equal(WorldCapabilities.None, entry.Capabilities);
        Assert.Equal(source.RandomDungeonsUnavailableReason, entry.UnavailableReason);
        Assert.Empty(catalog.GetChildren(Entry));
    }

    /// <summary>The synthetic install with province 0 local 34 at (138, 36) and a loose RANDOM1.MIF (32 synthetic chunks by default).</summary>
    private static ArenaWorldTestData.Install CreateInstall(byte[]? random1 = null)
    {
        var install = ArenaWorldTestData.CreateInstall();
        var cityData = ArenaSyntheticExecutable.CreateCityData();
        // Province 0's record starts the file; its locations follow a 28-byte header.
        var at = 28 + 34 * ArenaCityDataFile.LocationRecordLength;
        BinaryPrimitives.WriteUInt16LittleEndian(cityData.AsSpan(at + 20), 138);
        BinaryPrimitives.WriteUInt16LittleEndian(cityData.AsSpan(at + 22), 36);
        install.Write("CITYDATA.00", cityData);
        install.Write(ArenaRandomDungeonChunks.FileName, random1 ?? ArenaRandomDungeonTestData.Random1(32));
        return install;
    }

    private static ushort At(ushort[] plane, int column, int row)
    {
        return plane[column + row * 64];
    }
}

using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     Retail masters, each parsed alone, under TESObjectLAND::CreateLandscape's flat plane
///     (<see cref="EngineDefaultLandPlaneTests" />): per worldspace that does not remap its LAND, the cells holding the
///     plane under a LAND record without VHGT, the cells holding it without a LAND record (a reference, or authored
///     content within two cells), the LAND-less islands beyond that bound, which hold none, and the planes hidden whole,
///     with the plane's VHGT offset (its height / 8). Every figure is measured from the plugin bytes by
///     TestOutput/flat-default-land-20261026/staging/p01_package_pins.py, a model of this package's rule written apart
///     from the C# (review findings ENG-02, S2 and M1 applied), not by running BMT.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class EngineDefaultLandPlaneRetailTests
{
    /// <summary>
    ///     (world, plane VHGT offset, planes under a LAND record, planes without one, islands, planes hidden whole).
    /// </summary>
    private sealed record WorldPlanes(
        uint World,
        float Offset,
        int UnderLand,
        int WithoutLand,
        int Islands,
        int HiddenWhole);

    private static readonly WorldPlanes[] Fallout3Planes =
    [
        new(0x0000003C, -256f, 0, 21, 0, 0), // Wasteland
        new(0x00014BE2, -256f, 1, 4, 0, 0), // tLandscape
        new(0x00014E0E, -256f, 0, 37, 9, 0), // tGrantWorld
        new(0x00014F5B, -256f, 0, 4, 0, 0), // TestQAHL
        new(0x00015145, 0f, 0, 8, 0, 0), // CitadelWorld
        new(0x0001561C, -256f, 6, 58, 349, 0), // DCStreet02
        new(0x00018DE6, 1536f, 0, 8, 0, 0), // DCworld01
        new(0x0001A25D, 1536f, 0, 7, 0, 0), // DCworld18
        new(0x0001A25E, 1536f, 2, 12, 0, 0), // DCworld17
        new(0x0001A260, 1536f, 2, 18, 0, 0), // DCworld15
        new(0x0001A263, 1536f, 2, 11, 0, 0), // DCworld11
        new(0x0001A264, 1536f, 2, 33, 0, 0), // DCworld12
        new(0x0001A265, 1536f, 4, 88, 21, 0), // DCworld10
        new(0x0001A266, 1536f, 10, 26, 0, 0), // DCworld09
        new(0x0001A267, 1536f, 2, 24, 0, 0), // DCworld08
        new(0x0001A269, 1536f, 7, 25, 0, 0), // DCworld06
        new(0x0001A26A, 1536f, 0, 23, 0, 0), // DCworld05
        new(0x0001A26C, 1536f, 3, 23, 0, 0), // DCworld03
        new(0x000244A7, -256f, 65, 5, 0, 0), // TranquilityLane
        new(0x000271C0, 1536f, 27, 13, 0, 0), // MonumentWorld
        new(0x00029AAA, 1536f, 6, 72, 106, 0), // StatesmanRoofWorld
        new(0x00031E12, -256f, 0, 86, 0, 0), // FFEncounterWorld
        new(0x00048964, 1536f, 0, 11, 169, 0), // TestQAWorld
        new(0x0004C4D1, 1536f, 1, 6, 0, 0), // MamaDolcesWorld
        new(0x0004D49B, -256f, 0, 23, 0, 0), // OasisHarold
        new(0x000B3625, 128f, 0, 0, 28, 0), // FXInvertedDaylightWorld
        new(0x000C617E, 1536f, 32, 100, 167, 0) // WashMonTop
    ];
    private static readonly WorldPlanes[] NewVegasPlanes =
    [
        new(0x00031E12, -256f, 0, 86, 0, 0), // FFEncounterWorld
        new(0x000B3625, 128f, 0, 0, 28, 0), // FXInvertedDaylightWorld
        new(0x000D703C, 125f, 162, 114, 4, 0), // TestMap01
        new(0x000DA726, -312.5f, 2, 7, 1, 0), // WastelandNV
        new(0x0010BEEA, 125f, 65, 88, 59, 0), // FreesideWorld
        new(0x00110628, 125f, 33, 56, 21, 0), // GamorrahWorld
        new(0x0012A914, 125f, 5, 8, 2, 0), // GreenhouseWorld01
        new(0x0012D94D, 125f, 62, 41, 22, 0), // FreesideNorthWorld
        new(0x0012D94E, 125f, 65, 74, 107, 0), // FreesideFortWorld
        new(0x0014C723, 125f, 13, 15, 0, 0) // BoulderCityWorld
    ];
    private static readonly WorldPlanes[] SkyrimPlanes =
    [
        new(0x00016D71, -3375f, 1, 6, 0, 0), // MarkarthWorld
        new(0x0001B44A, 0f, 27, 22, 164, 0), // CWTestHold
        new(0x0001CDD3, 0f, 0, 3, 2, 0), // LabyrinthianWorld
        new(0x0001CDD9, 0f, 0, 6, 3, 0), // LabyrinthianWorld03
        new(0x0001E49D, 256f, 0, 2, 7, 0), // MossMotherCavernWorld
        new(0x0001EE62, 128f, 0, 100, 94, 0), // Blackreach
        new(0x0001FAE2, 128f, 0, 13, 0, 0), // BloatedMansGrottoWorld
        new(0x000204C7, 0f, 0, 3, 2, 0), // FallowstoneCaveWorldEnd
        new(0x00020BFE, 1174.875f, 0, 12, 1, 0), // SouthfringeWorld
        new(0x00020DCB, 0f, 0, 6, 0, 0), // BlindCliffCaveWorld
        new(0x00021EDB, 0f, 0, 9, 1, 0), // LabyrinthianWorld04
        new(0x000243DE, 12.5f, 2, 13, 0, 0), // FallowstoneCaveWorldStart
        new(0x000278DD, -256f, 12, 31, 0, 0), // SkuldafnWorld
        new(0x00029AB7, -617.524658203125f, 2, 8, 2, 0), // DeepwoodRedoubtWorld
        new(0x0002A9D8, 128f, 0, 10, 7, 0), // ShadowgreenCavernWorld
        new(0x0002B101, -256f, 0, 13, 18, 0), // RedEagleRedoubtWorld
        new(0x0002C965, 0f, 0, 30, 35, 0), // DarkwaterWorld
        new(0x0002EE41, 0f, 2, 168, 0, 0), // Sovngarde
        new(0x00034240, 128f, 8, 60, 12, 0), // BluePalaceWingWorld
        new(0x00035699, 128f, 0, 13, 1, 0), // KarthspireRedoubtWorld
        new(0x0003A9D6, -256f, 0, 13, 4, 0), // EldergleamSanctuaryWorld
        new(0x0004F838, 0f, 0, 3, 0, 0), // EastEmpireWarehouse
        new(0x00050015, 0f, 11, 2, 0, 0), // BrinewaterGrottoWorld
        new(0x00069857, 0f, 4, 8, 0, 0), // AlftandWorld
        new(0x0006ED38, 128f, 0, 0, 90, 0), // FXLightWorldSpace
        new(0x00094B35, -128f, 85, 41, 1, 0), // JaphetsFollyWorld
        new(0x000C97EB, -256f, 0, 15, 0, 0), // FrostmereCryptWorld
        new(0x00104217, -256f, 0, 16, 0, 16) // LabyrinthianMazeWorld
    ];
    private static readonly WorldPlanes[] OblivionPlanes =
    [
        new(0x00000858, -256f, 302, 2, 1, 0), // Toddland
        new(0x00000879, -256f, 0, 42, 0, 0), // ToddTestLand2
        new(0x00009F18, -256f, 0, 87, 78, 0), // SEWorld
        new(0x0000CC48, -256f, 1, 2, 0, 0), // TestTree
        new(0x00011F7C, -256f, 0, 13, 2, 0), // SETheFringeOrdered
        new(0x0001329F, -256f, 0, 1, 0, 0), // SETestGrant
        new(0x00017C71, -256f, 31, 0, 0, 0), // CamoranParadise
        new(0x0001AEB1, -256f, 2, 12, 10, 0), // TestRegion
        new(0x0001B5C1, -256f, 3, 8, 0, 0), // TestGnarlWorld
        new(0x0001BB37, -256f, 10, 8, 9, 0), // MS14World
        new(0x00023ECF, -256f, 0, 2, 0, 0), // TestGragtown
        new(0x0002525F, -256f, 5, 8, 0, 0), // TestWorld
        new(0x00025B2B, -256f, 34, 20, 0, 0), // MS37World
        new(0x00025E52, -256f, 0, 7, 0, 0), // TestFortRuinsExtWarehouse
        new(0x0003CA6F, -256f, 188, 0, 0, 0), // DAPeryiteRealm
        new(0x0004419F, -256f, 0, 2, 0, 0), // TestBaliwogWorld
        new(0x0004A99F, -256f, 430, 0, 0, 0), // OblivionRD003
        new(0x0004FE12, -256f, 0, 30, 0, 0), // SEManiaGarden
        new(0x0004FE13, -256f, 0, 31, 7, 0), // SEDementiaGarden
        new(0x000704CD, -256f, 0, 3, 0, 0), // DreamWorld
        new(0x00078C22, -256f, 0, 5, 0, 0), // SETestIsland
        new(0x000852F9, -256f, 11, 159, 63, 0), // PalePassWorld
        new(0x00085680, -256f, 0, 2, 0, 0), // DreamWorld02
        new(0x000988A3, -256f, 3, 21, 5, 0), // ArkvedsTowerWorld
        new(0x000AAAAA, -256f, 8, 58, 0, 0), // TestMatt
        new(0x0018AE30, -256f, 0, 6, 0, 0) // TestAlanBears
    ];

    [Fact]
    public async Task Fallout3PlanesMatchThePluginCensus()
    {
        // 918 planes (172 under a LAND without VHGT, 746 without a LAND: 197 with a reference, 549 near authored content)
        // and 849 islands; none in the four PNAM bit 0 children, which load Wasteland's LAND. Near misses: no bound (R1),
        // which would lay 1,767; the TES4-era WNAM rule, which gave the DC worlds Wasteland's heights.
        await AssertPlanesAsync(RealAssetPaths.Masters.Fallout3(), "Fallout3.esm", BethesdaGame.Fallout3, Fallout3Planes,
            918, 849);
    }

    [Fact]
    public async Task NewVegasPlanesMatchThePluginCensus()
    {
        // 896 planes (407 under a LAND without VHGT, 489 without one) and 244 islands. Every child of WastelandNV stores
        // PNAM 0x0004, so it lays its own plane at its own DNAM 1000.0 (offset 125; near miss: WastelandNV's -312.5).
        await AssertPlanesAsync(RealAssetPaths.Masters.FalloutNv(), "FalloutNV.esm", BethesdaGame.FalloutNewVegas,
            NewVegasPlanes, 896, 244);
    }

    [Fact]
    public async Task SkyrimPlanesMatchThePluginCensus()
    {
        // 780 planes (154 under a LAND without VHGT, 626 without one) and 444 islands. LabyrinthianMazeWorld's WRLD DATA
        // 0x10 hides all 16 of its planes whole (near miss: the plane drawn there); XCLC byte 8 hides no plane whole.
        await AssertPlanesAsync(RealAssetPaths.Masters.Skyrim(), "Skyrim.esm", BethesdaGame.Skyrim, SkyrimPlanes, 780,
            444);
    }

    [Fact]
    public async Task OblivionPlanesMatchThePluginCensus()
    {
        // 1,557 planes (1,028 under a LAND without VHGT, 529 without one) and 175 islands, every one at -2048.0 whatever
        // the world. The 579 pre-release relic LANDs (uncompressed, no layers) sit in WNAM children, which load their
        // parent's LAND and hold no plane; 30 CELLs without XCLC sit at grid (0, 0) (review finding ENG-02).
        await AssertPlanesAsync(RealAssetPaths.Masters.Oblivion(), "Oblivion.esm", BethesdaGame.Oblivion, OblivionPlanes,
            1_557, 175);
    }

    private static async Task AssertPlanesAsync(string? path, string name, BethesdaGame game, WorldPlanes[] expected,
        int expectedPlanes, int expectedIslands)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(path is null, $"Installed {name} is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var worlds = result.Records.Worldspaces;

        var measured = Measure(worlds, game);

        Assert.Equal(
            expected.Select(static row => (row.World, row.UnderLand, row.WithoutLand, row.Islands, row.HiddenWhole)),
            measured.Select(static row => (row.World, row.UnderLand, row.WithoutLand, row.Islands, row.HiddenWhole)));
        Assert.Equal(expectedPlanes, measured.Sum(static row => row.UnderLand + row.WithoutLand));
        Assert.Equal(expectedIslands, measured.Sum(static row => row.Islands));
        foreach (var row in expected)
        {
            var world = Assert.Single(worlds, candidate => candidate.FormId == row.World);
            Assert.All(Planes(world), plane => Assert.Equal(row.Offset, plane.HeightOffset));
        }
    }

    /// <summary>The counts of every worldspace that holds a plane or an island, by FormID.</summary>
    private static List<WorldPlanes> Measure(List<WorldspaceRecord> worlds, BethesdaGame game)
    {
        var byFormId = new Dictionary<uint, WorldspaceRecord>();
        foreach (var world in worlds)
        {
            byFormId.TryAdd(world.FormId, world);
        }

        var rows = new List<WorldPlanes>();
        foreach (var world in worlds.OrderBy(static world => world.FormId))
        {
            var cells = world.Cells.Where(IsPlaneCandidate).ToList();
            var planeCells = cells.Where(static cell => IsPlane(cell.Heightmap)).ToList();
            var islands = IsLandRemapped(world, byFormId, game)
                ? 0
                : cells.Count(static cell => cell.Heightmap is null && !cell.HasLandRecord &&
                                             cell.LandVisualData is null && cell.RuntimeTerrainMesh is null);
            var row = new WorldPlanes(world.FormId,
                planeCells.Count > 0 ? planeCells[0].Heightmap!.HeightOffset : 0f,
                planeCells.Count(static cell => cell.Heightmap!.Origin == LandHeightmapOrigin.EngineDefaultNoHeights),
                planeCells.Count(static cell => cell.Heightmap!.Origin == LandHeightmapOrigin.EngineDefaultNoLand),
                islands,
                planeCells.Count(static cell => cell.HiddenLandQuadrants == LandQuadrants.All));
            if (row.UnderLand + row.WithoutLand + row.Islands > 0)
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>The planes a world that does not remap lays; the remapped flat default is a PNAM child's, not one.</summary>
    private static IEnumerable<LandHeightmap> Planes(WorldspaceRecord world)
    {
        return world.Cells.Where(IsPlaneCandidate)
            .Select(static cell => cell.Heightmap)
            .Where(IsPlane)
            .OfType<LandHeightmap>();
    }

    private static bool IsPlane(LandHeightmap? heightmap)
    {
        return heightmap is { IsEngineDefault: true } &&
               heightmap.Origin != LandHeightmapOrigin.EngineDefaultRemapped;
    }

    /// <summary>
    ///     Whether the world loads a parent's LAND (TESObjectLAND::SetCell): PNAM bit 0 and a WNAM that resolves; in
    ///     Oblivion a WNAM that resolves.
    /// </summary>
    private static bool IsLandRemapped(WorldspaceRecord world, Dictionary<uint, WorldspaceRecord> byFormId,
        BethesdaGame game)
    {
        var resolves = world.ParentWorldspaceFormId is { } parent && byFormId.ContainsKey(parent);
        return game == BethesdaGame.Oblivion ? resolves : resolves && ((world.ParentUseFlags ?? 0) & 1) != 0;
    }

    private static bool IsPlaneCandidate(CellRecord cell)
    {
        return !cell.IsInterior && !cell.IsPersistentCell && !cell.IsVirtual && !cell.IsUnresolvedBucket &&
               cell.GridX.HasValue && cell.GridY.HasValue;
    }
}

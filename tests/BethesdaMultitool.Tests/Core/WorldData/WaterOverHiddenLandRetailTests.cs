using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The retail masters under the engines' exterior has-water rule (<see cref="EngineCellWater" />,
///     docs/formats/exterior-cell-water-20261027.md), each parsed alone. Every value below is measured from the
///     plugin bytes by the integration census of TestOutput/water-hidden-land-20261027
///     (integration/scripts/w01_water_census.py, out/w01_*.json and out/w02_pins.txt) and recounted by the binding
///     verifier's independent walker (verify/c10_census.py, out/c10_*), 0 disagreements, under the engine rule on the
///     heights BMT holds; none comes from running BMT. W's figures equal the engine's except the stated
///     approximations, named and counted here: Skyrim MossMotherCavernWorld's 15 drawn cells (a DNAM water of
///     9,999,999 BMT folds into "none", SA-6) and Oblivion's 3 drawn cells decided on BMT's own LAND (SA-5). "Kept" is
///     <see cref="WorldWaterCatalog.ResolveHeight" /> not null over a world's gridded exterior cells (the persistent
///     container excluded).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class WaterOverHiddenLandRetailTests
{
    /// <summary>Fallout 3: (world, cells hidden whole, hidden cells kept).</summary>
    private static readonly (uint World, int Hidden, int Kept)[] Fallout3HiddenCells =
    [
        (0x00000A74, 8, 0), // MegatonWorld
        (0x0001E37F, 130, 0), // GNRroofWorld
        (0x0002F222, 1, 0), // ParadiseFalls
        (0x000A0C2B, 27, 0) // Oasis
    ];

    /// <summary>
    ///     Skyrim: (world, cells hidden whole, cells partly hidden, hidden cells kept), with the 48 cells of
    ///     <see cref="SkyrimLandShownAfterLoadingScreen" /> drawn. At the first attach (the census's figures) Windhelm
    ///     was (41, 0, 21), Riften (14, 0, 3), Solitude (41, 0, 11), Dragonsreach (22, 0, 1), Katariah (9, 0, 8) and
    ///     the Pit (16, 0, 7).
    /// </summary>
    private static readonly (uint World, int Whole, int Part, int Kept)[] SkyrimHiddenCells =
    [
        (0x0001691D, 23, 0, 3), // WindhelmWorld
        (0x00016BB4, 11, 0, 0), // RiftenWorld
        (0x00016D71, 4, 4, 0), // MarkarthWorld
        (0x0001A26F, 48, 5, 0), // WhiterunWorld
        (0x00037EDF, 30, 0, 0), // SolitudeWorld
        (0x00046033, 21, 0, 0), // WhiterunDragonsreachWorld
        (0x000C350D, 1, 0, 0), // KatariahWorld
        (0x000D45F0, 9, 0, 0), // WindhelmPitWorldspace
        (0x00104217, 16, 0, 0) // LabyrinthianMazeWorld
    ];

    /// <summary>
    ///     The 3 Skyrim cells hidden whole whose water the engine keeps: WindhelmWorld's, each with XCLC byte 8 = 15
    ///     and references, so GetHideLand hides them at every attach (design measurement m01). 51 at the first attach.
    /// </summary>
    private static readonly uint[] SkyrimKeptHiddenCells = [0x0003837C, 0x0003837F, 0x00038382];

    /// <summary>
    ///     The 48 cells hidden at the first attach by their empty reference list alone (XCLC byte 8 = 0, no own or
    ///     keyed persistent reference) whose water the engine keeps: drawn as after a loading-screen arrival
    ///     (<see cref="CellRecord.LandShownAfterLoadingScreen" />), Tamriel's sea but four.
    /// </summary>
    private static readonly uint[] SkyrimLandShownAfterLoadingScreen =
    [
        0x0001E12E, 0x0001E12F, 0x0001E130, 0x0001E131, 0x0001E132, 0x0001E133, 0x00027FF7, 0x00037EEB, 0x00037EEC,
        0x00037EED, 0x00037EEE, 0x00037EEF, 0x00038374, 0x00038375, 0x00038376, 0x00038378, 0x00038379, 0x00038383,
        0x00039864, 0x00042248, 0x0005DB56, 0x00066379, 0x00069F09, 0x00069F0A, 0x0006FF4D, 0x0006FF4E, 0x0006FF51,
        0x0006FF52, 0x0006FF53, 0x0006FF55, 0x0008128D, 0x00081290, 0x000C350E, 0x000C350F, 0x000C3510, 0x000C3819,
        0x00105286, 0x001060CF, 0x001060D0, 0x00106E36, 0x001080D0, 0x0010A1B2, 0x0010A1B3, 0x0010A1B4, 0x0010A1B7,
        0x0010A1B8, 0x0010A1B9, 0x0010A1BC
    ];

    /// <summary>RiftenWorld's three shown cells hold an XCLW rounded to 10,624, Dragonsreach's one to -5,050.</summary>
    private static readonly (uint Cell, float Height)[] SkyrimKeptHiddenCellsOffTheSea =
    [
        (0x00039864, 10_624f), (0x00042248, 10_624f), (0x0005DB56, 10_624f), (0x001080D0, -5_050f)
    ];

    /// <summary>LabyrinthianMazeWorld's 14 equality cells: land minimum -2,048, exactly the DNAM water: dry.</summary>
    private static readonly uint[] SkyrimEqualityCells =
    [
        0x00104218, 0x00104219, 0x0010421A, 0x0010421C, 0x0010421D, 0x0010421E, 0x0010421F, 0x00104222, 0x00104223,
        0x00104224, 0x00104225, 0x00104226, 0x00106666, 0x0010CC9C
    ];

    /// <summary>
    ///     Drawn cells whose XCLW the engine holds as -2^31 (LabyrinthianWorld03's store -2^31, EastEmpireWarehouse's
    ///     and BrinewaterGrottoWorld's -FLT_MAX): dry in the game, where BMT drew -1,600 and 100.
    /// </summary>
    private static readonly uint[] SkyrimDrawnCellsDriedByTheirXclw =
        [0x0001CECC, 0x0001CECF, 0x0001CED1, 0x0001CED2, 0x0004FC0D, 0x0005D344];

    /// <summary>Drawn child-world cells that gain Tamriel's sea at -14,000 through PNAM bit 0.</summary>
    private static readonly uint[] SkyrimDrawnCellsGainingTheSea =
    [
        0x00037EE1, 0x00037EE2, 0x00037EE3, 0x00037EE7, 0x00037EEA, 0x00037EF0, 0x0006E76E, 0x0003837B, 0x000C3511,
        0x000C3512, 0x00106E37
    ];

    /// <summary>MossMotherCavernWorld's 15 drawn cells the engine keeps at 9,999,999: dry in BMT (SA-6).</summary>
    private static readonly uint[] SkyrimMossMotherCells =
    [
        0x0001E49F, 0x0001E4A0, 0x0001E4A1, 0x0001E4A4, 0x0001E4A5, 0x0001E4A6, 0x000B45FB, 0x000B45FC, 0x000B45FD,
        0x000B45FE, 0x000B45FF, 0x000B4600, 0x000B4601, 0x000B4602, 0x000B4603
    ];

    /// <summary>Oblivion's 30 WNAM children: (world, cells hidden whole, hidden cells kept).</summary>
    private static readonly (uint World, int Hidden, int Kept)[] OblivionHiddenCells =
    [
        (0x0000568F, 4, 0), // EmptyWorld
        (0x00011F7B, 62, 50), // SETheFringe
        (0x00011F7D, 29, 13), // SENSBliss
        (0x00011F7E, 33, 18), // SENSCrucible
        (0x000122E5, 25, 8), // SENSPalace
        (0x00014D44, 8, 8), // SEVitharnWorld
        (0x0001C318, 45, 0), // BrumaWorld
        (0x0001C319, 67, 39), // BravilWorld
        (0x0001C31A, 40, 15), // AnvilWorld
        (0x0001C31B, 50, 23), // LeyawiinWorld
        (0x0001C31C, 49, 1), // CheydinhalWorld
        (0x0001C31D, 41, 0), // SkingradWorld
        (0x0002C107, 54, 31), // ICTheArcaneUniversity
        (0x0002C108, 50, 25), // ICMarketDistrict
        (0x0002C109, 65, 18), // ICArboretumDistrict
        (0x0002C10A, 92, 35), // ICTalosPlazaDistrict
        (0x0002C10B, 61, 27), // ICElvenGardensDistrict
        (0x0002C10C, 52, 25), // ICTempleDistrict
        (0x0002C10D, 45, 14), // ICArenaDistrict
        (0x0002C10E, 38, 24), // ICImperialPrisonDistrict
        (0x0002C10F, 50, 23), // ICImperialPalace
        (0x00032AFE, 56, 1), // KvatchPlaza
        (0x0003633E, 41, 0), // ChorrolWorld
        (0x00038D48, 48, 16), // AnvilCastleCourtyardWorld
        (0x0004A250, 44, 23), // ICImperialPalaceMQ16
        (0x0004A251, 53, 25), // ICTempleDistrictMQ16
        (0x0005CF61, 44, 0), // KvatchEast
        (0x00071F7C, 52, 1), // KvatchEntrance
        (0x00091268, 299, 76), // TGTempleOfTheEmperorZero
        (0x00097CDA, 71, 3) // E3Kvatch
    ];

    /// <summary>The three Kvatch cells at (-345, -3), where Tamriel holds no LAND: -2048 under 0.0, kept.</summary>
    private static readonly uint[] OblivionCellsWithoutRootLand = [0x00071F7F, 0x0008FF69, 0x00097CE4];

    /// <summary>The 12 XCLC-less block CELLs, each its world's (0, 0) cell: hidden whole and dry.</summary>
    private static readonly uint[] OblivionXclcLessCells =
    [
        0x00005690, 0x0002C115, 0x0002C11E, 0x0002C123, 0x0002C134, 0x0002C137, 0x0002C13B, 0x0002C143, 0x0002C14B,
        0x0002C15C, 0x0004A287, 0x0004A2BD
    ];

    /// <summary>
    ///     Drawn cells whose own LAND (which BMT holds, SA-5) dips below the water where the root's the engine loads
    ///     does not: SETheFringe 0, CheydinhalWorld 7,000 (its XCLW), ICTheArcaneUniversity 0. These move with the cull
    ///     package's O-4 terrain remap.
    /// </summary>
    private static readonly (uint Cell, float Height)[] OblivionDrawnCellsOnHeldHeights =
        [(0x00019A52, 0f), (0x00005E0F, 7_000f), (0x00053841, 0f)];

    [Fact]
    public async Task Fallout3KeepsNoHiddenCellsWater()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = await LoadAsync(RealAssetPaths.Masters.Fallout3(), "Fallout3.esm");
        var catalog = WorldWaterCatalog.Create(records.Worldspaces, records.Game);

        Assert.Equal(Fallout3HiddenCells, PerWorld(records, catalog));
        var hidden = HiddenWhole(records).ToList();

        // ParadiseFalls (-6, 23): BMT's PNAM bit 3 route names Wasteland's 10,500 and drew a quad there; the engine
        // reads the world's own (absent) DNAM, 0.0, under land from 14,624 (owner call O-1 keeps the route for the
        // height).
        var falls = Single(hidden, 0x0005E216);
        Assert.Equal(10_500f, catalog.Get(0x0002F222).Height);
        Assert.Equal(0f, catalog.Get(0x0002F222).EngineDefaultHeight);
        Assert.Equal(14_624f, EngineCellWater.LandMinimum(falls));
        Assert.Null(catalog.ResolveHeight(falls));

        // Controls. BMT before: 1 hidden cell drew water. A PNAM bit 0 walk to Wasteland's 10,500 (Skyrim's rule)
        // would keep 27 (GNRroofWorld 26, Oasis 1).
        Assert.Equal(1, hidden.Count(cell => DrewWaterBefore(catalog, cell)));
        var walked = hidden.Where(static cell => EngineCellWater.LandMinimum(cell) < 10_500f).ToList();
        Assert.Equal((27, 26, 1), (walked.Count, walked.Count(static c => c.WorldspaceFormId == 0x0001E37F),
            walked.Count(static c => c.WorldspaceFormId == 0x000A0C2B)));

        Assert.Equal(3_348, GridCells(records).Count(cell => catalog.ResolveHeight(cell) is not null));
    }

    [Fact]
    public async Task NewVegasKeepsNoHiddenCellsWater()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = await LoadAsync(RealAssetPaths.Masters.FalloutNv(), "FalloutNV.esm");
        var catalog = WorldWaterCatalog.Create(records.Worldspaces, records.Game);

        // TheStripWorldNew (4, 2), its north-west quadrant hidden: land from 568 over the water at 0.0, dry (BMT drew
        // its quad at 0).
        var hidden = GridCells(records).Where(static cell => cell.HiddenLandQuadrants != 0).ToList();
        var strip = Assert.Single(hidden);
        Assert.Equal((0x0013B362u, 4, 2, (byte)0x4),
            (strip.FormId, strip.GridX.GetValueOrDefault(), strip.GridY.GetValueOrDefault(),
                strip.HiddenLandQuadrants));
        Assert.Equal(568f, EngineCellWater.LandMinimum(strip));
        Assert.True(DrewWaterBefore(catalog, strip));
        Assert.Null(catalog.ResolveHeight(strip));

        Assert.Equal(1_649, GridCells(records).Count(cell => catalog.ResolveHeight(cell) is not null));
    }

    [Fact]
    public async Task SkyrimKeepsTheSeaUnderItsHiddenCityCells()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = await LoadAsync(RealAssetPaths.Masters.Skyrim(), "Skyrim.esm");
        var catalog = WorldWaterCatalog.Create(records.Worldspaces, records.Game);
        var grid = GridCells(records).ToDictionary(static cell => cell.FormId);

        var perWorld = SkyrimHiddenCells.Select(row => row.World).Select(world =>
        {
            var cells = grid.Values.Where(cell => cell.WorldspaceFormId == world && cell.HiddenLandQuadrants != 0)
                .ToList();
            return (world, cells.Count(IsHiddenWhole), cells.Count(static c => !IsHiddenWhole(c)),
                cells.Count(cell => catalog.ResolveHeight(cell) is not null));
        });
        Assert.Equal(SkyrimHiddenCells, perWorld.ToArray());

        // The 3 kept hidden cells: all hidden whole by their XCLC bits, at Tamriel's -14,000 through PNAM bit 0 (near
        // miss: the child's own default, 0.0, keeps or drops 107 hidden cells differently).
        var hidden = grid.Values.Where(static cell => cell.HiddenLandQuadrants != 0).ToList();
        var kept = hidden.Where(cell => catalog.ResolveHeight(cell) is not null).OrderBy(static c => c.FormId).ToList();
        Assert.Equal(SkyrimKeptHiddenCells, kept.Select(static c => c.FormId).ToArray());
        Assert.All(kept, static cell => Assert.True(IsHiddenWhole(cell)));
        Assert.All(kept, cell => Assert.Equal(-14_000f, catalog.ResolveHeight(cell)));
        Assert.All(kept, static cell => Assert.False(cell.LandShownAfterLoadingScreen));

        // The 48 cells the empty list alone hid at the first attach, their water kept: drawn as after a loading-screen
        // arrival, each mask 0 (all store XCLC byte 8 = 0), its water unchanged (Tamriel's -14,000 but four rounded
        // XCLW), and a terrain cell of the 2D aggregate. Near miss: the first attach's cull (All, as before).
        var offTheSea = SkyrimKeptHiddenCellsOffTheSea.ToDictionary(static row => row.Cell, static row => row.Height);
        var shown = grid.Values.Where(static cell => cell.LandShownAfterLoadingScreen).OrderBy(static c => c.FormId)
            .ToList();
        Assert.Equal(SkyrimLandShownAfterLoadingScreen, shown.Select(static c => c.FormId).ToArray());
        var terrainCells = records.Worldspaces
            .SelectMany(world => HeightmapRenderer.GetTerrainCells(world.Cells))
            .Select(static item => item.Cell.FormId).ToHashSet();
        foreach (var cell in shown)
        {
            Assert.Equal(0, cell.HiddenLandQuadrants);
            Assert.Equal(offTheSea.GetValueOrDefault(cell.FormId, -14_000f), catalog.ResolveHeight(cell));
            Assert.Contains(cell.FormId, terrainCells);
        }

        var ownDefaultFlips = hidden.Count(cell =>
        {
            var world = records.Worldspaces.Single(w => w.FormId == cell.WorldspaceFormId);
            var water = EngineCellWater.CellHeight(cell, BethesdaGame.Skyrim) ?? world.DefaultWaterHeight ?? 0f;
            var rival = EngineCellWater.LandMinimum(cell) is { } land && EngineCellWater.Keeps(land, water);
            return rival != (catalog.ResolveHeight(cell) is not null);
        });
        Assert.Equal(107, ownDefaultFlips);

        // Per quadrant: 6 hidden quadrants of the 3 kept cells lie at or above the water on their own (near miss:
        // deciding each quadrant alone leaves them dry); the engine keeps one bit a cell. 29 in 20 cells at the first
        // attach.
        var quadrantFlips = kept.Select(cell => QuadrantsAtOrAboveTheWater(cell, catalog.ResolveHeight(cell)))
            .Where(static count => count > 0).ToList();
        Assert.Equal((6, 3), (quadrantFlips.Sum(), quadrantFlips.Count));

        // Equality: LabyrinthianMazeWorld's 14 cells, land minimum -2,048 at the DNAM water -2,048: dry ("<=" keeps).
        foreach (var formId in SkyrimEqualityCells)
        {
            var cell = grid[formId];
            Assert.Equal(-2048f, EngineCellWater.LandMinimum(cell));
            Assert.Equal(-2048f, catalog.Get(cell.WorldspaceFormId).EngineDefaultHeight);
            Assert.Null(catalog.ResolveHeight(cell));
        }

        Assert.All(SkyrimDrawnCellsDriedByTheirXclw, formId => Assert.Null(catalog.ResolveHeight(grid[formId])));
        Assert.All(SkyrimDrawnCellsGainingTheSea,
            formId => Assert.Equal(-14_000f, catalog.ResolveHeight(grid[formId])));
        Assert.All(SkyrimMossMotherCells, formId => Assert.Null(catalog.ResolveHeight(grid[formId])));

        // Controls: before, BMT drew the water of 8 of the hidden cells (MarkarthWorld's; Riften's 3 and Dragonsreach's
        // 1 are drawn now: 12 at the first attach); "no recompute" (the candidate alone) waters all 172 (220 at the
        // first attach).
        Assert.Equal(8, hidden.Count(cell => DrewWaterBefore(catalog, cell)));
        Assert.Equal(172, hidden.Count(cell => Candidate(catalog, cell, BethesdaGame.Skyrim) is not null));

        // Kept overall: the engine's 6,393 (6,390 drawn and 3 hidden) less MossMotherCavernWorld's 15; the water does
        // not move with the land.
        Assert.Equal(6_378, grid.Values.Count(cell => catalog.ResolveHeight(cell) is not null));

        // 2D: water over hidden land is exactly the kept hidden cells, each mask full over its hidden quadrants.
        AssertTwoDimensionalWater(records, catalog, kept);
    }

    [Fact]
    public async Task OblivionKeepsWaterInFiveHundredFortyTwoHiddenCells()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = await LoadAsync(RealAssetPaths.Masters.Oblivion(), "Oblivion.esm");
        var catalog = WorldWaterCatalog.Create(records.Worldspaces, records.Game);
        var grid = GridCells(records).ToDictionary(static cell => cell.FormId);

        // Needs the remap cull (TestOutput/oblivion-remap-cull-20261026): 1,668 hidden cells, 542 kept.
        Assert.Equal(OblivionHiddenCells, PerWorld(records, catalog));
        var hidden = HiddenWhole(records).ToList();
        var kept = hidden.Where(cell => catalog.ResolveHeight(cell) is not null).ToList();
        Assert.Equal((1_668, 542), (hidden.Count, kept.Count));
        Assert.Equal((541, 1), (kept.Count(cell => catalog.ResolveHeight(cell) is 0f),
            kept.Count(cell => catalog.ResolveHeight(cell) is 7_000f)));
        Assert.Equal(7_000f, catalog.ResolveHeight(grid[0x00005DD3]));

        Assert.All(OblivionCellsWithoutRootLand, formId => Assert.Equal(0f, catalog.ResolveHeight(grid[formId])));
        Assert.All(OblivionXclcLessCells, formId => Assert.Null(catalog.ResolveHeight(grid[formId])));
        foreach (var (formId, height) in OblivionDrawnCellsOnHeldHeights)
        {
            Assert.Equal(0, grid[formId].HiddenLandQuadrants);
            Assert.Equal(height, catalog.ResolveHeight(grid[formId]));
        }

        // Control: before, BMT drew water over all 1,668 (the 1,126 the game leaves dry among them).
        Assert.Equal(1_668, hidden.Count(cell => DrewWaterBefore(catalog, cell)));

        // Kept overall: the engine's 15,510 (14,968 drawn and 542 hidden) plus the three held-height cells.
        Assert.Equal(15_513, grid.Values.Count(cell => catalog.ResolveHeight(cell) is not null));

        AssertTwoDimensionalWater(records, catalog, kept);
    }

    /// <summary>
    ///     2D: <see cref="HeightmapRenderer.GetHiddenLandWaterCells" /> over every world gives exactly the kept hidden
    ///     cells, and each one's low-resolution mask is full coverage (every hidden pixel 180, the heightless cells'
    ///     too): near miss, BMT's former dry masks over a hidden quadrant.
    /// </summary>
    private static void AssertTwoDimensionalWater(RecordCollection records, WorldWaterCatalog catalog,
        List<CellRecord> kept)
    {
        var waterOnly = records.Worldspaces
            .SelectMany(world => HeightmapRenderer.GetHiddenLandWaterCells(world.Cells,
                catalog.Get(world.FormId).Height, waterCatalog: catalog))
            .Select(static item => item.Cell.FormId).Order().ToArray();
        Assert.Equal(kept.Select(static c => c.FormId).Order().ToArray(), waterOnly);
        foreach (var cell in kept)
        {
            var terrain = DecodedTerrainCell.Decode(cell);
            var mask = Assert.IsType<byte[]>(terrain.GetLowResWaterMask(catalog.ResolveHeight(cell)));
            Assert.All(mask, static coverage => Assert.Equal(DecodedTerrainCell.FullWaterCoverage, coverage));
        }
    }

    private static async Task<RecordCollection> LoadAsync(string? path, string name)
    {
        Assert.SkipWhen(path is null, "Installed " + name + " is unavailable");
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return result.Records;
    }

    /// <summary>(world, cells hidden whole, kept among them) for each world with a hidden cell, by FormID.</summary>
    private static (uint, int, int)[] PerWorld(RecordCollection records, WorldWaterCatalog catalog)
    {
        return HiddenWhole(records)
            .GroupBy(static cell => cell.WorldspaceFormId.GetValueOrDefault())
            .OrderBy(static group => group.Key)
            .Select(group => (group.Key, group.Count(), group.Count(cell => catalog.ResolveHeight(cell) is not null)))
            .ToArray();
    }

    private static IEnumerable<CellRecord> GridCells(RecordCollection records)
    {
        return records.Worldspaces.SelectMany(static world => world.Cells).Where(IsGridCell);
    }

    private static IEnumerable<CellRecord> HiddenWhole(RecordCollection records)
    {
        return GridCells(records).Where(IsHiddenWhole);
    }

    /// <summary>BMT's former resolution: the route height, the plane's land test alone, the TES4 flag gate.</summary>
    private static bool DrewWaterBefore(WorldWaterCatalog catalog, CellRecord cell)
    {
        var selected = catalog.Get(cell.WorldspaceFormId);
        return WorldRenderCache.ResolveEffectiveWaterHeight(cell, selected.Height, selected.RequiresCellHasWater) is
            > -1e6f and < 1e6f;
    }

    /// <summary>GetWaterHeight with has-water forced on, before the recompute.</summary>
    private static float? Candidate(WorldWaterCatalog catalog, CellRecord cell, BethesdaGame game)
    {
        var water = EngineCellWater.CellHeight(cell, game) ?? catalog.Get(cell.WorldspaceFormId).EngineDefaultHeight;
        return water is { } height && !WorldHeightNormalizer.IsNoWaterSentinel(height) ? height : null;
    }

    /// <summary>
    ///     The hidden quadrants whose own vertices (17 x 17, the shared row and column included) all lie at or above
    ///     the water.
    /// </summary>
    private static int QuadrantsAtOrAboveTheWater(CellRecord cell, float? water)
    {
        if (cell.Heightmap is not { } heightmap || water is not { } level)
        {
            return 0;
        }

        var heights = heightmap.CalculateHeights();
        var count = 0;
        for (var quadrant = 0; quadrant < LandQuadrants.Count; quadrant++)
        {
            if (!LandQuadrants.IsHidden(cell.HiddenLandQuadrants, quadrant))
            {
                continue;
            }

            var lowest = float.PositiveInfinity;
            for (var y = (quadrant >> 1) * 16; y <= (quadrant >> 1) * 16 + 16; y++)
            {
                for (var x = (quadrant & 1) * 16; x <= (quadrant & 1) * 16 + 16; x++)
                {
                    lowest = MathF.Min(lowest, heights[y, x]);
                }
            }

            if (!(lowest < level))
            {
                count++;
            }
        }

        return count;
    }

    private static CellRecord Single(List<CellRecord> cells, uint formId)
    {
        return Assert.Single(cells, cell => cell.FormId == formId);
    }

    private static bool IsGridCell(CellRecord cell)
    {
        return !cell.IsInterior && !cell.IsPersistentCell && cell.GridX.HasValue && cell.GridY.HasValue;
    }

    private static bool IsHiddenWhole(CellRecord cell)
    {
        return cell.HiddenLandQuadrants == LandQuadrants.All;
    }
}

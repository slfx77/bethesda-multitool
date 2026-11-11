using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The engines' exterior has-water rule (<see cref="EngineCellWater" />,
///     docs/formats/exterior-cell-water-20261027.md; TestOutput/water-hidden-land-20261027, binding verifier): CELL
///     Load forces has-water on, and after LoadVertices a cell keeps its water iff the minimum of the whole LAND it
///     loaded, culled quadrants included, lies strictly below GetWaterHeight; the cull never touches the water. Every
///     case names the nearest wrong reading it kills.
/// </summary>
public sealed class EngineCellWaterTests
{
    private const int Grid = 33;
    private const uint WorldId = 0x100;

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void AHiddenCellKeepsItsWaterWhenItsLandDipsBelowIt(BethesdaGame game)
    {
        // Hidden whole; only the south-west quadrant dips below the water at 0 (Oblivion: no DNAM, GetWaterHeight 0.0).
        // Near misses: "the cull removes the water" and "the drawn quadrants' minimum" (no quadrant drawn) give null.
        var cell = Cell(0x500, 0, static (x, y) => x < 16 && y < 16 ? -100f : 100f);
        cell.HiddenLandQuadrants = LandQuadrants.All;
        var catalog = WorldWaterCatalog.Create([SeaLevelWorld(game)], game);

        Assert.Equal(0f, catalog.ResolveHeight(cell));
        Assert.True(catalog.Get(WorldId).UsesHasWaterRule);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void EqualityIsDry(BethesdaGame game)
    {
        // The land's lowest vertex exactly at the water: dry (near miss "<=", which keeps it at 0); one unit lower
        // keeps.
        var catalog = WorldWaterCatalog.Create([SeaLevelWorld(game)], game);
        var equal = Cell(0x500, 0, static (x, y) => x == 3 && y == 3 ? 0f : 100f);
        var below = Cell(0x501, 1, static (x, y) => x == 3 && y == 3 ? -1f : 100f);

        Assert.Null(catalog.ResolveHeight(equal));
        Assert.Equal(0f, catalog.ResolveHeight(below));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void ALandAboveTheWaterHoldsNone_InThe3DIndexToo(BethesdaGame game)
    {
        // New Vegas TheStripWorldNew's shape: land from 568 over the water at 0. BMT drew a quad at 0 there; the engine
        // drops it. The 3D index takes only the kept neighbor (near miss: two quads).
        var strip = Cell(0x500, 0, static (_, _) => 568f);
        var lake = Cell(0x501, 1, static (_, _) => -8f);
        var data = CreateData(game, [SeaLevelWorld(game)], [strip, lake]);

        Assert.Null(data.WaterCatalog.ResolveHeight(strip));
        var index = WorldSpatialIndex.BuildFor3D(data, [strip, lake], null);

        var water = Assert.Single(index.WaterCells);
        Assert.Same(lake, water.Cell);
        Assert.Equal(0f, water.Height);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Oblivion, false)]
    [InlineData(BethesdaGame.Oblivion, true)]
    public void TheStoredHasWaterBitDecidesNothing(BethesdaGame game, bool inheritedOblivionDefault)
    {
        // DATA without 0x02, land at -100 under the water at 0: kept (near miss: the stored bit, or the TES4 gate on a
        // WNAM-inherited default, null). The forcing is Read in New Vegas X360, Skyrim and Oblivion; for the Fallout 3
        // and New Vegas PC builds it is Inferred (their CELL Load was not re-read), and this pins BMT's model of them.
        var world = inheritedOblivionDefault
            ? new WorldspaceRecord { FormId = WorldId, DefaultWaterHeight = 50, WaterFromParentWorldspace = true }
            : SeaLevelWorld(game);
        var catalog = WorldWaterCatalog.Create([world], game);
        var cell = Cell(0x500, 0, static (_, _) => -100f) with { Flags = 0 };

        Assert.False(cell.HasWater);
        Assert.Equal(0f, catalog.ResolveHeight(cell));
    }

    [Fact]
    public void TheWholeLandCountsACulledQuadrant()
    {
        // South-west hidden; its one vertex at -100 is the land's lowest, the drawn quadrants lie at +100. The engine's
        // GetMinMaxLandHeight reads all four quads: kept (near miss: the drawn quadrants' minimum, 100: dry).
        var catalog = WorldWaterCatalog.Create([SeaLevelWorld(BethesdaGame.FalloutNewVegas)],
            BethesdaGame.FalloutNewVegas);
        var cell = Cell(0x500, 0, static (x, y) => x == 2 && y == 2 ? -100f : 100f);
        cell.HiddenLandQuadrants = 0x1;

        Assert.Equal(0f, catalog.ResolveHeight(cell));
    }

    [Fact]
    public void SkyrimDefaultWaterWalksPnamBit0()
    {
        var tamriel = new WorldspaceRecord { FormId = 0x3C, DefaultLandHeight = -27_000, DefaultWaterHeight = -14_000 };
        var child = new WorldspaceRecord { FormId = 0x101, ParentWorldspaceFormId = 0x3C, ParentUseFlags = 0x7F };
        var grandchild = new WorldspaceRecord { FormId = 0x102, ParentWorldspaceFormId = 0x101, ParentUseFlags = 0x01 };
        var typeOnly = new WorldspaceRecord { FormId = 0x103, ParentWorldspaceFormId = 0x3C, ParentUseFlags = 0x08 };
        var stop = new WorldspaceRecord
        {
            FormId = 0x104, ParentWorldspaceFormId = 0x3C, ParentUseFlags = 0x08, DefaultWaterHeight = 500
        };
        var belowStop = new WorldspaceRecord { FormId = 0x105, ParentWorldspaceFormId = 0x104, ParentUseFlags = 0x01 };
        var lone = new WorldspaceRecord { FormId = 0x106 };
        var catalog = WorldWaterCatalog.Create([tamriel, child, grandchild, typeOnly, stop, belowStop, lone],
            BethesdaGame.Skyrim);

        float? Resolve(uint world) => catalog.ResolveHeight(Cell(0x500, 0, static (_, _) => -15_000f, world));

        // Near misses: the child's own default (0.0), one level only (0.0 for the grandchild), a PNAM bit 3 walk
        // (-14,000 for the bit 3 child), walking past a bit-0-clear world (-14,000 under 0x104), BMT before (null
        // without a DNAM).
        Assert.Equal(-14_000f, Resolve(child.FormId));
        Assert.Equal(-14_000f, Resolve(grandchild.FormId));
        Assert.Equal(0f, Resolve(typeOnly.FormId));
        Assert.Equal(500f, Resolve(belowStop.FormId));
        Assert.Equal(0f, Resolve(lone.FormId));
        Assert.Equal(-14_000f, catalog.Get(child.FormId).EngineDefaultHeight);
        Assert.Equal(-27_000f, catalog.Get(child.FormId).DefaultLandHeight);
        Assert.Null(catalog.Get(child.FormId).Height); // the report route is the child's own (no DNAM)

        // A cell holding no heights loads the chain's default land, -27,000, under the sea: kept (near miss: the
        // child's own -2048, dry).
        var heightless = Cell(0x501, 1, static (_, _) => 0f, child.FormId) with { Heightmap = null };
        Assert.Equal(-14_000f, catalog.ResolveHeight(heightless));
    }

    [Theory]
    [InlineData(0xCF000000u, -1000f, null)] // -2^31: held as -2147483648, dry (normalized to the default: -500)
    [InlineData(0xFF7FFFFFu, -1000f, null)] // -FLT_MAX: rounds to -2147483648, dry (normalized: -500)
    [InlineData(0x7F7FFFFFu, -1000f, -500f)] // FLT_MAX: the world default
    [InlineData(0x4F7FFFC9u, -1000f, -500f)] // 2^31 and above: the world default
    [InlineData(0x7FC00000u, -1000f, -500f)] // NaN: the bound's comparison fails, the world default
    [InlineData(0x4625FE66u, 10623.8f, 10624f)] // 10623.6 -> 10624 (no rounding: dry)
    [InlineData(0xC59DD59Au, -5050.3f, -5050f)] // -5050.7 -> -5050 (round to nearest: -5051, dry)
    [InlineData(0x3F000000u, 0.75f, 1f)] // 0.5 -> 1 (round half to even: 0, dry)
    public void SkyrimXclwIsReadAsTheEngineStoresIt(uint storedBits, float landMinimum, float? expected)
    {
        var world = new WorldspaceRecord { FormId = WorldId, DefaultWaterHeight = -500, DefaultLandHeight = -2048 };
        var catalog = WorldWaterCatalog.Create([world], BethesdaGame.Skyrim);
        var stored = BitConverter.UInt32BitsToSingle(storedBits);
        var cell = Cell(0x500, 0, (_, _) => landMinimum) with
        {
            StoredWaterHeight = stored,
            WaterHeight = WorldHeightNormalizer.PreserveSentinelOrNormalize(stored)
        };

        Assert.Equal(expected, catalog.ResolveHeight(cell));
    }

    [Fact]
    public void SkyrimStoredHeightRoundsAsTheLoadConversion()
    {
        Assert.Equal(10624f, EngineCellWater.SkyrimStoredHeight(10623.6f));
        Assert.Equal(-5050f, EngineCellWater.SkyrimStoredHeight(-5050.7f));
        Assert.Equal(1f, EngineCellWater.SkyrimStoredHeight(0.5f));
        Assert.Equal(0f, EngineCellWater.SkyrimStoredHeight(-0.5f));
        Assert.Equal(-2147483648f, EngineCellWater.SkyrimStoredHeight(float.MinValue));
        Assert.Equal(-2147483648f, EngineCellWater.SkyrimStoredHeight(-2147483648f));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, 0xC8F42400u, null)] // -500,000 over land at -1000: dry (normalized: 0, kept)
    [InlineData(BethesdaGame.FalloutNewVegas, 0xC8F42400u, null)]
    [InlineData(BethesdaGame.Fallout3, 0x7F7FFFFFu, 0f)] // exactly FLT_MAX: the own world's DNAM water
    [InlineData(BethesdaGame.FalloutNewVegas, 0x7F7FFFFFu, 0f)]
    [InlineData(BethesdaGame.Fallout3, 0x7FC00000u, null)] // NaN is kept: dry (normalized: 0, kept)
    [InlineData(BethesdaGame.FalloutNewVegas, 0x7FC00000u, null)]
    public void FalloutXclwIsUsedUnlessExactlyFltMax(BethesdaGame game, uint storedBits, float? expected)
    {
        var catalog = WorldWaterCatalog.Create([SeaLevelWorld(game)], game);
        var stored = BitConverter.UInt32BitsToSingle(storedBits);
        var cell = Cell(0x500, 0, static (_, _) => -1000f) with
        {
            StoredWaterHeight = stored,
            WaterHeight = WorldHeightNormalizer.PreserveSentinelOrNormalize(stored)
        };

        Assert.Equal(expected, catalog.ResolveHeight(cell));
    }

    [Fact]
    public void FalloutDecidesByTheOwnWorldsDnamWaterAndDrawsBmtsRouteHeight()
    {
        // ParadiseFalls' shape: PNAM bit 3 names Wasteland's 10,500, but GetWaterHeight reads the cell's own world,
        // which has no DNAM: 0.0. Land from 5,000 lies under 10,500 and above 0.0: dry (near miss: deciding on BMT's
        // route height, 10,500, kept). Under land at -10 the cell keeps water and draws the route's 10,500 (owner call
        // O-1, a stated approximation: 0 retail cells of the masters reach it).
        var wasteland = new WorldspaceRecord { FormId = 0x3C, DefaultWaterHeight = 10_500, DefaultLandHeight = -2048 };
        var falls = new WorldspaceRecord { FormId = 0x101, ParentWorldspaceFormId = 0x3C, ParentUseFlags = 0x3D };
        var catalog = WorldWaterCatalog.Create([wasteland, falls], BethesdaGame.Fallout3);

        Assert.Equal(10_500f, catalog.Get(falls.FormId).Height);
        Assert.Equal(0f, catalog.Get(falls.FormId).EngineDefaultHeight);
        Assert.Null(catalog.ResolveHeight(Cell(0x500, 0, static (_, _) => 5000f, falls.FormId)));
        Assert.Equal(10_500f, catalog.ResolveHeight(Cell(0x501, 1, static (_, _) => -10f, falls.FormId)));
    }

    [Fact]
    public void OblivionWaterIsXclwElseZeroInEveryWorld()
    {
        // A world with neither NAM2, DNAM nor WNAM: BMT drew none; the engine's GetWaterHeight is 0.0 (near miss:
        // null).
        var catalog = WorldWaterCatalog.Create([new WorldspaceRecord { FormId = WorldId }], BethesdaGame.Oblivion);
        var low = Cell(0x500, 0, static (_, _) => -10f);
        var raised = Cell(0x501, 1, static (_, _) => 3000f) with { StoredWaterHeight = 3500, WaterHeight = 3500 };

        Assert.Equal(0f, catalog.ResolveHeight(low));
        Assert.Equal(3500f, catalog.ResolveHeight(raised));
        Assert.Null(catalog.ResolveHeight(raised with { StoredWaterHeight = 2900, WaterHeight = 2900 }));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, null)] // DCStreet02's shape: DNAM land -2048 above its water at -5000: dry
    [InlineData(BethesdaGame.Oblivion, 0f)] // the Kvatch cells at (-345, -3): -2048 under 0.0: kept
    public void ACellWithoutHeightsDecidesByTheDefaultLandHeight(BethesdaGame game, float? expected)
    {
        // Near misses: BMT before (-5000 for Fallout 3: a floating sheet) and "no terrain is dry" (null for Oblivion).
        var world = game == BethesdaGame.Oblivion
            ? new WorldspaceRecord { FormId = WorldId }
            : new WorldspaceRecord { FormId = WorldId, DefaultLandHeight = -2048, DefaultWaterHeight = -5000 };
        var catalog = WorldWaterCatalog.Create([world], game);
        var cell = Cell(0x500, 0, static (_, _) => 0f) with { Heightmap = null };
        cell.HiddenLandQuadrants = game == BethesdaGame.Oblivion ? LandQuadrants.All : (byte)0;

        Assert.Equal(expected, catalog.ResolveHeight(cell));
    }

    [Fact]
    public void CalculateMinimumHeightIsCalculateHeightsLowest()
    {
        // Seeded deltas and offsets: the minimum of the very floats CalculateHeights accumulates (near misses: a
        // minimum over the deltas alone, or over the row starts, which these grids separate).
        var random = new Random(20261027);
        for (var sample = 0; sample < 50; sample++)
        {
            var deltas = new sbyte[Grid * Grid];
            for (var i = 0; i < deltas.Length; i++)
            {
                deltas[i] = (sbyte)random.Next(-128, 128);
            }

            var heightmap = new LandHeightmap { HeightOffset = random.Next(-2000, 2000) / 7f, HeightDeltas = deltas };
            var expected = heightmap.CalculateHeights().Cast<float>().Min();
            Assert.Equal(BitConverter.SingleToInt32Bits(expected),
                BitConverter.SingleToInt32Bits(heightmap.CalculateMinimumHeight()));
        }

        var exact = new float[Grid, Grid];
        exact[7, 9] = -42.5f;
        Assert.Equal(-42.5f, new LandHeightmap { HeightDeltas = [], ExactHeights = exact }.CalculateMinimumHeight());
        Assert.Equal(float.NegativeInfinity,
            new LandHeightmap { HeightOffset = float.PositiveInfinity, HeightDeltas = new sbyte[Grid * Grid] }
                .CalculateMinimumHeight());
        Assert.Equal(float.NegativeInfinity, new LandHeightmap { HeightDeltas = [] }.CalculateMinimumHeight());
    }

    [Fact]
    public void GrassGatesAgainstTheWaterAfterTheRecompute()
    {
        // The binding verifier's lean: the grass builders read GetWaterHeight after the recompute, so a dropped cell
        // gates against -FLT_MAX (float.MinValue), never "no water". Each row names the readings it separates.
        var below = Catalog(BethesdaGame.FalloutNewVegas, -100);
        var dropped = GrassCell(0x500, 0);
        Assert.Null(below.ResolveHeight(dropped));
        Assert.Equal(float.MinValue, below.ResolveGrassWaterHeight(dropped));
        // Type 1 (above, at most 20): after 0, before the recompute (-100: 100 above) 0, as no water 64.
        Assert.Equal(0, Placements(below, dropped, 1, 20));
        // Type 0 (above, at least -20): 64 under every reading (the control that every reading plants here).
        Assert.Equal(64, Placements(below, dropped, 0, 20));
        // Land at -88, 12 above the water at -100: after 0; before the recompute 64; as no water 64.
        var near = GrassCell(0x501, -11);
        Assert.Equal(0, Placements(below, near, 1, 20));

        // A kept cell gates against its water: type 3 (below, at most 100) plants at -88 under 0 (as -FLT_MAX: 0).
        var level = Catalog(BethesdaGame.FalloutNewVegas, 0);
        var kept = GrassCell(0x502, -11);
        Assert.Equal(0f, level.ResolveGrassWaterHeight(kept));
        Assert.Equal(64, Placements(level, kept, 3, 100));

        // An XCLW of -500,000 (New Vegas reads it raw): dropped, and the finite guard compares -FLT_MAX (BMT's former
        // range guard planted every grass: 64).
        var deep = dropped with
        {
            FormId = 0x503, StoredWaterHeight = -500_000, WaterHeight = WorldHeightNormalizer.NoWaterSentinel
        };
        Assert.Equal(float.MinValue, below.ResolveGrassWaterHeight(deep));
        Assert.Equal(0, Placements(below, deep, 1, 20));

        // Skyrim's stored -2^31 (held as -2147483648): dropped, the same gate (the former range guard and the
        // normalized reading, the world default -10 under the land at 0 before the recompute, plant 64).
        var skyrim = Catalog(BethesdaGame.Skyrim, -10);
        var minusTwo31 = GrassCell(0x504, 0) with
        {
            StoredWaterHeight = -2147483648f, WaterHeight = WorldHeightNormalizer.NoWaterSentinel
        };
        Assert.Equal(float.MinValue, skyrim.ResolveGrassWaterHeight(minusTwo31));
        Assert.Equal(0, Placements(skyrim, minusTwo31, 1, 20));
    }

    [Fact]
    public void FalloutGrassGatesAgainstTheOwnDnamWaterWhenTheRouteFails()
    {
        // PNAM bit 3 names a parent that is not loaded, so BMT's drawn route height is null, but GetWaterHeight reads
        // the cell's own world, DNAM 999: land at 0 lies under it, the cell keeps its water, and grass gates against
        // 999 (near miss: the drawn route height, null, which plants every grass). Type 3 (below, at most 100): 999
        // below plants none; under null, 64.
        var child = new WorldspaceRecord
        {
            FormId = WorldId, ParentWorldspaceFormId = 0x101, ParentUseFlags = 8, DefaultWaterHeight = 999,
            DefaultLandHeight = -2048
        };
        var catalog = WorldWaterCatalog.Create([child], BethesdaGame.FalloutNewVegas);
        var cell = GrassCell(0x500, 0);

        Assert.Null(catalog.Get(child.FormId).Height);
        Assert.Null(catalog.ResolveHeight(cell));
        Assert.Equal(999f, catalog.ResolveGrassWaterHeight(cell));
        Assert.Equal(0, Placements(catalog, cell, 3, 100));
        // Control: the same cell with land at 950 (offset 118.75 x 8), 49 under the water, plants under 999 too.
        Assert.Equal(64, Placements(catalog, GrassCell(0x501, 118.75f), 3, 100));
    }

    [Theory]
    [InlineData(true, 50f)]
    [InlineData(false, null)]
    public void OblivionGrassKeepsBmtsOwnWaterRoute(bool hasWater, float? expected)
    {
        // Oblivion's CreateGrass gates against 0x004CACE0, which the investigator reads as XCLW under CELL DATA bit 1,
        // else -FLT_MAX (not verified: OB-GRASS X2, Open O-2), so its gate keeps BMT's route (SA-7): the WNAM-inherited
        // 50 for a cell flagging has-water, none without (near miss: the rule's value, dry at 0.0 over land at 0).
        var world = new WorldspaceRecord
            { FormId = WorldId, DefaultWaterHeight = 50, WaterFromParentWorldspace = true };
        var catalog = WorldWaterCatalog.Create([world], BethesdaGame.Oblivion);
        var cell = GrassCell(0x500, 0) with { Flags = hasWater ? 2u : 0u };

        Assert.Null(catalog.ResolveHeight(cell));
        Assert.Equal(expected, catalog.ResolveGrassWaterHeight(cell));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void KeepsWaterAgreesWithTheCatalog(BethesdaGame game)
    {
        // The land cull decides a cell's water without a catalog (EngineCellWater.WorldDefaults + KeepsWater); over
        // every case below it must agree with the catalog's has-water rule. Near misses: KeepsWater reading the raw
        // XCLW (the 10623.6 cell over land 10,623.8: Skyrim holds 10,624, kept; raw, dry), or the child's own DNAM
        // water in Skyrim (-20,000: its -15,000 cell dry where the chain's -14,000 keeps it). In Fallout 3 and New
        // Vegas a kept cell draws BMT's route height, so every world here states its DNAM water (a world without one
        // draws none in those games while the rule keeps it: not a disagreement of the decision, and left out).
        var tamriel = new WorldspaceRecord { FormId = 0x3C, DefaultWaterHeight = -14_000, DefaultLandHeight = -27_000 };
        var child = new WorldspaceRecord
        {
            FormId = 0x101, ParentWorldspaceFormId = 0x3C, ParentUseFlags = 0x01, DefaultWaterHeight = -20_000
        };
        var folded = new WorldspaceRecord
        {
            FormId = 0x102, DefaultWaterHeight = WorldHeightNormalizer.NoWaterSentinel, DefaultLandHeight = -2048
        };
        var lone = new WorldspaceRecord { FormId = 0x103, DefaultWaterHeight = 0 };
        List<WorldspaceRecord> worlds = [tamriel, child, folded, lone];
        var catalog = WorldWaterCatalog.Create(worlds, game);
        var byFormId = worlds.ToDictionary(static world => world.FormId);

        var cells = new List<CellRecord>();
        var formId = 0x500u;
        foreach (var world in worlds)
        {
            var id = world.FormId;
            cells.Add(Cell(formId++, 0, static (_, _) => -15_000f, id));
            cells.Add(Cell(formId++, 1, static (x, y) => x == 4 && y == 4 ? -14_000f : -13_000f, id));
            cells.Add(Cell(formId++, 2, static (_, _) => -13_000f, id));
            cells.Add(Cell(formId++, 3, static (_, _) => 1f, id));
            cells.Add(Cell(formId++, 4, static (_, _) => -1f, id));
            cells.Add(Cell(formId++, 5, static (x, _) => x == 0 ? float.NaN : 50_000f, id));
            cells.Add(Cell(formId++, 6, static (_, _) => 0f, id) with { Heightmap = null });
            foreach (var stored in new[] { 10623.6f, float.MaxValue, float.NaN, float.MinValue })
            {
                cells.Add(Cell(formId++, 7, static (_, _) => 10623.8f, id) with
                {
                    StoredWaterHeight = stored,
                    WaterHeight = WorldHeightNormalizer.PreserveSentinelOrNormalize(stored)
                });
                cells.Add(Cell(formId++, 8, static (_, _) => 10_620f, id) with
                {
                    StoredWaterHeight = stored,
                    WaterHeight = WorldHeightNormalizer.PreserveSentinelOrNormalize(stored)
                });
            }
        }

        var kept = 0;
        foreach (var cell in cells)
        {
            var world = byFormId[cell.WorldspaceFormId!.Value];
            var (water, land) = EngineCellWater.WorldDefaults(world, byFormId, game);
            var keeps = EngineCellWater.KeepsWater(cell, water, land, game);
            var catalogKeeps = catalog.ResolveHeight(cell) is not null;
            Assert.True(keeps == catalogKeeps,
                $"cell 0x{cell.FormId:X} of world 0x{world.FormId:X}: KeepsWater {keeps}, catalog {catalogKeeps}");
            kept += keeps ? 1 : 0;
        }

        // Both outcomes occur, so the agreement is not one-sided.
        Assert.InRange(kept, 1, cells.Count - 1);
        var childCell = Assert.Single(cells, cell => cell.WorldspaceFormId == child.FormId && cell.GridX == 0);
        var (childWater, childLand) = EngineCellWater.WorldDefaults(child, byFormId, game);
        Assert.Equal(game == BethesdaGame.Skyrim ? -14_000f : -20_000f, childWater);
        Assert.Equal(game == BethesdaGame.Skyrim ? -27_000f : EngineCellWater.DefaultLandHeightWithoutDnam, childLand);
        Assert.Equal(game == BethesdaGame.Skyrim, EngineCellWater.KeepsWater(childCell, childWater, childLand, game));
        var riftenShaped = Assert.Single(cells, cell => cell.WorldspaceFormId == tamriel.FormId && cell.GridX == 7 &&
                                                         cell.StoredWaterHeight is 10623.6f);
        Assert.Equal(game == BethesdaGame.Skyrim,
            EngineCellWater.KeepsWater(riftenShaped, tamriel.DefaultWaterHeight!.Value, -27_000f, game));
    }

    private static WorldspaceRecord SeaLevelWorld(BethesdaGame game)
    {
        return game == BethesdaGame.Oblivion
            ? new WorldspaceRecord { FormId = WorldId }
            : new WorldspaceRecord { FormId = WorldId, DefaultWaterHeight = 0, DefaultLandHeight = -2048 };
    }

    private static WorldWaterCatalog Catalog(BethesdaGame game, float defaultWater)
    {
        return WorldWaterCatalog.Create(
            [new WorldspaceRecord { FormId = WorldId, DefaultWaterHeight = defaultWater, DefaultLandHeight = -2048 }],
            game);
    }

    private static CellRecord Cell(uint formId, int gridX, Func<int, int, float> height, uint world = WorldId)
    {
        var heights = new float[Grid, Grid];
        for (var y = 0; y < Grid; y++)
        {
            for (var x = 0; x < Grid; x++)
            {
                heights[y, x] = height(x, y);
            }
        }

        return new CellRecord
        {
            FormId = formId,
            WorldspaceFormId = world,
            GridX = gridX,
            GridY = 0,
            CellWorldSize = 4096,
            Flags = 0x02,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[Grid * Grid], ExactHeights = heights }
        };
    }

    private static CellRecord GrassCell(uint formId, float heightOffset) => new()
    {
        FormId = formId,
        WorldspaceFormId = WorldId,
        GridX = 0,
        GridY = 0,
        CellWorldSize = 4096,
        Flags = 0x02,
        Heightmap = new LandHeightmap { HeightOffset = heightOffset, HeightDeltas = new sbyte[Grid * Grid] },
        LandVisualData = new LandVisualData
        {
            TextureLayers = Enumerable.Range(0, 4).Select(q => new LandTextureLayer
                { Kind = LandTextureLayerKind.Base, TextureFormId = 0x700, Quadrant = (byte)q }).ToList()
        }
    };

    private static int Placements(WorldWaterCatalog catalog, CellRecord cell, uint waterType, ushort amount)
    {
        var cache = new WorldRenderCache
        {
            Game = BethesdaGame.FalloutNewVegas,
            WaterCatalog = catalog,
            LandTextureIndex = new Dictionary<uint, LandscapeTextureRecord>
                { [0x700] = new() { FormId = 0x700, GrassFormIds = [0x701] } },
            GrassIndex = new Dictionary<uint, GrassRecord>
            {
                [0x701] = new()
                {
                    FormId = 0x701, ModelPath = "grass.nif", ModelBound = 32,
                    Data = new GrassData
                    {
                        Density = 100, MaxSlope = 90, PositionRange = 512,
                        UnitsFromWaterAmount = amount, UnitsFromWaterType = waterType
                    }
                }
            }
        };
        return cache.GetPlacementList(cell).Length;
    }

    private static WorldViewData CreateData(BethesdaGame game, List<WorldspaceRecord> worlds, List<CellRecord> cells)
    {
        return new WorldViewData
        {
            Game = game,
            Worldspaces = worlds,
            InteriorCells = [],
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = FormIdResolver.Empty,
            MapMarkers = [],
            MarkersByWorldspace = [],
            AllCells = cells,
            CellByFormId = cells.ToDictionary(c => c.FormId),
            PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = []
        };
    }
}

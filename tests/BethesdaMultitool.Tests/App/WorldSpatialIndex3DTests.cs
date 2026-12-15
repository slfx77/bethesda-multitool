using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class WorldSpatialIndex3DTests
{
    [Fact]
    public void BuildFor3D_PreservesCellAndWaterQueriesWithoutBuildingMapOverlayBuckets()
    {
        var placedRef = new PlacedReference { FormId = 0x201, X = 256f, Y = 256f };
        var actor = new PlacedReference { FormId = 0x202, X = 512f, Y = 512f, RecordType = "ACHR" };
        var marker = new PlacedReference { FormId = 0x203, X = 600f, Y = 600f, IsMapMarker = true };
        var origin = new CellRecord
        {
            FormId = 0x101,
            GridX = 0,
            GridY = 0,
            WaterHeight = 100f,
            PlacedObjects = [placedRef, actor]
        };
        var far = new CellRecord
        {
            FormId = 0x102,
            GridX = 10,
            GridY = 10,
            PlacedObjects = [new PlacedReference { FormId = 0x204, X = 41_000f, Y = 41_000f }]
        };
        var cells = new List<CellRecord> { origin, far };
        var data = CreateData(cells);

        var mapIndex = WorldSpatialIndex.Build(data, cells, [marker], null, null);
        var index3D = WorldSpatialIndex.BuildFor3D(data, cells, null);

        Assert.True(mapIndex.IncludesMapOverlays);
        Assert.False(index3D.IncludesMapOverlays);
        Assert.Equal(mapIndex.CellCount, index3D.CellCount);

        var mapCells = new List<WorldSpatialCell>();
        var cells3D = new List<WorldSpatialCell>();
        mapIndex.QueryCellsInRadius(2048f, -2048f, 256f, mapCells);
        index3D.QueryCellsInRadius(2048f, -2048f, 256f, cells3D);
        Assert.Equal(mapCells.Select(c => c.Cell.FormId), cells3D.Select(c => c.Cell.FormId));

        var mapWater = new List<WorldWaterCell>();
        var water3D = new List<WorldWaterCell>();
        mapIndex.QueryWaterCellsInRadius(2048f, -2048f, 256f, mapWater);
        index3D.QueryWaterCellsInRadius(2048f, -2048f, 256f, water3D);
        Assert.Equal(mapWater, water3D);
        Assert.Single(water3D);

        // Performance invariant: the specialized 3D index must not retain a second global copy of
        // placed references (or the actor subset). ReferenceRenderer12 starts from the cells above
        // and asks WorldRenderCache for its tighter, lazy per-cell candidate index instead.
        var refs = new List<PlacedReference>();
        index3D.QueryRefsInViewport(Vector2.Zero, new Vector2(4096f, -4096f), refs);
        Assert.Empty(refs);
        index3D.QueryActorsInViewport(Vector2.Zero, new Vector2(4096f, -4096f), refs);
        Assert.Empty(refs);
        index3D.QueryMarkersNear(new Vector2(600f, -600f), 64f, refs);
        Assert.Empty(refs);

        mapIndex.QueryRefsInViewport(Vector2.Zero, new Vector2(4096f, -4096f), refs);
        Assert.Equal(2, refs.Count);
        mapIndex.QueryActorsInViewport(Vector2.Zero, new Vector2(4096f, -4096f), refs);
        Assert.Single(refs);
        Assert.Same(actor, refs[0]);
        mapIndex.QueryMarkersNear(new Vector2(600f, -600f), 64f, refs);
        Assert.Single(refs);
        Assert.Same(marker, refs[0]);
    }

    [Fact]
    public void BuildInterior_UsesTheSameCellOnly3DContract()
    {
        var placedRef = new PlacedReference { FormId = 0x301, X = 5000f, Y = 9000f };
        var actor = new PlacedReference
        {
            FormId = 0x302,
            X = 7000f,
            Y = 11_000f,
            RecordType = "ACHR"
        };
        var interior = new CellRecord
        {
            FormId = 0x103,
            Flags = 0x03,
            WaterHeight = 50f,
            PlacedObjects = [placedRef, actor]
        };
        var data = CreateData([interior]);

        var index = WorldSpatialIndex.BuildInterior(data, interior);

        Assert.False(index.IncludesMapOverlays);
        var key = WorldSpatialIndex.SyntheticInteriorKey(interior);
        var centerX = (key.gx + 0.5f) * index.CellSize;
        var centerCanvasY = -(key.gy + 0.5f) * index.CellSize;
        var cells = new List<WorldSpatialCell>();
        index.QueryCellsInRadius(centerX, centerCanvasY, 256f, cells);
        Assert.Single(cells);
        Assert.Same(interior, cells[0].Cell);
        Assert.Single(index.WaterCells);

        var refs = new List<PlacedReference>();
        index.QueryRefsInViewport(
            new Vector2(0f, -16_000f),
            new Vector2(16_000f, 0f),
            refs);
        Assert.Empty(refs);
        index.QueryActorsInViewport(
            new Vector2(0f, -16_000f),
            new Vector2(16_000f, 0f),
            refs);
        Assert.Empty(refs);
    }

    [Theory]
    [InlineData(0x03u, 14_095.9f, true)]
    [InlineData(0x21u, 14_095.9f, false)]
    [InlineData(0x03u, float.MaxValue, false)]
    public void ADumpsInterior_HasWaterByItsOwnFlagAndLevel(uint flags, float level, bool expected)
    {
        // As a plugin's interior does. Near miss: a ceiling of 10,000 units, which left SecuritronVault dry.
        var interior = new CellRecord { FormId = 0x103, Flags = flags, WaterHeight = level };
        var data = CreateData([interior]);
        data.IsMemoryDump = true;

        var index = WorldSpatialIndex.BuildInterior(data, interior);

        float[] levels = expected ? [level] : [];
        Assert.Equal(levels, index.WaterCells.Select(static water => water.Height));
    }

    [Theory]
    [InlineData(-2_500f, -2_300f, 11_720f, 11_850f, true)]
    [InlineData(-2_500f, -2_300f, 11_400f, 11_850f, true)]
    [InlineData(1_000f, 0f, 1_000f, float.MaxValue, false)]
    [InlineData(1_000f, 0f, 1_000f, 1_050f, true)]
    public void ADumpsExterior_HasWaterByItsOwnLevelAndLand(float worldLand, float worldWater, float land, float level,
        bool expected)
    {
        // Jacobstown's lake (0x000DAF09 and 0x000DAF0A of the WastelandNV world, 11,850 in the dumps and in the Xbox
        // 360 masters of July and August 2010; the 2022 master stores no level there) and an ordinary cell of the
        // Strip. Near misses: a level must lie within 256 units of the land's top (the second row), and a world whose
        // own water lies under its land takes no level of a cell (the fourth).
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y, x] = land;
            }
        }

        var cell = new CellRecord
        {
            FormId = 0x101,
            GridX = 0,
            GridY = 0,
            Flags = expected ? 0x12u : 0x10u,
            WaterHeight = level,
            WorldspaceFormId = 0x3C,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[33 * 33], ExactHeights = heights }
        };
        var world = new WorldspaceRecord
        {
            FormId = 0x3C,
            DefaultLandHeight = worldLand,
            DefaultWaterHeight = worldWater,
            Cells = [cell]
        };
        var data = CreateData([cell], BethesdaMultitool.Core.Games.BethesdaGame.FalloutNewVegas, [world]);
        data.IsMemoryDump = true;

        var index = WorldSpatialIndex.BuildFor3D(data, [cell], worldWater);

        float[] levels = expected ? [level] : [];
        Assert.Equal(levels, index.WaterCells.Select(static water => water.Height));
    }

    [Fact]
    public void AMorrowindExteriorCellReportsTheSeaButAddsNoWaterQuad()
    {
        // Morrowind's sea lies under the whole world and is drawn once, as the game's tile lattice (0x51ba20,
        // MorrowindExteriorSea); each exterior cell still reports the sea's -1 for the analysis layers and reports.
        // Near miss: a quad per CELL at -1, which stops the sea at the last CELL.
        var world = WorldspaceRecord.Tes3SyntheticExteriorFormId;
        var cell = new CellRecord { FormId = 0x101, GridX = 0, GridY = 0, Flags = 0, WorldspaceFormId = world };
        var cells = new List<CellRecord> { cell };
        var data = CreateData(cells, BethesdaMultitool.Core.Games.BethesdaGame.Morrowind,
            BethesdaMultitool.Core.Formats.Tes3.Tes3RecordParser.BuildWorldspaces(cells, world));

        var index = WorldSpatialIndex.BuildFor3D(data, cells, null);

        Assert.Equal(-1f, data.WaterCatalog.ResolveHeight(cell));
        Assert.Empty(index.WaterCells);
    }

    private static WorldViewData CreateData(List<CellRecord> cells,
        BethesdaMultitool.Core.Games.BethesdaGame game = BethesdaMultitool.Core.Games.BethesdaGame.Unknown,
        List<WorldspaceRecord>? worldspaces = null)
    {
        return new WorldViewData
        {
            Game = game,
            Worldspaces = worldspaces ?? [],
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
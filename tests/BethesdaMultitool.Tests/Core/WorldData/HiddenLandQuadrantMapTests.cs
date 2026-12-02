using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;
using BethesdaMultitool.Tests.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map draws no terrain where the engine culls a LAND quadrant (<c>CellRecord.HiddenLandQuadrants</c>,
///     TestOutput/pnam-parent-terrain-20261022), though the cell keeps the heights the engine loads: the heightmap
///     aggregate leaves those pixels without height, and the map's framing skips a cell whose four quadrants are
///     hidden. The cull never touches the water (TestOutput/water-hidden-land-20261027): a cell keeps one water surface
///     or none, decided over its whole LAND, so a kept cell's water covers its hidden quadrants and a dropped cell's
///     stay dry.
/// </summary>
public sealed class HiddenLandQuadrantMapTests
{
    private const int Grid = 33;

    [Fact]
    public void ComputeHeightmapData_LeavesAFullyHiddenCellOutOfTheTerrainExtent()
    {
        // Near miss: drawing the hidden cell's heights widens the image to two cells.
        var shown = TerrainCell(0, 0, static (_, _) => 100f);
        var hidden = TerrainCell(1, 0, static (_, _) => 200f);
        hidden.HiddenLandQuadrants = LandQuadrants.All;

        var data = Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([shown, hidden]));

        Assert.Equal(Grid, data.Width);
        Assert.Equal(0, data.MinCellX);
    }

    [Fact]
    public void ComputeHeightmapData_DrawsAKeptCellsWaterOverItsHiddenQuadrant()
    {
        // South-west hidden: its heights (-5000, under the water at 0) are neither drawn nor normalized against, but
        // they keep the cell's water, which covers the hidden quadrant. The visible heights run 100 to 200 west to east
        // (near miss: normalizing over every vertex turns the west edge near white).
        var cell = TerrainCell(0, 0, static (x, y) => x < 16 && y < 16 ? -5000f : 100f + x * 100f / 32f);
        cell.HiddenLandQuadrants = 0x1;

        var (grayscale, waterMask, width, _, _, _) =
            Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([cell], 0f));
        Assert.Equal(0, grayscale[0]); // north-west corner, height 100: the lowest drawn height
        Assert.Equal(255, grayscale[32]); // north-east corner, height 200
        Assert.Equal(0, grayscale[32 * width]); // south-west corner, hidden: no height
        Assert.Equal(180, waterMask[25 * width + 5]); // inside the hidden south-west quadrant: the cell's water
        Assert.Equal(0, waterMask[5 * width + 25]); // the drawn north-east quadrant, above the water
        Assert.Equal(60, waterMask[25 * width + 16]); // the shared column after the blur: (3 x 180) / 9

        // Control: the same cell with its hidden quadrant at +50 drops its water, and no pixel is wet (near miss:
        // filling every hidden quadrant whatever the land).
        var dry = TerrainCell(0, 0, static (x, y) => x < 16 && y < 16 ? 50f : 100f + x * 100f / 32f);
        dry.HiddenLandQuadrants = 0x1;
        var dryMask = Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([dry], 0f)).WaterMask;
        Assert.DoesNotContain(dryMask, static coverage => coverage != 0);
    }

    [Fact]
    public void ComputeHeightmapData_ClearsTheBlurredWaterOverADroppedCellsHiddenQuadrant()
    {
        // A (0, 0) lies wholly under the water at 0; B (1, 0) lies above it with its west half (south-west and
        // north-west) hidden, so B drops its water. The 3x3 blur spreads A's edge column one pixel into B's hidden
        // column 33, (3 x 180) / 9 = 60, which ClearHiddenWater takes back (near miss: no clear, 60); A's own edge
        // column keeps (6 x 180) / 9 = 120.
        var a = TerrainCell(0, 0, static (_, _) => -100f);
        var b = TerrainCell(1, 0, static (_, _) => 100f);
        b.HiddenLandQuadrants = 0x5;

        var (_, waterMask, width, _, _, _) = Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([a, b], 0f));

        Assert.Equal(2 * Grid, width);
        Assert.Equal(0, waterMask[16 * width + 33]);
        Assert.Equal(120, waterMask[16 * width + 32]);
    }

    [Fact]
    public void Water_CoversTheHiddenQuadrantsOfAKeptCell()
    {
        // Every vertex lies below the water at 0; the north-east quadrant is hidden: the cell's water covers it.
        var cell = TerrainCell(0, 0, static (_, _) => -100f);
        cell.HiddenLandQuadrants = 0x8;
        var terrain = DecodedTerrainCell.Decode(cell);

        // The analysis tint's mask (the Heightmap layer and the CLI preview).
        var lowRes = Assert.IsType<byte[]>(terrain.GetLowResWaterMask(0f));
        Assert.Equal(180, lowRes[32]); // top-right: north-east
        Assert.NotEqual(0, lowRes[32 * Grid]); // bottom-left: south-west

        // The game-look water (MapWaterLook): no ground is drawn under the hidden quadrant, so it is open water (the far
        // plane); the shown quadrants have the water at depth 100 over their ground.
        var (cache, appearance) = MapWaterLookTests.FalloutWorld();
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, MapWaterLook.UnlitSky);
        var kept = MapWaterLookTests.TerrainCell(0, 0, static (_, _) => -100f);
        kept.HiddenLandQuadrants = 0x8;
        var tile = Assert.IsType<byte[]>(look.BuildCellTile(kept, cache, null, 132));
        MapWaterLookTests.AssertPixel(
            ZenithWater.FalloutClassic(float.PositiveInfinity, appearance, MapWaterLook.UnlitSky), tile, 131 * 4);
        MapWaterLookTests.AssertPixel(
            ZenithWater.FalloutClassic(100f, appearance, MapWaterLook.UnlitSky), tile, 131 * 132 * 4);

        // Controls: wholly above the water the cell drops its water: no analysis mask, no tile.
        var above = TerrainCell(0, 0, static (_, _) => 100f);
        above.HiddenLandQuadrants = 0x8;
        Assert.Null(DecodedTerrainCell.Decode(above).GetLowResWaterMask(0f));
        var aboveKept = MapWaterLookTests.TerrainCell(0, 0, static (_, _) => 100f);
        aboveKept.HiddenLandQuadrants = 0x8;
        Assert.Null(look.BuildCellTile(aboveKept, cache, null, 132));

        // At +4 the cell drops its water too, so its hidden quadrant stays dry and no tile is drawn (near miss: the old
        // 8-unit band built a mask there with a rim of water over land above the waterline).
        var shore = MapWaterLookTests.TerrainCell(0, 0, static (_, _) => 4f);
        shore.HiddenLandQuadrants = 0x8;
        Assert.Null(look.BuildCellTile(shore, cache, null, 132));
    }

    [Fact]
    public void ComputeHeightmapData_AdmitsAHiddenCellWhoseWaterIsKept()
    {
        // (2, 0) is hidden whole but lies under the water at 0: the engine keeps its water, so with the water drawn the
        // image spans three cells and (2, 0) shows full coverage over a grayscale of 0 (near miss: width 33, the hidden
        // cell left out).
        var shown = TerrainCell(0, 0, static (_, _) => 100f);
        var hidden = TerrainCell(2, 0, static (_, _) => -100f);
        hidden.HiddenLandQuadrants = LandQuadrants.All;

        var (grayscale, waterMask, width, _, minCellX, _) =
            Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([shown, hidden], 0f, includeHiddenLandWater: true));

        Assert.Equal((3 * Grid, 0), (width, minCellX));
        Assert.Equal(180, waterMask[16 * width + 2 * Grid + 16]);
        Assert.Equal(0, grayscale[16 * width + 2 * Grid + 16]);
        Assert.Equal(0, waterMask[16 * width + 33 + 16]); // the absent middle cell, away from the blur

        // A hidden cell holding no heights is admitted on its resolved water alone, with a full mask.
        var heightless = new CellRecord
            { FormId = 0x200, GridX = 0, GridY = 0, HiddenLandQuadrants = LandQuadrants.All };
        var only = Assert.NotNull(
            HeightmapRenderer.ComputeHeightmapData([heightless], 0f, includeHiddenLandWater: true));
        Assert.Equal(Grid, only.Width);
        Assert.All(only.WaterMask, static coverage => Assert.Equal(180, coverage));

        // Water-free (every terrain layer with the water off): the kept hidden cell leaves the extent, which is the
        // shown cell's alone, so no layer paints its no-terrain fill over land the engine does not draw (near miss:
        // admitting it whatever the water, width 99), and a square of nothing but such cells has no image.
        var dryExtent = Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([shown, hidden], 0f));
        Assert.Equal((Grid, 0), (dryExtent.Width, dryExtent.MinCellX));
        Assert.Null(HeightmapRenderer.ComputeHeightmapData([heightless], 0f));
    }

    [Fact]
    public void GetHiddenLandWaterCells_LeaveOutDryPartlyHiddenAndPersistentCells()
    {
        // Water at 0. Only the cell hidden whole whose land dips below it is water over hidden land (near misses: a
        // partly hidden cell, which is drawn terrain; a dry one; the persistent container; an interior).
        var kept = TerrainCell(0, 0, static (_, _) => -100f);
        kept.HiddenLandQuadrants = LandQuadrants.All;
        var dry = TerrainCell(1, 0, static (_, _) => 100f);
        dry.HiddenLandQuadrants = LandQuadrants.All;
        var partly = TerrainCell(2, 0, static (_, _) => -100f);
        partly.HiddenLandQuadrants = 0x1;
        var persistent = TerrainCell(3, 0, static (_, _) => -100f) with { IsPersistentCell = true };
        persistent.HiddenLandQuadrants = LandQuadrants.All;
        var interior = TerrainCell(4, 0, static (_, _) => -100f) with { Flags = 0x01 };
        interior.HiddenLandQuadrants = LandQuadrants.All;

        var cells = HeightmapRenderer.GetHiddenLandWaterCells([kept, dry, partly, persistent, interior], 0f);

        var single = Assert.Single(cells);
        Assert.Same(kept, single.Cell);
        Assert.Equal(0f, single.WaterHeight);
    }

    [Fact]
    public void Framing_SkipsACellWhoseQuadrantsAreAllHidden()
    {
        // The hidden cell holds heights but draws none, so the occupied bounds stop at the shown cell (near miss:
        // HasTerrainData reading the heights alone frames six cells).
        var shown = TerrainCell(0, 0, static (_, _) => 100f);
        var hidden = TerrainCell(5, 0, static (_, _) => 100f);
        hidden.HiddenLandQuadrants = LandQuadrants.All;

        Assert.True(WorldMapViewportMath.HasTerrainData(shown));
        Assert.False(WorldMapViewportMath.HasTerrainData(hidden));
        var bounds = WorldMapViewportMath.TryGetOccupiedCellBounds([shown, hidden]);
        Assert.Equal(new WorldMapViewportMath.CanvasBounds(0f, -4096f, 4096f, 0f), bounds);
    }

    private static CellRecord TerrainCell(int gridX, int gridY, Func<int, int, float> height)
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
            FormId = (uint)(0x100 + gridX),
            GridX = gridX,
            GridY = gridY,
            Heightmap = new LandHeightmap { HeightDeltas = new sbyte[Grid * Grid], ExactHeights = heights }
        };
    }
}

using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map draws no terrain where the engine culls a LAND quadrant (<c>CellRecord.HiddenLandQuadrants</c>,
///     TestOutput/pnam-parent-terrain-20261022), though the cell keeps the heights the engine loads: the heightmap
///     aggregate leaves those pixels blank and dry, the water masks are dry there, and the map's framing skips a cell
///     whose four quadrants are hidden.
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
    public void ComputeHeightmapData_LeavesHiddenQuadrantPixelsBlankAndDry()
    {
        // South-west hidden: its heights (-5000, under the water at 0) are neither drawn, nor normalized against, nor
        // wet. The visible heights run 100 to 200 west to east (near miss: normalizing over every vertex turns the
        // west edge near white).
        var cell = TerrainCell(0, 0, static (x, y) => x < 16 && y < 16 ? -5000f : 100f + x * 100f / 32f);
        cell.HiddenLandQuadrants = 0x1;

        var (grayscale, waterMask, width, _, _, _) =
            Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([cell], 0f));
        Assert.Equal(0, grayscale[0]); // north-west corner, height 100: the lowest drawn height
        Assert.Equal(255, grayscale[32]); // north-east corner, height 200
        Assert.Equal(0, grayscale[32 * width]); // south-west corner, hidden
        Assert.DoesNotContain(waterMask, static coverage => coverage != 0);
    }

    [Fact]
    public void ComputeHeightmapData_ClearsTheBlurredWaterOverAHiddenQuadrant()
    {
        // South-west hidden; the east half (x 16 and up) lies under the water at 0, the west half above it. The 3x3
        // blur spreads the shared column's water one pixel west, (3 x 180) / 9 = 60: into the visible north-west
        // quadrant at (15, 10), which keeps it, and into the hidden south-west one at (15, 20), which draws no
        // terrain for water to lie on (near miss: no ClearHiddenWater, which leaves 60 there).
        var cell = TerrainCell(0, 0, static (x, _) => x >= 16 ? -100f : 100f);
        cell.HiddenLandQuadrants = 0x1;

        var (_, waterMask, width, _, _, _) = Assert.NotNull(HeightmapRenderer.ComputeHeightmapData([cell], 0f));

        Assert.Equal(60, waterMask[10 * width + 15]);
        Assert.Equal(0, waterMask[20 * width + 15]);
        Assert.Equal(180, waterMask[20 * width + 20]);
    }

    [Fact]
    public void WaterMasks_AreDryOverHiddenQuadrants()
    {
        // Every vertex lies below the water at 0; the north-east quadrant is hidden.
        var cell = TerrainCell(0, 0, static (_, _) => -100f);
        cell.HiddenLandQuadrants = 0x8;
        var terrain = DecodedTerrainCell.Decode(cell);

        var lowRes = Assert.IsType<byte[]>(terrain.GetLowResWaterMask(0f));
        Assert.Equal(0, lowRes[32]); // top-right: north-east
        Assert.NotEqual(0, lowRes[32 * Grid]); // bottom-left: south-west

        var hiRes = Assert.IsType<byte[]>(terrain.GetHiResWaterMask(0f, 132));
        Assert.Equal(0, hiRes[131]);
        Assert.NotEqual(0, hiRes[131 * 132]);

        var withNeighbors = Assert.IsType<byte[]>(
            DecodedTerrainCell.BuildLowResWaterMaskWithNeighbors(terrain, null, null, null, null, 0f));
        Assert.Equal(0, withNeighbors[32]);
        Assert.NotEqual(0, withNeighbors[32 * Grid]);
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

using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the analysis water tint's mask (<see cref="DecodedTerrainCell.GetLowResWaterMask" />: the Heightmap layer and
///     the CLI world preview), which stays an analysis tint and not the game's water, and its dry-cell early-out: the
///     mask may only be skipped where it would have been all-zero. The game-look water (MapWaterLook) has no 180 mask,
///     no blur and no band; its tiles are pinned in MapWaterLookTests, its dry early-out at every tier from 33 to 1056
///     px included.
/// </summary>
public sealed class DecodedTerrainCellWaterMaskTests
{
    [Fact]
    public void LowResMask_CellEntirelyAboveWaterline_ReturnsNull()
    {
        var cell = FlatCell(200f);

        Assert.Null(DecodedTerrainCell.Decode(cell).GetLowResWaterMask(100f));
    }

    /// <summary>The analysis tint's fixed 180 below the water (an analysis value, not a game's opacity).</summary>
    [Fact]
    public void LowResMask_SubmergedCell_StillBuilds()
    {
        var cell = FlatCell(80f);

        var mask = DecodedTerrainCell.Decode(cell).GetLowResWaterMask(100f);

        Assert.NotNull(mask);
        Assert.All(mask, v => Assert.Equal((byte)180, v));
    }

    [Fact]
    public void MinHeight_IsNegativeInfinity_WhenTheCellHasNoTerrain()
    {
        var decoded = DecodedTerrainCell.Decode(new CellRecord { FormId = 0x300 });

        Assert.False(decoded.HasTerrain);
        Assert.Equal(float.NegativeInfinity, decoded.MinHeight);
    }

    /// <summary>
    ///     The lowest vertex of the 33 analysis grid. For Morrowind's 65 and the BTD 129 grids it is the decimated
    ///     grid's: the game-look water tests the drawn native grid instead (MorrowindSeaSurfaceTests).
    /// </summary>
    [Fact]
    public void MinHeight_IsTheLowestVertexOnTheThirtyThreeGrid()
    {
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y, x] = 500f;
            }
        }

        heights[7, 11] = -42f;

        Assert.Equal(-42f, DecodedTerrainCell.Decode(RampCell(heights)).MinHeight);
    }

    private static CellRecord FlatCell(float height)
    {
        var heights = new float[33, 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y, x] = height;
            }
        }

        return RampCell(heights);
    }

    // ExactHeights bypasses VHGT delta decoding, so the fixture height IS the decoded height.
    // HeightDeltas is `required` but unread on that path — an empty grid keeps the fixture honest.
    private static CellRecord RampCell(float[,] heights)
    {
        return new CellRecord
        {
            FormId = 0x100,
            GridX = 0,
            GridY = 0,
            Heightmap = new LandHeightmap
            {
                HeightDeltas = new sbyte[33 * 33],
                ExactHeights = heights
            }
        };
    }
}
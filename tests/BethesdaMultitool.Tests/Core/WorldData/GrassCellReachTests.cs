using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Whether a cell can hold grass within a grass reach: its square, grown by the distance a grass origin can
///     stand outside it, against a circle around the viewer. The reach here is Skyrim's hard end with the cull's
///     slack, 5,012 units; the cell is (2, 0), which spans X 8,192 to 12,288 and Y 0 to 4,096.
/// </summary>
public sealed class GrassCellReachTests
{
    private const float CellSize = 4_096f;
    private const float Reach = 5_012f;
    private const float ReachSquared = Reach * Reach;

    [Theory]
    [InlineData(3_180f, 100f, 0f, true)] // 5,012 units west of the square: exactly the reach, which the cull passes
    [InlineData(3_179f, 100f, 0f, false)]
    [InlineData(2_980f, 100f, 200f, true)] // the same with a 200-unit margin
    [InlineData(2_979f, 100f, 200f, false)]
    [InlineData(10_000f, 2_000f, 0f, true)] // inside the square
    [InlineData(17_300f, 100f, 0f, true)] // 5,012 units east
    [InlineData(17_301f, 100f, 0f, false)]
    [InlineData(10_000f, -5_012f, 0f, true)] // south
    [InlineData(10_000f, -5_013f, 0f, false)]
    [InlineData(10_000f, 9_108f, 0f, true)] // north
    [InlineData(10_000f, 9_109f, 0f, false)]
    public void TheSquareIsTestedAgainstTheCircle(float x, float y, float margin, bool expected)
    {
        Assert.Equal(expected, GrassCellReach.MayReach(2, 0, CellSize, margin, x, y, ReachSquared));
    }

    [Fact]
    public void ACornerIsMeasuredInAStraightLine()
    {
        // 3,000 west and 4,000 south of the corner (8,192, 0): 5,000 units.
        Assert.True(GrassCellReach.MayReach(2, 0, CellSize, 0f, 5_192f, -4_000f, 5_000f * 5_000f));
        Assert.False(GrassCellReach.MayReach(2, 0, CellSize, 0f, 5_192f, -4_000f, 4_999f * 4_999f));
        // Near miss: a per-axis test would pass 4,999 here, since neither axis is that far.
    }

    [Fact]
    public void AReachWithoutAnEndAndAViewerThatIsNotANumberKeepTheGrass()
    {
        Assert.True(GrassCellReach.MayReach(2, 0, CellSize, 0f, 900_000f, 0f, float.PositiveInfinity));
        Assert.True(GrassCellReach.MayReach(2, 0, CellSize, 0f, float.NaN, 0f, ReachSquared));
        Assert.True(GrassCellReach.MayReach(2, 0, CellSize, 0f, 900_000f, 0f, float.NaN));
        Assert.True(GrassCellReach.MayReach(2, 0, CellSize, float.PositiveInfinity, 900_000f, 0f, ReachSquared));
    }

    [Fact]
    public void OnlyOblivionMovesGrassOffItsCell()
    {
        var grasses = new Dictionary<uint, GrassRecord>
        {
            [1] = Grass(1, 200f),
            [2] = Grass(2, -512f),
            [3] = Grass(3, float.NaN),
            [4] = new() { FormId = 4 }
        };

        // The largest range, one unit for the floor and one for rounding.
        Assert.Equal(514f, GrassCellReach.OutsideCellMargin(BethesdaGame.Oblivion, grasses));
        Assert.Equal(1f, GrassCellReach.OutsideCellMargin(BethesdaGame.Oblivion, null));
        Assert.Equal(1f, GrassCellReach.OutsideCellMargin(BethesdaGame.Skyrim, grasses));
        Assert.Equal(1f, GrassCellReach.OutsideCellMargin(BethesdaGame.FalloutNewVegas, grasses));

        grasses[5] = Grass(5, float.PositiveInfinity);
        Assert.True(float.IsPositiveInfinity(GrassCellReach.OutsideCellMargin(BethesdaGame.Oblivion, grasses)));
    }

    private static GrassRecord Grass(uint formId, float positionRange) =>
        new() { FormId = formId, Data = new GrassData { PositionRange = positionRange } };
}

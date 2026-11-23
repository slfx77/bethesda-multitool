using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game lens's arithmetic (<see cref="TravelsGameLens" /> over Shared's depth scale reference): at full strength
///     the cell boundaries of a straight corridor land on the game's own columns.
/// </summary>
public sealed class TravelsGameLensTests
{
    /// <summary>The vertical rules measured on the games' own screens (TRAVELS-3D d11 lens fits), as known inputs.</summary>
    internal static readonly TravelsGameLensRows StormholdRows = new(1.619286, 0.0019692460, 36.05);

    private static readonly TravelsGameLensRows DawnstarRows = new(1.642754, 0.0020607, 36.76);

    /// <summary>
    ///     The game's side-wall columns: the boundary before cell k (k = 1 to 5, at 144 k from the eye's cell's back edge,
    ///     144 k - 25 from the eye) of a corridor 144 wide is drawn at columns 18 (k - 1) on the left and 180 - 18 (k - 1)
    ///     on the right of the game's 176-column view (the faces center on column 90). Rules out a scale in 1 / depth (the
    ///     real lens: 161.7, 73.2, 47.3, 34.9 and 27.7 pixels half widths), a mirrored shift (center 86) and the depth
    ///     read without the 25-unit clearance.
    /// </summary>
    [Theory]
    [InlineData(1, 0f, 180f)]
    [InlineData(2, 18f, 162f)]
    [InlineData(3, 36f, 144f)]
    [InlineData(4, 54f, 126f)]
    [InlineData(5, 72f, 108f)]
    public void FullStrength_PutsTheCellBoundariesOnTheGamesColumns(int cell, float left, float right)
    {
        var lens = TravelsGameLens.For(StormholdRows, 1);
        var depth = 144f * cell - 25f;

        var (leftOffset, _, _) = lens.Project(-72f, 0f, depth);
        var (rightOffset, _, _) = lens.Project(72f, 0f, depth);

        Assert.Equal(left, 88f + leftOffset, 3);
        Assert.Equal(right, 88f + rightOffset, 3);
    }

    /// <summary>
    ///     The rows follow the measured side-wall line about the measured eye row: Stormhold's wall top (28 units above
    ///     the eye) and floor (112 below) two cells ahead are rows 36.05 - 28 s_v and 36.05 + 112 s_v, s_v = 1.619286 -
    ///     0.0019692460 x 288 = 1.0521468; the game draws 6 and 154. Rules out rows counted upward (a top below the eye).
    /// </summary>
    [Fact]
    public void FullStrength_DrawsTheMeasuredRows()
    {
        var lens = TravelsGameLens.For(StormholdRows, 1);

        var (_, top, _) = lens.Project(0f, 28f, 263f);
        var (_, bottom, _) = lens.Project(0f, -112f, 263f);

        Assert.Equal(36.05f - 28f * 1.0521468f, 78f + top, 2);
        Assert.Equal(36.05f + 112f * 1.0521468f, 78f + bottom, 2);
        Assert.InRange(78f + top, 5f, 7f);
        Assert.InRange(78f + bottom, 153f, 155f);
    }

    /// <summary>
    ///     The fade's depth: where a real lens of the same focal length draws a face at the scale's size, so that the
    ///     fade's black stop (a face one cell wide 36 pixels or less) falls on the far edge of the fourth cell, D = 720.
    /// </summary>
    [Fact]
    public void FadeDepth_PutsTheBlackStopAtTheFourthCell()
    {
        var lens = TravelsGameLens.For(DawnstarRows, 1);

        var (_, _, depth) = lens.Project(0f, 0f, 695f);

        Assert.Equal(144f * lens.ReferenceFocal / 36f, depth, 1);
    }

    /// <summary>A strength outside (0, 1] and a missing rule are refused.</summary>
    [Fact]
    public void Refusals()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsGameLens.For(StormholdRows, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsGameLens.For(StormholdRows, 1.5));
        Assert.Throws<ArgumentNullException>(() => TravelsGameLens.For(null!, 1));
    }
}

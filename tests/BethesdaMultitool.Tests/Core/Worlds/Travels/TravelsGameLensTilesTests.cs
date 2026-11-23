using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>The game lens's floor and ceiling rows (<see cref="TravelsGameLensTiles" />).</summary>
public sealed class TravelsGameLensTilesTests
{
    /// <summary>
    ///     Stormhold (eye row 36.05, s_v = 1.619286 - 0.0019692460 D): the floor 112 units below the eye. Tile row 107
    ///     (the near edge, D = 432 - 144 x 107.5 / 108 = 288.667): s_v = 1.050834, row 36.05 + 117.69 = 153.74, so 153;
    ///     tile row 0 (the far edge, D = 431.333): s_v = 0.769877, row 122.28, so 122. The ceiling 28 above: rows 6.63
    ///     and 14.49, so 6 and 14. Rules out the far edge taken as row 107 (the rows reversed), the depth from the eye
    ///     instead of the cell's back edge, and the real lens's rows (110 to 147).
    /// </summary>
    [Theory]
    [InlineData(107, 112.0, 153)]
    [InlineData(0, 112.0, 122)]
    [InlineData(107, -28.0, 6)]
    [InlineData(0, -28.0, 14)]
    public void StormholdRows_FollowTheGamesDepthRule(int row, double below, int expected)
    {
        var lens = TravelsGameLens.For(TravelsGameLensTests.StormholdRows, 1);

        Assert.Equal(expected, TravelsGameLensTiles.PictureRow(lens, 78.0 + lens.ShiftY, below, row, 156));
    }
}

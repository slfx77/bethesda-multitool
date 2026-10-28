using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     <see cref="TopDownLevelLadder.ForExtent" /> (bos-map-layers, design 3.A.4): the rectangle's corner as the origin and
///     the fewest levels whose coarsest one fits a tile.
/// </summary>
public sealed class TopDownLevelLadderForExtentTests
{
    /// <summary>
    ///     ⚑ A 2,758 x 2,633 rectangle (BAR's automap extent, tv-11) at 4 pixels a unit: 11,032 x 10,532 pixels and 1 +
    ///     ceil(log2(11,032 / 512)) = 6 levels, the coarsest 345 pixels, one tile; the origin is the rectangle's corner.
    ///     ⛔ Near miss: floor instead of ceil gives 5 levels, whose coarsest (690 pixels) needs 2 x 2 tiles.
    /// </summary>
    [Fact]
    public void ForExtent_TakesTheFewestLevelsWhoseCoarsestFitsOneTile()
    {
        var ladder = TopDownLevelLadder.ForExtent(new MapRectangle(-100, -2700, 2758, 2633), 4);

        Assert.Equal(new MapPoint(-100, -2700), ladder.Origin);
        Assert.Equal((11032, 10532), (ladder.PixelWidth(0), ladder.PixelHeight(0)));
        Assert.Equal(6, ladder.LevelCount);
        Assert.Equal(1 + (int)Math.Ceiling(Math.Log2(11032 / 512.0)), ladder.LevelCount);
        Assert.NotEqual(1 + (int)Math.Floor(Math.Log2(11032 / 512.0)), ladder.LevelCount);
        Assert.Equal((1, 1), (ladder.TileColumns(5), ladder.TileRows(5)));
        Assert.Equal((2, 2), (ladder.TileColumns(4), ladder.TileRows(4)));
    }

    /// <summary>A rectangle within one tile at level 0 takes one level; an empty one is refused.</summary>
    [Fact]
    public void ForExtent_SmallAndEmptyRectangles()
    {
        Assert.Equal(1, TopDownLevelLadder.ForExtent(new MapRectangle(0, 0, 128, 100), 4).LevelCount);
        Assert.Equal(2, TopDownLevelLadder.ForExtent(new MapRectangle(0, 0, 128.5, 100), 4).LevelCount);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TopDownLevelLadder.ForExtent(new MapRectangle(0, 0, 0, 100), 4));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TopDownLevelLadder.ForExtent(new MapRectangle(0, 0, 10, 10), double.NaN));
    }
}

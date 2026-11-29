using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The evening and the border of the edge-flattened wall tile (<see cref="TravelsSceneEdgeWall" />, recipe
///     bmt.travels.edge-flattened-side-wall/2, November 29, 2026). The owner, of the tile as recipe /1 made it: "The seam
///     in Stormhold still noticably loses saturation, and the top and bottom seems to be skewed slightly as the dark
///     brown border doesn't run the whole length."
/// </summary>
/// <remarks>
///     <para>
///         <b>The drawings.</b> The synthetic brick side wall of <see cref="TravelsSceneTestPictures.SideWall" /> on
///         Stormhold's sheet (columns 72 to 143; brick (160 + u % 7, 120, 110), mortar and joints (40, 30, 30); its wall
///         is tallest at its last columns, the near end), as it is, shaded, or outlined. Every texel of a tile is a
///         sheet pixel times its column's gain (nearest sheet column and row: no mixing), so a tile's texels stay in
///         two groups by their green: brick (120 times shade and gain) and dark (30 or less times shade and gain). The
///         tests tell them apart at green 60.
///     </para>
///     <para>
///         <b>Controls, run once on November 29, 2026 against this file</b> (a build with two temporary switches,
///         removed again). With recipe /1's evening (each column scaled toward the target by its OWN mean)
///         <see cref="AnUnshadedWall_KeepsItsBrickColorAtEveryJoint" /> fails (the gains spread by 1.674 where they
///         spread by 1.005 now) and <see cref="AShadedWall_IsEvened_AndItsJointColumnsAreNotBrightened" /> fails
///         (gains 1.092 to 1.959; a plain column at 116 beside the brightened near column's 140). With the border
///         measured but not rewritten <see cref="AnOutline_HasOneThicknessInEveryColumn" /> fails (a column of 3 dark
///         rows at the bottom where the tile's border is 4). As made, the tiles are 59 x 175: unshaded, gains 0.994
///         to 0.999 and every brick green 120; shaded, gains 1.055 to 1.274 in 12 levels and brick greens 110 to 119;
///         outlined, a border of 3 rows at the top and 4 at the bottom in every column but the four that hold a joint
///         at an edge.
///     </para>
/// </remarks>
public sealed class TravelsSceneEdgeWallEveningTests
{
    private const string Sheet = "newwallsnok.png";

    /// <summary>A texel is brick when its green is at least this (see the type remarks).</summary>
    private const int BrickGreen = 60;

    /// <summary>
    ///     A wall the art does not darken keeps its brick color in every column of the tile, the columns that hold a
    ///     joint included: every brick texel's green lies within 8% of the drawn 120, the least and the largest column
    ///     gain differ by under 3%, and no border is found (the drawing has none). Catches a column brightened because
    ///     a joint darkens its mean: the washed seam.
    /// </summary>
    [Fact]
    public void AnUnshadedWall_KeepsItsBrickColorAtEveryJoint()
    {
        var tile = Tile(TravelsSceneTestPictures.SideWall);

        Assert.InRange(tile.GainMax / tile.GainMin, 1.0, 1.03);
        Assert.Equal((0, 0), (tile.BorderTop, tile.BorderBottom));
        Assert.Equal("bmt.travels.edge-flattened-side-wall/2", TravelsSceneEdgeWall.Recipe);
        var jointColumns = 0;
        for (var c = 0; c < tile.Width; c++)
        {
            var (least, largest, dark) = BrickGreens(tile, c);
            Assert.True(least >= 110 && largest <= 130,
                $"Tile column {c}: brick green {least} to {largest}, drawn 120 (gains {tile.GainMin:0.000} to " +
                $"{tile.GainMax:0.000}).");
            if (dark > tile.Height / 4)
            {
                jointColumns++;
            }
        }

        // The control must be able to bite: the tile holds columns a joint darkens (it starts at one).
        Assert.True(jointColumns >= 1, "The tile holds no column with a joint: the test would see nothing.");
    }

    /// <summary>
    ///     A wall the art darkens with distance (shade 0.5 + 0.5 x in sixteenths, x the wall's height over its near
    ///     height) is evened: the darkening line of every channel rises with the height, the far columns' gain is at
    ///     least 1.1 times the near columns', and every brick texel's green lies within 12% of the near end's brick
    ///     green (unevened, the tile's far end is more than 15% darker); the columns that hold a joint included.
    ///     Catches an evening that does nothing, and one that brightens the joint columns.
    /// </summary>
    [Fact]
    public void AShadedWall_IsEvened_AndItsJointColumnsAreNotBrightened()
    {
        var tile = Tile(Shaded);

        Assert.Equal(3, tile.Darkening.Length);
        Assert.All(tile.Darkening, static line => Assert.True(line.B > 0, $"The line falls with the height: {line}."));
        Assert.True(tile.GainMax / tile.GainMin >= 1.1,
            $"The far columns are not brightened: gains {tile.GainMin:0.000} to {tile.GainMax:0.000}.");
        var (nearLeast, nearLargest, _) = BrickGreens(tile, FirstPlainColumn(tile));
        var near = (nearLeast + nearLargest) / 2.0;
        for (var c = 0; c < tile.Width; c++)
        {
            var (least, largest, _) = BrickGreens(tile, c);
            Assert.True(least >= 0.88 * near && largest <= 1.12 * near,
                $"Tile column {c}: brick green {least} to {largest}, the near end's {near:0.0} (gains " +
                $"{tile.GainMin:0.000} to {tile.GainMax:0.000}, {tile.GainLevels} levels).");
        }
    }

    /// <summary>
    ///     A wall outlined along its top and bottom with two dark sheet rows (the art's border, a constant thickness on
    ///     the SHEET, so thicker on the flattened strip where the wall is smaller) gets a border of one thickness: in
    ///     every tile column the dark run from each edge is the tile's <c>BorderTop</c> or <c>BorderBottom</c>, or runs
    ///     to the cap (a joint meeting the edge, left as drawn), and at least three quarters of the columns show the
    ///     one thickness. Catches a border that thickens toward the tile's far end: the skewed top and bottom.
    /// </summary>
    [Fact]
    public void AnOutline_HasOneThicknessInEveryColumn()
    {
        var tile = Tile(Outlined);

        Assert.InRange(tile.BorderTop, 1, 4);
        Assert.InRange(tile.BorderBottom, 1, 4);
        var cap = Math.Max(2, tile.Height / TravelsSceneEdgeWall.BorderCapDivisor);
        var evenTop = 0;
        var evenBottom = 0;
        for (var c = 0; c < tile.Width; c++)
        {
            var top = DarkRun(tile, c, fromTop: true, cap);
            var bottom = DarkRun(tile, c, fromTop: false, cap);
            Assert.True(top == tile.BorderTop || top >= cap,
                $"Tile column {c}: {top} dark rows at the top, the tile's border is {tile.BorderTop} (cap {cap}).");
            Assert.True(bottom == tile.BorderBottom || bottom >= cap,
                $"Tile column {c}: {bottom} dark rows at the bottom, the tile's border is {tile.BorderBottom} " +
                $"(cap {cap}).");
            if (top == tile.BorderTop)
            {
                evenTop++;
            }

            if (bottom == tile.BorderBottom)
            {
                evenBottom++;
            }
        }

        Assert.True(4 * evenTop >= 3 * tile.Width, $"Only {evenTop} of {tile.Width} columns show the top border.");
        Assert.True(4 * evenBottom >= 3 * tile.Width,
            $"Only {evenBottom} of {tile.Width} columns show the bottom border.");
    }

    /// <summary>The edge-flattened tile of Stormhold's sheet over a drawing.</summary>
    private static TravelsSceneEdgeWallTile Tile(Func<string, int, int, (byte, byte, byte, byte)?> change)
    {
        var pictures = TravelsSceneTestPictures.Stormhold(named: false, change: change);
        return TravelsSceneEdgeWall.Tile(pictures[Sheet], TravelsViewGame.Stormhold);
    }

    /// <summary>
    ///     The synthetic side wall darkened with distance: every opaque pixel of column u scaled by s / 16, s =
    ///     round(16 (0.5 + 0.5 x)), x = (u + 0.5 - 61) / 76.5 (the drawing's height at column u over its height at
    ///     column 137, the nearest column the sheet does not clip), at most 16.
    /// </summary>
    private static (byte, byte, byte, byte)? Shaded(string name, int x, int y)
    {
        if (TravelsSceneTestPictures.SideWall(name, x, y) is not { } pixel)
        {
            return null;
        }

        if (pixel.Item4 == 0)
        {
            return pixel;
        }

        var share = (x + 0.5 - 61) / 76.5;
        var sixteenths = Math.Min(16, (int)Math.Round(16 * (0.5 + 0.5 * share), MidpointRounding.ToEven));
        return ((byte)(pixel.Item1 * sixteenths / 16), (byte)(pixel.Item2 * sixteenths / 16),
            (byte)(pixel.Item3 * sixteenths / 16), pixel.Item4);
    }

    /// <summary>
    ///     The synthetic side wall with its first two and last two opaque rows of every column drawn (20, 10, 10): the
    ///     outline. The rows are the drawing's own (top = max(0, ceil((7200 - 47 k) / 200)), bottom = min(175,
    ///     floor((360 + 9 k) / 10)), k = 2 u - 121).
    /// </summary>
    private static (byte, byte, byte, byte)? Outlined(string name, int x, int y)
    {
        if (TravelsSceneTestPictures.SideWall(name, x, y) is not { } pixel)
        {
            return null;
        }

        if (pixel.Item4 == 0)
        {
            return pixel;
        }

        var k = 2 * x - 121;
        var top = Math.Max(0, (int)Math.Ceiling((7200 - 47 * k) / 200.0));
        var bottom = Math.Min(175, (int)Math.Floor((360 + 9 * k) / 10.0));
        if (y <= top + 1 || y >= bottom - 1)
        {
            return (20, 10, 10, 255);
        }

        return pixel;
    }

    /// <summary>The least and the largest green of a tile column's brick texels, and its count of dark texels.</summary>
    private static (int Least, int Largest, int Dark) BrickGreens(TravelsSceneEdgeWallTile tile, int column)
    {
        var least = int.MaxValue;
        var largest = int.MinValue;
        var dark = 0;
        for (var v = 0; v < tile.Height; v++)
        {
            int green = tile.Rgba[4 * (v * tile.Width + column) + 1];
            if (green < BrickGreen)
            {
                dark++;
                continue;
            }

            least = Math.Min(least, green);
            largest = Math.Max(largest, green);
        }

        Assert.True(least <= largest, $"Tile column {column} holds no brick texel.");
        return (least, largest, dark);
    }

    /// <summary>The first tile column that holds no joint: under a quarter of its texels dark.</summary>
    private static int FirstPlainColumn(TravelsSceneEdgeWallTile tile)
    {
        for (var c = 0; c < tile.Width; c++)
        {
            if (BrickGreens(tile, c).Dark <= tile.Height / 4)
            {
                return c;
            }
        }

        Assert.Fail("Every tile column holds a joint.");
        return -1;
    }

    /// <summary>The dark texels a tile column begins with at one edge, at most the cap.</summary>
    private static int DarkRun(TravelsSceneEdgeWallTile tile, int column, bool fromTop, int cap)
    {
        var run = 0;
        while (run < cap)
        {
            var v = run;
            if (!fromTop)
            {
                v = tile.Height - 1 - run;
            }

            if (tile.Rgba[4 * (v * tile.Width + column) + 1] >= BrickGreen)
            {
                break;
            }

            run++;
        }

        return run;
    }
}

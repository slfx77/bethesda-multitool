using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The floor and ceiling tiles' row evening (<see cref="TravelsSceneLook.EvenRows" />) and the mirror of every other
///     row of cells (<see cref="TravelsSceneGeometry.TileRows" />), both since November 20, 2026 (the owner's review of
///     the tiles: a gradient that reset at every seam, and a jump in the pattern there).
/// </summary>
public sealed class TravelsSceneTileEveningTests
{
    /// <summary>
    ///     A dark row and a bright row come out at the tile's mean brightness, each by one gain for its three channels
    ///     (worked by hand: rows of (30, 60, 90) and (90, 120, 150), means 60 and 120, the tile's 90; gains 1.5 and 0.75).
    /// </summary>
    [Fact]
    public void EvenRows_ScalesEachRowToTheTilesMean_OneGainARow()
    {
        var tile = new byte[]
        {
            30, 60, 90, 255, 30, 60, 90, 255,
            90, 120, 150, 255, 90, 120, 150, 255
        };

        var evened = TravelsSceneLook.EvenRows(tile, 2, 2);

        Assert.Equal(new byte[] { 45, 90, 135, 255, 45, 90, 135, 255, 68, 90, 112, 255, 68, 90, 112, 255 }, evened);
        Assert.Equal((byte)30, tile[0]);
    }

    /// <summary>Control: a tile whose rows are already equally bright is returned unchanged, so the step can fail.</summary>
    [Fact]
    public void EvenRows_LeavesAnEvenTileAsItIs()
    {
        var tile = new byte[] { 10, 20, 30, 255, 30, 20, 10, 255, 20, 20, 20, 255, 0, 40, 20, 255 };

        Assert.Equal(tile, TravelsSceneLook.EvenRows(tile, 2, 2));
    }

    /// <summary>
    ///     A see-through texel is neither counted nor changed, and a texel's gain stops where its brightest channel reaches
    ///     255, so its hue stays (worked by hand: row 0 holds one opaque texel (30, 30, 200), brightness 86.67, and one
    ///     see-through; row 1 two texels of (160, 160, 160); the mean of the three opaque texels is 406.67 / 3 =
    ///     135.56, so row 0's gain is 1.564, stopped at 255 / 200 = 1.275: 30 x 1.275 = 38.25, so 38, and 255; row 1's
    ///     0.8472, giving 135.56, so 136). Control that must fail: a clamp per channel gives (47, 47, 255), a bluish
    ///     gray.
    /// </summary>
    [Fact]
    public void EvenRows_SkipsSeeThroughTexels_AndKeepsHues()
    {
        var tile = new byte[]
        {
            30, 30, 200, 255, 9, 9, 9, 0,
            160, 160, 160, 255, 160, 160, 160, 255
        };

        var evened = TravelsSceneLook.EvenRows(tile, 2, 2);

        Assert.Equal(new byte[] { 38, 38, 255, 255, 9, 9, 9, 0, 136, 136, 136, 255, 136, 136, 136, 255 }, evened);
    }

    /// <summary>
    ///     The drawn tile is the near half (the last rows) followed by the same rows in reverse order (worked by hand: a
    ///     1 x 4 tile of rows A, B, C, D, row 0 the far edge, gives C, D, D, C). Control that must fail: the far half
    ///     (A, B, B, A).
    /// </summary>
    [Fact]
    public void NearHalfMirrored_KeepsTheNearRows_ThenTheirMirror()
    {
        var tile = new byte[] { 1, 1, 1, 255, 2, 2, 2, 255, 3, 3, 3, 255, 4, 4, 4, 255 };

        var drawn = TravelsSceneLook.NearHalfMirrored(tile, 1, 4);

        Assert.Equal(new byte[] { 3, 3, 3, 255, 4, 4, 4, 255, 4, 4, 4, 255, 3, 3, 3, 255 }, drawn);
        Assert.Throws<ArgumentException>(() => TravelsSceneLook.NearHalfMirrored(new byte[12], 1, 3));
    }

    /// <summary>
    ///     Even rows of cells take the tile from the north edge, odd rows its mirror image, so the two cells either side
    ///     of a seam meet at the same tile row; the swapped reading (odd rows plain) must fail.
    /// </summary>
    [Fact]
    public void FloorAndCeiling_MirrorEveryOtherRowOfCells()
    {
        Assert.Equal((0f, 1f), TravelsSceneGeometry.TileRows(4));
        Assert.Equal((1f, 0f), TravelsSceneGeometry.TileRows(5));

        // The floor's corners run south-west, south-east, north-east, north-west.
        var even = TravelsSceneGeometry.Floor(3, 4);
        var odd = TravelsSceneGeometry.Floor(3, 5);
        Assert.Equal(new Vector2(0f, 1f), even.UvA);
        Assert.Equal(new Vector2(0f, 0f), even.UvD);
        Assert.Equal(new Vector2(0f, 0f), odd.UvA);
        Assert.Equal(new Vector2(0f, 1f), odd.UvD);

        // Across the seam between rows 4 and 5, the south edge of row 4 and the north edge of row 5 read the same row.
        Assert.Equal(even.UvA.Y, odd.UvD.Y);

        // The ceiling's corners run north-west, north-east, south-east, south-west.
        var ceiling = TravelsSceneGeometry.Ceiling(3, 5, 140f);
        Assert.Equal(new Vector2(0f, 1f), ceiling.UvA);
        Assert.Equal(new Vector2(0f, 0f), ceiling.UvD);
    }
}

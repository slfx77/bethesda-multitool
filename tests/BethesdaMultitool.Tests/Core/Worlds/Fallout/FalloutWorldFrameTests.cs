using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Worlds.Fallout;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Fallout;

/// <summary>
///     The Fallout map frame (<see cref="FalloutWorldFrame" />): the game's screen pixels as square_coord and tile_coord
///     lay them, the picking cell that inverts the tile lattice, the object anchor and the lattice lines, against values
///     computed by hand from the two formulas.
/// </summary>
public sealed class FalloutWorldFrameTests
{
    /// <summary>
    ///     Tile (x, y)'s bitmap sits at (-16 + 48 (99 - x) + 32 y, -2 - 12 (99 - x) + 24 y): x runs to the left and up, y to
    ///     the right and down; tile (0, 0) at (4736, -1190), (99, 0) at (-16, -2), (0, 1) at (4768, -1166).
    /// </summary>
    [Fact]
    public void TileOrigin_IsSquareCoord()
    {
        Assert.Equal(new MapPoint(4736, -1190), FalloutWorldFrame.TileOrigin(0, 0));
        Assert.Equal(new MapPoint(-16, -2), FalloutWorldFrame.TileOrigin(99, 0));
        Assert.Equal(new MapPoint(4768, -1166), FalloutWorldFrame.TileOrigin(0, 1));
        Assert.Equal(new MapPoint(4896, -590), FalloutWorldFrame.TileOrigin(10, 20));
        Assert.Equal(new MapRectangle(4896, -590, 80, 36), FalloutWorldFrame.TileBounds(10, 20));
        Assert.Equal(new MapPoint(4936, -572), FalloutWorldFrame.TileCenter(10, 20));
    }

    /// <summary>
    ///     Every tile's centre picks that tile, at the grid's corners and inside; the top-left corner of a tile's bitmap lies
    ///     outside its cell, in the tile of the row above (tile (10, 20)'s (2, 2) is in (10, 19)), which is what tells the
    ///     parallelogram from the bitmap rectangle; points off the 100 x 100 grid and non-finite points pick nothing.
    /// </summary>
    [Fact]
    public void TryGetTile_InvertsTheLattice()
    {
        foreach (var (x, y) in new[] { (0, 0), (99, 0), (0, 99), (99, 99), (10, 20), (57, 3) })
        {
            Assert.True(FalloutWorldFrame.TryGetTile(FalloutWorldFrame.TileCenter(x, y), out var column, out var row));
            Assert.Equal((x, y), (column, row));
        }

        var origin = FalloutWorldFrame.TileOrigin(10, 20);
        Assert.True(FalloutWorldFrame.TryGetTile(new MapPoint(origin.X + 2, origin.Y + 2), out var cornerX,
            out var cornerY));
        Assert.Equal((10, 19), (cornerX, cornerY));
        Assert.True(FalloutWorldFrame.TryGetTile(new MapPoint(origin.X + 32, origin.Y + 10), out var anchorX,
            out var anchorY));
        Assert.Equal((10, 20), (anchorX, anchorY));
        Assert.False(FalloutWorldFrame.TryGetTile(FalloutWorldFrame.TileCenter(-1, 0), out _, out _));
        Assert.False(FalloutWorldFrame.TryGetTile(FalloutWorldFrame.TileCenter(0, 100), out _, out _));
        Assert.False(FalloutWorldFrame.TryGetTile(new MapPoint(double.NaN, 0), out _, out _));
    }

    /// <summary>
    ///     An object stands at its hex point plus (16, 8): hex 8021 (column 21, row 40) is tile_coord (4912, -588), so its
    ///     anchor is (4928, -580), which is tile (10, 20)'s top-left plus (32, 10).
    /// </summary>
    [Fact]
    public void HexAnchor_IsTheHexPointPlusSixteenEight()
    {
        Assert.Equal(new MapPoint(4928, -580), FalloutWorldFrame.HexAnchor(40 * 200 + 21));
        var origin = FalloutWorldFrame.TileOrigin(10, 20);
        Assert.Equal(new MapPoint(origin.X + 32, origin.Y + 10), FalloutWorldFrame.HexAnchor(40 * 200 + 21));
    }

    /// <summary>
    ///     The lattice has 202 lines; the first runs along column 0's far edge from row 0's edge to row 100's, the last along
    ///     row 99's far edge from column 99's edge to column 0's; a point just above the column line through tile (10, 20)'s
    ///     left corner picks tile 10 and one just below it tile 11, the column to its left (x runs to the left).
    /// </summary>
    [Fact]
    public void GridLines_LayTheLattice()
    {
        var lines = FalloutWorldFrame.GridLines(new System.Numerics.Vector4(1, 1, 1, 0.5f));

        Assert.Equal(202, lines.Count);
        Assert.All(lines, static line => Assert.Equal(MapShapeKind.Polyline, line.Kind));
        Assert.Equal(FalloutWorldFrame.CellCorner(-1, 0), lines[0].Points[0]);
        Assert.Equal(FalloutWorldFrame.CellCorner(-1, 100), lines[0].Points[1]);
        Assert.Equal(FalloutWorldFrame.CellCorner(99, 100), lines[^1].Points[0]);
        Assert.Equal(FalloutWorldFrame.CellCorner(-1, 100), lines[^1].Points[1]);

        // The column line between tiles 10 and 11 runs through tile (10, 20)'s left corner, (4896, -578), along (32, 24).
        var corner = FalloutWorldFrame.CellCorner(10, 20);
        Assert.Equal(new MapPoint(4896, -578), corner);
        Assert.True(FalloutWorldFrame.TryGetTile(new MapPoint(corner.X + 2, corner.Y), out var above, out var aboveRow));
        Assert.True(FalloutWorldFrame.TryGetTile(new MapPoint(corner.X + 2, corner.Y + 3), out var below,
            out var belowRow));
        Assert.Equal((10, 20), (above, aboveRow));
        Assert.Equal((11, 20), (below, belowRow));
    }

    /// <summary>
    ///     The tile extent covers floor bitmaps where they are and roof bitmaps 96 pixels higher: floors (10, 20) and
    ///     (11, 20) and a roof on (12, 20) cover (4800, -662) to (4976, -542); a grid with no tile has none.
    /// </summary>
    [Fact]
    public void TileExtent_CoversFloorsAndLiftedRoofs()
    {
        var tiles = Enumerable.Repeat(new FalloutMapTile(1, 1), 10_000).ToArray();
        tiles[20 * 100 + 10] = new FalloutMapTile(1, 2);
        tiles[20 * 100 + 11] = new FalloutMapTile(1, 0x1002);
        tiles[20 * 100 + 12] = new FalloutMapTile(3, 1);

        Assert.Equal(new MapRectangle(4800, -662, 176, 120), FalloutWorldFrame.TileExtent(tiles));
        Assert.Null(FalloutWorldFrame.TileExtent(Enumerable.Repeat(new FalloutMapTile(1, 1), 10_000).ToArray()));
    }

    /// <summary>A map's documents share one coordinate space: its identity, screen pixels, no world mapping.</summary>
    [Fact]
    public void Coordinates_NameTheMapAndCarryNoWorldMapping()
    {
        var coordinates = FalloutWorldFrame.Coordinates("HallDed");

        Assert.Equal("fallout/map/hallded", coordinates.WorldId);
        Assert.Equal(FalloutWorldFrame.Units, coordinates.Units);
        Assert.False(coordinates.HasWorldMapping);
    }
}

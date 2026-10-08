using System.Numerics;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>
///     The one frame of every Fallout 1 and Fallout 2 map document: the game's own screen projection, in which the classic
///     2D pane already draws a map (<see cref="FalloutMapLevel2DSource" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Units.</b> A map unit is one pixel of the frame <see cref="FalloutMapLevel2DSource" /> shares between floors,
///         hexes and sprites, before its crop and downscale: <c>square_coord</c> puts floor tile (x, y) (x = i % 100,
///         y = i / 100) with its 80 x 36 bitmap's top-left at <see cref="FalloutMapLevel2DSource.SquarePosition" />,
///         <c>tile_coord</c> puts hex h at <see cref="FalloutMapLevel2DSource.HexPosition" />, both read off
///         <c>FALLOUTW.EXE</c> by that source (see its remarks). Map +X is screen right and map +Y screen down, so the
///         rasters are placed without any flip: the picture is the game's own screen. Both games are two-dimensional
///         (<c>WorldDimensions.TwoDimensional</c>), so no scene shares this frame and the coordinate space carries no world
///         mapping.
///     </para>
///     <para>
///         <b>Tiles.</b> One floor tile step is (-48, +12) along x (x runs to the LEFT and up) and (+32, +24) along y. The
///         picking cell of tile (x, y) is the parallelogram from the left corner of its bitmap, top-left + (0, 12), spanned
///         by e1 = (48, -12) (toward tile x - 1) and e2 = (32, 24) (toward tile y + 1): its corners are (0, 12), (48, 0),
///         (80, 24) and (32, 36) of the bitmap, so the cells tile the plane exactly and the tile's centre is the bitmap's
///         centre, (40, 18). Measured over the frame-0 art of every 80 x 36 tile <c>ART\TILES\TILES.LST</c> names (Fallout 1
///         1,620, Fallout 2 2,971): 95.2% of the opaque pixels fall inside this cell, against 81.3% for the rival skew
///         (e1 = (32, -24), e2 = (48, 12)) and 90.1% to 95.7% for the cell shifted one pixel
///         (<c>TestOutput/fallout-world-adapter-20261008/receipts/tile_shape*.json</c>). A roof tile draws 96 pixels above
///         its cell (<c>roof_coord</c>, <see cref="FalloutMapLevel2DSource.RoofLift" />).
///     </para>
///     <para>
///         <b>Objects.</b> A placed object stands at its anchor, the hex point plus (16, 8): <c>obj_bound</c> draws its
///         sprite with the bottom centre there (plus the sprite's direction shift and the object's own offset, which this
///         frame leaves to the raster).
///     </para>
///     <para>
///         <b>Grid.</b> Shared's <see cref="MapGrid" /> is axis-aligned and cannot lay this lattice, so the documents carry
///         no grid; the lattice is drawn as lines instead (<see cref="GridLines" />) and the tile under a point is found by
///         inverting the lattice (<see cref="TryGetTile" />). See the package's contract-gap note.
///     </para>
///     <para>
///         <b>Orientation.</b> The picture is the game's screen as the code read off the executable lays it; the
///         renderer's own caveat stands: its retail control (walls and scenery over empty floor cells, 127 of 77,195 on
///         Fallout 1 under this frame against 569 to 1,548 for the mirrored and transposed ones) fixes the hex-to-square
///         relation, not the handedness of the whole picture, which rests on the code and on the render reading as the
///         game's own screen. No compass direction is established.
///     </para>
/// </remarks>
internal static class FalloutWorldFrame
{
    /// <summary>The map-unit identifier: a pixel of the game's screen frame.</summary>
    public const string Units = "fallout.screen-pixel";

    /// <summary>Floor tiles across a grid.</summary>
    public const int GridSize = FalloutMapFile.GridWidth;

    /// <summary>The y of the picking cell's left corner inside a tile bitmap.</summary>
    public const int CellCornerY = 12;

    /// <summary>Where a hex's objects stand, from the hex point (<c>obj_bound</c>).</summary>
    public static readonly MapPoint HexAnchorOffset = new(16, 8);

    /// <summary>One cell edge: the step toward tile x - 1.</summary>
    public static readonly MapPoint EdgeTowardLowerX = new(48, -12);

    /// <summary>The other cell edge: the step toward tile y + 1.</summary>
    public static readonly MapPoint EdgeTowardHigherY = new(32, 24);

    /// <summary>The cross product of the two edges: the area of one cell in square map units.</summary>
    private const double CellArea = 48.0 * 24.0 + 12.0 * 32.0;

    /// <summary>The coordinate space of a map's documents (every elevation shares it).</summary>
    /// <param name="stem">The map's file stem.</param>
    /// <returns>The space: the map's identity, screen pixels, no world mapping.</returns>
    public static MapCoordinateSpace Coordinates(string stem)
    {
        return new MapCoordinateSpace(FalloutWorldIds.Map(stem), null, Units);
    }

    /// <summary>The top-left of floor tile (x, y)'s bitmap (<c>square_coord</c>).</summary>
    /// <param name="x">The tile column, 0 to 99 (any integer for a lattice line).</param>
    /// <param name="y">The tile row.</param>
    /// <returns>The point.</returns>
    public static MapPoint TileOrigin(int x, int y)
    {
        var (left, top) = FalloutMapLevel2DSource.SquarePosition(x, y);
        return new MapPoint(left, top);
    }

    /// <summary>The 80 x 36 rectangle of floor tile (x, y)'s bitmap.</summary>
    /// <param name="x">The tile column.</param>
    /// <param name="y">The tile row.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle TileBounds(int x, int y)
    {
        var origin = TileOrigin(x, y);
        return new MapRectangle(origin.X, origin.Y, FalloutMapLevel2DSource.TileWidth,
            FalloutMapLevel2DSource.TileHeight);
    }

    /// <summary>The centre of floor tile (x, y): its bitmap's centre, (40, 18) from the top-left.</summary>
    /// <param name="x">The tile column.</param>
    /// <param name="y">The tile row.</param>
    /// <returns>The point.</returns>
    public static MapPoint TileCenter(int x, int y)
    {
        var origin = TileOrigin(x, y);
        return new MapPoint(origin.X + FalloutMapLevel2DSource.TileWidth / 2.0,
            origin.Y + FalloutMapLevel2DSource.TileHeight / 2.0);
    }

    /// <summary>The left corner of tile (x, y)'s picking cell, (0, 12) from its bitmap's top-left.</summary>
    /// <param name="x">The tile column.</param>
    /// <param name="y">The tile row.</param>
    /// <returns>The point.</returns>
    public static MapPoint CellCorner(int x, int y)
    {
        var origin = TileOrigin(x, y);
        return new MapPoint(origin.X, origin.Y + CellCornerY);
    }

    /// <summary>The floor tile whose picking cell holds a point, or false off the 100 x 100 grid.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="x">The tile column on success.</param>
    /// <param name="y">The tile row on success.</param>
    /// <returns>True when the point lies on the grid.</returns>
    public static bool TryGetTile(MapPoint point, out int x, out int y)
    {
        x = -1;
        y = -1;
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            return false;
        }

        // point = CellCorner(0, 0) + a e1 + b e2, and tile (x, y) holds a in [-x, 1 - x), b in [y, y + 1).
        var origin = CellCorner(0, 0);
        var dx = point.X - origin.X;
        var dy = point.Y - origin.Y;
        var a = (dx * EdgeTowardHigherY.Y - dy * EdgeTowardHigherY.X) / CellArea;
        var b = (EdgeTowardLowerX.X * dy - EdgeTowardLowerX.Y * dx) / CellArea;
        var column = -Math.Floor(a);
        var row = Math.Floor(b);
        if (column < 0 || row < 0 || column >= GridSize || row >= GridSize)
        {
            return false;
        }

        x = (int)column;
        y = (int)row;
        return true;
    }

    /// <summary>Where a hex's objects stand: the hex point plus (16, 8).</summary>
    /// <param name="hex">The hex index on the 200 x 200 grid.</param>
    /// <returns>The anchor.</returns>
    public static MapPoint HexAnchor(int hex)
    {
        var (x, y) = FalloutMapLevel2DSource.HexPosition(hex);
        return new MapPoint(x + HexAnchorOffset.X, y + HexAnchorOffset.Y);
    }

    /// <summary>
    ///     The 202 lines of the 100 x 100 floor-tile lattice: 101 between the columns (each from row 0's edge to row 100's)
    ///     and 101 between the rows (each from column 99's edge to column 0's far edge).
    /// </summary>
    /// <param name="color">The straight-alpha stroke color.</param>
    /// <returns>The polylines.</returns>
    public static IReadOnlyList<MapShape> GridLines(Vector4 color)
    {
        var lines = new List<MapShape>(2 * (GridSize + 1));
        for (var column = -1; column < GridSize; column++)
        {
            lines.Add(new MapShape(MapShapeKind.Polyline, [CellCorner(column, 0), CellCorner(column, GridSize)],
                color));
        }

        for (var row = 0; row <= GridSize; row++)
        {
            lines.Add(new MapShape(MapShapeKind.Polyline, [CellCorner(GridSize - 1, row), CellCorner(-1, row)],
                color));
        }

        return lines;
    }

    /// <summary>
    ///     The rectangle the drawn tiles of an elevation cover: every floor tile's bitmap and every roof tile's bitmap 96
    ///     pixels higher, the cells <see cref="FalloutMapLevel2DSource" /> crops to before its objects; null for an elevation
    ///     with no tile.
    /// </summary>
    /// <param name="tiles">The elevation's 10,000 tiles in file order.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? TileExtent(IReadOnlyList<FalloutMapTile> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        for (var index = 0; index < tiles.Count; index++)
        {
            var tile = tiles[index];
            if (!tile.HasFloor && !tile.HasRoof)
            {
                continue;
            }

            var bounds = TileBounds(index % FalloutMapFile.GridWidth, index / FalloutMapFile.GridWidth);
            left = Math.Min(left, bounds.X);
            right = Math.Max(right, bounds.X + bounds.Width);
            if (tile.HasFloor)
            {
                top = Math.Min(top, bounds.Y);
                bottom = Math.Max(bottom, bounds.Y + bounds.Height);
            }

            if (tile.HasRoof)
            {
                top = Math.Min(top, bounds.Y - FalloutMapLevel2DSource.RoofLift);
                bottom = Math.Max(bottom, bounds.Y + bounds.Height - FalloutMapLevel2DSource.RoofLift);
            }
        }

        return left > right ? null : new MapRectangle(left, top, right - left, bottom - top);
    }
}

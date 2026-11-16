using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     The frame of an Oblivion mobile level's map: the game's own isometric screen, in screen pixels, with the level's cells
///     as the world the cursor readout reports.
/// </summary>
/// <remarks>
///     <para>
///         <b>Map plane.</b> Map (x, y) is the engine's screen point (x, y) in pixels, x running right and y down, as
///         <see cref="OblivionMobileIsometric" /> places tiles: the corner (u, v) of the cell grid, in cells, is the map
///         point ((u - v) * 16, (u + v) * 8), so cell (i, j)'s 2:1 diamond spans the box ((i - j) * 16 - 16, (i + j) * 8,
///         32, 16), its top vertex at grid corner (i, j), its right at (i + 1, j), its bottom at (i + 1, j + 1) and its left
///         at (i, j + 1). The .jtm's i axis (its width, the column) runs down and to the right, its j axis (its height, the
///         row) down and to the left. With 128 world units a cell, this is the engine's projection
///         <c>sx = (wx - wy) / 8</c>, <c>sy = (wx + wy) / 16</c> without its constant 16-pixel blit offset. A world
///         position (x, y) in engine units is the map point ((x - y) >> 3, (x + y) >> 4) (<see cref="FromWorld" />),
///         the projection the engine applies before its camera offset.
///     </para>
///     <para>
///         <b>Why pixels, not cells.</b> The rasters are the classic 2D pane's pictures (the engine's isometric composite and
///         the passability diamonds, <c>OblivionMobileLevel2DSource</c>), and a map raster is placed on an axis-aligned
///         rectangle with no resampling, so the only plane they lie in unchanged is the screen. In cell units the tile art
///         would have to be resampled through a shear and every tall wall tile, which rises out of its own diamond, would be
///         smeared over the wrong cells. Pixels also keep every diamond vertex and every tile rectangle integral, and the
///         host's world-map zoom range (0.001 to 50 DIPs a map unit) reaches 50 times the art's own size; in units of a
///         32-pixel tile width it would stop at about 1.56 times.
///     </para>
///     <para>
///         <b>Cells as the world.</b> The tile measure is carried by the coordinate space's world mapping instead: one map
///         pixel to the right is (1/32, -1/32, 0) cells and one pixel down (1/16, 1/16, 0), so the host's cursor readout
///         (<see cref="MapCoordinateSpace.TryToWorld" />) prints the fractional cell (u along i, v along j, 0) under the
///         pointer, whose floor is the cell's (column, row). There is no 3D view, so nothing else uses the mapping, and the
///         world's third axis carries no meaning (it is not a height).
///     </para>
///     <para>
///         <b>Grid.</b> Shared's <see cref="MapGrid" /> lays axis-aligned rectangular cells and cannot describe a diamond
///         grid, so the document carries none; the cell grid is drawn as one line per cell boundary
///         (<see cref="OblivionMobileWorldMarkers.GridLines" />) and the cell under a point is
///         <see cref="TryGetCell" />. Orientation: the map shows the level as the engine's projection draws it, unmirrored;
///         compass directions are not established (no data of the game names one).
///     </para>
/// </remarks>
internal static class OblivionMobileWorldFrame
{
    /// <summary>The map-unit identifier: one pixel of the engine's isometric screen.</summary>
    public const string Units = "oblivion-mobile.screen-pixel";

    /// <summary>The width of a cell's diamond in pixels (<see cref="OblivionMobileIsometric.TileWidth" />).</summary>
    public const int CellWidth = OblivionMobileIsometric.TileWidth;

    /// <summary>The height of a cell's diamond in pixels (<see cref="OblivionMobileIsometric.TileHeight" />).</summary>
    public const int CellHeight = OblivionMobileIsometric.TileHeight;

    /// <summary>Half a diamond's width: the screen x step of one cell along i (and minus it along j).</summary>
    public const int HalfCellWidth = OblivionMobileIsometric.HalfTileWidth;

    /// <summary>Half a diamond's height: the screen y step of one cell along i or j.</summary>
    public const int HalfCellHeight = OblivionMobileIsometric.HalfTileHeight;

    /// <summary>Engine world units a cell (<see cref="OblivionMobileIsometric" />: cells are 128 x 128 world units).</summary>
    public const int WorldUnitsPerCell = 128;

    /// <summary>The cells one map pixel to the right covers: (1/32, -1/32, 0).</summary>
    public static Vector3 HorizontalAxis { get; } = new(1f / CellWidth, -1f / CellWidth, 0);

    /// <summary>The cells one map pixel down covers: (1/16, 1/16, 0).</summary>
    public static Vector3 VerticalAxis { get; } = new(1f / CellHeight, 1f / CellHeight, 0);

    /// <summary>The coordinate space of a level's map (see the type remarks).</summary>
    /// <param name="stem">The level's stem.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string stem)
    {
        return new MapCoordinateSpace(OblivionMobileWorldIds.Level(stem), null, Units, Vector3.Zero, HorizontalAxis,
            VerticalAxis);
    }

    /// <summary>The map point of a grid position in cells.</summary>
    /// <param name="u">The position along the i axis, in cells.</param>
    /// <param name="v">The position along the j axis, in cells.</param>
    /// <returns>((u - v) * 16, (u + v) * 8).</returns>
    public static MapPoint FromCell(double u, double v)
    {
        return new MapPoint((u - v) * HalfCellWidth, (u + v) * HalfCellHeight);
    }

    /// <summary>The grid position in cells of a map point, the inverse of <see cref="FromCell" />.</summary>
    /// <param name="point">The map point.</param>
    /// <returns>(x / 32 + y / 16, y / 16 - x / 32).</returns>
    public static (double U, double V) ToCell(MapPoint point)
    {
        return (point.X / CellWidth + point.Y / CellHeight, point.Y / CellHeight - point.X / CellWidth);
    }

    /// <summary>The map point at the center of cell (i, j): ((i - j) * 16, (i + j) * 8 + 8).</summary>
    /// <param name="i">The column.</param>
    /// <param name="j">The row.</param>
    /// <returns>The point.</returns>
    public static MapPoint CellCenter(int i, int j)
    {
        return FromCell(i + 0.5, j + 0.5);
    }

    /// <summary>The box of cell (i, j)'s diamond, the rectangle its tile art is blitted from before its draw offset.</summary>
    /// <param name="i">The column.</param>
    /// <param name="j">The row.</param>
    /// <returns>((i - j) * 16 - 16, (i + j) * 8, 32, 16).</returns>
    public static MapRectangle CellBox(int i, int j)
    {
        var (x, y) = OblivionMobileIsometric.CellOrigin(i, j);
        return new MapRectangle(x, y, CellWidth, CellHeight);
    }

    /// <summary>The four vertices of cell (i, j)'s diamond: top, right, bottom, left.</summary>
    /// <param name="i">The column.</param>
    /// <param name="j">The row.</param>
    /// <returns>The vertices.</returns>
    public static MapPoint[] Diamond(int i, int j)
    {
        return [FromCell(i, j), FromCell(i + 1, j), FromCell(i + 1, j + 1), FromCell(i, j + 1)];
    }

    /// <summary>The box of a grid's diamonds: (-16 H, 0, 16 (W + H), 8 (W + H)).</summary>
    /// <param name="width">The grid width (cells along i).</param>
    /// <param name="height">The grid height (cells along j).</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle GridBounds(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new MapRectangle(-(double)HalfCellWidth * height, 0, (double)HalfCellWidth * (width + height),
            (double)HalfCellHeight * (width + height));
    }

    /// <summary>The cell under a map point, or false off a grid of the given size.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="width">The grid width.</param>
    /// <param name="height">The grid height.</param>
    /// <param name="i">The column on success.</param>
    /// <param name="j">The row on success.</param>
    /// <returns>True when the point lies on the grid; a point on a shared edge belongs to the higher-numbered cell.</returns>
    public static bool TryGetCell(MapPoint point, int width, int height, out int i, out int j)
    {
        i = -1;
        j = -1;
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            return false;
        }

        var (u, v) = ToCell(point);
        var column = Math.Floor(u);
        var row = Math.Floor(v);
        if (column < 0 || row < 0 || column >= width || row >= height)
        {
            return false;
        }

        i = (int)column;
        j = (int)row;
        return true;
    }

    /// <summary>The engine world position of cell (i, j)'s corner, 128 units a cell.</summary>
    /// <param name="i">The column.</param>
    /// <param name="j">The row.</param>
    /// <returns>(128 i, 128 j).</returns>
    public static (int X, int Y) WorldCorner(int i, int j)
    {
        return (i * WorldUnitsPerCell, j * WorldUnitsPerCell);
    }

    /// <summary>
    ///     The map point of an engine world position: ((x - y) >> 3, (x + y) >> 4), the engine's own projection with its
    ///     arithmetic shifts, so a cell's corner (128 i, 128 j) lands on <see cref="FromCell" /> (i, j).
    /// </summary>
    /// <param name="x">The world x, engine units.</param>
    /// <param name="y">The world y, engine units.</param>
    /// <returns>The map point.</returns>
    public static MapPoint FromWorld(int x, int y)
    {
        return new MapPoint((x - y) >> 3, (x + y) >> 4);
    }
}

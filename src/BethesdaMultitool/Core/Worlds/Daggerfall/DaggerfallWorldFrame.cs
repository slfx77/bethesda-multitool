using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The frames of the Daggerfall world documents: the world map's (map pixels, no 3D view) and each dungeon's, which its
///     map document and its scene document share, so a focus moves between the dungeon's 2D and 3D views
///     (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>World map.</b> Map units are MAPS.BSA's map pixels (<see cref="MapPixelUnits" />): map (x, y) lies in map pixel
///         (floor x, floor y), the pixel WOODS.WLD's heightmap stores at (x, y) and the PAK overlays at column x + 1 of row y
///         (row 0 first, as stored), and the pixel a location's <c>MapPixelX</c> and <c>MapPixelY</c> name (the latter is 499
///         minus MAPTABLE's latitude / 128, latitude counting up from the bottom row). The overlays' column shift is
///         FALL.EXE's own (1.07): its climate lookup sub_2010f (0x20125..0x20128) and its region lookup sub_20089
///         (0x2009F..0x200A2, which walks POLITIC.PAK) both pass the 1-based column (X &gt;&gt; 15) + 2 to the run walk
///         sub_201b8, whose first subtraction makes 1 the first run, so map pixel column x reads the 0-based stored column
///         x + 1 (docs/formats/daggerfall-fall-exe-rmb-names-20261008.md, verifier correction 3, reads the climate lookup's
///         column the same way) and stored column 0 is never read for an X of 0 or more, every location's. An overlay
///         therefore lies at <see cref="OverlayBounds" />, its stored column 0 one map pixel west of the world. Measured on
///         retail (the map-marker investigation's verifier, TestOutput/owner-notes-20261021/daggerfall-markers/verify v18
///         and v23, reproduced by TestOutput/daggerfall-map-colors-20261021/receipts/pak_columns.py): POLITIC.PAK holds
///         region + 128 at column x + 1 of 15,248 of the 15,251 locations' pixels (near misses: column x 14,960, x + 2
///         15,009, x - 1 14,724); WOODS.WLD's height is at least 3 under 15,247 of them at column x (x + 1 15,154, x - 1
///         15,094); with the rows flipped the political value is scattered and 4,431 locations fall on height below 3. The
///         edge columns cannot say which column is the extra one: stored columns 0 to 2 hold the sea on every row of both
///         files, so column 0 equals column 1 trivially, and column 1,000 holds land that differs from column 999 on 3 rows
///         of CLIMATE.PAK and 1 of POLITIC.PAK, as neighboring land columns do
///         (TestOutput/daggerfall-map-colors-20261021/receipts/review_pak_edges.py). A location is placed at the center of
///         its pixel: the game keys a location by its pixel (WorldPixelId = y x 1000 + x; no two retail locations share
///         one), and where MAPTABLE's seven finer longitude and latitude bits put it inside the pixel is not established.
///         The world map carries no mapping into a 3D frame: no world scene exists. An install whose WOODS.WLD declares
///         and tiles to another size (<see cref="DaggerfallWorldDimensions" />: the 1996 demos' 28 x 25) is drawn in
///         that frame: its heightmap at (0, 0, W, H), its overlays at <see cref="OverlayBoundsOf" /> and a location's
///         row H - 1 minus its latitude / 128. The map-pixel grid (<see cref="WorldGrid" />) is bounded to the
///         heightmap's W x H pixels, so the overlays' extra stored column at x = -1 gets no grid line or label.
///     </para>
///     <para>
///         <b>Dungeon scene.</b> The scene document is the dungeon scene reader's frame (<see cref="DaggerfallSceneUnits" />):
///         native units (block units x 256), the engine's native frame (+X right, +Y down, +Z forward, block units) mapped by
///         Q = diag(1, -1, -1) with the block's far z edge at 0, so an object at block position (x, y, z) in the slot at grid
///         (X, Z) is the document point 256 (x + 2,048 X, -y, 2,048 - z - 2,048 Z) (RE-26, FALL.EXE).
///     </para>
///     <para>
///         <b>Dungeon map.</b> Map units are block units (<see cref="BlockUnits" />): map (x, y) is the engine position
///         (x, 2,048 - z) with the grid offset folded in, that is map x = x + 2,048 X and map y = 2,048 - z - 2,048 Z, so
///         <c>MapCoordinateSpace(dungeon, null, BlockUnits, (0, 0, 0), (256, 0, 0), (0, 0, 256))</c> maps map (x, y) to the
///         document point (256 x, 0, 256 y), whose plane normal, cross(vertical, horizontal), is +Y. Map +X is native +x and
///         map up is native +z: FALL.EXE displays its native frame right-handed (RE-26; the mode 13h top-left raster is the
///         one inferred link), so this top view, camera right +x and camera up +z looking down +Y, is not mirrored. Grid cell
///         (X, Z), the MAPS.BSA slot's own numbers, is the square (2,048 X, -2,048 Z, 2,048, 2,048). Compass north is not
///         established for either frame (FALL.EXE's compass was not read).
///     </para>
/// </remarks>
internal static class DaggerfallWorldFrame
{
    /// <summary>The world map's unit identifier: one MAPS.BSA map pixel.</summary>
    public const string MapPixelUnits = "daggerfall.map-pixel";

    /// <summary>The dungeon map's unit identifier: one block unit (256 native mesh units).</summary>
    public const string BlockUnits = "daggerfall.block-unit";

    /// <summary>Document (native) units per block unit.</summary>
    public const float NativeUnitsPerBlockUnit = DaggerfallSceneUnits.NativeUnitsPerBlockUnit;

    /// <summary>The side of one dungeon block in block units, the grid step.</summary>
    public const double BlockSide = DaggerfallSceneUnits.BlockSide;

    /// <summary>Map pixels the world map's default location frame extends on every side of the location's pixel.</summary>
    public const double LocationFramePadding = 12;

    /// <summary>Map pixels a region's default frame extends on every side of its locations' pixels.</summary>
    public const double RegionFramePadding = 4;

    /// <summary>World up in a dungeon scene: document +Y.</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The ground-plane direction toward a dungeon map's top: document -Z, native +z.</summary>
    public static Vector3 MapUp => -Vector3.UnitZ;

    /// <summary>The world map's coordinate space (no 3D mapping).</summary>
    public static MapCoordinateSpace WorldCoordinates { get; } =
        new(DaggerfallWorldIds.World, null, MapPixelUnits);

    /// <summary>
    ///     Where a PAK overlay's 1,001 x 500 pixels lie on the world map: (-1, 0, 1,001, 500), stored column c over map pixel
    ///     column c - 1 (see the type remarks), so its stored column 0, the one FALL.EXE never reads for a location, lies one
    ///     map pixel west of the world.
    /// </summary>
    public static MapRectangle OverlayBounds { get; } = OverlayBoundsOf(DaggerfallWorldDimensions.Retail);

    /// <summary>
    ///     The world map's bounds: the overlays' rectangle (<see cref="OverlayBounds" />), which holds the heightmap's
    ///     1,000 x 500 map pixels at (0, 0) and every location.
    /// </summary>
    public static MapRectangle WorldBounds => OverlayBounds;

    /// <summary>
    ///     Where a PAK overlay of a world lies on its map: (-1, 0, W + 1, H), as <see cref="OverlayBounds" /> places
    ///     retail's (the 1996 demos' 28 x 25 world: (-1, 0, 29, 25)).
    /// </summary>
    /// <param name="dimensions">The world's size.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle OverlayBoundsOf(DaggerfallWorldDimensions dimensions)
    {
        return new MapRectangle(-1, 0, dimensions.PakWidth, dimensions.Height);
    }

    /// <summary>
    ///     A world map's bounds: its overlays' rectangle (<see cref="OverlayBoundsOf" />), which holds the heightmap's
    ///     W x H map pixels at (0, 0) and every location.
    /// </summary>
    /// <param name="dimensions">The world's size.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle WorldBoundsOf(DaggerfallWorldDimensions dimensions)
    {
        return OverlayBoundsOf(dimensions);
    }

    /// <summary>
    ///     The map-pixel grid of a world map, numbered as MAPS.BSA numbers its pixels and bounded to the world's W x H
    ///     pixels (0, 0, W, H), the heightmap's. The overlays' stored column 0 over map column -1
    ///     (<see cref="OverlayBoundsOf" />) is no map pixel: views draw no grid line or label west of x = 0, and
    ///     <see cref="MapGrid.Contains" /> is false there.
    /// </summary>
    /// <param name="dimensions">The world's size: retail's 1,000 x 500, the 1996 demos' 28 x 25.</param>
    /// <returns>The grid.</returns>
    public static MapGrid WorldGrid(DaggerfallWorldDimensions dimensions)
    {
        return new MapGrid(new MapPoint(0, 0), 1, 1,
            cellBounds: new MapGridCellRange(0, 0, dimensions.Width, dimensions.Height));
    }

    /// <summary>A location's marker position: the center of its map pixel.</summary>
    /// <param name="location">The location.</param>
    /// <returns>(MapPixelX + 0.5, MapPixelY + 0.5).</returns>
    public static MapPoint LocationPoint(DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return new MapPoint(location.MapPixelX + 0.5, location.MapPixelY + 0.5);
    }

    /// <summary>The world map rectangle a location entry opens on: its pixel, padded.</summary>
    /// <param name="location">The location.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle LocationFrame(DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return Padded(location.MapPixelX, location.MapPixelY, location.MapPixelX + 1, location.MapPixelY + 1,
            LocationFramePadding);
    }

    /// <summary>The world map rectangle a region entry opens on: its locations' pixels, padded; null without locations.</summary>
    /// <param name="region">The region.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? RegionFrame(DaggerfallRegion region)
    {
        ArgumentNullException.ThrowIfNull(region);
        if (region.Locations.Count == 0)
        {
            return null;
        }

        int left = int.MaxValue, top = int.MaxValue, right = int.MinValue, bottom = int.MinValue;
        foreach (var location in region.Locations)
        {
            left = Math.Min(left, location.MapPixelX);
            top = Math.Min(top, location.MapPixelY);
            right = Math.Max(right, location.MapPixelX + 1);
            bottom = Math.Max(bottom, location.MapPixelY + 1);
        }

        return Padded(left, top, right, bottom, RegionFramePadding);
    }

    /// <summary>The coordinate space of a dungeon's map and scene documents (see the type remarks).</summary>
    /// <param name="documentId">The dungeon document's identity.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace DungeonCoordinates(string documentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return new MapCoordinateSpace(documentId, null, BlockUnits, Vector3.Zero,
            new Vector3(NativeUnitsPerBlockUnit, 0, 0), new Vector3(0, 0, NativeUnitsPerBlockUnit));
    }

    /// <summary>The dungeon map point of an object's block position in the slot at a grid cell.</summary>
    /// <param name="x">The object's X in block units.</param>
    /// <param name="z">The object's Z in block units.</param>
    /// <param name="gridX">The slot's grid column.</param>
    /// <param name="gridZ">The slot's grid row.</param>
    /// <returns>(x + 2,048 X, 2,048 - z - 2,048 Z).</returns>
    public static MapPoint DungeonPoint(int x, int z, int gridX, int gridZ)
    {
        return new MapPoint(x + BlockSide * gridX, BlockSide - z - BlockSide * gridZ);
    }

    /// <summary>The height (block units, positive up) of an object's block Y (positive down).</summary>
    /// <param name="y">The stored Y.</param>
    /// <returns>-y.</returns>
    public static double Height(int y)
    {
        return -(double)y;
    }

    /// <summary>The dungeon document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in block units, positive up.</param>
    /// <returns>(256 x, 256 height, 256 y).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return new Vector3((float)(point.X * NativeUnitsPerBlockUnit), (float)(height * NativeUnitsPerBlockUnit),
            (float)(point.Y * NativeUnitsPerBlockUnit));
    }

    /// <summary>The dungeon map point under a document position.</summary>
    /// <param name="x">The document X.</param>
    /// <param name="z">The document Z.</param>
    /// <returns>(x / 256, z / 256).</returns>
    public static MapPoint FromDocument(double x, double z)
    {
        return new MapPoint(x / NativeUnitsPerBlockUnit, z / NativeUnitsPerBlockUnit);
    }

    /// <summary>The dungeon map rectangle of the block in the slot at a grid cell.</summary>
    /// <param name="gridX">The grid column.</param>
    /// <param name="gridZ">The grid row.</param>
    /// <returns>The square (2,048 X, -2,048 Z, 2,048, 2,048).</returns>
    public static MapRectangle BlockBounds(int gridX, int gridZ)
    {
        return new MapRectangle(BlockSide * gridX, -BlockSide * gridZ, BlockSide, BlockSide);
    }

    /// <summary>The dungeon block grid: one cell per block, labeled with the MAPS.BSA slot's (X, Z).</summary>
    /// <returns>The grid (origin (0, 2,048), rows inverted).</returns>
    public static MapGrid DungeonGrid()
    {
        return new MapGrid(new MapPoint(0, BlockSide), BlockSide, BlockSide, invertRows: true);
    }

    /// <summary>The smallest rectangle holding every block of a dungeon's slots, or null without one.</summary>
    /// <param name="cells">The used slots' grid cells.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? BlocksBounds(IEnumerable<(int X, int Z)> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        double left = double.PositiveInfinity, top = double.PositiveInfinity;
        double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
        foreach (var (x, z) in cells)
        {
            var block = BlockBounds(x, z);
            left = Math.Min(left, block.X);
            top = Math.Min(top, block.Y);
            right = Math.Max(right, block.X + block.Width);
            bottom = Math.Max(bottom, block.Y + block.Height);
        }

        return double.IsFinite(left) ? new MapRectangle(left, top, right - left, bottom - top) : null;
    }

    private static MapRectangle Padded(double left, double top, double right, double bottom, double padding)
    {
        return new MapRectangle(left - padding, top - padding, right - left + 2 * padding,
            bottom - top + 2 * padding);
    }
}

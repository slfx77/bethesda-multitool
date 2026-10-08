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
///         (floor x, floor y), the pixel WOODS.WLD's heightmap and the PAK overlays store at (x, y) (row 0 first, as stored)
///         and the pixel a location's <c>MapPixelX</c> and <c>MapPixelY</c> name (the latter is 499 minus MAPTABLE's latitude
///         / 128, latitude counting up from the bottom row). Measured on retail
///         (<c>receipts/dagger_census.json</c>, <c>receipts/dagger_overlay_controls.json</c>): POLITIC.PAK holds region + 128
///         at 14,960 of the 15,251 locations' pixels, and WOODS.WLD's height is at least 3 under 15,247 of them; with the rows
///         flipped the political value is scattered and 4,431 locations fall on height below 3. A location is placed at the
///         center of its pixel: the game keys a location by its pixel (WorldPixelId = y x 1000 + x; no two retail locations
///         share one), and where MAPTABLE's seven finer longitude and latitude bits put it inside the pixel is not
///         established. The world map carries no mapping into a 3D frame: no world scene exists.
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
    ///     The world map's bounds: the PAK overlays' 1,001 x 500 pixels, one column wider than the heightmap's 1,000 (the
    ///     overlays' last column is the format's own repeat).
    /// </summary>
    public static MapRectangle WorldBounds { get; } = new(0, 0, DaggerfallPakFile.Width, DaggerfallPakFile.Height);

    /// <summary>The map-pixel grid of the world map, numbered as MAPS.BSA numbers its pixels.</summary>
    /// <returns>The grid.</returns>
    public static MapGrid WorldGrid()
    {
        return new MapGrid(new MapPoint(0, 0), 1, 1);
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

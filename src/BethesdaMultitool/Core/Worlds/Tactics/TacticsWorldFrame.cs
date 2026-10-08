using System.Numerics;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>
///     The frame of a Fallout Tactics mission map: the game's own isometric screen at the game's own pixel scale, in which
///     every map coordinate is computed by the projection read off BOS.exe (<see cref="TacticsIsometricProjection" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Map units</b> are <see cref="Units" />, one pixel of the game's screen before any downscaling: a tile-unit point
///         (x, height y, z) sits at map (6 (x - z), round(-3 x - 3 z - 7.5 y)), map +X running to the screen's right and map
///         +Y down the screen, exactly as BOS.exe computes a screen position (<c>FUN_0044de60</c>, <c>FUN_00704800</c>,
///         round-half-even). This is the only frame in which the classic 2D pane's picture
///         (<see cref="TacticsMissionLevel2DSource" />, the game's own tile art composited far to near) is an axis-aligned image,
///         so it is placed as it is drawn, with no resampling. Tile units cannot be map units: a screen point is the image of
///         a whole line of tile-unit points (height is folded into screen y), so no map point names one tile-unit position;
///         every marker's inspection gives its tile-unit position from the decoded record instead.
///     </para>
///     <para>
///         <b>Orientation.</b> The map is the game's view by construction: the projection's two constants are the only values
///         BOS.exe ever writes to the projection object (<see cref="TacticsIsometricProjection" />), and far-to-near painter
///         order is what renders the Brahmin Wood compound with intact walls. A larger x + z lies higher on the map. Which
///         way is north is not established (no compass of the game's has been read); nothing here names one.
///     </para>
///     <para>
///         <b>No 3D link.</b> Fallout Tactics is a two-dimensional game here (<c>GameProfile.WorldDimensions</c>): the frame
///         carries no world mapping (<see cref="MapCoordinateSpace.HasWorldMapping" /> is false), so no scene shares it.
///     </para>
///     <para>
///         <b>The grid.</b> A mission files its tiles in regions of <see cref="TacticsMissionWorld.RegionSize" /> tile units a
///         side (<see cref="TacticsMissionWorld.RegionIndexOf" />, exact on 2,733,005 of 2,733,005 retail instances); the
///         region lattice projects to a lattice of 3,072 by 1,536-pixel diamonds, which an axis-aligned
///         <see cref="MapGrid" /> cannot describe, so it is drawn as lines (<see cref="RegionLines" />) on the plane of the
///         mission's most common floor top (<see cref="ReferenceHeight" />): a floor tile's art is the projected top face of
///         its bounding box (measured on mission01: 10,684 of its 12,590 (6, 1, 6) floor tiles carry the image rectangle
///         (-36, -43, 37, -6), the face at height Y + 1 within a pixel and a half), and entities stand on that face (a
///         placed actor's frame height 32 quarter units is 128, over floors at 127). Anything at another height is drawn
///         7.5 pixels per tile unit above or below the lattice, as the game draws it.
///     </para>
/// </remarks>
internal static class TacticsWorldFrame
{
    /// <summary>The map unit: one pixel of the game's screen at the projection's own scale.</summary>
    public const string Units = "tactics.screen-pixel";

    /// <summary>The map coordinates of a mission's document: its own identity, screen pixels, no world mapping.</summary>
    /// <param name="entryId">The mission entry's identity.</param>
    /// <returns>The coordinates.</returns>
    public static MapCoordinateSpace Coordinates(string entryId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return new MapCoordinateSpace(entryId, null, Units);
    }

    /// <summary>The map point of an integer tile-unit point (a tile instance's origin, a region corner).</summary>
    /// <param name="x">Tile-unit x.</param>
    /// <param name="y">Height in tile units.</param>
    /// <param name="z">Tile-unit z.</param>
    /// <returns>The map point.</returns>
    public static MapPoint Project(int x, int y, int z)
    {
        var (screenX, screenY) = TacticsIsometricProjection.Project(x, y, z);
        return new MapPoint(screenX, screenY);
    }

    /// <summary>The map point of a fractional tile-unit point (an entity's position, a zone's corner).</summary>
    /// <param name="position">(x, height, z) in tile units.</param>
    /// <returns>The map point.</returns>
    public static MapPoint Project(Vector3 position)
    {
        return new MapPoint(TacticsIsometricProjection.ScreenX(position.X, position.Z),
            TacticsIsometricProjection.ScreenY(position.X, position.Y, position.Z));
    }

    /// <summary>
    ///     The map rectangle the classic pane's picture covers: its left and top edges at the game's scale, and its pixel size
    ///     times the integer divisor it was downscaled by (raster pixel (u, v) covers screen pixels
    ///     [left + u d, left + (u + 1) d) by [top + v d, top + (v + 1) d)).
    /// </summary>
    /// <param name="picture">The mission's 2D source.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle PictureBounds(TacticsMissionLevel2DSource picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return new MapRectangle(picture.Left, picture.Top, (double)picture.Width * picture.Divisor,
            (double)picture.Height * picture.Divisor);
    }

    /// <summary>
    ///     The height the region lattice is drawn at: the most common top (<see cref="TacticsTileInstance.Y2" />) of the
    ///     mission's floor tiles, the lower on a tie; 0 for a mission without floor tiles.
    /// </summary>
    /// <param name="world">The mission world.</param>
    /// <returns>The height in tile units.</returns>
    public static int ReferenceHeight(TacticsMissionWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var counts = new Dictionary<int, int>();
        foreach (var tile in world.Instances.Where(tile => world.TileHeaders[tile.TileIndex].Type == TacticsTileType.Floor))
        {
            counts[tile.Y2] = counts.GetValueOrDefault(tile.Y2) + 1;
        }

        return counts.Count == 0
            ? 0
            : counts.OrderByDescending(static pair => pair.Value).ThenBy(static pair => pair.Key).First().Key;
    }

    /// <summary>The column and row of a region (x-major over the region grid, as the mission files it).</summary>
    /// <param name="world">The mission world.</param>
    /// <param name="index">The region index.</param>
    /// <returns>The column (along x) and row (along z), counted from the grid's origin.</returns>
    public static (int Column, int Row) RegionCell(TacticsMissionWorld world, int index)
    {
        ArgumentNullException.ThrowIfNull(world);
        return (index % world.RegionsX, index / world.RegionsX);
    }

    /// <summary>The tile-unit corner of a region with the least x and z.</summary>
    /// <param name="world">The mission world.</param>
    /// <param name="column">The region's column.</param>
    /// <param name="row">The region's row.</param>
    /// <returns>(x, z) in tile units.</returns>
    public static (int X, int Z) RegionCorner(TacticsMissionWorld world, int column, int row)
    {
        ArgumentNullException.ThrowIfNull(world);
        return ((world.RegionOriginX + column) * TacticsMissionWorld.RegionSize,
            (world.RegionOriginZ + row) * TacticsMissionWorld.RegionSize);
    }

    /// <summary>The map point of a region's center on the lattice's plane.</summary>
    /// <param name="world">The mission world.</param>
    /// <param name="index">The region index.</param>
    /// <param name="height">The lattice height (<see cref="ReferenceHeight" />).</param>
    /// <returns>The map point.</returns>
    public static MapPoint RegionCenter(TacticsMissionWorld world, int index, int height)
    {
        var (column, row) = RegionCell(world, index);
        var (x, z) = RegionCorner(world, column, row);
        const int Half = TacticsMissionWorld.RegionSize / 2;
        return Project(x + Half, height, z + Half);
    }

    /// <summary>
    ///     The region grid's boundary lines on the plane at <paramref name="height" />: one line of constant x per column
    ///     edge and one of constant z per row edge, each spanning the whole grid.
    /// </summary>
    /// <param name="world">The mission world.</param>
    /// <param name="height">The lattice height.</param>
    /// <param name="stroke">The line color.</param>
    /// <returns>(regions along x + 1) + (regions along z + 1) two-point polylines.</returns>
    public static IReadOnlyList<MapShape> RegionLines(TacticsMissionWorld world, int height, Vector4 stroke)
    {
        ArgumentNullException.ThrowIfNull(world);
        var (x0, z0) = RegionCorner(world, 0, 0);
        var (x1, z1) = RegionCorner(world, world.RegionsX, world.RegionsZ);
        var lines = new List<MapShape>(world.RegionsX + world.RegionsZ + 2);
        for (var column = 0; column <= world.RegionsX; column++)
        {
            var x = x0 + column * TacticsMissionWorld.RegionSize;
            lines.Add(new MapShape(MapShapeKind.Polyline, [Project(x, height, z0), Project(x, height, z1)], stroke));
        }

        for (var row = 0; row <= world.RegionsZ; row++)
        {
            var z = z0 + row * TacticsMissionWorld.RegionSize;
            lines.Add(new MapShape(MapShapeKind.Polyline, [Project(x0, height, z), Project(x1, height, z)], stroke));
        }

        return lines;
    }

    /// <summary>The region holding a tile-unit point, or false for a point outside the region grid.</summary>
    /// <param name="world">The mission world.</param>
    /// <param name="x">Tile-unit x.</param>
    /// <param name="z">Tile-unit z.</param>
    /// <param name="column">The region's column on success.</param>
    /// <param name="row">The region's row on success.</param>
    /// <returns>True inside the grid.</returns>
    public static bool TryGetRegion(TacticsMissionWorld world, double x, double z, out int column, out int row)
    {
        ArgumentNullException.ThrowIfNull(world);
        column = (int)Math.Floor(x / TacticsMissionWorld.RegionSize) - world.RegionOriginX;
        row = (int)Math.Floor(z / TacticsMissionWorld.RegionSize) - world.RegionOriginZ;
        return column >= 0 && column < world.RegionsX && row >= 0 && row < world.RegionsZ;
    }

    /// <summary>A zone's box in tile units (the stored quarter units times <see cref="TacticsWorldEntity.UnitsPerFrameUnit" />).</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The low and high corners.</returns>
    public static (Vector3 Minimum, Vector3 Maximum) ZoneBox(TacticsWorldZone zone)
    {
        return (zone.Minimum * TacticsWorldEntity.UnitsPerFrameUnit, zone.Maximum * TacticsWorldEntity.UnitsPerFrameUnit);
    }

    /// <summary>
    ///     The map outline of a zone's floor face (its box at the box's least height), corner by corner, or empty when the
    ///     face has no extent along x or z.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <returns>Four map points, or none.</returns>
    public static IReadOnlyList<MapPoint> ZoneFloor(TacticsWorldZone zone)
    {
        var (minimum, maximum) = ZoneBox(zone);
        if (maximum.X <= minimum.X || maximum.Z <= minimum.Z)
        {
            return [];
        }

        return
        [
            Project(new Vector3(minimum.X, minimum.Y, minimum.Z)), Project(new Vector3(maximum.X, minimum.Y, minimum.Z)),
            Project(new Vector3(maximum.X, minimum.Y, maximum.Z)), Project(new Vector3(minimum.X, minimum.Y, maximum.Z))
        ];
    }

    /// <summary>The map point of the center of a zone's floor face.</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The map point.</returns>
    public static MapPoint ZoneCenter(TacticsWorldZone zone)
    {
        var (minimum, maximum) = ZoneBox(zone);
        return Project(new Vector3((minimum.X + maximum.X) / 2, minimum.Y, (minimum.Z + maximum.Z) / 2));
    }
}

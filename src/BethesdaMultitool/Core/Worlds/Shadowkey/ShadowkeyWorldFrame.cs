using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The one frame a Shadowkey zone's map document and scene document share, so a focus moves between the 2D and 3D
///     views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> The scene document is the zone reader's frame (<see cref="ShadowkeyModelUnits" />,
///         <c>bmt.shadowkey.zone</c>): mesh units, 256 a tile, +Z up. Tile corner (x, y) is the document point
///         (256 x, 256 y, height) with the <c>.zcp</c> height raw (8.8 tiles, so already mesh units), and an <c>.ent</c>
///         placement's marker stands at its raw 24.8 position (RawX, RawY); its mesh origin is drawn at height
///         RawZ - 64 (0x10057190). Both are exact integers, so the one composed instance is placed with the identity
///         transform.
///     </para>
///     <para>
///         <b>Map.</b> Map units are the same mesh units, and a map point (x, y) is the document point (x, -y, 0):
///         <c>MapCoordinateSpace(zone, null, Units, (0, 0, 0), (1, 0, 0), (0, -1, 0))</c>, whose plane normal,
///         cross(vertical, horizontal), is +Z, world up. Grid column c spans map x from 256 c to 256 (c + 1) and grid row r
///         map y from -256 (r + 1) to -256 r, so row 0 lies along the map's bottom edge and the zone covers the map rectangle
///         (0, -256 H, 256 W, 256 H). The cell grid is laid with inverted rows (<see cref="MapGrid.InvertRows" />), so its
///         labels and the cursor readout print the zone's own (column, row). This is the World tab's canvas convention for a
///         +Z-up world, (X, -Y).
///     </para>
///     <para>
///         <b>Orientation.</b> The map is the view from above of the scene as the shared renderer draws the zone reader's
///         document, right-handed: map +X is document +X and the map's top is document +Y. The game shows a zone this way
///         round, read from <c>6r51.app</c> 2026-10-26: its zone camera 0x10073760 is a proper rotation of (x, height, row)
///         (determinant +1; a mirrored camera draws none of the faces the game draws), so the document's (x, row, height),
///         +Z up and right-handed, is the game's picture unmirrored (<see cref="ShadowkeyModelUnits.ZoneBasisEvidence" />).
///         The placements' x mirror is read (0x10073A70, 2026-10-27) and applied by the mesh reader
///         (<see cref="ShadowkeyRecordHandedness" />); compass north is still open. The classic 2D
///         pane draws grid row 0 at the top of its picture, so this map is that picture turned upside down, which is what
///         keeps it the top view of the 3D scene.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldFrame
{
    /// <summary>The map-unit identifier: Shadowkey's mesh unit, 1/256 of a tile (1/512 m, Assumed).</summary>
    public const string Units = "shadowkey.mesh-unit";

    /// <summary>Mesh units per tile (<see cref="ShadowkeyModelUnits.UnitsPerTile" />).</summary>
    public const int UnitsPerTile = ShadowkeyModelUnits.UnitsPerTile;

    /// <summary>World up: document +Z.</summary>
    public static Vector3 WorldUp => Vector3.UnitZ;

    /// <summary>The ground-plane direction toward the map's top: document +Y.</summary>
    public static Vector3 MapUp => Vector3.UnitY;

    /// <summary>The map's vertical axis in the document: one map unit down the map is one unit along document -Y.</summary>
    public static Vector3 VerticalAxis { get; } = new(0, -1, 0);

    /// <summary>The coordinate space of a zone's documents (see the type remarks).</summary>
    /// <param name="stem">The zone's file stem.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string stem)
    {
        return new MapCoordinateSpace(ShadowkeyWorldIds.Zone(stem), null, Units, Vector3.Zero, Vector3.UnitX,
            VerticalAxis);
    }

    /// <summary>The map point of a raw 24.8 position (an <c>.ent</c> placement or a <c>.pth</c> point).</summary>
    /// <param name="rawX">The raw x, in mesh units.</param>
    /// <param name="rawY">The raw y, in mesh units.</param>
    /// <returns>The point (rawX, -rawY).</returns>
    public static MapPoint FromRaw(double rawX, double rawY)
    {
        return new MapPoint(rawX, -rawY);
    }

    /// <summary>The map point of a tile position.</summary>
    /// <param name="tileX">The x in tiles.</param>
    /// <param name="tileY">The y in tiles.</param>
    /// <returns>The point (256 x, -256 y).</returns>
    public static MapPoint FromTile(double tileX, double tileY)
    {
        return new MapPoint(tileX * UnitsPerTile, -tileY * UnitsPerTile);
    }

    /// <summary>The document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in mesh units, positive up.</param>
    /// <returns>(x, -y, height).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return new Vector3((float)point.X, (float)-point.Y, (float)height);
    }

    /// <summary>The map rectangle a zone's grid covers.</summary>
    /// <param name="width">The grid width in tiles.</param>
    /// <param name="height">The grid height in tiles.</param>
    /// <returns>The rectangle (0, -256 H, 256 W, 256 H).</returns>
    public static MapRectangle ZoneBounds(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        return new MapRectangle(0, -(double)UnitsPerTile * height, (double)UnitsPerTile * width,
            (double)UnitsPerTile * height);
    }

    /// <summary>The map rectangle of one grid cell.</summary>
    /// <param name="column">The cell column.</param>
    /// <param name="row">The cell row.</param>
    /// <returns>The square (256 c, -256 (r + 1), 256, 256).</returns>
    public static MapRectangle CellBounds(int column, int row)
    {
        return new MapRectangle((double)UnitsPerTile * column, -(double)UnitsPerTile * (row + 1), UnitsPerTile,
            UnitsPerTile);
    }

    /// <summary>
    ///     The map rectangle a trigger covers in the game's frame (2026-10-28, docs/formats/shadowkey-6r51-script-state-20261028.md
    ///     R15): InitLevel's <c>.zon</c> loader stores the row as (x0, H - y0, x1, H - y1), H the <c>.zmp</c>'s grid height
    ///     (0x100255EC, 0x10025670), and the per-frame test 0x1001B260 is x0 &lt;= column &lt; x1 and H - y1 &lt;= row &lt;
    ///     H - y0 of the player's cell; so the rectangle is columns [X0, X1) and rows [H - Y1, H - Y0). Null when it holds no
    ///     cell (X1 &lt;= X0 or Y1 &lt;= Y0; no retail row). Control (the verifier's, confirmed): over 46 arrivals the
    ///     arrival's cell lies a median 2.1 tiles from its return exit's nearest cell as the engine tests it, 92.7 as the
    ///     stored rows read inclusive and unflipped; the staging run's point-to-area measurement over 47 (the Bucket-B pin)
    ///     gives 1.58 against 91.87.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="gridHeight">The zone grid's height H in tiles.</param>
    /// <returns>The rectangle (256 X0, -256 (H - Y0), 256 (X1 - X0), 256 (Y1 - Y0)), or null.</returns>
    public static MapRectangle? TriggerBounds(ShadowkeyTriggerZone trigger, int gridHeight)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        if (trigger.X1 <= trigger.X0 || trigger.Y1 <= trigger.Y0)
        {
            return null;
        }

        return new MapRectangle((double)UnitsPerTile * trigger.X0, -(double)UnitsPerTile * (gridHeight - trigger.Y0),
            (double)UnitsPerTile * (trigger.X1 - trigger.X0), (double)UnitsPerTile * (trigger.Y1 - trigger.Y0));
    }

    /// <summary>The cell grid: one cell per tile, numbered as the zone numbers its columns and rows.</summary>
    /// <returns>The grid.</returns>
    public static MapGrid Grid()
    {
        return new MapGrid(new MapPoint(0, 0), UnitsPerTile, UnitsPerTile, invertRows: true);
    }

    /// <summary>The grid cell under a map point, or false off a grid of the given size.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="width">The grid width in tiles.</param>
    /// <param name="height">The grid height in tiles.</param>
    /// <param name="column">The cell column on success.</param>
    /// <param name="row">The cell row on success.</param>
    /// <returns>True when the point lies on the grid.</returns>
    public static bool TryGetCell(MapPoint point, int width, int height, out int column, out int row)
    {
        column = -1;
        row = -1;
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            return false;
        }

        var x = Math.Floor(point.X / UnitsPerTile);
        var y = Math.Floor(-point.Y / UnitsPerTile);
        if (x < 0 || y < 0 || x >= width || y >= height)
        {
            return false;
        }

        column = (int)x;
        row = (int)y;
        return true;
    }
}

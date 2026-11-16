using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The frame of the Stormhold and Dawnstar layout map: one map unit is one cell of a map's own grid, map +X east
///     and map +Y south, the hub's slot at the origin (<see cref="TravelsDungeonLayout" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Orientation, from the game.</b> A map's cell (x, y) is the engine's own: x grows past the edge a link
///         names E, y past the edge it names S. The player's facing 1 steps y - 1 and the compass draws it as N, facing
///         2 steps x + 1 (E), 3 y + 1 (S), 4 x - 1 (W), and a turn steps the facing by one, round the compass
///         (<c>javap</c>, Stormhold <c>j.class</c> and <c>e.class</c>; Dawnstar's compass table is the same), so north
///         is up and east right on this map, unmirrored.
///     </para>
///     <para>
///         <b>Slots.</b> Map m in slot (sx, sy) covers cells x 35 sx to 35 sx + 34 and y 35 sy to 35 sy + 34; the hub
///         covers cells 8 to 26 of slot (0, 0) both ways, because the engine centers it against a neighbor's 35-cell
///         edge. The 8-cell margin around the hub is no place in the game: stepping off the hub's north edge enters the
///         north neighbor's southern row directly. The document's grid (<see cref="SlotGrid" />) is the slot lattice,
///         so the cursor reads the slot under it; its numbers are unlabeled.
///     </para>
///     <para>
///         <b>One world.</b> The layout and every map's 3D scene share this frame: map point (u, v) is world point
///         (144 u, 0, 144 v), +X east, +Y up, +Z south, 144 units a cell
///         (<see cref="TravelsSceneUnits.CellUnits" />, a derived width), so a focus carries between the 2D and the 3D
///         view. Each map's model is local and its scene instance stands at its layout offset.
///     </para>
/// </remarks>
internal static class TravelsWorldFrame
{
    /// <summary>The map unit: one cell of a map's grid.</summary>
    public const string Units = "travels.cell";

    /// <summary>The cells added around a map's footprint when its entry opens.</summary>
    public const int MapFramePadding = 4;

    /// <summary>The layout's and every scene's coordinates: its own identity, cells, 144 world units a cell.</summary>
    public static MapCoordinateSpace Coordinates { get; } = new(TravelsWorldIds.Layout, null, Units, Vector3.Zero,
        new Vector3(TravelsSceneUnits.CellUnits, 0f, 0f), new Vector3(0f, 0f, TravelsSceneUnits.CellUnits));

    /// <summary>World up: +Y, which is not in the map plane (X, Z).</summary>
    public static Vector3 WorldUp => Vector3.UnitY;

    /// <summary>The slot lattice: 35-cell squares from the hub's slot corner, unlabeled.</summary>
    public static MapGrid SlotGrid { get; } = new(new MapPoint(0, 0), TravelsDungeonLayout.SlotSize,
        TravelsDungeonLayout.SlotSize, labelMinimumScale: double.PositiveInfinity);

    /// <summary>The cells a map covers, in layout cells.</summary>
    /// <param name="map">The placed map.</param>
    /// <returns>(origin x, origin y, size, size).</returns>
    public static MapRectangle Footprint(TravelsPlacedMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new MapRectangle(map.OriginX, map.OriginY, map.Size, map.Size);
    }

    /// <summary>The middle of a map's footprint.</summary>
    /// <param name="map">The placed map.</param>
    /// <returns>The point.</returns>
    public static MapPoint Center(TravelsPlacedMap map)
    {
        return Footprint(map).Center;
    }

    /// <summary>A map's footprint with <see cref="MapFramePadding" /> cells around it: what its entry frames.</summary>
    /// <param name="map">The placed map.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle Frame(TravelsPlacedMap map)
    {
        var footprint = Footprint(map);
        return new MapRectangle(footprint.X - MapFramePadding, footprint.Y - MapFramePadding,
            footprint.Width + 2 * MapFramePadding, footprint.Height + 2 * MapFramePadding);
    }

    /// <summary>The union of every placed map's footprint.</summary>
    /// <param name="layout">The placed layout.</param>
    /// <returns>The rectangle.</returns>
    /// <exception cref="ArgumentException">The layout places no map.</exception>
    public static MapRectangle Bounds(TravelsDungeonLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.Maps.Count == 0)
        {
            throw new ArgumentException("The layout places no map.", nameof(layout));
        }

        var left = layout.Maps.Min(static map => map.OriginX);
        var top = layout.Maps.Min(static map => map.OriginY);
        var right = layout.Maps.Max(static map => map.OriginX + map.Size);
        var bottom = layout.Maps.Max(static map => map.OriginY + map.Size);
        return new MapRectangle(left, top, right - left, bottom - top);
    }

    /// <summary>The layout cells a doorway's passage covers.</summary>
    /// <param name="map">The map the doorway opens.</param>
    /// <param name="doorway">The doorway.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle Passage(TravelsPlacedMap map, TravelsDoorway doorway)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(doorway);
        var cells = doorway.Passage;
        return new MapRectangle(map.OriginX + cells.X, map.OriginY + cells.Y, cells.Width, cells.Height);
    }

    /// <summary>The middle of a doorway's cell on the map's edge: where its marker stands.</summary>
    /// <param name="map">The map the doorway opens.</param>
    /// <param name="doorway">The doorway.</param>
    /// <returns>The point.</returns>
    public static MapPoint DoorwayPosition(TravelsPlacedMap map, TravelsDoorway doorway)
    {
        var passage = Passage(map, doorway);
        return doorway.Edge switch
        {
            TravelsEdge.North or TravelsEdge.West => new MapPoint(passage.X + 0.5, passage.Y + 0.5),
            TravelsEdge.South => new MapPoint(passage.X + 0.5, passage.Bottom - 0.5),
            TravelsEdge.East => new MapPoint(passage.Right - 0.5, passage.Y + 0.5),
            _ => throw new ArgumentOutOfRangeException(nameof(doorway))
        };
    }
}

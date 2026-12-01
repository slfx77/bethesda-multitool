using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>One map a scene places: its id, its cell (0, 0) at scene cell (OriginX, OriginY), and its size in cells.</summary>
/// <param name="MapId">The 1-based map id.</param>
/// <param name="OriginX">The scene column of the map's cell (0, 0).</param>
/// <param name="OriginY">The scene row of the map's cell (0, 0).</param>
/// <param name="Size">The map's width and height in cells.</param>
internal readonly record struct TravelsSnapPart(int MapId, int OriginX, int OriginY, int Size);

/// <summary>
///     The snap of a free 3D eye to the nearest place the game puts a player: the cell, among those a test accepts,
///     whose canonical eye for the eye's facing is nearest the eye in the level plane (design d20, D16; the owner's
///     "snapped to the closest position in 'Original Art'", 2026-11-30).
/// </summary>
/// <remarks>
///     <para>
///         <b>The facing</b> is <see cref="TravelsScreenPlaces.Facing" />: the level direction's larger component, a tie
///         going to north or south, pitch ignored.
///     </para>
///     <para>
///         <b>The canonical eye</b> of a cell facing k is the one Original Art's walk hands the 3D camera
///         (<see cref="TravelsSceneCamera.StartPose" />): the cell's middle less the facing's direction times
///         <see cref="TravelsSceneUnits.HalfCell" /> - <see cref="TravelsSceneCamera.BackEdgeClearance" /> (47 units),
///         compared in X and Z only (the height is ignored).
///     </para>
///     <para>
///         <b>Which cells.</b> The parts in their order (the shown map, then the maps beyond its passages west, east,
///         north and south, as <see cref="TravelsScreenPlaces.Locate" /> claims cells), each cell the test accepts. A
///         scene cell an earlier part already covers is skipped in a later part, so a snapped place is always one
///         <see cref="TravelsScreenPlaces.Locate" /> would name (the hub's corner squares, which two maps beyond
///         neighboring edges cover, belong to the x edge's map). Ties go to the earlier part, then the lower row, then
///         the lower column. Reachability is not asked: the nearest place may lie past a rock corner (a stated choice:
///         the snap is the closest in space).
///     </para>
///     <para>
///         <b>Cost.</b> Every cell of every part, one distance each: at most 5 x 35 x 35 = 6,125 for a scene.
///     </para>
/// </remarks>
internal static class TravelsGameSnap
{
    /// <summary>
    ///     The order in which the maps beyond a scene's passages claim a scene cell, here and in <see
    ///     cref="TravelsScreenPlaces.Locate" />: the x edges first, as the game's cell read past a corner of the hub.
    /// </summary>
    public static IReadOnlyList<TravelsEdge> EdgeOrder { get; } =
        [TravelsEdge.West, TravelsEdge.East, TravelsEdge.North, TravelsEdge.South];

    /// <summary>The nearest accepted place to an eye (see the type remarks), or null.</summary>
    /// <param name="parts">The scene's maps, in their claiming order.</param>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The eye's forward direction (its facing).</param>
    /// <param name="usable">Whether a map's cell (map id, x, y) is a place the caller accepts.</param>
    /// <returns>The place, or null when the eye is not finite or no cell of any part is accepted.</returns>
    /// <exception cref="ArgumentNullException">The test is null.</exception>
    public static TravelsScreenPlace? Nearest(ReadOnlySpan<TravelsSnapPart> parts, Vector3 eye, Vector3 forward,
        Func<int, int, int, bool> usable)
    {
        ArgumentNullException.ThrowIfNull(usable);
        if (!float.IsFinite(eye.X) || !float.IsFinite(eye.Z))
        {
            return null;
        }

        var facing = TravelsScreenPlaces.Facing(forward);
        var ahead = TravelsWorldSceneBuilder.Forward(facing);
        const double Back = TravelsSceneUnits.HalfCell - (double)TravelsSceneCamera.BackEdgeClearance;
        TravelsScreenPlace? best = null;
        var bestDistance = double.PositiveInfinity;
        for (var index = 0; index < parts.Length; index++)
        {
            var part = parts[index];
            for (var y = 0; y < part.Size; y++)
            {
                for (var x = 0; x < part.Size; x++)
                {
                    var u = part.OriginX + x;
                    var v = part.OriginY + y;
                    if (ClaimedEarlier(parts, index, u, v) || !usable(part.MapId, x, y))
                    {
                        continue;
                    }

                    var dx = eye.X - ((double)TravelsSceneUnits.CellUnits * u + TravelsSceneUnits.HalfCell -
                                      ahead.X * Back);
                    var dz = eye.Z - ((double)TravelsSceneUnits.CellUnits * v + TravelsSceneUnits.HalfCell -
                                      ahead.Z * Back);
                    var distance = dx * dx + dz * dz;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = new TravelsScreenPlace(part.MapId, x, y, facing);
                    }
                }
            }
        }

        return best;
    }

    /// <summary>Whether a part before the one at an index covers a scene cell.</summary>
    private static bool ClaimedEarlier(ReadOnlySpan<TravelsSnapPart> parts, int index, int u, int v)
    {
        for (var earlier = 0; earlier < index; earlier++)
        {
            var part = parts[earlier];
            if (u >= part.OriginX && u < part.OriginX + part.Size && v >= part.OriginY && v < part.OriginY + part.Size)
            {
                return true;
            }
        }

        return false;
    }
}

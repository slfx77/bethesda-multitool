using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>The markers of one Oblivion PSP zone map, by layer.</summary>
/// <param name="Links">The entrances and exits: <c>CPlayerSpawner</c> and <c>ZoneTrigger</c> entities.</param>
/// <param name="Entities">Every other placed entity.</param>
internal sealed record OblivionPspWorldMarkerSet(IReadOnlyList<MapMarker> Links, IReadOnlyList<MapMarker> Entities);

/// <summary>
///     Turns a zone's placed entities into map markers (<see cref="OblivionPspWorldLegend" />) in the zone's frame
///     (<see cref="OblivionPspWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         Every entity whose system commands carry a matrix (<see cref="OblivionPspEntity.Matrix" />) with a finite
///         position is a marker at that position seen from above, (x, z). Floor control (verifier section 4, 2007-1-31):
///         695 of 697 patrol points, 146 of 151 player spawners and 467 of 492 loot spawners stand on a zone or collision
///         triangle between 1.5 below and 0.1 above, against 25 or fewer for every mirrored or swapped near miss.
///     </para>
///     <para>
///         Labels: an entrance by its tag (the <c>CBaseBehaviour</c> name a trigger names), an exit by the zone and
///         entrance it names, any other entity by its name, else its class.
///     </para>
///     <para>
///         <b>Heading</b> (<see cref="Heading" />; psp-map-and-picking R4): atan2(at.Z, at.X) radians of the matrix's at
///         row (system command 1's third row), map (x, y) = document (x, z), Shared's convention (from map +X toward map
///         +Y); it is the map direction of the placement instance's model +Z (E maps model +Z to the at row), so 2D and 3D
///         agree by construction; that +Z is the object's front is Assumed, as the start pose assumes. None when the at row's
///         ground part is at most 1e-4 long or not finite (<see cref="OblivionPspWorldFrame.Facing" />'s threshold).
///         MEASURED over the markers of both layers (instances-11, two investigators and the verifier): 189 of 189, 2,997
///         of 3,034, 4,547 of 4,589, 4,605 of 4,659, 4,605 of 4,659 and 371 of 371 in the six builds; the degenerate rows are
///         (0, +-1, 0) on 52 of 54 (two CMoverNodes carry (0, -0.054, 0)). ⚠ Shared draws a heading only through a
///         footprint or a directional icon, so it is data here (Inspection, hit test, a later footprint).
///     </para>
/// </remarks>
internal static class OblivionPspWorldMarkers
{
    /// <summary>Builds the markers of a zone (see the type remarks).</summary>
    /// <param name="zone">The zone.</param>
    /// <returns>The markers.</returns>
    public static OblivionPspWorldMarkerSet Build(OblivionPspWorldZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var links = new List<MapMarker>();
        var entities = new List<MapMarker>();
        foreach (var entity in zone.Entities)
        {
            if (entity.Matrix is not { } matrix || Position(matrix) is not { } position)
            {
                continue;
            }

            var category = OblivionPspWorldLegend.Category(entity.ClassName);
            var marker = new MapMarker(OblivionPspWorldLegend.Element(entity.Ordinal),
                position, Label(entity), category, Heading(matrix.At));
            (category is OblivionPspWorldLegend.Entrance or OblivionPspWorldLegend.Exit ? links : entities).Add(marker);
        }

        return new OblivionPspWorldMarkerSet(links, entities);
    }

    internal static MapPoint? Position(OblivionPspMatrix? matrix) =>
        matrix is { Position: var position } && float.IsFinite(position.X) && float.IsFinite(position.Z)
            ? OblivionPspWorldFrame.ToMap(position)
            : null;

    /// <summary>A marker's heading (see the type remarks), or null for a vertical or nonfinite at row.</summary>
    /// <param name="at">The matrix's at row.</param>
    /// <returns>The heading in radians, from map +X toward map +Y, or null.</returns>
    public static double? Heading(Vector3 at)
    {
        var length = Math.Sqrt((double)at.X * at.X + (double)at.Z * at.Z);
        return length > 1e-4 && double.IsFinite(length) ? Math.Atan2(at.Z, at.X) : null;
    }

    /// <summary>A marker's label (see the type remarks).</summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The label.</returns>
    public static string Label(OblivionPspEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        switch (entity.ClassName)
        {
            case OblivionPspWorldZone.SpawnerClass:
                return string.IsNullOrEmpty(entity.Name) ? "Entrance" : "Entrance " + entity.Name;
            case OblivionPspWorldZone.TriggerClass:
                var target = entity.CommandText(OblivionPspWorldZone.TriggerClass, 0);
                var entrance = entity.CommandText(OblivionPspWorldZone.TriggerClass, 1);
                if (string.IsNullOrEmpty(target))
                {
                    return "Exit";
                }

                return string.IsNullOrEmpty(entrance) ? "To " + target : "To " + target + " (entrance " + entrance + ")";
            default:
                return string.IsNullOrEmpty(entity.Name) ? entity.ClassName : entity.Name;
        }
    }
}

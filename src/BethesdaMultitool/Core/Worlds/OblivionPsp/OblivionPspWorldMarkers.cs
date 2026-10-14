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
///         entrance it names, any other entity by its name, else its class. No heading is drawn.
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
            if (entity.Matrix is not { } matrix || !float.IsFinite(matrix.Position.X) ||
                !float.IsFinite(matrix.Position.Z))
            {
                continue;
            }

            var category = OblivionPspWorldLegend.Category(entity.ClassName);
            var marker = new MapMarker(OblivionPspWorldLegend.Element(entity.Ordinal),
                OblivionPspWorldFrame.ToMap(matrix.Position), Label(entity), category);
            (category is OblivionPspWorldLegend.Entrance or OblivionPspWorldLegend.Exit ? links : entities).Add(marker);
        }

        return new OblivionPspWorldMarkerSet(links, entities);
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

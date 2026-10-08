using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>The structured content of one mission map, in the frame of <see cref="TacticsWorldFrame" />.</summary>
/// <param name="Entities">One marker per placed entity, in slot order.</param>
/// <param name="Zones">One marker per world zone, in file order.</param>
/// <param name="ZoneFloors">The zones' floor outlines (a zone whose floor face has no extent has none).</param>
/// <param name="Regions">One marker per region of the region grid, in index order.</param>
/// <param name="RegionLines">The region lattice.</param>
internal sealed record TacticsWorldMarkerSet(
    IReadOnlyList<MapMarker> Entities,
    IReadOnlyList<MapMarker> Zones,
    IReadOnlyList<MapShape> ZoneFloors,
    IReadOnlyList<MapMarker> Regions,
    IReadOnlyList<MapShape> RegionLines);

/// <summary>What a mission files in one region: its tiles by type and their height range.</summary>
/// <param name="Tiles">The tile instances the region holds.</param>
/// <param name="ByType">Those tiles by the type their tile-table header declares.</param>
/// <param name="LowestBase">The least tile height (<see cref="TacticsTileInstance.Y" />), or null without tiles.</param>
/// <param name="HighestTop">The greatest tile top (<see cref="TacticsTileInstance.Y2" />), or null without tiles.</param>
internal sealed record TacticsWorldRegionCensus(
    int Tiles,
    IReadOnlyDictionary<TacticsTileType, int> ByType,
    int? LowestBase,
    int? HighestTop);

/// <summary>
///     Turns a parsed mission world into the map's structured markers and outlines: only decoded content with a decoded
///     position becomes a marker.
/// </summary>
/// <remarks>
///     <para>
///         <b>Entities.</b> Every entity that carries a <c>frame</c> (<see cref="TacticsMissionWorld.PlacedEntities" />; an
///         entity in another's inventory has none) is a marker at its frame translation in tile units
///         (<see cref="TacticsWorldEntity.Position" />), projected exactly as the classic pane centers its overlay square.
///         Label: the <c>Display Name</c> property, else the class name. No heading is drawn: which local axis the frame's
///         rotation turns toward the entity's facing is not established.
///     </para>
///     <para>
///         <b>World zones.</b> Each <c>&lt;world_zone&gt;</c> box is a marker at the center of its floor face (the box at its
///         least height) and an outline of that face; the stored box is in the entities' quarter units, so its corners are
///         multiplied by <see cref="TacticsWorldEntity.UnitsPerFrameUnit" /> (measured: mission01's zones, multiplied out,
///         lie at heights 121 to 167 around its floors at 127 and 128).
///     </para>
///     <para>
///         <b>Regions.</b> Each region of the grid is a marker at its center on the lattice's plane, labeled
///         <c>column,row</c> as a grid cell is; together with the lattice lines they stand in for the cell grid an
///         axis-aligned <see cref="MapGrid" /> cannot draw here (<see cref="TacticsWorldFrame" />).
///     </para>
///     <para>
///         <b>Not markers.</b> The <c>&lt;mph&gt;</c> roster and the nine <c>&lt;Team&gt;</c> chunks name teams but give no
///         position; triggers carry condition and action class names but no position; the players, timers, variables,
///         objectives and ambient sounds carry none either.
///     </para>
/// </remarks>
internal static class TacticsWorldMarkers
{
    /// <summary>Builds the markers and outlines of a mission.</summary>
    /// <param name="world">The parsed world.</param>
    /// <param name="height">The lattice height (<see cref="TacticsWorldFrame.ReferenceHeight" />).</param>
    /// <param name="cancellationToken">Cancels between sections.</param>
    /// <returns>The markers.</returns>
    public static TacticsWorldMarkerSet Build(TacticsMissionWorld world, int height,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        var entities = world.PlacedEntities.Select(static entity => new MapMarker(
            TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, entity.Slot),
            TacticsWorldFrame.Project(entity.Position.GetValueOrDefault()), Label(entity),
            TacticsWorldLegend.Category(entity.ClassName))).ToList();
        cancellationToken.ThrowIfCancellationRequested();

        var zones = new List<MapMarker>(world.Zones.Count);
        var floors = new List<MapShape>(world.Zones.Count);
        var stroke = TacticsWorldLegend.ZoneColor with { W = 0.9f };
        for (var index = 0; index < world.Zones.Count; index++)
        {
            var zone = world.Zones[index];
            var label = zone.Name.Length > 0
                ? zone.Name
                : string.Create(CultureInfo.InvariantCulture, $"Zone {index}");
            zones.Add(new MapMarker(TacticsWorldLegend.Element(TacticsWorldLegend.ZoneFamily, index),
                TacticsWorldFrame.ZoneCenter(zone), label, TacticsWorldLegend.Zone));
            var outline = TacticsWorldFrame.ZoneFloor(zone);
            if (outline.Count > 0)
            {
                floors.Add(new MapShape(MapShapeKind.Polygon, outline, stroke, null, 1.5f));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var regions = new List<MapMarker>(world.RegionsX * world.RegionsZ);
        for (var index = 0; index < world.RegionsX * world.RegionsZ; index++)
        {
            var (column, row) = TacticsWorldFrame.RegionCell(world, index);
            regions.Add(new MapMarker(TacticsWorldLegend.Element(TacticsWorldLegend.RegionFamily, index),
                TacticsWorldFrame.RegionCenter(world, index, height),
                string.Create(CultureInfo.InvariantCulture, $"{column},{row}"), TacticsWorldLegend.Region));
        }

        return new TacticsWorldMarkerSet(entities, zones, floors, regions,
            TacticsWorldFrame.RegionLines(world, height, TacticsWorldLegend.RegionLineColor));
    }

    /// <summary>What each region of a mission holds, by region index.</summary>
    /// <param name="world">The parsed world.</param>
    /// <returns>One census per region of the grid.</returns>
    public static IReadOnlyList<TacticsWorldRegionCensus> CountRegions(TacticsMissionWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        var count = world.RegionsX * world.RegionsZ;
        var byType = new Dictionary<TacticsTileType, int>[count];
        var lowest = new int?[count];
        var highest = new int?[count];
        for (var index = 0; index < count; index++)
        {
            byType[index] = new Dictionary<TacticsTileType, int>();
        }

        foreach (var tile in world.Instances.Where(tile => tile.RegionIndex >= 0 && tile.RegionIndex < count))
        {
            var region = tile.RegionIndex;
            var type = world.TileHeaders[tile.TileIndex].Type;
            byType[region][type] = byType[region].GetValueOrDefault(type) + 1;
            lowest[region] = Math.Min(lowest[region] ?? tile.Y, tile.Y);
            highest[region] = Math.Max(highest[region] ?? tile.Y2, tile.Y2);
        }

        var census = new TacticsWorldRegionCensus[count];
        for (var index = 0; index < count; index++)
        {
            census[index] = new TacticsWorldRegionCensus(byType[index].Values.Sum(), byType[index], lowest[index],
                highest[index]);
        }

        return census;
    }

    /// <summary>An entity's label: its <c>Display Name</c>, else its class name.</summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The label.</returns>
    public static string Label(TacticsWorldEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.DisplayName is { Length: > 0 } name ? name : entity.ClassName;
    }

    /// <summary>The tile-unit position of a placed entity as a <see cref="Vector3" /> (x, height, z).</summary>
    /// <param name="entity">The entity, which carries a frame.</param>
    /// <returns>The position, or the origin for an entity without a frame.</returns>
    public static Vector3 Position(TacticsWorldEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.Position.GetValueOrDefault();
    }
}

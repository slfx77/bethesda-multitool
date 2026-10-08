using System.Globalization;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Tactics;

/// <summary>A Fallout Tactics mission map and what its inspection reads back.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Mission">The catalog's mission copy.</param>
/// <param name="World">The parsed world the markers came from.</param>
/// <param name="Regions">What each region holds, by region index.</param>
/// <param name="ReferenceHeight">The height the region lattice is drawn at.</param>
/// <param name="Divisor">The integer the picture was downscaled by.</param>
/// <param name="UnresolvedTiles">Distinct tile-table entries whose art the mount could not supply.</param>
internal sealed record TacticsWorldMapResult(
    MapDocument Document,
    TacticsWorldMission Mission,
    TacticsMissionWorld World,
    IReadOnlyList<TacticsWorldRegionCensus> Regions,
    int ReferenceHeight,
    int Divisor,
    int UnresolvedTiles);

/// <summary>
///     Builds the map document of one Fallout Tactics mission: the classic 2D pane's pictures as rasters, the region
///     lattice, the world zones and the placed entities as structured markers, and the legend, all in the frame of
///     <see cref="TacticsWorldFrame" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> The pixels the classic pane draws (<see cref="TacticsMissionLevel2DSource" />, one source per map so
///         the two pictures share its decoded tiles): every placed tile's own <c>.til</c> art, far to near, the longest
///         edge within <see cref="TacticsMissionLevel2DSource.MaxRasterEdge" /> pixels by an integer divisor; first all
///         tiles, then the floor tiles alone, one exclusive group. They are the game's art, not diagnostic colors; a tile the
///         mount cannot supply is a translucent block in its type's color (<see cref="TacticsMissionLevel2DSource.UnresolvedFill" />),
///         which the layer's label then counts and calls diagnostic. The classic pane's third picture, which paints the
///         entities into the pixels, is not used: the entities are markers here.
///     </para>
///     <para>
///         <b>Layers</b>, bottom to top: the two pictures, the region lattice with its region markers (hit last), the world
///         zones' floor outlines with their markers, and the placed entities (hit first).
///     </para>
///     <para>
///         <b>Bounds.</b> The picture's rectangle widened to every entity and zone marker and every zone outline; the region
///         lattice, which spans the mission's declared bounds and often reaches past its tiles, is a reference drawn over
///         them and does not widen the frame the map opens on.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the entry's
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />). No <see cref="MapGrid" /> (see <see cref="TacticsWorldFrame" />).
///     </para>
/// </remarks>
internal static class TacticsWorldMapBuilder
{
    /// <summary>The all-tiles picture.</summary>
    public const string TilesLayerId = "tactics.tiles";

    /// <summary>The floor-tiles picture.</summary>
    public const string FloorsLayerId = "tactics.floors";

    /// <summary>The exclusive group of the two pictures.</summary>
    public const string PictureGroupId = "tactics.picture";

    /// <summary>The region lattice and its region markers.</summary>
    public const string RegionsLayerId = "tactics.regions";

    /// <summary>The world zones.</summary>
    public const string ZonesLayerId = "tactics.zones";

    /// <summary>The placed entities.</summary>
    public const string EntitiesLayerId = "tactics.entities";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "tactics.marker";

    /// <summary>The all-tiles picture's label.</summary>
    public const string TilesLabel = "All tiles (the game's tile art, far to near in BOS.exe's projection)";

    /// <summary>The floor-tiles picture's label.</summary>
    public const string FloorsLabel = "Floor tiles only (the game's tile art)";

    /// <summary>The world zones' label.</summary>
    public const string ZonesLabel = "World zones (floor faces of the zone boxes)";

    /// <summary>The placed entities' label.</summary>
    public const string EntitiesLabel = "Placed entities";

    /// <summary>Entities: 6-DIP dots, labeled above half the game's scale (a floor tile 36 DIPs wide), first to be hit.</summary>
    public static MapMarkerStyle EntityStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 0.5,
        HitPriority = 2
    };

    /// <summary>World zones: 8-DIP dots, labeled above 0.08 DIP per pixel, hit after the entities.</summary>
    public static MapMarkerStyle ZoneStyle { get; } = new()
    {
        Diameter = 8,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 0.08,
        HitPriority = 1
    };

    /// <summary>Regions: 4-DIP dots, labeled above 0.05 DIP per pixel (a region about 150 DIPs wide), hit last.</summary>
    public static MapMarkerStyle RegionStyle { get; } = new()
    {
        Diameter = 4,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 0.05,
        HitPriority = 0
    };

    /// <summary>Builds the map of a mission.</summary>
    /// <param name="mission">The catalog's mission copy.</param>
    /// <param name="world">Its parsed world.</param>
    /// <param name="readTile">Resolves a <c>tiles/...</c> path through the install's mount, or returns null.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between pictures and sections.</param>
    /// <returns>The map.</returns>
    public static TacticsWorldMapResult Build(TacticsWorldMission mission, TacticsMissionWorld world,
        Func<string, byte[]?> readTile, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mission);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(readTile);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var picture = new TacticsMissionLevel2DSource(world, readTile, mission.Label);
        var bounds = TacticsWorldFrame.PictureBounds(picture);
        var tiles = Picture(picture, Level2DLayer.Walls);
        cancellationToken.ThrowIfCancellationRequested();
        var floors = Picture(picture, Level2DLayer.Floor);
        cancellationToken.ThrowIfCancellationRequested();

        var unresolved = picture.UnresolvedTiles;
        var height = TacticsWorldFrame.ReferenceHeight(world);
        var markers = TacticsWorldMarkers.Build(world, height, cancellationToken);
        var layers = new List<MapLayer>(5)
        {
            new MapLayer(TilesLayerId, PictureLabel(TilesLabel, unresolved), [new MapRaster(tiles, bounds)], [])
            {
                ExclusiveGroupId = PictureGroupId
            },
            new MapLayer(FloorsLayerId, PictureLabel(FloorsLabel, unresolved), [new MapRaster(floors, bounds)], [],
                visible: false)
            {
                ExclusiveGroupId = PictureGroupId
            },
            new MapLayer(RegionsLayerId, RegionsLabel(height), [], markers.RegionLines)
            {
                Markers = markers.Regions,
                MarkerStyle = RegionStyle
            },
            new MapLayer(ZonesLayerId, ZonesLabel, [], markers.ZoneFloors)
            {
                Markers = markers.Zones,
                MarkerStyle = ZoneStyle
            },
            new MapLayer(EntitiesLayerId, EntitiesLabel, [], [])
            {
                Markers = markers.Entities,
                MarkerStyle = EntityStyle
            }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, mission.EntryId, typeof(TacticsWorldMapBuilder),
            MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, TacticsWorldFrame.Coordinates(mission.EntryId), Bounds(bounds, markers),
            layers, TacticsWorldLegend.Legend);
        return new TacticsWorldMapResult(document, mission, world, TacticsWorldMarkers.CountRegions(world), height,
            picture.Divisor, unresolved);
    }

    /// <summary>A picture's label, counting the tiles drawn as diagnostic blocks when there are any.</summary>
    /// <param name="label">The picture's own label.</param>
    /// <param name="unresolved">Distinct tile-table entries the mount could not supply.</param>
    /// <returns>The label.</returns>
    public static string PictureLabel(string label, int unresolved)
    {
        ArgumentNullException.ThrowIfNull(label);
        return unresolved == 0
            ? label
            : string.Create(CultureInfo.InvariantCulture,
                $"{label}; {unresolved} tile files unresolved, drawn as blocks in their type's diagnostic color");
    }

    /// <summary>The region layer's label, naming the height its lattice is drawn at.</summary>
    /// <param name="height">The lattice height in tile units.</param>
    /// <returns>The label.</returns>
    public static string RegionsLabel(int height)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Region grid (256 x 256 tile units, drawn at height {height}, the most common floor top)");
    }

    /// <summary>One of the classic pane's pictures as an image, rows as drawn (screen y grows down, as map y does).</summary>
    private static DecodedImage Picture(TacticsMissionLevel2DSource picture, Level2DLayer layer)
    {
        var render = picture.Render(layer) ??
                     throw new InvalidOperationException("The mission's 2D source drew no " + layer + " picture.");
        return new DecodedImage(render.Width, render.Height, render.Rgba);
    }

    /// <summary>The picture's rectangle widened to every entity and zone marker and every zone outline.</summary>
    private static MapRectangle Bounds(MapRectangle picture, TacticsWorldMarkerSet markers)
    {
        double left = picture.X, top = picture.Y, right = picture.X + picture.Width, bottom = picture.Y + picture.Height;
        var points = markers.Entities.Concat(markers.Zones).Select(static marker => marker.Position)
            .Concat(markers.ZoneFloors.SelectMany(static shape => shape.Points));
        foreach (var point in points)
        {
            left = Math.Min(left, point.X);
            top = Math.Min(top, point.Y);
            right = Math.Max(right, point.X);
            bottom = Math.Max(bottom, point.Y);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }
}

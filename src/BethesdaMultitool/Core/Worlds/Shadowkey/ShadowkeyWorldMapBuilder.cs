using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>A Shadowkey zone map and the zone it was built from (its inspection reads the rows back).</summary>
/// <param name="Document">The map document.</param>
/// <param name="Zone">The zone.</param>
internal sealed record ShadowkeyWorldMapResult(MapDocument Document, ShadowkeyWorldZone Zone);

/// <summary>
///     Builds the map document of one Shadowkey zone: the grid's layers as rasters, the zone's small files as structured
///     markers (<see cref="ShadowkeyWorldMarkers" />), the legend and the cell grid, all in the frame the scene shares
///     (<see cref="ShadowkeyWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> The pixels the classic 2D pane draws (<see cref="ShadowkeyZoneLevel2DSource" />: the floor and
///         ceiling relief, each pixel the bilinear blend of its cell's four corner heights through a ramp over the open
///         cells, and the solid-cell mask), at <see cref="RasterScale" /> pixels a tile (clamped as the source clamps), with
///         their rows reversed: the source draws grid row 0 at the top of its picture, and this map puts grid row 0 along its
///         bottom edge (see the frame). Every color is DIAGNOSTIC, as the layer labels say: which <c>.sur</c> surface a
///         floor, ceiling or wall uses is unresolved, so no tile is drawn with the game's art. The three form one exclusive
///         group, the floor shown first.
///     </para>
///     <para>
///         <b>Layers.</b> The rasters, then the trigger rectangles (filled translucent, their markers hit last), the paths,
///         and the placements, which draw last and win a click.
///     </para>
///     <para>
///         <b>Bounds.</b> The grid's rectangle, every marker position (the three delfhide placements parked outside the grid
///         included) and every trigger rectangle; the catalog entry frames the zone's open cells on open
///         (<c>WorldEntry.DefaultFrame</c>).
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the zone's
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />).
///     </para>
/// </remarks>
internal static class ShadowkeyWorldMapBuilder
{
    /// <summary>Pixels per tile edge of the rasters: 1,024 x 1,024 (4 MiB) for a 128-tile zone.</summary>
    public const int RasterScale = 8;

    /// <summary>The floor relief layer.</summary>
    public const string FloorLayerId = "shadowkey.floor";

    /// <summary>The solid-cell layer.</summary>
    public const string SolidLayerId = "shadowkey.solid";

    /// <summary>The ceiling relief layer.</summary>
    public const string CeilingLayerId = "shadowkey.ceiling";

    /// <summary>The exclusive group of the grid rasters.</summary>
    public const string TerrainGroupId = "shadowkey.terrain";

    /// <summary>The trigger layer.</summary>
    public const string TriggersLayerId = "shadowkey.triggers";

    /// <summary>The path layer.</summary>
    public const string PathsLayerId = "shadowkey.paths";

    /// <summary>The placement layer.</summary>
    public const string PlacementsLayerId = "shadowkey.placements";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "shadowkey.marker";

    /// <summary>The floor layer's label.</summary>
    public const string FloorLabel = "Floor height (diagnostic ramp, dark low to light high; tile textures unresolved)";

    /// <summary>The solid-cell layer's label.</summary>
    public const string SolidLabel = "Solid cells (diagnostic: the blocked flag 0x02)";

    /// <summary>The ceiling layer's label.</summary>
    public const string CeilingLabel = "Ceiling height (diagnostic ramp, dark low to light high)";

    /// <summary>
    ///     Placements: 6-DIP dots, labeled above 0.25 DIP per mesh unit (a tile 64 DIPs wide), first to be hit.
    /// </summary>
    public static MapMarkerStyle PlacementStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 0.25,
        HitPriority = 2
    };

    /// <summary>Path points: 5-DIP dots, labeled above 0.25 DIP per mesh unit.</summary>
    public static MapMarkerStyle PathStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 9,
        MinimumHitRadius = 7,
        LabelMinimumScale = 0.25,
        HitPriority = 1
    };

    /// <summary>
    ///     Triggers: the rectangle as the footprint at every scale, labeled above 0.04 DIP per mesh unit (a tile 10 DIPs
    ///     wide), hit last, and ranked after any smaller hit, so what stands inside a trigger stays selectable.
    /// </summary>
    public static MapMarkerStyle TriggerStyle { get; } = new()
    {
        Diameter = 8,
        HitRadius = 10,
        MinimumHitRadius = 8,
        FootprintMinimumScale = 0,
        SmallFootprintArea = 0,
        LabelMinimumScale = 0.04,
        HitPriority = 0
    };

    /// <summary>Builds the map of a zone.</summary>
    /// <param name="zone">The zone, which shows a map.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentException">The zone shows no map.</exception>
    public static ShadowkeyWorldMapResult Build(ShadowkeyWorldZone zone, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        if (zone.Map is not { } map || zone.Prototypes is not { } prototypes)
        {
            throw new ArgumentException("The zone shows no map: " + zone.Refusal, nameof(zone));
        }

        var picture = ShadowkeyZoneLevel2DSource.ForZone(map, prototypes, null, RasterScale);
        var grid = ShadowkeyWorldFrame.ZoneBounds(map.Width, map.Height);
        var layers = new List<MapLayer>(6)
        {
            Raster(FloorLayerId, FloorLabel, picture, Level2DLayer.Floor, grid, true)
        };
        cancellationToken.ThrowIfCancellationRequested();
        layers.Add(Raster(SolidLayerId, SolidLabel, picture, Level2DLayer.Walls, grid, false));
        cancellationToken.ThrowIfCancellationRequested();
        layers.Add(Raster(CeilingLayerId, CeilingLabel, picture, Level2DLayer.Ceiling, grid, false));
        cancellationToken.ThrowIfCancellationRequested();

        var markers = ShadowkeyWorldMarkers.Build(zone, cancellationToken);
        layers.Add(new MapLayer(TriggersLayerId, "Trigger zones (.zon)", [], markers.TriggerAreas)
        {
            Markers = markers.Triggers,
            MarkerStyle = TriggerStyle
        });
        layers.Add(new MapLayer(PathsLayerId, "Paths (.pth)", [], markers.PathLines)
        {
            Markers = markers.PathPoints,
            MarkerStyle = PathStyle
        });
        layers.Add(new MapLayer(PlacementsLayerId, "Placements (.ent)", [], [])
        {
            Markers = markers.Placements,
            MarkerStyle = PlacementStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, ShadowkeyWorldIds.Zone(zone.Key),
            typeof(ShadowkeyWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, ShadowkeyWorldFrame.Coordinates(zone.Key), Bounds(zone, grid, layers),
            layers, ShadowkeyWorldLegend.Legend, ShadowkeyWorldFrame.Grid());
        return new ShadowkeyWorldMapResult(document, zone);
    }

    /// <summary>A Level2D picture with its rows reversed, so its first row is the grid's last.</summary>
    /// <param name="render">The picture, grid row 0 at its top.</param>
    /// <returns>The image, grid row 0 at its bottom.</returns>
    public static DecodedImage FlipRows(Level2DRender render)
    {
        var stride = render.Width * 4;
        var flipped = new byte[render.Rgba.Length];
        for (var row = 0; row < render.Height; row++)
        {
            Buffer.BlockCopy(render.Rgba, row * stride, flipped, (render.Height - 1 - row) * stride, stride);
        }

        return new DecodedImage(render.Width, render.Height, flipped);
    }

    /// <summary>The grid's rectangle widened to hold every marker and every trigger rectangle.</summary>
    private static MapRectangle Bounds(ShadowkeyWorldZone zone, MapRectangle grid, List<MapLayer> layers)
    {
        double left = grid.X, top = grid.Y, right = grid.X + grid.Width, bottom = grid.Y + grid.Height;
        foreach (var marker in layers.SelectMany(static layer => layer.Markers))
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        foreach (var trigger in zone.Triggers)
        {
            if (ShadowkeyWorldFrame.TriggerBounds(trigger) is { } box)
            {
                left = Math.Min(left, box.X);
                top = Math.Min(top, box.Y);
                right = Math.Max(right, box.X + box.Width);
                bottom = Math.Max(bottom, box.Y + box.Height);
            }
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }

    private static MapLayer Raster(string id, string label, ShadowkeyZoneLevel2DSource picture, Level2DLayer layer,
        MapRectangle bounds, bool visible)
    {
        var render = picture.Render(layer) ??
                     throw new InvalidOperationException("The zone's 2D source drew no " + layer + " layer.");
        return new MapLayer(id, label, [new MapRaster(FlipRows(render), bounds)], [], visible)
        {
            ExclusiveGroupId = TerrainGroupId
        };
    }
}

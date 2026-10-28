using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>An Oblivion PSP zone map, the zone it was built from, its pictures and its placement instances.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Zone">The zone.</param>
/// <param name="Picture">The stored-color picture.</param>
/// <param name="Placements">
///     The zone's placement instances (<see cref="OblivionPspZoneModelParts.Plan" />), their records only, so a marker's
///     Inspection shows the same placement block as its 3D element.
/// </param>
/// <param name="TopView">The top view's lazy tile source, or null when the caller gave none.</param>
internal sealed record OblivionPspWorldMapResult(MapDocument Document, OblivionPspWorldZone Zone,
    OblivionPspWorldPicture Picture, IReadOnlyList<OblivionPspPlacementInstance> Placements,
    TopDownTileSource? TopView);

/// <summary>
///     Builds the map document of one Oblivion PSP zone: the top view of its scene (<see cref="OblivionPspTopView" />), the
///     render world drawn from above in its stored colors (<see cref="OblivionPspWorldMapRaster" />) and the placed
///     entities as markers (<see cref="OblivionPspWorldMarkers" />), in the frame the scene shares
///     (<see cref="OblivionPspWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The top view (<see cref="OblivionPspTopView.TopLayerId" />, as the 3D view draws the zone: placed
///         objects, baked lighting, alpha; the default picture, owner call Q4) and the stored-color picture
///         (<see cref="SurfaceLayerId" />, off), one exclusive group (<see cref="OblivionPspTopView.PictureGroup" />), so one
///         shows at a time; then the entities; then the entrances and exits, which draw last and win a click. A caller
///         without a tile source gets the stored picture alone, shown. No cell grid: a zone is one world, not a grid of
///         cells.
///     </para>
///     <para>
///         <b>Bounds.</b> The picture's rectangle (the world's bounds seen from above) widened to hold every marker; the
///         catalog entry frames the world's bounds on open (<c>WorldEntry.DefaultFrame</c>).
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the zone's
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class OblivionPspWorldMapBuilder
{
    /// <summary>The picture layer.</summary>
    public const string SurfaceLayerId = "oblivion-psp.surface";

    /// <summary>The entity layer.</summary>
    public const string EntitiesLayerId = "oblivion-psp.entities";

    /// <summary>The entrance and exit layer.</summary>
    public const string LinksLayerId = "oblivion-psp.links";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "oblivion-psp.marker";

    /// <summary>The picture's label for a prelit world.</summary>
    public const string PrelitLabel =
        "World from above (upward faces, textured and prelit as stored; the highest surface wins)";

    /// <summary>The picture's label for a world without prelight.</summary>
    public const string ShadedLabel =
        "World from above (upward faces in texture and material colors, slope-shaded: DIAGNOSTIC, no prelight)";

    /// <summary>Entities: 6-DIP dots, labeled above 12 DIPs per unit (meter, Assumed).</summary>
    public static MapMarkerStyle EntityStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 12,
        HitPriority = 1
    };

    /// <summary>Entrances and exits: 9-DIP dots, labeled above 3 DIPs per unit, first to be hit.</summary>
    public static MapMarkerStyle LinkStyle { get; } = new()
    {
        Diameter = 9,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 3,
        HitPriority = 2
    };

    /// <summary>Builds the map of a zone (see the type remarks).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="topView">The top view's tile source, or null for the stored picture alone.</param>
    /// <param name="cancellationToken">Observed while drawing.</param>
    /// <returns>The map.</returns>
    public static OblivionPspWorldMapResult Build(OblivionPspWorldGeometry geometry, object sourceIdentity,
        long generation, TopDownTileSource? topView = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var zone = geometry.Zone;
        var picture = OblivionPspWorldMapRaster.Render(geometry, cancellationToken);
        var prelit = zone.World?.IsPrelit == true;
        var markers = OblivionPspWorldMarkers.Build(zone);
        var layers = new List<MapLayer>(4);
        if (topView is not null)
        {
            layers.Add(new MapLayer(OblivionPspTopView.TopLayerId, OblivionPspTopView.TopLayerLabel, [], [])
            {
                TileSource = topView,
                ExclusiveGroupId = OblivionPspTopView.PictureGroup
            });
        }

        layers.Add(new MapLayer(SurfaceLayerId, prelit ? PrelitLabel : ShadedLabel,
            [new MapRaster(picture.Image, picture.Bounds)], [], visible: topView is null)
        {
            ExclusiveGroupId = topView is null ? null : OblivionPspTopView.PictureGroup
        });
        layers.Add(new MapLayer(EntitiesLayerId, "Entities (placed by their RwMatrix)", [], [])
        {
            Markers = markers.Entities,
            MarkerStyle = EntityStyle
        });
        layers.Add(new MapLayer(LinksLayerId, "Entrances and exits", [], [])
        {
            Markers = markers.Links,
            MarkerStyle = LinkStyle
        });
        var id = OblivionPspWorldIds.Zone(zone.EntryName);
        var domain = new InspectionDomain(sourceIdentity, generation, id, typeof(OblivionPspWorldMapBuilder),
            MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, OblivionPspWorldFrame.Coordinates(id), Bounds(picture.Bounds, layers),
            layers, OblivionPspWorldLegend.Legend);
        return new OblivionPspWorldMapResult(document, zone, picture, OblivionPspZoneModelParts.Plan(geometry), topView);
    }

    /// <summary>The picture's rectangle widened to hold every marker.</summary>
    private static MapRectangle Bounds(MapRectangle picture, List<MapLayer> layers)
    {
        double left = picture.X, top = picture.Y, right = picture.X + picture.Width, bottom = picture.Y + picture.Height;
        foreach (var marker in layers.SelectMany(static layer => layer.Markers))
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }
}

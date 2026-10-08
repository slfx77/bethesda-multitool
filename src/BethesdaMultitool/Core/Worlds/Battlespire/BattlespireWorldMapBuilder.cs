using System.Globalization;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>A Battlespire level map, the level it was built from (its inspection reads the rows) and its floor plan.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="Plan">The floor plan, or null.</param>
/// <param name="PlanReason">Why there is no floor plan, or null.</param>
internal sealed record BattlespireWorldMapResult(
    MapDocument Document,
    BattlespireWorldLevel Level,
    BattlespireWorldPlan? Plan,
    string? PlanReason);

/// <summary>
///     Builds the map document of one Battlespire level: its floor plan raster (<see cref="BattlespireWorldPlanRaster" />),
///     its rows as structured markers (<see cref="BattlespireWorldMarkers" />), the legend and the reference grid, all in the
///     frame the scene shares (<see cref="BattlespireWorldFrame" />). Battlespire stores no authored 2D plan.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The floor plan (or, when the scene reader declines the level, an empty hidden layer whose label
///         says why), then the placed meshes and lights (off by default: dense), the drawn flats and the markers, which draw
///         last and win a click.
///     </para>
///     <para>
///         <b>Bounds.</b> The plan's rectangle and the level's content rectangle together; the catalog entry frames the
///         content rectangle on open (<c>WorldEntry.DefaultFrame</c>).
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />).
///     </para>
/// </remarks>
internal static class BattlespireWorldMapBuilder
{
    /// <summary>The floor plan layer.</summary>
    public const string PlanLayerId = "battlespire.plan";

    /// <summary>The placed meshes and lights layer.</summary>
    public const string PlacementsLayerId = "battlespire.placements";

    /// <summary>The drawn flats layer.</summary>
    public const string FlatsLayerId = "battlespire.flats";

    /// <summary>The flat markers layer.</summary>
    public const string MarkersLayerId = "battlespire.markers";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "battlespire.marker";

    /// <summary>The label prefix of the plan layer when there is no plan.</summary>
    public const string PlanUnavailablePrefix = "Floor plan unavailable: ";

    /// <summary>Flat markers: 10-DIP dots, labeled above 0.25 DIP per world unit, first to be hit.</summary>
    public static MapMarkerStyle MarkerLayerStyle { get; } = new()
    {
        Diameter = 10,
        HitRadius = 14,
        MinimumHitRadius = 12,
        LabelMinimumScale = 0.25,
        HitPriority = 2
    };

    /// <summary>Drawn flats: 8-DIP dots, labeled above 0.25 DIP per world unit.</summary>
    public static MapMarkerStyle FlatStyle { get; } = new()
    {
        Diameter = 8,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.25,
        HitPriority = 1
    };

    /// <summary>Placed meshes and lights: 6-DIP dots, labeled above 1 DIP per world unit, hit last.</summary>
    public static MapMarkerStyle PlacementStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 1,
        HitPriority = 0
    };

    /// <summary>Builds the map of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="plan">The level's floor plan, or null.</param>
    /// <param name="planReason">Why there is no floor plan, or null.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The map.</returns>
    public static BattlespireWorldMapResult Build(BattlespireWorldLevel level, BattlespireWorldPlan? plan,
        string? planReason, object sourceIdentity, long generation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var layers = new List<MapLayer>(4)
        {
            plan is null
                ? new MapLayer(PlanLayerId, PlanUnavailablePrefix + (planReason ?? "no geometry"), [], [], false)
                : new MapLayer(PlanLayerId, PlanLabel(plan), [plan.Raster], [])
        };
        var markers = BattlespireWorldMarkers.Build(level, cancellationToken);
        layers.Add(new MapLayer(PlacementsLayerId, "Placed meshes and lights", [], [])
        {
            Markers = markers.Placements,
            MarkerStyle = PlacementStyle
        });
        layers.Add(new MapLayer(FlatsLayerId, "Drawn flats", [], [])
        {
            Markers = markers.Flats,
            MarkerStyle = FlatStyle
        });
        layers.Add(new MapLayer(MarkersLayerId, "Flat markers (never drawn by GAME.EXE)", [], [])
        {
            Markers = markers.Markers,
            MarkerStyle = MarkerLayerStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, level.DocumentId,
            typeof(BattlespireWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, BattlespireWorldFrame.Coordinates(level.DocumentId),
            Bounds(level.Summary, plan), layers, BattlespireWorldLegend.Legend, BattlespireWorldFrame.Grid());
        return new BattlespireWorldMapResult(document, level, plan, planReason);
    }

    /// <summary>The plan's rectangle and the content rectangle together, or whichever exists (a small box at the origin when neither does).</summary>
    /// <param name="level">The level.</param>
    /// <param name="plan">The level's floor plan, or null.</param>
    /// <returns>The map bounds.</returns>
    public static MapRectangle Bounds(BattlespireWorldLevelSummary level, BattlespireWorldPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(level);
        var content = level.Content;
        if (plan is null)
        {
            return content ?? new MapRectangle(-BattlespireWorldExtent.MinimumMargin, -BattlespireWorldExtent.MinimumMargin,
                2 * BattlespireWorldExtent.MinimumMargin, 2 * BattlespireWorldExtent.MinimumMargin);
        }

        var drawn = plan.Raster.Bounds;
        if (content is not { } box)
        {
            return drawn;
        }

        var left = Math.Min(drawn.X, box.X);
        var top = Math.Min(drawn.Y, box.Y);
        var right = Math.Max(drawn.Right, box.Right);
        var bottom = Math.Max(drawn.Bottom, box.Bottom);
        return new MapRectangle(left, top, right - left, bottom - top);
    }

    /// <summary>The plan layer's label: what it shows, the heights its greys span, and that its colors are diagnostic.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The label.</returns>
    public static string PlanLabel(BattlespireWorldPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return string.Create(CultureInfo.InvariantCulture,
            $"Floor plan (up-facing surfaces of the 3D level, grey by height {plan.LowestHeight:0.#} to {plan.HighestHeight:0.#} world units; diagnostic)");
    }
}

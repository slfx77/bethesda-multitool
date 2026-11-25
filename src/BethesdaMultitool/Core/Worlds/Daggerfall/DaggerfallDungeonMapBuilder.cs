using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>A Daggerfall dungeon map, the level it was built from (its inspection reads the objects back) and its index.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded level.</param>
internal sealed record DaggerfallDungeonMapResult(MapDocument Document, DaggerfallDungeonLevel Level)
{
    /// <summary>The document's marker bridge and lookup.</summary>
    public DaggerfallMapIndex Index { get; } = new(Document);

    /// <summary>The top views' tile sources ("All" first, then the storeys ascending), or none.</summary>
    public IReadOnlyList<TopDownTileSource> TopViews { get; init; } = [];
}

/// <summary>
///     Builds the map document of one Daggerfall dungeon, top down: its RDB block grid (each used slot's 2,048-unit square
///     and a marker at its center) and every object of every resolved block as a structured marker
///     (<see cref="DaggerfallDungeonMarkers" />), with the legend (<see cref="DaggerfallDungeonLegend" />) and the block
///     grid, in the frame the dungeon's scene shares (<see cref="DaggerfallWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> When the source gives top views (<see cref="DaggerfallDungeonTopView" />), they come first: "All"
///         (<see cref="DaggerfallDungeonTopView.AllLayerId" />, the up-facing front of the dungeon's own 3D scene), then one
///         slice per offered storey, ascending, all in one exclusive group
///         (<see cref="DaggerfallDungeonTopView.ExclusiveGroupId" />, one shows at a time), the start storey's visible (owner
///         call O-2, recorded at the design's recommendation 2026-10-28: where the 3D view opens; "All" when the dungeon has
///         no start marker or its storey is not offered). The slices are a presentation choice measured on the data: how
///         FALL.EXE's own dungeon automap presents levels is not read. Then the blocks (outlines and block markers), then the
///         dots of the objects the top views lay (<see cref="DrawnObjectsLayerId" />: models, models with an action,
///         flats), then the other objects (<see cref="ObjectsLayerId" />: off by default by their categories, editor
///         flats, lights and what FALL.EXE never loads or deletes), then the start marker, which draws last and wins a
///         click: the CLI's dungeon plan
///         (<c>classic block export</c>'s RDB plan, one dot per object) over the whole grid, as <c>classic dungeon export</c>
///         assembles it.
///     </para>
///     <para>
///         <b>Dots</b> (owner's note on the Daggerfall top views, 2026-11-23: "I don't think the model dots are needed if
///         the model itself is rendered"). Every top-view layer, "All" and each slice, supersedes the drawn objects' dots
///         (<see cref="MapLayer.SupersedesLayerIds" />: while it shows, Shared neither draws nor hit-tests them). The
///         superseding is per top-view layer, not per storey: a slice keeps everything below its cut, not one storey, and
///         one dots layer per storey would take up to 64 more layers next to up to 65 top-view layers, past Shared's 128.
///         So in a storey slice a model or flat above the cut has no dot (it shows in the higher slices and in "All"), and
///         in "All" one covered by a higher storey's floor has none either. The start marker and the block markers stay;
///         the editor flats, lights, unloaded and deleted objects keep their layer and their defaults (no top view lays
///         them). While a top view shows, a click on a model or flat does not select it.
///     </para>
///     <para>
///         <b>Bounds.</b> Every block square and every object position (seven retail objects stray up to 664 units past their
///         block), padded by <see cref="DaggerfallWorldCatalogBuilder.DungeonFramePadding" />, and with top views also their
///         ladder (the block squares padded by <see cref="DaggerfallDungeonTopView.Padding" />, which holds the largest retail
///         overhang of a block's geometry, 256 units); the catalog's default frame still opens on the blocks.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class DaggerfallDungeonMapBuilder
{
    /// <summary>The blocks layer.</summary>
    public const string BlocksLayerId = "daggerfall.dungeon.blocks";

    /// <summary>The objects layer: the objects no top view lays (see the type remarks).</summary>
    public const string ObjectsLayerId = "daggerfall.dungeon.objects";

    /// <summary>The dots of the models, the models with an action and the flats, which every top-view layer supersedes.</summary>
    public const string DrawnObjectsLayerId = "daggerfall.dungeon.objects.drawn";

    /// <summary>The drawn objects' dots layer's label.</summary>
    public const string DrawnObjectsLabel = "Models and flats (dots, under the top views)";

    /// <summary>The start layer.</summary>
    public const string StartLayerId = "daggerfall.dungeon.start";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "daggerfall.dungeon-marker";

    /// <summary>Block markers: 10-DIP dots at block centers, labeled above 0.02 DIP per block unit, hit last.</summary>
    public static MapMarkerStyle BlockStyle { get; } = new()
    {
        Diameter = 10,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.02,
        HitPriority = 0
    };

    /// <summary>Objects: 5-DIP dots, labeled above 0.6 DIP per block unit.</summary>
    public static MapMarkerStyle ObjectStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 0.6,
        HitPriority = 1
    };

    /// <summary>The start marker: a 12-DIP dot, always labeled, hit first.</summary>
    public static MapMarkerStyle StartStyle { get; } = new()
    {
        Diameter = 12,
        HitRadius = 14,
        MinimumHitRadius = 12,
        HitPriority = 2
    };

    /// <summary>Builds the map of a loaded dungeon.</summary>
    /// <param name="level">The level.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="topViews">The top views' tile sources (see the type remarks), or null for none.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The map.</returns>
    public static DaggerfallDungeonMapResult Build(DaggerfallDungeonLevel level, object sourceIdentity,
        long generation, DaggerfallDungeonTopViewLayers? topViews = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var markers = DaggerfallDungeonMarkers.Build(level, cancellationToken);
        var layers = new List<MapLayer>(4 + (topViews is null ? 0 : 1 + topViews.Slices.Count));
        string[] supersedes = [DrawnObjectsLayerId];
        List<TopDownTileSource> tiles = [];
        if (topViews is not null)
        {
            var visible = topViews.VisibleLayerId;
            var label = topViews.Storeys.CappedReason is { } reason
                ? DaggerfallDungeonTopView.AllLayerLabel + " (" + reason + ")"
                : DaggerfallDungeonTopView.AllLayerLabel;
            layers.Add(new MapLayer(DaggerfallDungeonTopView.AllLayerId, label, [], [],
                visible: visible == DaggerfallDungeonTopView.AllLayerId)
            {
                TileSource = topViews.All,
                ExclusiveGroupId = DaggerfallDungeonTopView.ExclusiveGroupId,
                SupersedesLayerIds = supersedes
            });
            tiles.Add(topViews.All);
            foreach (var (storey, slice) in topViews.Slices)
            {
                var id = DaggerfallDungeonTopView.StoreyLayerId(storey);
                layers.Add(new MapLayer(id, DaggerfallDungeonTopView.StoreyLayerLabel(storey), [], [],
                    visible: visible == id)
                {
                    TileSource = slice,
                    ExclusiveGroupId = DaggerfallDungeonTopView.ExclusiveGroupId,
                    SupersedesLayerIds = supersedes
                });
                tiles.Add(slice);
            }
        }

        layers.Add(new MapLayer(BlocksLayerId, "Blocks", [], markers.Outlines)
        {
            Markers = markers.Blocks,
            MarkerStyle = BlockStyle
        });
        layers.Add(new MapLayer(DrawnObjectsLayerId, DrawnObjectsLabel, [], [])
        {
            Markers = markers.Objects.Where(static marker => DaggerfallDungeonLegend.IsDrawnByTopView(marker.CategoryIndex))
                .ToList(),
            MarkerStyle = ObjectStyle
        });
        layers.Add(new MapLayer(ObjectsLayerId, "Objects", [], [])
        {
            Markers = markers.Objects.Where(static marker => !DaggerfallDungeonLegend.IsDrawnByTopView(marker.CategoryIndex))
                .ToList(),
            MarkerStyle = ObjectStyle
        });
        layers.Add(new MapLayer(StartLayerId, "Start", [], [])
        {
            Markers = markers.Start,
            MarkerStyle = StartStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id,
            typeof(DaggerfallDungeonMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallWorldFrame.DungeonCoordinates(level.Document.Id),
            Bounds(level, markers, topViews?.Ladder), layers, DaggerfallDungeonLegend.Legend,
            DaggerfallWorldFrame.DungeonGrid());
        return new DaggerfallDungeonMapResult(document, level) { TopViews = tiles };
    }

    /// <summary>Every block square and marker position, padded, and the top views' ladder (see the type remarks).</summary>
    private static MapRectangle Bounds(DaggerfallDungeonLevel level, DaggerfallDungeonMarkerSet markers,
        TopDownLevelLadder? ladder)
    {
        double left = double.PositiveInfinity, top = double.PositiveInfinity;
        double right = double.NegativeInfinity, bottom = double.NegativeInfinity;
        if (DaggerfallWorldFrame.BlocksBounds(level.Cells) is { } blocks)
        {
            left = blocks.X;
            top = blocks.Y;
            right = blocks.X + blocks.Width;
            bottom = blocks.Y + blocks.Height;
        }

        foreach (var marker in markers.Objects.Concat(markers.Start))
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        if (!double.IsFinite(left))
        {
            return DaggerfallWorldFrame.BlockBounds(0, 0);
        }

        var padding = DaggerfallWorldCatalogBuilder.DungeonFramePadding;
        left -= padding;
        top -= padding;
        right += padding;
        bottom += padding;
        if (ladder is not null)
        {
            left = Math.Min(left, ladder.Origin.X);
            top = Math.Min(top, ladder.Origin.Y);
            right = Math.Max(right, ladder.Origin.X + ladder.Width);
            bottom = Math.Max(bottom, ladder.Origin.Y + ladder.Height);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }
}

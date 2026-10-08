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
}

/// <summary>
///     Builds the map document of one Daggerfall dungeon, top down: its RDB block grid (each used slot's 2,048-unit square
///     and a marker at its center) and every object of every resolved block as a structured marker
///     (<see cref="DaggerfallDungeonMarkers" />), with the legend (<see cref="DaggerfallDungeonLegend" />) and the block
///     grid, in the frame the dungeon's scene shares (<see cref="DaggerfallWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The blocks (outlines and block markers), then the objects (models, models with an action, flats,
///         and, off by default, editor flats, lights and what FALL.EXE never loads), then the start marker, which draws last
///         and wins a click. This is the CLI's dungeon plan (<c>classic block export</c>'s RDB plan, one dot per object) over
///         the whole grid, as <c>classic dungeon export</c> assembles it.
///     </para>
///     <para>
///         <b>Bounds.</b> Every block square and every object position (seven retail objects stray up to 664 units past their
///         block), padded by <see cref="DaggerfallWorldCatalogBuilder.DungeonFramePadding" />.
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

    /// <summary>The objects layer.</summary>
    public const string ObjectsLayerId = "daggerfall.dungeon.objects";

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
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The map.</returns>
    public static DaggerfallDungeonMapResult Build(DaggerfallDungeonLevel level, object sourceIdentity,
        long generation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var markers = DaggerfallDungeonMarkers.Build(level, cancellationToken);
        var layers = new List<MapLayer>(3)
        {
            new(BlocksLayerId, "Blocks", [], markers.Outlines)
            {
                Markers = markers.Blocks,
                MarkerStyle = BlockStyle
            },
            new(ObjectsLayerId, "Objects", [], [])
            {
                Markers = markers.Objects,
                MarkerStyle = ObjectStyle
            },
            new(StartLayerId, "Start", [], [])
            {
                Markers = markers.Start,
                MarkerStyle = StartStyle
            }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id,
            typeof(DaggerfallDungeonMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallWorldFrame.DungeonCoordinates(level.Document.Id),
            Bounds(level, markers), layers, DaggerfallDungeonLegend.Legend, DaggerfallWorldFrame.DungeonGrid());
        return new DaggerfallDungeonMapResult(document, level);
    }

    /// <summary>Every block square and marker position, padded (see the type remarks).</summary>
    private static MapRectangle Bounds(DaggerfallDungeonLevel level, DaggerfallDungeonMarkerSet markers)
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
        return new MapRectangle(left - padding, top - padding, right - left + 2 * padding,
            bottom - top + 2 * padding);
    }
}

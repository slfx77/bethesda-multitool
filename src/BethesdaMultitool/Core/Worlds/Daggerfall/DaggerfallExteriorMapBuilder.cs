using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>A Daggerfall exterior map, the level it was built from (its inspection reads the blocks back) and its index.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded exterior.</param>
internal sealed record DaggerfallExteriorMapResult(MapDocument Document, DaggerfallExteriorLevel Level)
{
    /// <summary>The document's marker bridge and lookup.</summary>
    public DaggerfallMapIndex Index { get; } = new(Document);
}

/// <summary>
///     Builds the map document of one Daggerfall exterior, top down and north up: the composed automap
///     (<see cref="DaggerfallExteriorAutomap" />), the block grid (each slot's 4,096-unit square and a marker at its center)
///     and one marker per sub-block (<see cref="DaggerfallExteriorMarkers" />), with the legend
///     (<see cref="DaggerfallExteriorLegend" />) and the grid numbered with the game's (column, row), in the frame the
///     exterior's scene shares (<see cref="DaggerfallExteriorFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The automap raster, then the blocks (outlines and markers), then the buildings, which draw last and
///         win a click.
///     </para>
///     <para>
///         <b>Bounds.</b> The grid and every building position, padded by <see cref="FramePadding" />.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class DaggerfallExteriorMapBuilder
{
    /// <summary>The automap layer.</summary>
    public const string AutomapLayerId = "daggerfall.exterior.automap";

    /// <summary>The blocks layer.</summary>
    public const string BlocksLayerId = "daggerfall.exterior.blocks";

    /// <summary>The buildings layer.</summary>
    public const string BuildingsLayerId = "daggerfall.exterior.buildings";

    /// <summary>The automap layer's label.</summary>
    public const string AutomapLabel = "Automap (diagnostic hues per code)";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "daggerfall.exterior-marker";

    /// <summary>Block units the map's bounds and an exterior entry's default frame extend beyond the grid.</summary>
    public const double FramePadding = 256;

    /// <summary>Block markers: 10-DIP dots at block centers, labeled above 0.01 DIP per block unit, hit last.</summary>
    public static MapMarkerStyle BlockStyle { get; } = new()
    {
        Diameter = 10,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.01,
        HitPriority = 0
    };

    /// <summary>Buildings: 6-DIP dots, labeled above 0.1 DIP per block unit, hit first.</summary>
    public static MapMarkerStyle BuildingStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 9,
        MinimumHitRadius = 7,
        LabelMinimumScale = 0.1,
        HitPriority = 1
    };

    /// <summary>The map rectangle an exterior entry opens on: its grid, padded.</summary>
    /// <param name="layout">The location's layout, with at least one slot.</param>
    /// <returns>The rectangle.</returns>
    public static MapRectangle DefaultFrame(DaggerfallExteriorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return Padded(DaggerfallExteriorFrame.AutomapBounds(layout.Width, layout.Height));
    }

    /// <summary>Builds the map of a loaded exterior.</summary>
    /// <param name="level">The level, whose layout has at least one slot.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The map.</returns>
    public static DaggerfallExteriorMapResult Build(DaggerfallExteriorLevel level, object sourceIdentity,
        long generation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var markers = DaggerfallExteriorMarkers.Build(level, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var layers = new List<MapLayer>(3)
        {
            new(AutomapLayerId, AutomapLabel, [DaggerfallExteriorAutomap.Raster(level)], []),
            new(BlocksLayerId, "Blocks", [], markers.Outlines)
            {
                Markers = markers.Blocks,
                MarkerStyle = BlockStyle
            },
            new(BuildingsLayerId, "Buildings", [], [])
            {
                Markers = markers.Buildings,
                MarkerStyle = BuildingStyle
            }
        };
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id,
            typeof(DaggerfallExteriorMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallExteriorFrame.Coordinates(level.Document.Id),
            Bounds(level, markers), layers, DaggerfallExteriorLegend.Legend, DaggerfallExteriorFrame.Grid());
        return new DaggerfallExteriorMapResult(document, level);
    }

    /// <summary>The grid and every building position, padded (see the type remarks).</summary>
    private static MapRectangle Bounds(DaggerfallExteriorLevel level, DaggerfallExteriorMarkerSet markers)
    {
        var grid = DaggerfallExteriorFrame.AutomapBounds(level.Layout.Width, level.Layout.Height);
        double left = grid.X, top = grid.Y, right = grid.X + grid.Width, bottom = grid.Y + grid.Height;
        foreach (var marker in markers.Buildings)
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        return Padded(new MapRectangle(left, top, right - left, bottom - top));
    }

    private static MapRectangle Padded(MapRectangle rectangle)
    {
        return new MapRectangle(rectangle.X - FramePadding, rectangle.Y - FramePadding,
            rectangle.Width + 2 * FramePadding, rectangle.Height + 2 * FramePadding);
    }
}

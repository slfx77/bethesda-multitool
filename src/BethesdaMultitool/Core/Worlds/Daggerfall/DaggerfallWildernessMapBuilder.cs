using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>A wilderness map, the level it was built from, the block's locations and its index.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded wilderness.</param>
/// <param name="Locations">The locations whose pixel lies in the block, each with its region.</param>
/// <param name="TopView">The deferred top view, or null.</param>
internal sealed record DaggerfallWildernessMapResult(
    MapDocument Document,
    DaggerfallWildernessLevel Level,
    IReadOnlyList<(DaggerfallRegion Region, DaggerfallLocation Location)> Locations,
    TopDownTileSource? TopView)
{
    /// <summary>The document's marker bridge and lookup.</summary>
    public DaggerfallMapIndex Index { get; } = new(Document);
}

/// <summary>
///     Builds the map document of one Daggerfall wilderness, top down and north up, in the frame its scene shares
///     (<see cref="DaggerfallWildernessFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The textured top view of the 3D scene (<see cref="DaggerfallWildernessTopView" />, the ground and
///         the city's roofs, visible), the terrain's height index as a diagnostic gray raster (hidden), the four resident map
///         pixels (outlines and a marker at each center, the arrival pixel's outline wider), the flattened rectangles
///         (outlines and markers) and the locations whose pixel lies in the block (a marker each at its grid's center, its
///         identity the location's DLOC FormID, as the world map's).
///     </para>
///     <para>
///         <b>Bounds.</b> The block, (0, 0, 65,536, 65,536). <b>Grid.</b> The map pixels, 32,768 block units a cell.
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class DaggerfallWildernessMapBuilder
{
    /// <summary>The height raster layer.</summary>
    public const string HeightsLayerId = "daggerfall.wilderness.heights";

    /// <summary>The height raster's label.</summary>
    public const string HeightsLabel = "Height (diagnostic, gray)";

    /// <summary>The map pixels layer.</summary>
    public const string PixelsLayerId = "daggerfall.wilderness.pixels";

    /// <summary>The flattened rectangles layer.</summary>
    public const string PlateausLayerId = "daggerfall.wilderness.plateaus";

    /// <summary>The locations layer.</summary>
    public const string LocationsLayerId = "daggerfall.wilderness.locations";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "daggerfall.wilderness-marker";

    /// <summary>Markers: 10-DIP dots, labeled above 0.005 DIP per block unit.</summary>
    public static MapMarkerStyle MarkerStyle { get; } = new()
    {
        Diameter = 10,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.005,
        HitPriority = 1
    };

    /// <summary>Builds the map of a loaded wilderness.</summary>
    /// <param name="level">The level.</param>
    /// <param name="locations">The locations whose pixel lies in the block, with their regions.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="topView">The deferred top view, or null for the diagnostic layers alone.</param>
    /// <returns>The map.</returns>
    public static DaggerfallWildernessMapResult Build(DaggerfallWildernessLevel level,
        IReadOnlyList<(DaggerfallRegion Region, DaggerfallLocation Location)> locations, object sourceIdentity,
        long generation, TopDownTileSource? topView = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var layers = new List<MapLayer>(5);
        if (topView is not null)
        {
            layers.Add(new MapLayer(DaggerfallWildernessTopView.TopLayerId, DaggerfallWildernessTopView.TopLayerLabel, [],
                []) { TileSource = topView });
        }

        layers.Add(new MapLayer(HeightsLayerId, HeightsLabel, [HeightRaster(level.Maps)], [], visible: false));
        layers.Add(PixelsLayer(level));
        layers.Add(PlateausLayer(level));
        layers.Add(LocationsLayer(level, locations));
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id,
            typeof(DaggerfallWildernessMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallWildernessFrame.Coordinates(level.Document.Id),
            DaggerfallWildernessFrame.BlockBounds, layers, DaggerfallWildernessLegend.Legend,
            DaggerfallWildernessFrame.PixelGrid());
        return new DaggerfallWildernessMapResult(document, level, locations, topView);
    }

    /// <summary>The height index of every map vertex as gray (2 x index), one pixel per vertex over the block.</summary>
    /// <param name="maps">The resident terrain.</param>
    /// <returns>The raster.</returns>
    public static MapRaster HeightRaster(DaggerfallTerrainMaps maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        const int side = DaggerfallTerrainMaps.Side;
        var pixels = new byte[side * side * 4];
        for (var row = 0; row < side; row++)
        {
            for (var column = 0; column < side; column++)
            {
                var gray = (byte)(2 * maps.HeightIndex(row, column));
                var offset = (row * side + column) * 4;
                pixels[offset] = gray;
                pixels[offset + 1] = gray;
                pixels[offset + 2] = gray;
                pixels[offset + 3] = 255;
            }
        }

        return new MapRaster(new DecodedImage(side, side, pixels), DaggerfallWildernessFrame.BlockBounds);
    }

    private static MapLayer PixelsLayer(DaggerfallWildernessLevel level)
    {
        var shapes = new List<MapShape>(DaggerfallTerrainMaps.Slots);
        var markers = new List<MapMarker>(DaggerfallTerrainMaps.Slots);
        var arrivalSlot = level.Arrival.Order.Order[0].Slot;
        var color = DaggerfallWildernessLegend.Color(DaggerfallWildernessLegend.Pixel);
        for (var slot = 0; slot < DaggerfallTerrainMaps.Slots; slot++)
        {
            var bounds = DaggerfallWildernessFrame.PixelBounds(slot);
            shapes.Add(new MapShape(MapShapeKind.Rectangle,
                [new MapPoint(bounds.X, bounds.Y), new MapPoint(bounds.X + bounds.Width, bounds.Y + bounds.Height)],
                color with { W = 0.9f }, null, slot == arrivalSlot ? 3f : 1.5f));
            var (column, row) = level.PixelOf(slot);
            markers.Add(new MapMarker(DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.Pixel, slot, 0),
                new MapPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2),
                string.Create(CultureInfo.InvariantCulture,
                    $"Pixel ({column}, {row}){(slot == arrivalSlot ? ", arrival" : string.Empty)}"),
                DaggerfallWildernessLegend.Pixel));
        }

        return new MapLayer(PixelsLayerId, "Map pixels", [], shapes)
        {
            Markers = markers,
            MarkerStyle = MarkerStyle
        };
    }

    private static MapLayer PlateausLayer(DaggerfallWildernessLevel level)
    {
        var shapes = new List<MapShape>();
        var markers = new List<MapMarker>();
        var color = DaggerfallWildernessLegend.Color(DaggerfallWildernessLegend.Plateau);
        foreach (var pass in level.Arrival.Passes)
        {
            if (pass.Plateau is not { IsFlattened: true } plateau)
            {
                continue;
            }

            var bounds = DaggerfallWildernessFrame.PlateauBounds(plateau);
            shapes.Add(new MapShape(MapShapeKind.Rectangle,
                [new MapPoint(bounds.X, bounds.Y), new MapPoint(bounds.X + bounds.Width, bounds.Y + bounds.Height)],
                color with { W = 0.9f }, color with { W = 0.15f }, 1.5f));
            markers.Add(new MapMarker(DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.Plateau, pass.Slot, 0),
                new MapPoint(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2),
                string.Create(CultureInfo.InvariantCulture,
                    $"{plateau.Location.Name}: level {plateau.Level} ({plateau.LevelUnits} units)"),
                DaggerfallWildernessLegend.Plateau));
        }

        return new MapLayer(PlateausLayerId, "Flattened rectangles", [], shapes)
        {
            Markers = markers,
            MarkerStyle = MarkerStyle
        };
    }

    private static MapLayer LocationsLayer(DaggerfallWildernessLevel level,
        IReadOnlyList<(DaggerfallRegion Region, DaggerfallLocation Location)> locations)
    {
        var markers = new List<MapMarker>(locations.Count);
        foreach (var (region, location) in locations)
        {
            markers.Add(new MapMarker(DaggerfallWorldLegend.Element(region.Index, location.Index),
                LocationPoint(level, location), location.Name, DaggerfallWildernessLegend.Location));
        }

        return new MapLayer(LocationsLayerId, "Locations", [], [])
        {
            Markers = markers,
            MarkerStyle = MarkerStyle
        };
    }

    /// <summary>A location's marker point: its exterior grid's center from the header origin, or the origin itself.</summary>
    /// <param name="level">The level (the frame's origin).</param>
    /// <param name="location">The location.</param>
    /// <returns>The map point.</returns>
    public static MapPoint LocationPoint(DaggerfallWildernessLevel level, DaggerfallLocation location)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(location);
        var half = DaggerfallExteriorLayout.BlockSide / 2.0;
        return level.MapPointOf(location.WorldX + half * location.GridWidth,
            location.WorldY + half * location.GridHeight);
    }
}

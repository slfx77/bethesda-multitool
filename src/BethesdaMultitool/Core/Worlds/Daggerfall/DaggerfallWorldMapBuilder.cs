using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The inputs of the world map: MAPS.BSA, the three world rasters and the travel map's palette, or why each raster is
///     missing.
/// </summary>
/// <param name="Maps">The install's MAPS.BSA.</param>
/// <param name="Woods">WOODS.WLD, or null.</param>
/// <param name="WoodsReason">Why WOODS.WLD is not drawn, or null.</param>
/// <param name="Climate">CLIMATE.PAK, or null.</param>
/// <param name="ClimateReason">Why CLIMATE.PAK is not drawn, or null.</param>
/// <param name="Politic">POLITIC.PAK, or null.</param>
/// <param name="PoliticReason">Why POLITIC.PAK is not drawn, or null.</param>
internal sealed record DaggerfallWorldMapInputs(
    DaggerfallMapsFile Maps,
    DaggerfallWoodsFile? Woods,
    string? WoodsReason,
    DaggerfallPakFile? Climate,
    string? ClimateReason,
    DaggerfallPakFile? Politic,
    string? PoliticReason)
{
    /// <summary>
    ///     FMAP_PAL.COL as the travel map shows it (<see cref="DaggerfallTravelMapPalette.Parse" />), whose dot colors
    ///     the location categories take; null for BMT's hues.
    /// </summary>
    public Palette? TravelPalette { get; init; }

    /// <summary>Why FMAP_PAL.COL is not used, or null.</summary>
    public string? TravelPaletteReason { get; init; }

    /// <summary>
    ///     The world's size (<see cref="DaggerfallWorldDimensions.ForDataRoot" />): retail's 1,000 x 500 unless the
    ///     install's WOODS.WLD declares and tiles to another (the 1996 demos' 28 x 25). The overlays must be
    ///     <see cref="DaggerfallWorldDimensions.PakWidth" /> x <see cref="DaggerfallWorldDimensions.Height" /> to be
    ///     drawn.
    /// </summary>
    public DaggerfallWorldDimensions Dimensions { get; init; } = DaggerfallWorldDimensions.Retail;

    /// <summary>
    ///     Why the map holds no place (the install ships no MAPS.BSA, the 1995 demos), stated in the locations layer's
    ///     label, or null.
    /// </summary>
    public string? LocationsReason { get; init; }
}

/// <summary>The world map, the MAPS.BSA its inspection reads the locations from, and its marker index.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Maps">The install's MAPS.BSA.</param>
internal sealed record DaggerfallWorldMapResult(MapDocument Document, DaggerfallMapsFile Maps)
{
    /// <summary>The document's marker bridge and lookup, shared by every entry that opens the world map.</summary>
    public DaggerfallMapIndex Index { get; } = new(Document);

    /// <summary>
    ///     Why the location categories show BMT's hues instead of the travel map's dot colors (the install holds no readable
    ///     FMAP_PAL.COL), or null when they show the game's.
    /// </summary>
    public string? TravelColorsReason { get; init; }
}

/// <summary>
///     Builds the Daggerfall world map, the one document the world, region and location entries open: WOODS.WLD's heightmap
///     and the CLIMATE and POLITIC overlays as one exclusive group of rasters, one structured marker per location, the legend
///     (<see cref="DaggerfallWorldLegend" />: the travel map's filter groups and dot colors) and the map-pixel grid bounded to
///     the world's pixels, in the world map frame (<see cref="DaggerfallWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> The pixels the classic map pane and <c>classic map export</c> draw (<see cref="DaggerfallMapLevel2DSource" />,
///         through the same <c>VoxelLayerRasterizer</c> loops as the CLI's <c>DaggerfallMapRenderer</c>): the heightmap as
///         grey (elevation byte to luminance), placed over (0, 0, 1,000, 500), pixel (x, y) over map pixel (x, y); each
///         overlay in stable diagnostic hues per value (the values index engine tables, they are not colors), placed over
///         (-1, 0, 1,001, 500) (<see cref="DaggerfallWorldFrame.OverlayBounds" />), its stored column c over map pixel column
///         c - 1, as FALL.EXE reads it. One pixel per map pixel. The elevation shows first; a missing or unreadable file keeps
///         an empty layer whose label says why.
///     </para>
///     <para>
///         <b>Declared world size</b> (DF-DEMO-DETECT). Every rectangle above is the world's own
///         (<see cref="DaggerfallWorldMapInputs.Dimensions" />, the 1996 demos' 28 x 25): the heightmap over
///         (0, 0, W, H), the overlays over <see cref="DaggerfallWorldFrame.OverlayBoundsOf" /> (-1, 0, W + 1, H), the
///         document over <see cref="DaggerfallWorldFrame.WorldBoundsOf" />. An overlay of another size is not drawn,
///         its label naming both sizes. An install without MAPS.BSA (the 1995 demos) has no marker, and the locations
///         layer's label says why (<see cref="DaggerfallWorldMapInputs.LocationsReason" />).
///     </para>
///     <para>
///         <b>Markers.</b> One per location at the center of its map pixel, in its type's category, labeled with its name;
///         the element identity is the location's DLOC FormID. The categories take FMAP_PAL.COL's dot colors when the
///         install holds a readable one (<see cref="DaggerfallWorldInstall.TravelMapPaletteFileName" />), else BMT's hues
///         (<see cref="DaggerfallWorldMapResult.TravelColorsReason" /> says why). The inspection
///         (<see cref="DaggerfallWorldInspection" />) reads the location back from MAPS.BSA: its region, pixel, coordinates,
///         travel map dot, exterior, buildings and dungeon.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class DaggerfallWorldMapBuilder
{
    /// <summary>The elevation layer.</summary>
    public const string ElevationLayerId = "daggerfall.world.elevation";

    /// <summary>The climate layer.</summary>
    public const string ClimateLayerId = "daggerfall.world.climate";

    /// <summary>The political layer.</summary>
    public const string PoliticLayerId = "daggerfall.world.politic";

    /// <summary>The exclusive group of the three rasters.</summary>
    public const string BackgroundGroupId = "daggerfall.world.background";

    /// <summary>The locations layer.</summary>
    public const string LocationsLayerId = "daggerfall.world.locations";

    /// <summary>The inspection granularity: one target per location marker.</summary>
    public const string MarkerGranularity = "daggerfall.location";

    /// <summary>Location markers: 6-DIP dots, labeled above 6 DIPs per map pixel.</summary>
    public static MapMarkerStyle LocationStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 9,
        MinimumHitRadius = 7,
        LabelMinimumScale = 6,
        HitPriority = 1
    };

    /// <summary>Builds the world map.</summary>
    /// <param name="inputs">MAPS.BSA and the rasters.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers and regions.</param>
    /// <returns>The map.</returns>
    public static DaggerfallWorldMapResult Build(DaggerfallWorldMapInputs inputs, object sourceIdentity,
        long generation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var dimensions = inputs.Dimensions;
        Level2DRender? elevation = inputs.Woods is { } woods
            ? new DaggerfallMapLevel2DSource(woods, null).Render(Level2DLayer.Floor)
            : null;
        var elevationBounds = inputs.Woods is { } drawn
            ? new MapRectangle(0, 0, drawn.Width, drawn.Height)
            : new MapRectangle(0, 0, dimensions.Width, dimensions.Height);
        var overlayBounds = DaggerfallWorldFrame.OverlayBoundsOf(dimensions);
        var (climate, climateReason) = FittedOverlay(inputs.Climate, inputs.ClimateReason, dimensions);
        var (politic, politicReason) = FittedOverlay(inputs.Politic, inputs.PoliticReason, dimensions);
        var rasters = new (string Id, string Label, string FileName, Level2DRender? Render, MapRectangle Bounds,
            string? Reason)[]
            {
                (ElevationLayerId, "Elevation (WOODS.WLD, grey)", DaggerfallWorldInstall.WoodsFileName, elevation,
                    elevationBounds, inputs.WoodsReason),
                (ClimateLayerId, "Climate (CLIMATE.PAK, diagnostic hues)", DaggerfallWorldInstall.ClimateFileName,
                    Overlay(climate), overlayBounds, climateReason),
                (PoliticLayerId, "Political regions (POLITIC.PAK, diagnostic hues)",
                    DaggerfallWorldInstall.PoliticFileName, Overlay(politic), overlayBounds, politicReason)
            };
        var layers = new List<MapLayer>(rasters.Length + 1);
        var shown = false;
        foreach (var raster in rasters)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var visible = !shown && raster.Render is not null;
            shown |= visible;
            layers.Add(RasterLayer(raster.Id, raster.Label, raster.FileName, raster.Render, raster.Bounds,
                raster.Reason, visible));
        }

        var markers = new List<MapMarker>(inputs.Maps.LocationCount);
        foreach (var region in inputs.Maps.Regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var location in region.Locations)
            {
                markers.Add(new MapMarker(DaggerfallWorldLegend.Element(region.Index, location.Index),
                    DaggerfallWorldFrame.LocationPoint(location), location.Name,
                    DaggerfallWorldLegend.Category(location.LocationType)));
            }
        }

        var locationsLabel = inputs.LocationsReason is { } none ? "Locations: none, " + none : "Locations";
        layers.Add(new MapLayer(LocationsLayerId, locationsLabel, [], [])
        {
            Markers = markers,
            MarkerStyle = LocationStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, DaggerfallWorldIds.World,
            typeof(DaggerfallWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallWorldFrame.WorldCoordinates,
            DaggerfallWorldFrame.WorldBoundsOf(dimensions), layers, DaggerfallWorldLegend.Create(inputs.TravelPalette),
            DaggerfallWorldFrame.WorldGrid(dimensions));
        return new DaggerfallWorldMapResult(document, inputs.Maps)
        {
            TravelColorsReason = inputs.TravelPalette is null
                ? inputs.TravelPaletteReason ?? "the install holds no " + DaggerfallWorldInstall.TravelMapPaletteFileName
                : null
        };
    }

    private static Level2DRender? Overlay(DaggerfallPakFile? pak)
    {
        return pak is null ? null : new DaggerfallMapLevel2DSource(null, pak).Render(Level2DLayer.Overlay);
    }

    /// <summary>
    ///     An overlay that fits the world ((W + 1) x H values), or none with the reason naming both sizes (an overlay
    ///     never stretches over a world of another size).
    /// </summary>
    private static (DaggerfallPakFile? Pak, string? Reason) FittedOverlay(DaggerfallPakFile? pak, string? reason,
        DaggerfallWorldDimensions dimensions)
    {
        if (pak is null || (pak.Width == dimensions.PakWidth && pak.Height == dimensions.Height))
        {
            return (pak, reason);
        }

        return (null, string.Create(CultureInfo.InvariantCulture,
            $"its {pak.Width} x {pak.Height} values do not fit the {dimensions} world, which needs " +
            $"{dimensions.PakWidth} x {dimensions.Height}"));
    }

    /// <summary>
    ///     One raster of the exclusive group: the image over its rectangle; or an empty layer whose label names the file and
    ///     why it is not drawn.
    /// </summary>
    private static MapLayer RasterLayer(string id, string label, string fileName, Level2DRender? render,
        MapRectangle bounds, string? reason, bool visible)
    {
        if (render is not { } image)
        {
            return new MapLayer(id, fileName + ": not shown, " + (reason ?? "the install holds no " + fileName), [],
                [], false)
            {
                ExclusiveGroupId = BackgroundGroupId
            };
        }

        return new MapLayer(id, label,
            [new MapRaster(new DecodedImage(image.Width, image.Height, image.Rgba), bounds)], [], visible)
        {
            ExclusiveGroupId = BackgroundGroupId
        };
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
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

    /// <summary>
    ///     Why the building classes show BMT's hues instead of PAL.RAW's entries (FALL.EXE opens no town automap at the
    ///     location, or the install holds no readable PAL.RAW), or null when they show the game's.
    /// </summary>
    public string? ClassColorsReason { get; init; }
}

/// <summary>
///     Builds the map document of one Daggerfall exterior, top down and north up: the composed automap
///     (<see cref="DaggerfallExteriorAutomap" />), the block grid (each slot's 4,096-unit square and a marker at its center)
///     and one marker per sub-block (<see cref="DaggerfallExteriorMarkers" />), with the legend
///     (<see cref="DaggerfallExteriorLegend" />: the buildings in the town automap's four color classes, through PAL.RAW
///     where the game shows its town automap) and the grid numbered with the game's (column, row), in the frame the
///     exterior's scene shares (<see cref="DaggerfallExteriorFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Layers.</b> The automap raster in diagnostic hues per code (<see cref="AutomapLayerId" />), then the game's
///         automap (<see cref="GameColorsLayerId" />: FALL.EXE's own town automap colors through PAL.RAW,
///         <see cref="DaggerfallExteriorAutomap.GameColorRaster" />, transparent where the game draws nothing; owner decision
///         2026-10-14, an engine-drawn layer), then the blocks (outlines and markers), then the buildings, which draw last
///         and win a click. The game's automap layer exists only when PAL.RAW was read and the game opens a town automap at
///         the location (<see cref="DaggerfallExteriorAutomap.IsShownInGame(DaggerfallLocation)" />: record header byte 105
///         of 0, 1, 2, 3, 5, 6 or 8). Where it exists it is the visible default and the diagnostic hues are hidden: the
///         owner's standing rule of 2026-10-13 takes the engine's behavior as the default where it is known, and the automap
///         verifier's item 8 has the game colors replace the hues, the hues behind an option. Elsewhere (location types 4,
///         7 and 9 to 14, or no readable PAL.RAW) the diagnostic automap is the only automap and stays visible.
///     </para>
///     <para>
///         The building classes take PAL.RAW's entries under the same condition (the legend is
///         <see cref="DaggerfallExteriorLegend.Create" /> of PAL.RAW where the game opens a town automap, else of null), so
///         a location without one keeps BMT's hues, like its automap, and the Inspection says why
///         (<see cref="DaggerfallExteriorMapResult.ClassColorsReason" />).
///     </para>
///     <para>
///         Both automap layers are plain checkboxes, so the automap can be hidden altogether (an exclusive group would offer
///         radio buttons with no "none"). The game's layer supersedes the diagnostic one while it is visible
///         (<see cref="MapLayer.SupersedesLayerIds" />: neither drawn nor hit-tested), so the opaque diagnostic raster never
///         shows under it, where its dark gray and hues would fill every cell the game leaves empty (codes 0, 250 and 251)
///         and read as game colors; with the game's layer off, the diagnostic one draws when checked. A block's Inspection
///         lists what the game draws of the block by color (<see cref="DaggerfallExteriorAutomap.GameColorKey" />).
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

    /// <summary>
    ///     The game's automap layer: FALL.EXE's own colors, visible where it exists and superseding the diagnostic automap
    ///     (see the type remarks).
    /// </summary>
    public const string GameColorsLayerId = "daggerfall.exterior.automap-game";

    /// <summary>The game's automap layer's label.</summary>
    public const string GameColorsLabel = "Automap (game colors)";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "daggerfall.exterior-marker";

    /// <summary>Block units the map's bounds and an exterior entry's default frame extend beyond the grid.</summary>
    public const double FramePadding = 256;

    /// <summary>The layers the game's automap supersedes while it is visible: the diagnostic automap.</summary>
    private static readonly string[] GameColorsSupersedes = [AutomapLayerId];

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
    /// <param name="gamePalette">
    ///     PAL.RAW (<see cref="DaggerfallPalRaw.Parse" />), or null for no game automap layer and the building classes in
    ///     BMT's hues.
    /// </param>
    /// <param name="gamePaletteReason">Why PAL.RAW was not read, or null; the Inspection's reason for BMT's hues.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The map.</returns>
    public static DaggerfallExteriorMapResult Build(DaggerfallExteriorLevel level, object sourceIdentity,
        long generation, Palette? gamePalette = null, string? gamePaletteReason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var markers = DaggerfallExteriorMarkers.Build(level, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // The game's colors, the automap's and the building classes', only where the game opens a town automap (see the
        // type remarks).
        var shownPalette = DaggerfallExteriorAutomap.IsShownInGame(level.Location) ? gamePalette : null;
        var gameRaster = shownPalette is not null ? DaggerfallExteriorAutomap.GameColorRaster(level, shownPalette) : null;
        // The diagnostic hues hide behind the game's automap where it exists, else they are the only automap (see the type
        // remarks).
        var layers = new List<MapLayer>(4)
        {
            new(AutomapLayerId, AutomapLabel, [DaggerfallExteriorAutomap.Raster(level)], [], visible: gameRaster is null)
        };
        if (gameRaster is not null)
        {
            layers.Add(new MapLayer(GameColorsLayerId, GameColorsLabel, [gameRaster], [])
            {
                SupersedesLayerIds = GameColorsSupersedes
            });
        }

        layers.Add(new MapLayer(BlocksLayerId, "Blocks", [], markers.Outlines)
        {
            Markers = markers.Blocks,
            MarkerStyle = BlockStyle
        });
        layers.Add(new MapLayer(BuildingsLayerId, "Buildings", [], [])
        {
            Markers = markers.Buildings,
            MarkerStyle = BuildingStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id,
            typeof(DaggerfallExteriorMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, DaggerfallExteriorFrame.Coordinates(level.Document.Id),
            Bounds(level, markers), layers, DaggerfallExteriorLegend.Create(shownPalette), DaggerfallExteriorFrame.Grid());
        return new DaggerfallExteriorMapResult(document, level)
        {
            ClassColorsReason = ClassHueReason(level.Location, gamePalette, gamePaletteReason)
        };
    }

    /// <summary>
    ///     Why the building classes show BMT's hues (see the type remarks): FALL.EXE opens no town automap at the location,
    ///     or the install holds no readable PAL.RAW; null when they show PAL.RAW's entries.
    /// </summary>
    private static string? ClassHueReason(DaggerfallLocation location, Palette? gamePalette,
        string? gamePaletteReason)
    {
        if (!DaggerfallExteriorAutomap.IsShownInGame(location))
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"FALL.EXE opens no town automap for location type {location.HeaderByte105} (record header byte 105)");
        }

        return gamePalette is null ? gamePaletteReason ?? "the install holds no " + DaggerfallPalRaw.FileName : null;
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

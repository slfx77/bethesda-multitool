using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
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

    /// <summary>The top view's tile source (<see cref="DaggerfallExteriorTopView" />), or null when the map has none.</summary>
    public TopDownTileSource? TopView { get; init; }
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
///         <b>Layers.</b> The textured top view (<see cref="DaggerfallExteriorTopView.TopLayerId" />: the up-facing front of
///         the exterior's own 3D scene, streamed as tiles, <see cref="DaggerfallExteriorTopView" />), when the source gives
///         one; then the automap raster in diagnostic hues per code (<see cref="AutomapLayerId" />), then the game's automap
///         (<see cref="GameColorsLayerId" />: FALL.EXE's own town automap colors through PAL.RAW,
///         <see cref="DaggerfallExteriorAutomap.GameColorRaster" />, transparent where the game draws nothing; owner decision
///         2026-10-14, an engine-drawn layer), then the blocks (outlines and markers), then the buildings, which draw last
///         and win a click. The game's automap layer exists only when PAL.RAW was read and the game opens a town automap at
///         the location (<see cref="DaggerfallExteriorAutomap.IsShownInGame(DaggerfallLocation)" />: record header byte 105
///         of 0, 1, 2, 3, 5, 6 or 8).
///     </para>
///     <para>
///         <b>Default visibility.</b> With a top view, it is the visible default and both automaps are hidden, one click
///         away (owner call O-1, recorded at the design's recommendation 2026-10-28, the Arena precedent: the owner's
///         2026-10-14 decision has a 2D map show the picture the 3D view draws, with the game's own automap colors as another
///         layer). FALL.EXE draws no textured top view, so this default departs from the standing rule of 2026-10-13 (the
///         engine's behavior as the default where it is known) by the owner's own later decision; the game's automap is the
///         engine-drawn layer the owner keeps. Without a top view (no block resolves) the earlier rule holds: where the
///         game's automap exists it is the visible default and the diagnostic hues are hidden (the automap verifier's item
///         8 has the game colors replace the hues, the hues behind an option); elsewhere (location types 4, 7 and 9 to 14,
///         or no readable PAL.RAW) the diagnostic automap is the only automap and stays visible.
///     </para>
///     <para>
///         <b>Building dots.</b> The top view supersedes the buildings layer (<see cref="MapLayer.SupersedesLayerIds" />:
///         while it shows, Shared neither draws nor hit-tests the building dots; owner's note on the Daggerfall top views,
///         2026-11-23: "I don't think the model dots are needed if the model itself is rendered"): every sub-block of a
///         resolved block is part of the block the top view draws whole, so its exterior models show there, and a block
///         that does not load fails the whole top view rather than dropping its buildings. With the top view turned off
///         the building dots show over the automaps again. The block markers and outlines stay: a block is a grid cell, no
///         model. While the top view shows, a click on a building does not select it (the superseded layer is not
///         hit-tested).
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

    /// <summary>The layers the top view supersedes while it is visible: the building dots.</summary>
    private static readonly string[] TopViewSupersedes = [BuildingsLayerId];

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
    /// <param name="topView">The top view's tile source (see the type remarks), or null for none.</param>
    /// <param name="cancellationToken">Cancels between slots.</param>
    /// <returns>The map.</returns>
    public static DaggerfallExteriorMapResult Build(DaggerfallExteriorLevel level, object sourceIdentity,
        long generation, Palette? gamePalette = null, string? gamePaletteReason = null,
        TopDownTileSource? topView = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var markers = DaggerfallExteriorMarkers.Build(level, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // The game's colors, the automap's and the building classes', only where the game opens a town automap (see the
        // type remarks).
        var shownPalette = DaggerfallExteriorAutomap.IsShownInGame(level.Location) ? gamePalette : null;
        var gameRaster = shownPalette is not null ? DaggerfallExteriorAutomap.GameColorRaster(level, shownPalette) : null;
        // The top view is the visible default where it exists (owner call O-1); else the diagnostic hues hide behind the
        // game's automap where it exists, else they are the only automap (see the type remarks).
        var layers = new List<MapLayer>(5);
        if (topView is not null)
        {
            // The top view draws every building's model, so it supersedes their dots (see the type remarks).
            layers.Add(new MapLayer(DaggerfallExteriorTopView.TopLayerId, DaggerfallExteriorTopView.TopLayerLabel, [], [])
            {
                TileSource = topView,
                SupersedesLayerIds = TopViewSupersedes
            });
        }

        layers.Add(new MapLayer(AutomapLayerId, AutomapLabel, [DaggerfallExteriorAutomap.Raster(level)], [],
            visible: topView is null && gameRaster is null));
        if (gameRaster is not null)
        {
            layers.Add(new MapLayer(GameColorsLayerId, GameColorsLabel, [gameRaster], [], visible: topView is null)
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
            ClassColorsReason = ClassHueReason(level.Location, gamePalette, gamePaletteReason),
            TopView = topView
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

using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     An Oblivion mobile level map, the level it was built from (its inspection reads the cells back) and the inspection
///     facts of its script placements.
/// </summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The level.</param>
/// <param name="PlacementFacts">
///     Every script marker's inspection properties, by element identity (<see cref="OblivionMobileWorldScriptLayers" />).
/// </param>
internal sealed record OblivionMobileWorldMapResult(
    MapDocument Document,
    OblivionMobileWorldLevel Level,
    IReadOnlyDictionary<ulong, IReadOnlyList<KeyValuePair<string, string>>> PlacementFacts);

/// <summary>
///     Builds the map document of one Oblivion mobile level: the classic 2D pane's pictures as rasters at their own screen
///     positions, the cell grid as lines, the live object tiles and half-cell blockers as structured markers
///     (<see cref="OblivionMobileWorldMarkers" />) and what the scripts that load the level place when it starts
///     (<see cref="OblivionMobileWorldScriptLayers" />), all in the level's frame (<see cref="OblivionMobileWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> The pixels the classic 2D pane draws (<see cref="OblivionMobileLevel2DSource" />, one decode
///         path), each placed at the screen origin it was drawn from (<see cref="OblivionMobileLevel2DSource.RenderPlaced" />),
///         so the pictures line up with each other, with the grid and with the markers. Two of them are the game's OWN TILE
///         ART: the atlas's PNG sheets cut and composited in the engine's i-outer, j-inner walk, the background layers in
///         one picture, one whole layer after another as the game pre-renders them, and the live object layer in
///         another drawn over it. The third is DIAGNOSTIC: the passability
///         diamonds, open cells slate and blocked or half-blocked cells green (values 1 to 5 alike). The background art and
///         the passability form one exclusive group, the art shown first; a level without background art (no atlas, or a
///         2-layer map whose only tile layer is the live one) shows its passability instead.
///     </para>
///     <para>
///         <b>Layers.</b> The background group, the live object art, the cell grid, then the half-cell blockers and the live
///         object tiles as markers; then one layer per script that loads the level and places something when it starts
///         (<see cref="OblivionMobileWorldScriptLayers" />), drawn last and first to be hit, shown when the map opens
///         only when it is the level's only one.
///     </para>
///     <para>
///         <b>Bounds.</b> The grid's diamond box, every raster (wall art rises above row 0), every marker position and every
///         footprint; the catalog entry frames the grid's box on open (<c>WorldEntry.DefaultFrame</c>).
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the level's
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />).
///     </para>
/// </remarks>
internal static class OblivionMobileWorldMapBuilder
{
    /// <summary>The background tile art layer.</summary>
    public const string ArtLayerId = "oblivion-mobile.art";

    /// <summary>The passability layer.</summary>
    public const string PassabilityLayerId = "oblivion-mobile.passability";

    /// <summary>The exclusive group of the background art and the passability.</summary>
    public const string BackgroundGroupId = "oblivion-mobile.background";

    /// <summary>The live object layer's art.</summary>
    public const string LiveArtLayerId = "oblivion-mobile.live-art";

    /// <summary>The cell grid's lines.</summary>
    public const string GridLayerId = "oblivion-mobile.grid";

    /// <summary>The half-cell blocker markers.</summary>
    public const string HalfBlockersLayerId = "oblivion-mobile.half-blockers";

    /// <summary>The live object tile markers.</summary>
    public const string LiveTilesLayerId = "oblivion-mobile.live-tiles";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "oblivion-mobile.marker";

    /// <summary>The background art layer's label.</summary>
    public const string ArtLabel = "Tile art: background layers (the game's own tiles from the paired atlas)";

    /// <summary>The passability layer's label.</summary>
    public const string PassabilityLabel =
        "Passability (diagnostic colors: green blocked or half-blocked, values 1 to 5; slate open, value 0)";

    /// <summary>The live object art layer's label.</summary>
    public const string LiveArtLabel = "Tile art: live object layer (the last .jtm layer, drawn over the background)";

    /// <summary>The grid layer's label.</summary>
    public const string GridLabel = "Cell grid (diamonds: column i runs down and right, row j down and left)";

    /// <summary>The half-cell blocker layer's label.</summary>
    public const string HalfBlockersLabel = "Half-cell blockers (passability 2 to 5)";

    /// <summary>The live object tile layer's label.</summary>
    public const string LiveTilesLabel = "Live object layer tiles";

    /// <summary>
    ///     A one-byte atlas document with no image entries (a prefix length of 0 and nothing after it): what the passability
    ///     picture is drawn through when the level has no atlas, since <see cref="OblivionMobileLevel2DSource" /> takes one.
    /// </summary>
    private static readonly byte[] EmptyAtlas = [0];

    /// <summary>
    ///     Live object tiles: 6-DIP dots; above 1 DIP a pixel, the art's rectangle as the footprint; labeled above 2 DIPs a
    ///     pixel; first to be hit.
    /// </summary>
    public static MapMarkerStyle LiveTileStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        FootprintMinimumScale = 1,
        LabelMinimumScale = 2,
        HitPriority = 2
    };

    /// <summary>Half-cell blockers: 5-DIP dots, labeled above 3 DIPs a pixel, hit after the tiles.</summary>
    public static MapMarkerStyle HalfBlockerStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 3,
        HitPriority = 1
    };

    /// <summary>Builds the map of a level.</summary>
    /// <param name="level">The level, which shows a map.</param>
    /// <param name="install">The install the atlas's PNG sheets, the scripts and the text tables are read from.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentException">The level shows no map.</exception>
    public static OblivionMobileWorldMapResult Build(OblivionMobileWorldLevel level, OblivionMobileWorldInstall install,
        object sourceIdentity, long generation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        if (level.Map is not { } map)
        {
            throw new ArgumentException("The level shows no map: " + level.Refusal, nameof(level));
        }

        var picture = OblivionMobileLevel2DSource.ForMap(map,
            level.Atlas ?? OblivionMobileAtlas.Parse(EmptyAtlas, "(no atlas)"), install.Read, level.Stem);
        var art = level.Atlas is null ? null : picture.RenderPlaced(Level2DLayer.Floor);
        cancellationToken.ThrowIfCancellationRequested();
        var liveArt = level.Atlas is null ? null : picture.RenderPlaced(Level2DLayer.Overlay);
        cancellationToken.ThrowIfCancellationRequested();
        var passability = picture.RenderPlaced(Level2DLayer.Walls) ??
                          throw new InvalidOperationException("The level's 2D source drew no passability picture.");
        cancellationToken.ThrowIfCancellationRequested();

        var layers = new List<MapLayer>(6);
        if (art is { } background)
        {
            layers.Add(new MapLayer(ArtLayerId, ArtLabel, [Raster(background)], [])
            {
                ExclusiveGroupId = BackgroundGroupId
            });
        }

        layers.Add(new MapLayer(PassabilityLayerId, PassabilityLabel, [Raster(passability)], [], art is null)
        {
            ExclusiveGroupId = BackgroundGroupId
        });
        if (liveArt is { } live)
        {
            layers.Add(new MapLayer(LiveArtLayerId, LiveArtLabel, [Raster(live)], []));
        }

        var markers = OblivionMobileWorldMarkers.Build(map, level.Atlas);
        layers.Add(new MapLayer(GridLayerId, GridLabel, [], markers.GridLines));
        layers.Add(new MapLayer(HalfBlockersLayerId, HalfBlockersLabel, [], [])
        {
            Markers = markers.HalfBlockers,
            MarkerStyle = HalfBlockerStyle
        });
        layers.Add(new MapLayer(LiveTilesLayerId, LiveTilesLabel, [], [])
        {
            Markers = markers.LiveTiles,
            MarkerStyle = LiveTileStyle
        });
        var scripts = OblivionMobileWorldScriptLayers.Build(level, install, cancellationToken);
        layers.AddRange(scripts.Layers);
        var domain = new InspectionDomain(sourceIdentity, generation, OblivionMobileWorldIds.Level(level.Key),
            typeof(OblivionMobileWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, OblivionMobileWorldFrame.Coordinates(level.Key),
            Bounds(OblivionMobileWorldFrame.GridBounds(map.Width, map.Height), layers), layers,
            OblivionMobileWorldLegend.Legend);
        return new OblivionMobileWorldMapResult(document, level, scripts.Facts);
    }

    /// <summary>A placed picture as a map raster on the screen rectangle it was drawn from, pixels borrowed.</summary>
    /// <param name="placed">The picture and its screen origin.</param>
    /// <returns>The raster.</returns>
    public static MapRaster Raster(OblivionMobilePlacedRender placed)
    {
        var render = placed.Render;
        return new MapRaster(new DecodedImage(render.Width, render.Height, render.Rgba),
            new MapRectangle(placed.ScreenX, placed.ScreenY, render.Width, render.Height));
    }

    /// <summary>The grid's box widened to hold every raster, marker and footprint.</summary>
    private static MapRectangle Bounds(MapRectangle grid, List<MapLayer> layers)
    {
        double left = grid.X, top = grid.Y, right = grid.Right, bottom = grid.Bottom;
        foreach (var raster in layers.SelectMany(static layer => layer.Rasters))
        {
            left = Math.Min(left, raster.Bounds.X);
            top = Math.Min(top, raster.Bounds.Y);
            right = Math.Max(right, raster.Bounds.Right);
            bottom = Math.Max(bottom, raster.Bounds.Bottom);
        }

        foreach (var marker in layers.SelectMany(static layer => layer.Markers))
        {
            var footprint = marker.Footprint;
            left = Math.Min(left, marker.Position.X + (footprint?.Left ?? 0));
            top = Math.Min(top, marker.Position.Y + (footprint?.Top ?? 0));
            right = Math.Max(right, marker.Position.X + (footprint?.Right ?? 0));
            bottom = Math.Max(bottom, marker.Position.Y + (footprint?.Bottom ?? 0));
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }
}

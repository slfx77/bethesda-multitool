using System.Numerics;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Fallout;

/// <summary>What a map document was built from, kept for its inspection.</summary>
/// <param name="Map">The map's catalog summary.</param>
/// <param name="Elevation">The elevation shown.</param>
/// <param name="ElevationName">The elevation's automap name, or null.</param>
/// <param name="Tiles">The elevation's 10,000 tiles in file order.</param>
/// <param name="Objects">The elevation's objects in file order (the markers' ordinals index it).</param>
/// <param name="Prototypes">Each object's prototype, by id.</param>
/// <param name="ArtFiles">The file each object's art id names, by art id.</param>
/// <param name="TileNames">The lines of <c>ART\TILES\TILES.LST</c>, or empty when the install has none.</param>
/// <param name="Table">The game's map table.</param>
/// <param name="ObjectsNote">Why the objects were not decoded, or null.</param>
internal sealed record FalloutWorldMapContent(
    FalloutWorldMapSummary Map,
    int Elevation,
    string? ElevationName,
    IReadOnlyList<FalloutMapTile> Tiles,
    IReadOnlyList<FalloutMapObject> Objects,
    IReadOnlyDictionary<uint, FalloutWorldPrototype> Prototypes,
    IReadOnlyDictionary<uint, string> ArtFiles,
    IReadOnlyList<string> TileNames,
    FalloutWorldMapTable Table,
    string? ObjectsNote);

/// <summary>A Fallout map document with what it was built from and the tiles a click can select.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Content">What it was built from.</param>
/// <param name="Cells">The selectable tiles, those with a floor or a roof, as (column, row).</param>
internal sealed record FalloutWorldMapResult(
    MapDocument Document,
    FalloutWorldMapContent Content,
    IReadOnlyList<MapGridCell> Cells);

/// <summary>
///     Builds the map document of one elevation of a Fallout 1 or Fallout 2 map: the classic 2D pane's four pictures, the
///     floor-tile lattice, the decoded objects and the header's start, in the game's screen frame
///     (<see cref="FalloutWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> The map is parsed by <see cref="FalloutMapFile.TryParse" /> with the install's item and
///         scenery subtypes (<see cref="FalloutMapPrototypes" />), and drawn by <see cref="FalloutMapLevel2DSource" /> over a
///         <see cref="FalloutMapArt" /> reading the install's mount: exactly the classic 2D pane's
///         (<c>AssetLevel2DSource.ParseFalloutMap</c>), so the pictures are its pixels. When the object walk fails (an
///         install whose prototypes do not resolve every object) the map is parsed again without it: the tiles still draw,
///         no object is drawn or marked, and the object layer's label says why.
///     </para>
///     <para>
///         <b>Rasters.</b> The source's four layers as one exclusive group, each placed over the source's crop
///         (<see cref="FalloutMapLevel2DSource.CropLeft" />, <see cref="FalloutMapLevel2DSource.CropTop" />) at its
///         downscale: "Floor tiles", "Floor and objects" (shown first: every placed object over the floor, roofs lifted, the
///         view of the map's contents), "Roof tiles", and "Everything, roofs on top" (as the game shows a map before the
///         player walks under a roof). They are the game's own art through <c>COLOR.PAL</c>, not diagnostic colors. A raster
///         is at most 4,096 pixels on its longer edge, so the four stay within Shared's 256 MiB raster budget.
///     </para>
///     <para>
///         <b>Layers above.</b> The tile lattice (off by default; <see cref="FalloutWorldFrame.GridLines" />), the exit
///         grids, the dots of the placed objects the pictures with objects draw (<see cref="DrawnObjectsLayerId" />), the
///         dots of the placed objects no picture shows (<see cref="ObjectsLayerId" />) and the header's start, which draws
///         last and wins a click (<see cref="FalloutWorldMarkers" />, <see cref="FalloutWorldLegend" />).
///     </para>
///     <para>
///         <b>Sprites, not dots</b> (owner's note on the Fallout and Fallout 2 CD maps, 2026-11-23: "I would prefer if the
///         sprites rendered instead of having dots"). "Floor and objects" and "Everything" draw every placed object's own
///         frame (<see cref="FalloutMapLevel2DSource" />: its art id through its type's <c>.LST</c>, the direction its
///         rotation names and its stored frame, its bottom center at the hex point plus (16, 8) plus the direction's shift
///         and its own offset, <c>obj_bound</c>); an object those pictures show
///         (<see cref="FalloutWorldMarkers.PictureShows" />) has its dot in the drawn layer, which those two pictures
///         supersede (<see cref="MapLayer.SupersedesLayerIds" />: while either shows, Shared neither draws nor hit-tests
///         the drawn layer), so "Floor tiles" and "Roof tiles", which draw no object, bring those dots back. A dot shows
///         over the objects' pictures where no frame resolves (the art's list line or file is missing), where the object
///         is hidden, and where a critter or an item is drawn but covered or empty: less than
///         <see cref="FalloutWorldMarkers.LeastVisibleShare" /> of its own opaque pixels are still on top once the whole
///         elevation is drawn (a critter behind a wall, <see cref="FalloutMapCover" />). The legend's categories still
///         filter both layers. The exit grids keep their dots: a dot carries the destination, which no sprite shows. While
///         a picture with objects shows, a click on a drawn object selects the tile under it, not the object (the
///         superseded layer is not hit-tested).
///     </para>
///     <para>
///         <b>Cover.</b> Measured once per build, after the four pictures, over the very placements "Floor and objects"
///         blits (<see cref="FalloutMapLevel2DSource.MeasureCover" />); nothing more is rendered. Its owner buffer is
///         under 5 MiB and is released before this returns (<see cref="FalloutMapCover" />). The measure is the
///         one for "Floor and objects". "Everything" also draws the roofs over the objects and supersedes the same layer,
///         so there a critter under a roof shows neither sprite nor dot (as before this rule).
///     </para>
///     <para>
///         <b>Bounds.</b> The rasters, the tiles and every marker. <b>Inspection domain.</b> Source: the world source;
///         generation: the source's; catalog identity: the elevation's identity; provider: this builder; target count: the
///         markers, then one occurrence per tile with a floor or a roof (<see cref="FalloutWorldInspection" />).
///     </para>
/// </remarks>
internal static class FalloutWorldMapBuilder
{
    /// <summary>The exclusive group of the four pictures.</summary>
    public const string PictureGroupId = "fallout.picture";

    /// <summary>The floor picture.</summary>
    public const string FloorLayerId = "fallout.floor";

    /// <summary>The floor and objects picture, shown first.</summary>
    public const string ObjectsPictureLayerId = "fallout.floor-objects";

    /// <summary>The roof picture.</summary>
    public const string RoofLayerId = "fallout.roof";

    /// <summary>The everything picture.</summary>
    public const string EverythingLayerId = "fallout.everything";

    /// <summary>The tile lattice.</summary>
    public const string GridLayerId = "fallout.tile-grid";

    /// <summary>The exit grid markers.</summary>
    public const string ExitsLayerId = "fallout.exits";

    /// <summary>
    ///     The markers of the other placed objects the pictures do not show: no frame resolves, hidden, or a critter or
    ///     item drawn but covered or empty (see the type remarks).
    /// </summary>
    public const string ObjectsLayerId = "fallout.objects";

    /// <summary>
    ///     The markers of the other placed objects the pictures draw and stand in for
    ///     (<see cref="FalloutWorldMarkers.PictureShows" />: walls, scenery and misc whatever their pixels): visible, superseded by
    ///     "Floor and objects" and "Everything" (see the type remarks).
    /// </summary>
    public const string DrawnObjectsLayerId = "fallout.objects.drawn";

    /// <summary>The label of the objects no picture shows.</summary>
    public const string ObjectsLabel = "Placed objects the picture does not show (no art, hidden or covered)";

    /// <summary>The label of the drawn objects' dots.</summary>
    public const string DrawnObjectsLabel = "Placed objects drawn in the picture (dots)";

    /// <summary>The header's start.</summary>
    public const string StartLayerId = "fallout.start";

    /// <summary>The inspection granularity: one target per marker and per drawn tile.</summary>
    public const string Granularity = "fallout.marker-or-tile";

    /// <summary>The floor picture's label.</summary>
    public const string FloorLabel = "Floor tiles (the game's art)";

    /// <summary>The floor and objects picture's label.</summary>
    public const string ObjectsPictureLabel = "Floor and objects (roofs lifted)";

    /// <summary>The roof picture's label.</summary>
    public const string RoofLabel = "Roof tiles";

    /// <summary>The everything picture's label.</summary>
    public const string EverythingLabel = "Everything, roofs on top (as the game shows the map)";

    /// <summary>The tile lattice's label.</summary>
    public const string GridLabel = "Floor tile grid (100 x 100 on the game's isometric lattice)";

    /// <summary>The layers the pictures with objects supersede: the drawn objects' dots.</summary>
    private static readonly string[] DrawnBySprites = [DrawnObjectsLayerId];

    /// <summary>The lattice's stroke: white at 40 of 255, the shared grid's own look.</summary>
    public static readonly Vector4 GridColor = new(1f, 1f, 1f, 40f / 255f);

    /// <summary>The start: a 12-DIP dot, labeled above 0.1 DIP per pixel, hit first.</summary>
    public static MapMarkerStyle StartStyle { get; } = new()
    {
        Diameter = 12,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.1,
        HitPriority = 3
    };

    /// <summary>Placed objects: 6-DIP dots, labeled at the game's own zoom and closer.</summary>
    public static MapMarkerStyle ObjectStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 1,
        HitPriority = 2
    };

    /// <summary>Exit grids (each a strip of hexes): 5-DIP dots, labeled close in, hit after the objects on them.</summary>
    public static MapMarkerStyle ExitStyle { get; } = new()
    {
        Diameter = 5,
        HitRadius = 6,
        MinimumHitRadius = 5,
        LabelMinimumScale = 1.5,
        MaximumLabels = 64,
        HitPriority = 1
    };

    /// <summary>Builds the map of one elevation.</summary>
    /// <param name="map">The map's catalog summary, which reads.</param>
    /// <param name="elevation">The elevation to show; the map stores it.</param>
    /// <param name="install">The install.</param>
    /// <param name="prototypes">The install's prototypes.</param>
    /// <param name="table">The game's map table.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The map.</returns>
    /// <exception cref="FileNotFoundException">The install no longer resolves the map.</exception>
    /// <exception cref="InvalidDataException">
    ///     The map no longer reads, or no longer stores the elevation, or the install has no <c>COLOR.PAL</c>, or an
    ///     object's frame lies more than <see cref="FalloutMapCover.LatticeMargin" /> pixels past the floor lattice.
    /// </exception>
    public static FalloutWorldMapResult Build(FalloutWorldMapSummary map, int elevation, FalloutWorldInstall install,
        FalloutWorldPrototypes prototypes, FalloutWorldMapTable table, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var bytes = install.Read(map.File.Path) ??
                    throw new FileNotFoundException("The install no longer resolves " + map.File.Path + ".");
        var name = EnginePath.FileName(map.File.Path);
        string? objectsNote = null;
        if (!FalloutMapFile.TryParse(bytes, name, out var parsed, out var objectError,
                prototypes.Subtypes.SubtypeOf))
        {
            objectsNote = objectError;
            if (!FalloutMapFile.TryParse(bytes, name, out parsed, out var error))
            {
                throw new InvalidDataException(error);
            }
        }

        if (parsed.Elevations.All(stored => stored.Index != elevation))
        {
            throw new InvalidDataException(name + " does not store elevation " + elevation + ".");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var art = new FalloutMapArt(install.Read);
        var picture = new FalloutMapLevel2DSource(parsed, art, elevation);
        var shown = picture.Elevation;
        var layers = new List<MapLayer>(9)
        {
            Picture(picture, Level2DLayer.Floor, FloorLayerId, FloorLabel, false, cancellationToken),
            Picture(picture, Level2DLayer.Walls, ObjectsPictureLayerId, ObjectsPictureLabel, true, cancellationToken,
                DrawnBySprites),
            Picture(picture, Level2DLayer.Ceiling, RoofLayerId, RoofLabel, false, cancellationToken),
            Picture(picture, Level2DLayer.Overlay, EverythingLayerId, EverythingLabel, false, cancellationToken,
                DrawnBySprites),
            new(GridLayerId, GridLabel, [], FalloutWorldFrame.GridLines(GridColor), false)
        };

        var resolved = new Dictionary<uint, FalloutWorldPrototype>();
        var artFiles = new Dictionary<uint, string>();
        var artSeen = new HashSet<uint>();
        foreach (var item in shown.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resolved.TryAdd(item.ProtoId, prototypes.Resolve(item.ProtoId));
            if (artSeen.Add(item.FrameId) && ArtFile(art, item.FrameId) is { } file)
            {
                artFiles[item.FrameId] = file;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var cover = picture.MeasureCover(cancellationToken);
        var markers = FalloutWorldMarkers.Build(parsed, shown, resolved, table, cover, cancellationToken);
        layers.Add(new MapLayer(ExitsLayerId, "Exit grids", [], []) { Markers = markers.Exits, MarkerStyle = ExitStyle });
        // The dots of the objects the pictures draw and stand in for, superseded by those pictures (see the type remarks).
        layers.Add(new MapLayer(DrawnObjectsLayerId, DrawnObjectsLabel, [], [])
        {
            Markers = markers.Drawn,
            MarkerStyle = ObjectStyle
        });
        layers.Add(new MapLayer(ObjectsLayerId,
            objectsNote is null ? ObjectsLabel : "Placed objects: none decoded (" + objectsNote + ")", [], [])
        {
            Markers = markers.Objects,
            MarkerStyle = ObjectStyle
        });
        layers.Add(new MapLayer(StartLayerId, "Player start (map header)", [], [])
        {
            Markers = markers.Start,
            MarkerStyle = StartStyle
        });

        var cells = new List<MapGridCell>();
        for (var index = 0; index < shown.Tiles.Count; index++)
        {
            var tile = shown.Tiles[index];
            if (tile.HasFloor || tile.HasRoof)
            {
                cells.Add(new MapGridCell(index % FalloutMapFile.GridWidth, index / FalloutMapFile.GridWidth));
            }
        }

        var documentId = FalloutWorldIds.Elevation(map.File.Stem, elevation);
        var domain = new InspectionDomain(sourceIdentity, generation, documentId, typeof(FalloutWorldMapBuilder),
            Granularity, MaterializedMarkerTargets.Count(layers, cells));
        var document = new MapDocument(domain, FalloutWorldFrame.Coordinates(map.File.Stem),
            Bounds(layers, map.Elevation(elevation)?.TileExtent), layers, FalloutWorldLegend.Legend);
        var tileNames = art.List(FalloutArtId.TileType)?.Names ?? [];
        var content = new FalloutWorldMapContent(map, elevation, map.Name?.ElevationName(elevation), shown.Tiles,
            shown.Objects, resolved, artFiles, tileNames, table, objectsNote);
        return new FalloutWorldMapResult(document, content, cells);
    }

    /// <summary>The file an art id names in its family's list, or null when the list or line is absent.</summary>
    /// <param name="art">The install's art.</param>
    /// <param name="frameId">The art id.</param>
    /// <returns>The file name the game builds for it (from a critter's alias line where it takes one), or null.</returns>
    public static string? ArtFile(FalloutMapArt art, uint frameId)
    {
        ArgumentNullException.ThrowIfNull(art);
        var list = art.List(FalloutArtId.Type(frameId));
        if (list is null)
        {
            return null;
        }

        var named = FalloutArtId.WithAlias(frameId, list.Names);
        var index = FalloutArtId.Index(named);
        return index < list.Count ? FalloutArtId.FileNamesFor(named, list.Names[index]).FirstOrDefault() : null;
    }

    /// <summary>One of the source's pictures, placed over its crop at its downscale, superseding the given layers.</summary>
    private static MapLayer Picture(FalloutMapLevel2DSource picture, Level2DLayer layer, string id, string label,
        bool visible, CancellationToken cancellationToken, IReadOnlyList<string>? supersedes = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var render = picture.Render(layer) ??
                     throw new InvalidOperationException("The map's 2D source drew no " + layer + " layer.");
        var bounds = new MapRectangle(picture.CropLeft, picture.CropTop, (double)render.Width * picture.Downscale,
            (double)render.Height * picture.Downscale);
        return new MapLayer(id, label, [new MapRaster(new DecodedImage(render.Width, render.Height, render.Rgba), bounds)],
            [], visible)
        {
            ExclusiveGroupId = PictureGroupId,
            SupersedesLayerIds = supersedes ?? []
        };
    }

    /// <summary>The rasters, the tiles and every marker.</summary>
    private static MapRectangle Bounds(List<MapLayer> layers, MapRectangle? tiles)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        void Include(double x, double y, double width, double height)
        {
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + width);
            bottom = Math.Max(bottom, y + height);
        }

        foreach (var raster in layers.SelectMany(static layer => layer.Rasters))
        {
            Include(raster.Bounds.X, raster.Bounds.Y, raster.Bounds.Width, raster.Bounds.Height);
        }

        if (tiles is { } extent)
        {
            Include(extent.X, extent.Y, extent.Width, extent.Height);
        }

        foreach (var marker in layers.SelectMany(static layer => layer.Markers))
        {
            Include(marker.Position.X, marker.Position.Y, 0, 0);
        }

        return new MapRectangle(left, top, Math.Max(1, right - left), Math.Max(1, bottom - top));
    }
}

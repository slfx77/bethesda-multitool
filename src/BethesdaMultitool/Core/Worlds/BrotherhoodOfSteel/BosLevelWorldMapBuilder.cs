using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>A Brotherhood of Steel level's map, the level it was built from and its decoded automap.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded level (its inspection reads the placements back).</param>
/// <param name="Automap">The decoded automap.</param>
/// <param name="Placement">Where the automap lies in the world.</param>
/// <param name="Start">The start the level's scene opens at (<see cref="BosLevelWorldSceneBuilder.Start" />).</param>
/// <param name="Tiles">The streamed raster layers, or null for a map of the automap alone.</param>
internal sealed record BosLevelWorldMapResult(
    MapDocument Document,
    BosLevelWorldLevel Level,
    BosAutomap Automap,
    BosAutomapPlacement Placement,
    BosLevelWorldStart Start,
    BosLevelWorldMapTiles? Tiles = null);

// BEGIN bos-map-layers map tiles
/// <summary>The streamed raster layers of a level's map (bos-map-layers, design 3.A.7): one tile source per picture.</summary>
/// <param name="Top">The textured top view (<see cref="BosLevelWorldTopView.TopLayerId" />).</param>
/// <param name="Lighting">The vertex lighting (<see cref="BosLevelWorldTopView.LightingLayerId" />).</param>
/// <param name="Height">The height of the highest drawn surface (<see cref="BosLevelWorldTopView.HeightLayerId" />).</param>
internal sealed record BosLevelWorldMapTiles(TopDownTileSource Top, TopDownTileSource Lighting, TopDownTileSource Height)
{
    /// <summary>The three sources, in layer order.</summary>
    public IReadOnlyList<TopDownTileSource> All => [Top, Lighting, Height];
}
// END bos-map-layers map tiles

/// <summary>
///     Builds the map document of one Brotherhood of Steel level: the textured top view, the vertex lighting and the height
///     of the highest drawn surface (<see cref="BosLevelWorldTopView" />, streamed tile sources) beside the game's own
///     automap (<see cref="BosAutomap" />, world header <c>+0x6C</c>, PS2 and Xbox) as one raster placed where the game
///     draws it (<see cref="BosAutomapPlacement" />), the four in one exclusive group, and the level's <c>Player1</c>
///     placements, placed objects and actors as markers, in the frame the level's scene shares
///     (<see cref="BosLevelWorldFrame" />), so a focus carries between the 2D and 3D views and the start the 3D view opens at
///     stands on the map where the game's own map arrow would.
/// </summary>
/// <remarks>
///     <para>
///         <b>Raster.</b> The automap's <see cref="BosAutomap.Rgba" />: the palette's RGB as the game draws it (on the Xbox
///         through the loader's saturation boost, <see cref="BosAutomap.IsSaturationBoosted" />), the alpha of the FULLY
///         REVEALED map (<see cref="BosAutomap.LayerAlpha" />). The game reveals the map cell by cell as the player comes near
///         (a byte per 32-texel cell vertex) and fades its edges; both are run-time state, which the layer label says
///         (<see cref="StaticNote" />). Placement: texel column k spans world x from West + k / 0.12, stored row r world y from
///         South + r / 0.12; the stored rows go bottom-up (row 0 south), so the image is the stored rows REVERSED (the map's
///         top is north, as the frame's), and it covers the map rectangle (West, -North, w / 0.12, h / 0.12)
///         (<see cref="BosLevelWorldFrame.AutomapBounds" />).
///     </para>
///     <para>
///         <b>Layers</b> (bos-map-layers, design 3.A.7, owner call O-1), in order: <see cref="BosLevelWorldTopView.TopLayerId" />
///         (visible), <see cref="BosLevelWorldTopView.LightingLayerId" />, <see cref="BosLevelWorldTopView.HeightLayerId" />
///         and <see cref="AutomapLayerId" /> (hidden, one click away), all four in
///         <see cref="BosLevelWorldTopView.RasterGroupId" />, so a view shows one of them, then <see cref="StartsLayerId" />,
///         <see cref="ObjectsLayerId" /> and <see cref="ActorsLayerId" /> (bos-level-instances).
///         A map built without tile sources (a test, or <see cref="Build(BosLevelWorldLevel, object, long, CancellationToken)" />)
///         keeps the automap alone, visible, and the three marker layers.
///     </para>
///     <para>
///         <b>Markers.</b> One per <c>Player1</c> placement with a position (spec 14.3): the start the 3D view opens at
///         (<see cref="BosLevelWorldSceneBuilder.Start" />, the one with a <c>default</c> property on every retail level) in
///         its own category, the others (the starts a previous level's <c>from</c> property selects) in a second, each
///         turned to its placement's heading. Identities: <see cref="StartElement" />, the placement's index under
///         <see cref="StartFamily" />, distinct from every scene instance. Labels: <c>Player1</c>, with the
///         <c>from</c> property's level when it has one.
///     </para>
///     <para>
///         <b>Objects and actors</b> (bos-level-instances, design 3.B.6; owner call O-4): <see cref="ObjectsLayerId" /> and
///         <see cref="ActorsLayerId" />, visible, after the starts. A drawn-class placement (class 0, 1, 2, 3 or 13) that
///         passes the placed-object pass's own record checks (<see cref="BosLevelSceneObjects.Precheck" />: its fields
///         read, its mesh tag is set, a class-3 record's <c>+0xC0</c> is 0) is a marker, so one rule decides the marker and
///         the 3D instance (design R14: on retail the markers are exactly the placed outcomes, PS2 7,799 objects and 2,568
///         actors, Xbox 7,701 and 2,501); the map load reads no model, so a marker whose mesh then fails to draw says so in
///         its Inspection once the scene is loaded (<see cref="BosLevelWorldLevel.Elements" />). Identities: the 3D
///         instance's own (<see cref="BosLevelWorldIds.ObjectElement" />, <see cref="BosLevelWorldIds.ActorElement" />), so a
///         selection carries between the views; held weapons have no marker. Position the placement's x and y
///         (<see cref="BosLevelWorldFrame.ToMap" />), heading its stored angle as the starts' (the engine's heading, which
///         actors face); label the placement's name (the name its record is keyed by), else the record's key in hex;
///         category by class (<see cref="Legend" />). At most 515 markers a level (WARE_2), far under Shared's 262,144.
///     </para>
///     <para>
///         <b>Bounds.</b> The automap's rectangle (which is also the top view's ladder extent) and every marker of every
///         layer. The automap already frames the level with a margin (64 texels a side on retail, 533 world units), so no
///         padding is added.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the level's
///         identity; provider and granularity: this builder's; target count: the markers.
///     </para>
/// </remarks>
internal static class BosLevelWorldMapBuilder
{
    /// <summary>The automap layer.</summary>
    public const string AutomapLayerId = "bos.automap";

    /// <summary>The start marker layer.</summary>
    public const string StartsLayerId = "bos.starts";

    /// <summary>The placed-object marker layer (classes 1, 2, 3 and 13).</summary>
    public const string ObjectsLayerId = "bos.objects";

    /// <summary>The placed-object marker layer's label.</summary>
    public const string ObjectsLabel = "Placed objects (classes 1, 2, 3, 13)";

    /// <summary>The actor marker layer (class 0).</summary>
    public const string ActorsLayerId = "bos.actors";

    /// <summary>The actor marker layer's label.</summary>
    public const string ActorsLabel = "Actors (class 0)";

    /// <summary>The legend category of an actor (class 0).</summary>
    public const int ActorCategory = 2;

    /// <summary>The legend category of a world object (class 1).</summary>
    public const int WorldObjectCategory = 3;

    /// <summary>The legend category of a placed weapon record (class 2).</summary>
    public const int WeaponCategory = 4;

    /// <summary>The legend category of an inventory item (class 3).</summary>
    public const int ItemCategory = 5;

    /// <summary>The legend category of a trap (class 13).</summary>
    public const int TrapCategory = 6;

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "bos.start";

    /// <summary>The legend category of the start the 3D view opens at.</summary>
    public const int OpeningStartCategory = 0;

    /// <summary>The legend category of every other <c>Player1</c> placement.</summary>
    public const int OtherStartCategory = 1;

    /// <summary>The top byte of a start marker's identity (the scene's geometry instance is 0x40).</summary>
    public const ulong StartFamily = 0x0100_0000_0000_0000UL;

    /// <summary>The start marker layer's label.</summary>
    public const string StartsLabel = "Player starts (Player1)";

    /// <summary>What the static layer shows and what it cannot.</summary>
    public const string StaticNote =
        "the fully revealed map: the game reveals it cell by cell as the player comes near and fades its edges, " +
        "both at run time, so this layer shows every texel the game can draw";

    /// <summary>What a map with its raster layers shows (the Inspection panel's "Map shows").</summary>
    public const string LayersNote =
        "one of four layers at a time: the textured top view of the scene the 3D view draws (the default; " +
        BosLevelWorldTopView.ActorsNote + "), the vertex lighting (" + BosLevelWorldTopView.LightingNote +
        "), the height of the highest drawn surface (a ramp per level, gray unless Height colors chooses another " +
        "look, not the walkable ground) and the game's " +
        "own automap, which traces the walkable ground patches";

    /// <summary>What a map without its raster layers shows.</summary>
    public const string AutomapOnlyNote = "the game's own automap alone";

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend: the opening start, the other starts, then the placed records by class.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("bos.start.opening", "Start the 3D view opens at", Swatch(145)),
        new MapCategory("bos.start.other", "Other Player1 starts (entered from another level)", Swatch(60)),
        new MapCategory("bos.actor", "Actors (class 0)", Swatch(25)),
        new MapCategory("bos.object.world", "World objects (class 1)", Swatch(220)),
        new MapCategory("bos.object.weapon", "Weapons (class 2)", Swatch(285)),
        new MapCategory("bos.object.item", "Inventory items (class 3)", Swatch(100)),
        new MapCategory("bos.object.trap", "Traps (class 13)", Swatch(330))
    ]);

    /// <summary>Objects and actors: 7-DIP dots under the starts, labeled above 0.5 DIP per world unit.</summary>
    public static MapMarkerStyle PlacedStyle { get; } = new()
    {
        Diameter = 7,
        HitRadius = 10,
        MinimumHitRadius = 8,
        LabelMinimumScale = 0.5,
        HitPriority = 0
    };

    /// <summary>Starts: 9-DIP dots, labeled above 0.1 DIP per world unit.</summary>
    public static MapMarkerStyle StartStyle { get; } = new()
    {
        Diameter = 9,
        HitRadius = 12,
        MinimumHitRadius = 10,
        LabelMinimumScale = 0.1,
        HitPriority = 1
    };

    /// <summary>The automap layer's label for an automap of a console (see the type remarks).</summary>
    /// <param name="platform">The console the automap was read as.</param>
    /// <returns>The label.</returns>
    public static string AutomapLabel(BosPlatform platform)
    {
        return platform == BosPlatform.Ps2
            ? "Automap, fully revealed (the game reveals it and fades its edges at run time)"
            : "Automap, fully revealed (the game reveals it and fades its edges at run time; Xbox alpha scale assumed)";
    }

    /// <summary>Builds the map of a loaded level with the automap alone (no tile sources; see the type remarks).</summary>
    /// <param name="level">The loaded level.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Checked between the raster and the markers.</param>
    /// <returns>The map.</returns>
    /// <exception cref="NotSupportedException">The automap does not decode (the decoder's reason).</exception>
    public static BosLevelWorldMapResult Build(BosLevelWorldLevel level, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        var (automap, placement) = ReadAutomap(level);
        return Build(level, automap, placement, sourceIdentity, generation, null, cancellationToken);
    }

    /// <summary>A level's decoded automap and where it lies (<see cref="BosAutomapPlacement.For" />).</summary>
    /// <param name="level">The loaded level.</param>
    /// <returns>The automap and its placement.</returns>
    /// <exception cref="NotSupportedException">The automap does not decode (the decoder's reason).</exception>
    public static (BosAutomap Automap, BosAutomapPlacement Placement) ReadAutomap(BosLevelWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        if (!BosAutomap.TryRead(level.World, out var automap, out var error))
        {
            throw new NotSupportedException(error);
        }

        return (automap, BosAutomapPlacement.For(level.World, automap.Width, automap.Height));
    }

    /// <summary>Builds the map of a loaded level (see the type remarks).</summary>
    /// <param name="level">The loaded level.</param>
    /// <param name="automap">Its decoded automap (<see cref="ReadAutomap" />).</param>
    /// <param name="placement">Where the automap lies.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="tiles">The streamed raster layers, or null for the automap alone.</param>
    /// <param name="cancellationToken">Checked between the raster and the markers.</param>
    /// <returns>The map.</returns>
    public static BosLevelWorldMapResult Build(BosLevelWorldLevel level, BosAutomap automap,
        BosAutomapPlacement placement, object sourceIdentity, long generation, BosLevelWorldMapTiles? tiles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(automap);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var bounds = BosLevelWorldFrame.AutomapBounds(placement);
        var raster = new MapRaster(new DecodedImage(automap.Width, automap.Height, NorthUp(automap)), bounds);
        cancellationToken.ThrowIfCancellationRequested();
        var start = BosLevelWorldSceneBuilder.Start(level.World, level.Placements);
        var starts = Starts(level.Placements, start);
        var layers = new List<MapLayer>(7);
        // BEGIN bos-map-layers raster layers
        if (tiles is not null)
        {
            layers.Add(new MapLayer(BosLevelWorldTopView.TopLayerId,
                BosLevelWorldTopView.TopLayerLabelFor(level.World.Platform), [], [])
            {
                TileSource = tiles.Top,
                ExclusiveGroupId = BosLevelWorldTopView.RasterGroupId
            });
            layers.Add(new MapLayer(BosLevelWorldTopView.LightingLayerId, BosLevelWorldTopView.LightingLayerLabel, [],
                [], visible: false)
            {
                TileSource = tiles.Lighting,
                ExclusiveGroupId = BosLevelWorldTopView.RasterGroupId
            });
            layers.Add(new MapLayer(BosLevelWorldTopView.HeightLayerId, BosLevelWorldTopView.HeightLayerLabel, [], [],
                visible: false)
            {
                TileSource = tiles.Height,
                ExclusiveGroupId = BosLevelWorldTopView.RasterGroupId
            });
            layers.Add(new MapLayer(AutomapLayerId, AutomapLabel(automap.Platform), [raster], [], visible: false)
            {
                ExclusiveGroupId = BosLevelWorldTopView.RasterGroupId
            });
        }
        else
        {
            layers.Add(new MapLayer(AutomapLayerId, AutomapLabel(automap.Platform), [raster], []));
        }
        // END bos-map-layers raster layers

        layers.Add(new MapLayer(StartsLayerId, StartsLabel, [], [])
        {
            Markers = starts,
            MarkerStyle = StartStyle
        });
        // BEGIN bos-level-instances marker layers
        var (objects, actors) = Placed(level);
        layers.Add(new MapLayer(ObjectsLayerId, ObjectsLabel, [], [])
        {
            Markers = objects,
            MarkerStyle = PlacedStyle
        });
        layers.Add(new MapLayer(ActorsLayerId, ActorsLabel, [], [])
        {
            Markers = actors,
            MarkerStyle = PlacedStyle
        });
        // END bos-level-instances marker layers
        var domain = new InspectionDomain(sourceIdentity, generation, level.Summary.Id,
            typeof(BosLevelWorldMapBuilder), MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, BosLevelWorldFrame.Coordinates(level.Summary.Id),
            Bounds(bounds, layers), layers, Legend);
        return new BosLevelWorldMapResult(document, level, automap, placement, start, tiles);
    }

    /// <summary>The layer by its identity, or null (the layers' order is not an interface).</summary>
    /// <param name="document">The map document.</param>
    /// <param name="layerId">The layer identity.</param>
    /// <returns>The layer, or null.</returns>
    public static MapLayer? Layer(MapDocument document, string layerId)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Layers.FirstOrDefault(layer => string.Equals(layer.Id, layerId, StringComparison.Ordinal));
    }

    /// <summary>The automap's RGBA with its stored rows reversed: the first row is the stored top row, the north edge.</summary>
    /// <param name="automap">The automap.</param>
    /// <returns>The image rows, north first.</returns>
    public static byte[] NorthUp(BosAutomap automap)
    {
        ArgumentNullException.ThrowIfNull(automap);
        var stride = automap.Width * 4;
        var flipped = new byte[automap.Rgba.Length];
        for (var row = 0; row < automap.Height; row++)
        {
            Buffer.BlockCopy(automap.Rgba, row * stride, flipped, (automap.Height - 1 - row) * stride, stride);
        }

        return flipped;
    }

    /// <summary>The start markers (see the type remarks), in placement order.</summary>
    /// <param name="placements">The level's placement list, or null when it does not read.</param>
    /// <param name="start">The start the level's scene opens at.</param>
    /// <returns>The markers.</returns>
    public static IReadOnlyList<MapMarker> Starts(BosPlacementList? placements, BosLevelWorldStart start)
    {
        var markers = new List<MapMarker>();
        foreach (var placement in placements?.Entries ?? [])
        {
            if (placement.Kind != BosPlacementKind.Special ||
                !string.Equals(placement.Name, BosLevelWorldSceneBuilder.PlayerName, StringComparison.Ordinal) ||
                !float.IsFinite(placement.X) || !float.IsFinite(placement.Y))
            {
                continue;
            }

            var opening = (start.Kind is BosLevelWorldStartKind.DefaultPlayer or BosLevelWorldStartKind.FirstPlayer) &&
                          start.Placement == placement.Index;
            markers.Add(new MapMarker(StartElement(placement.Index), BosLevelWorldFrame.ToMap(placement.X, placement.Y),
                Label(placement), opening ? OpeningStartCategory : OtherStartCategory,
                BosLevelWorldFrame.MapHeading(placement.Angle)));
        }

        return markers;
    }

    /// <summary>
    ///     The object and actor markers of a loaded level (see the type remarks), each in placement order: one per
    ///     drawn-class placement with a finite position that passes <see cref="BosLevelSceneObjects.Precheck" />.
    /// </summary>
    /// <param name="level">The loaded level (its placements and level file).</param>
    /// <returns>The object markers (classes 1, 2, 3 and 13) and the actor markers (class 0).</returns>
    public static (IReadOnlyList<MapMarker> Objects, IReadOnlyList<MapMarker> Actors) Placed(BosLevelWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var objects = new List<MapMarker>();
        var actors = new List<MapMarker>();
        foreach (var placement in level.Placements?.Entries ?? [])
        {
            if (placement.Kind != BosPlacementKind.Record || placement.Record is not { } record ||
                !BosLevelSceneObjectRecord.IsDrawnClass(record.Type) || !float.IsFinite(placement.X) ||
                !float.IsFinite(placement.Y) || placement.Index > BosLevelWorldIds.MaximumPlacementIndex ||
                BosLevelSceneObjects.Precheck(level.DataFileBytes, record, out _, out _) is not null)
            {
                continue;
            }

            var actor = record.Type == BosLevelSceneObjectRecord.ActorClass;
            var marker = new MapMarker(
                actor ? BosLevelWorldIds.ActorElement(placement.Index) : BosLevelWorldIds.ObjectElement(placement.Index),
                BosLevelWorldFrame.ToMap(placement.X, placement.Y),
                BosLevelWorldElementTable.Title(placement, record.Hash), CategoryOf(record.Type),
                BosLevelWorldFrame.MapHeading(placement.Angle));
            (actor ? actors : objects).Add(marker);
        }

        return (objects, actors);
    }

    /// <summary>The legend category of a drawn-class record (see <see cref="Legend" />).</summary>
    /// <param name="type">The record's class: 0, 1, 2, 3 or 13.</param>
    /// <returns>The category.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The class is not drawn.</exception>
    public static int CategoryOf(uint type)
    {
        return type switch
        {
            BosLevelSceneObjectRecord.ActorClass => ActorCategory,
            BosLevelSceneObjectRecord.WorldObjectClass => WorldObjectCategory,
            BosLevelSceneObjectRecord.WeaponClass => WeaponCategory,
            BosLevelSceneObjectRecord.ItemClass => ItemCategory,
            BosLevelSceneObjectRecord.TrapClass => TrapCategory,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a drawn class.")
        };
    }

    /// <summary>The identity of the start marker of a placement.</summary>
    /// <param name="placementIndex">The placement's index in its list.</param>
    /// <returns>The identity.</returns>
    public static ulong StartElement(int placementIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placementIndex);
        return StartFamily | (uint)placementIndex;
    }

    /// <summary>The placement index a start marker's identity carries, or false for any other identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="placementIndex">The index on success.</param>
    /// <returns>True for a start marker identity.</returns>
    public static bool TryDecodeStart(ulong elementId, out int placementIndex)
    {
        placementIndex = -1;
        var ordinal = elementId & OrdinalMask;
        if ((elementId & ~OrdinalMask) != StartFamily || ordinal > int.MaxValue)
        {
            return false;
        }

        placementIndex = (int)ordinal;
        return true;
    }

    /// <summary>A start's label: <c>Player1</c>, and the level its <c>from</c> property names.</summary>
    private static string Label(BosPlacement placement)
    {
        foreach (var property in placement.Properties)
        {
            if (property.StartsWith("from=", StringComparison.Ordinal) && property.Length > 5)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{BosLevelWorldSceneBuilder.PlayerName} from {property[5..]}");
            }
        }

        return BosLevelWorldSceneBuilder.PlayerName;
    }

    /// <summary>The automap's rectangle widened to hold every marker of every layer (review D-14).</summary>
    private static MapRectangle Bounds(MapRectangle automap, IReadOnlyList<MapLayer> layers)
    {
        double left = automap.X, top = automap.Y, right = automap.X + automap.Width, bottom = automap.Y + automap.Height;
        foreach (var marker in layers.SelectMany(static layer => layer.Markers))
        {
            left = Math.Min(left, marker.Position.X);
            top = Math.Min(top, marker.Position.Y);
            right = Math.Max(right, marker.Position.X);
            bottom = Math.Max(bottom, marker.Position.Y);
        }

        return new MapRectangle(left, top, right - left, bottom - top);
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}

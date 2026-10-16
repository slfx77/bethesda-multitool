using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>An Arena world map, what it could not place, and how its rasters were colored.</summary>
/// <param name="Document">The map document.</param>
/// <param name="OmittedMarkers">
///     LOCK, TRIG or TARG entries whose voxel lies outside the level, which have no position and are not drawn.
/// </param>
/// <param name="Colors">
///     The rasters' colors: per plane, the voxels drawn in their texture's average color and those that kept their
///     diagnostic hue (<see cref="ArenaMapTextureColors.CensusOf" />).
/// </param>
internal sealed record ArenaWorldMapResult(MapDocument Document, int OmittedMarkers, ArenaMapTextureColors Colors);

/// <summary>
///     Builds the map document of one Arena level: the FLOR, MAP1 and MAP2 rasters the existing 2D path draws, the
///     placements the game reads from the level and the 2D path never drew, as structured markers, the legend and the voxel
///     grid, all in the frame the scene shares (<see cref="ArenaWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> One pixel per voxel through <c>ArenaMapLevel2DSource.RasterizeAutomap</c>, the rasterizer
///         <c>classic map export</c> (<c>ArenaMapRenderer</c>) draws with too, each voxel read through
///         <see cref="ArenaMifLevel.VoxelAt" />: pixel column x shows voxel column W - 1 - x, so column 0 (east) is the right
///         edge and the image is the game's automap orientation. Each voxel is drawn in the average color of the texture it
///         draws with in the 3D view (<see cref="ArenaMapTextureColors" />, owner decision 2026-10-09) through the texture
///         source given, the world source's install; a voxel whose texture does not resolve keeps its diagnostic hue
///         (<see cref="VoxelLayerRasterizer.ColorFor" />), and without a source every voxel does. A plane the level does not
///         author is not a layer. The three are one exclusive group (one shown at a time, FLOR first, as the pane opens).
///     </para>
///     <para>
///         <b>The game's automap</b> (owner decision 2026-10-14, an extra engine-drawn layer): <c>arena.automap</c>, the
///         level in ACD.EXE's own automap colors (<see cref="ArenaAutomapColors" /> through AUTOMAP.IMG's palette,
///         <see cref="ArenaAutomapPalette" />), one pixel per voxel in the same orientation, every cell seen at full intensity
///         (a fully explored interior; a city is always drawn so), the wilderness through the game's wilderness reader. A cell
///         the game's automap leaves empty is transparent. It is checkable, starts hidden (the plane rasters stay the default
///         picture), belongs to no exclusive group and draws above the planes and below the markers. It is built only with a
///         palette (the world source's install) and the level's .INF, whose ids name the transitions and menu walls; the
///         game never draws a level without its .INF.
///     </para>
///     <para>
///         <b>Markers.</b> Start points (MHDR, at their exact position), locks, triggers and targets (LOCK, TRIG, TARG, their
///         (x, y) read as (column, row), the scene reader's measured reading), doors, level transitions and menu walls
///         (<see cref="ArenaLevelMarkers.Transitions" />), flats (<see cref="ArenaLevelMarkers.Flats" />) and, for a generated
///         city, its doors and gates labeled from the generator's building tables, for a generated wilderness window its
///         named taverns and temples (<see cref="ArenaWorldDoorLabels" />). A generated city's menu walls are its doors, so
///         the generic menu-wall scan is not repeated there, and a labeled wilderness door replaces the menu wall at its
///         voxel. Voxel markers sit at the voxel's center with the voxel as their footprint; identities follow
///         <see cref="ArenaWorldLegend.MarkerElement" />.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers, the count a
///         <c>MaterializedMarkerTargets</c> sizes a domain with (Shared S3.1).
///     </para>
/// </remarks>
internal static class ArenaWorldMapBuilder
{
    /// <summary>The FLOR layer.</summary>
    public const string FloorLayerId = "arena.flor";

    /// <summary>The MAP1 layer.</summary>
    public const string WallsLayerId = "arena.map1";

    /// <summary>The MAP2 layer.</summary>
    public const string UpperLayerId = "arena.map2";

    /// <summary>The game's automap layer.</summary>
    public const string AutomapLayerId = "arena.automap";

    /// <summary>The game's automap layer's label.</summary>
    public const string AutomapLabel = "Automap (game colors)";

    /// <summary>The marker layer.</summary>
    public const string MarkersLayerId = "arena.markers";

    /// <summary>The exclusive group of the three plane rasters.</summary>
    public const string PlaneGroupId = "arena.plane";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "arena.marker";

    /// <summary>The marker style: 8-DIP dots; voxel footprints above 1/16 DIP per unit (a voxel 8 DIPs wide).</summary>
    public static MapMarkerStyle MarkerStyle { get; } = new()
    {
        Diameter = 8,
        HitRadius = 12,
        MinimumHitRadius = 12,
        FootprintMinimumScale = 1.0 / 16,
        LabelMinimumScale = 0.375,
        HitPriority = 1
    };

    /// <summary>Builds the map of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="textures">
    ///     Where the voxel textures' images come from (<see cref="ArenaLibraryMapTextures" /> over the install), or null to
    ///     draw every voxel in its diagnostic hue.
    /// </param>
    /// <param name="automap">
    ///     AUTOMAP.IMG's palette (<see cref="ArenaAutomapPalette.TryRead" /> over the install), or null for no game automap
    ///     layer.
    /// </param>
    /// <returns>The map, the markers it could not place and the rasters' colors.</returns>
    public static ArenaWorldMapResult Build(ArenaWorldLevel level, object sourceIdentity, long generation,
        IArenaMapTextureSource? textures = null, ArenaAutomapPalette? automap = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var planes = level.Planes;
        var colors = new ArenaMapTextureColors(level.Textures, textures);
        var layers = new List<MapLayer>(5);
        var first = true;
        foreach (var (id, label, plane, kind) in new[]
                 {
                     (FloorLayerId, "FLOR (floors)", planes.Floor, ArenaMapPlane.Floor),
                     (WallsLayerId, "MAP1 (walls)", planes.Map1, ArenaMapPlane.Map1),
                     (UpperLayerId, "MAP2 (upper storeys)", planes.Map2, ArenaMapPlane.Map2)
                 })
        {
            if (plane.Length == 0)
            {
                continue;
            }

            layers.Add(new MapLayer(id, label, [Raster(planes.Width, planes.Depth, plane, colors.For(kind))], [], first)
            {
                ExclusiveGroupId = PlaneGroupId
            });
            first = false;
        }

        if (automap is not null && level.Textures is { } voxelTextures)
        {
            layers.Add(new MapLayer(AutomapLayerId, AutomapLabel,
                [AutomapRaster(level, ArenaAutomapIds.FromInf(voxelTextures, ArenaFlatItems.FromInf(level.Inf)), automap)],
                [], visible: false));
        }

        var markers = Markers(level, out var omitted);
        layers.Add(new MapLayer(MarkersLayerId, "Markers", [], [])
        {
            Markers = markers,
            MarkerStyle = MarkerStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id, typeof(ArenaWorldMapBuilder),
            MarkerGranularity, markers.Count);
        var document = new MapDocument(domain, ArenaWorldFrame.Coordinates(level.Document.Id),
            ArenaWorldFrame.Bounds(planes.Width, planes.Depth), layers, ArenaWorldLegend.Legend, ArenaWorldFrame.Grid(planes.Width));
        return new ArenaWorldMapResult(document, omitted, colors);
    }

    /// <summary>One plane as an image in the automap orientation (see the type remarks), placed over the whole level.</summary>
    private static MapRaster Raster(int width, int depth, ushort[] plane, Func<ushort, (byte R, byte G, byte B)> colorOf)
    {
        var (pixels, imageWidth, imageHeight, _) =
            ArenaMapLevel2DSource.RasterizeAutomap(plane, width, depth, 1, colorOf);
        return new MapRaster(new DecodedImage(imageWidth, imageHeight, pixels), ArenaWorldFrame.Bounds(width, depth));
    }

    /// <summary>
    ///     The level in the game's automap colors (see the type remarks), one pixel per voxel, placed over the whole level.
    /// </summary>
    private static MapRaster AutomapRaster(ArenaWorldLevel level, ArenaAutomapIds ids, ArenaAutomapPalette palette)
    {
        var planes = level.Planes;
        var plane = ArenaAutomapColors.IndexPlane(planes, level.Kind, ids);
        var pixels = ArenaAutomapRaster.Pixels(plane, planes.Width, planes.Depth, palette, 1);
        return new MapRaster(new DecodedImage(planes.Width, planes.Depth, pixels),
            ArenaWorldFrame.Bounds(planes.Width, planes.Depth));
    }

    /// <summary>Every marker of a level, in legend order then plane order.</summary>
    private static List<MapMarker> Markers(ArenaWorldLevel level, out int omitted)
    {
        omitted = 0;
        var planes = level.Planes;
        var width = planes.Width;
        var markers = new List<MapMarker>();
        for (var slot = 0; slot < level.StartPoints.Count; slot++)
        {
            var start = level.StartPoints[slot];
            if (start.IsUnset)
            {
                continue;
            }

            markers.Add(new MapMarker(
                ArenaWorldLegend.MarkerElement(ArenaWorldLegend.Start, slot, start.X >> 7, start.Y >> 7),
                ArenaWorldFrame.FromNative(width, start.X, start.Y),
                string.Create(CultureInfo.InvariantCulture, $"Start point {slot}"), ArenaWorldLegend.Start));
        }

        var city = level.Document.Kind == ArenaWorldDocumentKind.City;
        var labeledDoors = level.CityDoors.Select(static door => (door.Column, door.Row)).ToHashSet();
        foreach (var marker in ArenaLevelMarkers.Transitions(planes, level.Textures))
        {
            var category = marker.Kind switch
            {
                ArenaVoxelMarkerKind.Door => ArenaWorldLegend.Door,
                ArenaVoxelMarkerKind.LevelUp => ArenaWorldLegend.LevelUp,
                ArenaVoxelMarkerKind.LevelDown => ArenaWorldLegend.LevelDown,
                _ => ArenaWorldLegend.Menu
            };
            if (category == ArenaWorldLegend.Menu && (city || labeledDoors.Contains((marker.Column, marker.Row))))
            {
                continue;
            }

            var label = marker.Kind switch
            {
                ArenaVoxelMarkerKind.Door => "Door",
                ArenaVoxelMarkerKind.LevelUp => "Level up",
                ArenaVoxelMarkerKind.LevelDown => "Level down",
                _ => string.Create(CultureInfo.InvariantCulture, $"Menu wall {marker.Index}")
            };
            markers.Add(Voxel(width, category, 0, marker.Column, marker.Row, label));
        }

        foreach (var door in level.CityDoors)
        {
            var category = door.Action == ArenaDoorAction.LeaveCity
                ? ArenaWorldLegend.CityGate
                : ArenaWorldLegend.BuildingDoor;
            markers.Add(Voxel(width, category, 0, door.Column, door.Row, door.Label));
        }

        if (level.MifLevel is { } mif)
        {
            for (var index = 0; index < mif.Locks.Count; index++)
            {
                var entry = mif.Locks[index];
                AddListed(markers, planes, ArenaWorldLegend.Lock, index, entry.X, entry.Y,
                    string.Create(CultureInfo.InvariantCulture, $"Lock, level {entry.LockLevel}"), ref omitted);
            }

            for (var index = 0; index < mif.Triggers.Count; index++)
            {
                var entry = mif.Triggers[index];
                AddListed(markers, planes, ArenaWorldLegend.Trigger, index, entry.X, entry.Y,
                    TriggerLabel(entry, level.Inf), ref omitted);
            }

            for (var index = 0; index < mif.Targets.Count; index++)
            {
                var entry = mif.Targets[index];
                AddListed(markers, planes, ArenaWorldLegend.Target, index, entry.X, entry.Y, "Target", ref omitted);
            }
        }

        var flats = level.Inf?.Flats;
        foreach (var flat in ArenaLevelMarkers.Flats(planes))
        {
            var texture = flats is not null && flat.Index < flats.Count ? flats[flat.Index].TextureName : null;
            var label = texture is null
                ? string.Create(CultureInfo.InvariantCulture, $"Flat {flat.Index}")
                : string.Create(CultureInfo.InvariantCulture, $"Flat {flat.Index}: {texture}");
            markers.Add(Voxel(width, ArenaWorldLegend.Flat, 0, flat.Column, flat.Row, label));
        }

        return markers;
    }

    /// <summary>A LOCK, TRIG or TARG entry: placed at its voxel, or counted as omitted outside the level.</summary>
    private static void AddListed(List<MapMarker> markers, ArenaLevelPlanes planes, int category, int ordinal,
        int column, int row, string label, ref int omitted)
    {
        if (column < 0 || row < 0 || column >= planes.Width || row >= planes.Depth)
        {
            omitted++;
            return;
        }

        markers.Add(Voxel(planes.Width, category, ordinal, column, row, label));
    }

    /// <summary>A marker at a voxel's center with the voxel as its footprint.</summary>
    private static MapMarker Voxel(int width, int category, int ordinal, int column, int row, string label)
    {
        const double half = ArenaWorldFrame.UnitsPerVoxel / 2;
        return new MapMarker(ArenaWorldLegend.MarkerElement(category, ordinal, column, row),
            ArenaWorldFrame.VoxelCenter(width, column, row), label, category,
            footprint: new MapMarkerFootprint(-half, -half, half, half));
    }

    /// <summary>A trigger's label: its @TEXT id (and what the .INF holds under it) and its @SOUND file.</summary>
    private static string TriggerLabel(ArenaMifTrigger trigger, ArenaInfFile? inf)
    {
        var label = new StringBuilder("Trigger");
        if (trigger.HasText)
        {
            label.Append(CultureInfo.InvariantCulture, $", text {trigger.TextIndex}");
            var text = inf?.Texts.FirstOrDefault(entry => entry.Id == trigger.TextIndex);
            if (text?.Riddle is not null)
            {
                label.Append(" (riddle)");
            }
            else if (text?.KeyId is { } key)
            {
                label.Append(CultureInfo.InvariantCulture, $" (key {key})");
            }
        }

        if (trigger.HasSound)
        {
            var sound = inf?.Sounds.Where(entry => entry.Id == trigger.SoundIndex).Select(static entry => entry.FileName)
                .FirstOrDefault();
            label.Append(", sound ").Append(sound ?? trigger.SoundIndex.ToString(CultureInfo.InvariantCulture));
        }

        return label.ToString();
    }
}

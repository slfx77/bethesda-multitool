using BethesdaMultitool.Core.Rendering.Level2D;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>A Redguard world map, the level it was built from (its inspection reads the rows) and what it left out.</summary>
/// <param name="Document">The map document.</param>
/// <param name="Level">The loaded level.</param>
/// <param name="OmittedRoutes">Navigation routes not drawn (<see cref="RedguardWorldMarkerSet.OmittedRoutes" />).</param>
internal sealed record RedguardWorldMapResult(MapDocument Document, RedguardWorldLevel Level, int OmittedRoutes);

/// <summary>
///     Builds the map document of one Redguard world document: the terrain's layers as rasters (when the scene reader's
///     plan places a terrain), the RGM's rows as structured markers (<see cref="RedguardWorldMarkers" />) with the
///     navigation graphs' routes as lines, the legend and the WLD cell grid, all in the frame the scene shares
///     (<see cref="RedguardWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Rasters.</b> The pixels <c>classic map export</c> writes (<see cref="RedguardWldRasterizer" />), placed over the
///         terrain's map rectangle (0, 0, 65,536, 65,536), pixel row y being WLD row y. The surface is drawn from its
///         texture records (TEXTURE.302 on retail) through the document's palette (its world's WORLD.INI palette, then the
///         scene reader's plan's candidates: the map's own .COL, then <c>art_pal.COL</c>), at <see cref="SurfaceScale" />
///         pixels a cell; when the set or every palette is missing, in diagnostic hues per record, one pixel a cell. The
///         height (index x 2, grey) and, when it holds anything (never on retail), the scatter layer follow, one pixel a
///         cell. The three form one exclusive group, the surface shown first.
///     </para>
///     <para>
///         <b>Layers.</b> The rasters, then the navigation graphs (WDNM nodes and their routes; hidden until enabled, as
///         dense as the placements), the placements (objects, statics, flats, lights, ropes) and the entry points (start,
///         MPMK markers, entries and exits, world entries), which draw last and win a click.
///     </para>
///     <para>
///         <b>Bounds.</b> The terrain's rectangle and the map's content rectangle together; the catalog entry frames the
///         content rectangle on open (<c>WorldEntry.DefaultFrame</c>), so ISLAND opens on the island, not the sea.
///     </para>
///     <para>
///         <b>Inspection domain.</b> Source: the world source; generation: the source's; catalog identity: the document
///         identity; provider and granularity: this builder's; target count: the markers
///         (<see cref="MaterializedMarkerTargets.Count" />).
///     </para>
/// </remarks>
internal static class RedguardWorldMapBuilder
{
    /// <summary>Pixels per cell edge of the textured surface: 2,048 x 2,048, 16 MiB.</summary>
    public const int SurfaceScale = 8;

    /// <summary>The surface layer.</summary>
    public const string SurfaceLayerId = "redguard.surface";

    /// <summary>The height layer.</summary>
    public const string HeightLayerId = "redguard.height";

    /// <summary>The scatter layer (only when the WLD names a scatter flat).</summary>
    public const string ScatterLayerId = "redguard.scatter";

    /// <summary>The exclusive group of the terrain rasters.</summary>
    public const string TerrainGroupId = "redguard.terrain";

    /// <summary>The navigation layer.</summary>
    public const string NavigationLayerId = "redguard.navigation";

    /// <summary>The placements layer.</summary>
    public const string PlacementsLayerId = "redguard.placements";

    /// <summary>The entry-point layer.</summary>
    public const string EntriesLayerId = "redguard.entries";

    /// <summary>The inspection granularity: one target per marker.</summary>
    public const string MarkerGranularity = "redguard.marker";

    /// <summary>Entry points: 10-DIP dots, labeled above 0.05 DIP per world unit, first to be hit.</summary>
    public static MapMarkerStyle EntryStyle { get; } = new()
    {
        Diameter = 10,
        HitRadius = 14,
        MinimumHitRadius = 12,
        LabelMinimumScale = 0.05,
        HitPriority = 2
    };

    /// <summary>
    ///     Placements: 6-DIP dots, object footprints above 0.05 DIP per world unit (a 200-unit house 10 DIPs wide), labels
    ///     above 0.5; a footprint larger than one WLD cell ranks after smaller hits, so what stands inside a house stays
    ///     selectable.
    /// </summary>
    public static MapMarkerStyle PlacementStyle { get; } = new()
    {
        Diameter = 6,
        HitRadius = 10,
        MinimumHitRadius = 8,
        FootprintMinimumScale = 0.05,
        SmallFootprintArea = RedguardWorldFrame.CellSize * RedguardWorldFrame.CellSize,
        LabelMinimumScale = 0.5,
        HitPriority = 1
    };

    /// <summary>Navigation nodes: 4-DIP dots, labeled above 1 DIP per world unit, hit last.</summary>
    public static MapMarkerStyle NavigationStyle { get; } = new()
    {
        Diameter = 4,
        HitRadius = 8,
        MinimumHitRadius = 6,
        LabelMinimumScale = 1,
        HitPriority = 0
    };

    /// <summary>Builds the map of a loaded level.</summary>
    /// <param name="level">The level.</param>
    /// <param name="sourceIdentity">The world source, the inspection domain's source identity.</param>
    /// <param name="generation">The source generation.</param>
    /// <param name="cancellationToken">Cancels between layers.</param>
    /// <returns>The map.</returns>
    public static RedguardWorldMapResult Build(RedguardWorldLevel level, object sourceIdentity, long generation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(sourceIdentity);
        var layers = new List<MapLayer>(6);
        if (level.Terrain is { } terrain)
        {
            var bounds = RedguardWorldFrame.TerrainBounds;
            var whyIndex = level.SurfaceArtReason is { } reason ? ": " + reason : string.Empty;
            var (surface, surfaceLabel) = level.SurfaceArt is { } art
                ? (RedguardWldRasterizer.SurfaceTextured(terrain, art.Textures, art.Palette, SurfaceScale),
                    "Surface (" + art.TextureName + " through " + art.PaletteName + ")")
                : (RedguardWldRasterizer.SurfaceIndex(terrain, 1),
                    "Surface texture index (diagnostic hues" + whyIndex + ")");
            layers.Add(new MapLayer(SurfaceLayerId, surfaceLabel, [Raster(surface, bounds)], [], true)
            {
                ExclusiveGroupId = TerrainGroupId
            });
            cancellationToken.ThrowIfCancellationRequested();
            layers.Add(new MapLayer(HeightLayerId, "Height (index x 2, grey)",
                [Raster(RedguardWldRasterizer.Height(terrain, 1), bounds)], [], false)
            {
                ExclusiveGroupId = TerrainGroupId
            });
            if (RedguardWldRasterizer.HasScatter(terrain))
            {
                layers.Add(new MapLayer(ScatterLayerId, "Scatter flats (diagnostic hues)",
                    [Raster(RedguardWldRasterizer.Scatter(terrain, 1), bounds)], [], false)
                {
                    ExclusiveGroupId = TerrainGroupId
                });
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var markers = RedguardWorldMarkers.Build(level, cancellationToken);
        layers.Add(new MapLayer(NavigationLayerId, "Navigation graphs (WDNM)", [], markers.Routes, false)
        {
            Markers = markers.Navigation,
            MarkerStyle = NavigationStyle
        });
        layers.Add(new MapLayer(PlacementsLayerId, "Placements", [], [])
        {
            Markers = markers.Placements,
            MarkerStyle = PlacementStyle
        });
        layers.Add(new MapLayer(EntriesLayerId, "Entry points", [], [])
        {
            Markers = markers.Entries,
            MarkerStyle = EntryStyle
        });
        var domain = new InspectionDomain(sourceIdentity, generation, level.Document.Id, typeof(RedguardWorldMapBuilder),
            MarkerGranularity, MaterializedMarkerTargets.Count(layers));
        var document = new MapDocument(domain, RedguardWorldFrame.Coordinates(level.Document.Stem), Bounds(level),
            layers, RedguardWorldLegend.Legend, level.Terrain is null ? null : RedguardWorldFrame.Grid());
        return new RedguardWorldMapResult(document, level, markers.OmittedRoutes);
    }

    /// <summary>The terrain's rectangle and the content rectangle together, or whichever exists.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The map bounds.</returns>
    public static MapRectangle Bounds(RedguardWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var content = level.Map.Content;
        if (level.Terrain is null)
        {
            return content ?? RedguardWorldFrame.TerrainBounds;
        }

        if (content is not { } box)
        {
            return RedguardWorldFrame.TerrainBounds;
        }

        var terrain = RedguardWorldFrame.TerrainBounds;
        var left = Math.Min(terrain.X, box.X);
        var top = Math.Min(terrain.Y, box.Y);
        var right = Math.Max(terrain.X + terrain.Width, box.X + box.Width);
        var bottom = Math.Max(terrain.Y + terrain.Height, box.Y + box.Height);
        return new MapRectangle(left, top, right - left, bottom - top);
    }

    private static MapRaster Raster(RedguardWldRaster raster, MapRectangle bounds)
    {
        return new MapRaster(new DecodedImage(raster.Width, raster.Height, raster.Pixels), bounds);
    }
}

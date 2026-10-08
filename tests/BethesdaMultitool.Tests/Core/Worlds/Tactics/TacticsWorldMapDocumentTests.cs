using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Tactics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Tactics;

/// <summary>
///     The map document of the synthetic install's loose <c>mission01.mis</c> (<see cref="TacticsWorldTestData" />, the
///     rich world): the classic pane's pictures placed in the frame, the region lattice and markers, the zone, the entity
///     markers and the inspection text, each pinned against values computed by hand from the fixture.
/// </summary>
/// <remarks>
///     Hand computation (screen x = 6 (x - z), screen y = round-half-even(-3 x - 3 z - 7.5 y)): floors at (0, 127, 0),
///     (6, 127, 0) and (900, 127, 0) project to (0, -952), (36, -970) and (5400, -3652), the wall at (300, 127, 12) to
///     (1728, -1888); with their image rectangles (-36, -43, 37, -6) and (-36, -133, 37, -6) and the entities' 8-pixel
///     squares the picture spans screen x -36 to 5437 and y -3695 to -958, 5,473 x 2,737, halved to 2,737 x 1,369 pixels
///     covering map (-36, -3695, 5474, 2738). The floor art (red and blue, transparent below) box-filters to
///     (127, 0, 127, 127) and blends over the background (24, 24, 28) to (75, 12, 77); the wall, whose tile no layer holds,
///     is the classic pane's wall block (120, 120, 130, 200), which blends to (99, 99, 108).
/// </remarks>
public sealed class TacticsWorldMapDocumentTests
{
    private static readonly string[] LayerOrder =
    [
        TacticsWorldMapBuilder.TilesLayerId, TacticsWorldMapBuilder.FloorsLayerId, TacticsWorldMapBuilder.RegionsLayerId,
        TacticsWorldMapBuilder.ZonesLayerId, TacticsWorldMapBuilder.EntitiesLayerId
    ];

    private static readonly string[] EntityLabels = ["CORE_raider", "lamp", "Weapon"];

    private static readonly int[] EntityCategories =
        [TacticsWorldLegend.Actor, TacticsWorldLegend.Light, TacticsWorldLegend.OtherEntity];

    private static readonly MapPoint[] EntityPositions =
        [new MapPoint(120, -1140), new MapPoint(432, -1254), new MapPoint(1608, -1836)];

    private static readonly MapPoint[] RegionCenters =
        [new MapPoint(0, -1728), new MapPoint(1536, -2496), new MapPoint(3072, -3264), new MapPoint(4608, -4032)];

    private static readonly string[] RegionLabels = ["0,0", "1,0", "2,0", "3,0"];

    private static readonly byte[] FloorPixel = [75, 12, 77, 255];

    private static readonly byte[] WallPixel = [99, 99, 108, 255];

    private static readonly byte[] Background = [24, 24, 28, 255];

    private static readonly byte[] ActorSquare = [255, 40, 40, 255];

    /// <summary>
    ///     The two pictures form one exclusive group over the picture's rectangle at half resolution (all tiles shown, floors
    ///     hidden), the tiles' label counting the wall tile no layer holds; the floor art and the wall block sit where the
    ///     frame puts the tiles' image corners (map (-36, -995), (5364, -3695) and (1692, -2021)), the pixel above the first
    ///     floor is background, and the floors-only picture leaves the wall out.
    /// </summary>
    [Fact]
    public async Task Pictures_ArePlacedWhereTheFramePutsTheirTiles()
    {
        var map = await Mission01MapAsync();
        var document = map.Document;

        Assert.Equal(LayerOrder, document.Layers.Select(static layer => layer.Id));
        var tiles = document.Layers[0];
        var floors = document.Layers[1];
        Assert.True(tiles.Visible);
        Assert.False(floors.Visible);
        Assert.Equal(TacticsWorldMapBuilder.PictureGroupId, tiles.ExclusiveGroupId);
        Assert.Equal(TacticsWorldMapBuilder.PictureGroupId, floors.ExclusiveGroupId);
        Assert.Equal(
            TacticsWorldMapBuilder.TilesLabel +
            "; 1 tile files unresolved, drawn as blocks in their type's diagnostic color", tiles.Label);
        Assert.Equal((2, 1), (map.Divisor, map.UnresolvedTiles));
        var picture = Assert.Single(tiles.Rasters);
        Assert.Equal(new MapRectangle(-36, -3695, 5474, 2738), picture.Bounds);
        Assert.Equal((2737, 1369), (picture.Image.Width, picture.Image.Height));
        Assert.Equal(picture.Bounds, Assert.Single(floors.Rasters).Bounds);

        Assert.Equal(FloorPixel, Pixel(picture, new MapPoint(-36, -995)));
        Assert.Equal(FloorPixel, Pixel(picture, new MapPoint(5364, -3695)));
        Assert.Equal(Background, Pixel(picture, new MapPoint(-36, -997)));
        Assert.Equal(WallPixel, Pixel(picture, new MapPoint(1692, -2021)));
        Assert.Equal(Background, Pixel(Assert.Single(floors.Rasters), new MapPoint(1692, -2021)));
        Assert.Equal(FloorPixel, Pixel(Assert.Single(floors.Rasters), new MapPoint(-36, -995)));
    }

    /// <summary>
    ///     The structured content: the 4 x 1 region grid's seven lattice lines and four region markers at height 128 (its
    ///     floors' top), the zone's floor outline and marker, and the three placed entities in their classes' categories at
    ///     their projected frame positions, labeled by display name or class, identified by slot. No grid, no world mapping,
    ///     and the bounds widen the picture to the zone (but not to the region lattice).
    /// </summary>
    [Fact]
    public async Task Markers_SitWhereTheFrameProjectsTheirRecords()
    {
        var map = await Mission01MapAsync();
        var document = map.Document;

        Assert.Null(document.Grid);
        Assert.False(document.Coordinates.HasWorldMapping);
        Assert.Equal(128, map.ReferenceHeight);
        var regions = document.Layers[2];
        Assert.Equal(TacticsWorldMapBuilder.RegionsLabel(128), regions.Label);
        Assert.Equal(7, regions.Shapes.Count);
        Assert.Equal(RegionCenters, regions.Markers.Select(static marker => marker.Position));
        Assert.Equal(RegionLabels, regions.Markers.Select(static marker => marker.Label));
        Assert.All(regions.Markers, static marker => Assert.Equal(TacticsWorldLegend.Region, marker.CategoryIndex));
        Assert.Equal(0, regions.MarkerStyle.HitPriority);

        var zones = document.Layers[3];
        var zone = Assert.Single(zones.Markers);
        Assert.Equal(("Guard_House", new MapPoint(-501, -3675), TacticsWorldLegend.Zone),
            (zone.Label, zone.Position, zone.CategoryIndex));
        Assert.Equal(TacticsWorldLegend.Element(TacticsWorldLegend.ZoneFamily, 0), zone.Id);
        Assert.Equal(MapShapeKind.Polygon, Assert.Single(zones.Shapes).Kind);

        var entities = document.Layers[4].Markers;
        Assert.Equal(EntityLabels, entities.Select(static marker => marker.Label));
        Assert.Equal(EntityCategories, entities.Select(static marker => marker.CategoryIndex));
        Assert.Equal(EntityPositions, entities.Select(static marker => marker.Position));
        Assert.Equal(TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, 2), entities[0].Id);
        Assert.Equal(TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, 4), entities[2].Id);
        Assert.All(entities, static marker => Assert.Null(marker.Heading));
        Assert.Equal(2, document.Layers[4].MarkerStyle.HitPriority);

        Assert.Equal(new MapRectangle(-636, -3742, 6074, 2785), document.Bounds);
        Assert.False(document.Legend.Categories[TacticsWorldLegend.Light].VisibleByDefault);
        Assert.True(document.Legend.Categories[TacticsWorldLegend.Actor].VisibleByDefault);
    }

    /// <summary>
    ///     The actor's structured marker lands on the square the classic pane paints for it: rendering the same world's
    ///     overlay picture, the pixel under the marker is the actor color (255, 40, 40).
    /// </summary>
    [Fact]
    public async Task EntityMarkers_AgreeWithTheClassicPanesOverlay()
    {
        using var install = TacticsWorldTestData.CreateInstall();
        var map = await Mission01MapAsync(install);
        var file = TacticsMissionFile.Parse(
            await File.ReadAllBytesAsync(
                Path.Combine(install.Root, "core", "campaigns", "missions", "core", "mission01.mis"),
                TestContext.Current.CancellationToken),
            "mission01.mis");
        var overlay = new TacticsMissionLevel2DSource(TacticsMissionWorld.Parse(file), static _ => null, "mission01")
            .Render(Level2DLayer.Overlay);

        Assert.NotNull(overlay);
        var raster = new MapRaster(new DecodedImage(overlay.Value.Width, overlay.Value.Height, overlay.Value.Rgba),
            Assert.Single(map.Document.Layers[0].Rasters).Bounds);
        Assert.Equal(ActorSquare, Pixel(raster, map.Document.Layers[4].Markers[0].Position));
    }

    /// <summary>
    ///     Inspection reads every marker's record back: the actor's class, slot, name, tile-unit position, stored frame,
    ///     rotation and region; the zone's box in both units, color and flag; a region's square, tiles by type and heights,
    ///     and an empty region; each with its map position and element identity.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesEachRecord()
    {
        using var install = TacticsWorldTestData.CreateInstall();
        await using var document = TacticsWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await document.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("tactics/mission/" + TacticsWorldTestData.Mission01, out var entry));
        var presentation = await document.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);

        var actor = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, 2));
        Assert.Equal("CORE_raider", actor.DisplayName);
        KeyValuePair<string, string>[] expected =
        [
            Property("Category", "Actors"), Property("Class", "Actor"), Property("Slot", "2 of 5"),
            Property("Display name", "CORE_raider"), Property("Position (x, height, z; tile units)", "40, 128, 20"),
            Property("Frame translation (quarter units, as stored)", "10, 32, 5"),
            Property("Frame rotation (rows, as stored)", "identity"), Property("Region (column, row)", "0, 0"),
            Property("Property bag", "2 properties"), Property("Map position (screen pixels)", "120, -1140"),
            Property("Element ID", "0x0100000000000002")
        ];
        Assert.Equal(expected, actor.Properties);

        var weapon = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.EntityFamily, 4));
        Assert.Equal("Weapon", weapon.DisplayName);
        Assert.Contains(Property("Region (column, row)", "1, 0"), weapon.Properties);

        var zone = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.ZoneFamily, 0));
        Assert.Equal("Guard_House", zone.DisplayName);
        Assert.Contains(Property("Box (tile units)", "x 399 to 425, height 127 to 135, z 486 to 505"), zone.Properties);
        Assert.Contains(Property("Box (quarter units, as stored)", "99.75, 31.75, 121.5 to 106.25, 33.75, 126.25"),
            zone.Properties);
        Assert.Contains(Property("Stored color (three floats)", "1, 1, 0"), zone.Properties);
        Assert.Contains(Property("Flag", "1"), zone.Properties);
        Assert.Contains(Property("Map position (screen pixels)", "-501, -3675"), zone.Properties);

        var region = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.RegionFamily, 1));
        Assert.Equal("1,0", region.DisplayName);
        Assert.Contains(Property("Region", "1 of 4 (4 x 1)"), region.Properties);
        Assert.Contains(Property("Square (tile units)", "x 256 to 512, z 0 to 256"), region.Properties);
        Assert.Contains(Property("Tiles", "1: Wall 1"), region.Properties);
        Assert.Contains(Property("Heights (tile units)", "127 (lowest base) to 139 (highest top)"), region.Properties);
        var first = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.RegionFamily, 0));
        Assert.Contains(Property("Tiles", "2: Floor 2"), first.Properties);
        var empty = Describe(presentation, elements, TacticsWorldLegend.Element(TacticsWorldLegend.RegionFamily, 2));
        Assert.Contains(Property("Tiles", "none"), empty.Properties);
        Assert.DoesNotContain(empty.Properties, static property => property.Key == "Heights (tile units)");
        Assert.Contains(Property("Element ID", "0x0300000000000002"), empty.Properties);
    }

    private static MapInspectionDetails Describe(WorldMapPresentation presentation, IWorldElementTargets elements,
        ulong id)
    {
        Assert.True(elements.TryGetTarget(id, out var target), "the map holds element " + id);
        return presentation.Describe!(target);
    }

    private static async Task<TacticsWorldMapResult> Mission01MapAsync(TacticsWorldTestData.Install? existing = null)
    {
        var install = existing ?? TacticsWorldTestData.CreateInstall();
        try
        {
            await using var source = TacticsWorldSource.Open(install.Root);
            var token = TestContext.Current.CancellationToken;
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("tactics/mission/" + TacticsWorldTestData.Mission01, out var entry));
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            return map;
        }
        finally
        {
            if (existing is null)
            {
                install.Dispose();
            }
        }
    }

    /// <summary>The RGBA of the raster pixel covering a map point, from the raster's own placement.</summary>
    private static byte[] Pixel(MapRaster raster, MapPoint point)
    {
        var image = raster.Image;
        var bounds = raster.Bounds;
        var u = (int)Math.Floor((point.X - bounds.X) * image.Width / bounds.Width);
        var v = (int)Math.Floor((point.Y - bounds.Y) * image.Height / bounds.Height);
        Assert.InRange(u, 0, image.Width - 1);
        Assert.InRange(v, 0, image.Height - 1);
        return image.Pixels.Slice((v * image.Width + u) * 4, 4).ToArray();
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}

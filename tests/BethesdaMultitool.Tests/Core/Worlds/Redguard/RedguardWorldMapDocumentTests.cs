using BethesdaMultitool.Core.Worlds.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The map documents of the synthetic install (<see cref="RedguardWorldTestData" />): layers, structured markers at the
///     positions RG.EXE uses, the world-specific parts (the start marker, the MPSL list, the surface palette) and the
///     inspection text, each pinned against the fixture's literal values.
/// </summary>
public sealed class RedguardWorldMapDocumentTests
{
    /// <summary>The x positions of the lights TEST shows under world 1: world 1's own and the world-0 one.</summary>
    private static readonly double[] World1LightXs = [6100.0, 6300.0];

    /// <summary>The x positions of the lights TEST shows under world 7: world 7's own and the world-0 one.</summary>
    private static readonly double[] World7LightXs = [6200.0, 6300.0];

    /// <summary>
    ///     TEST under world 1: the terrain rasters (surface first, then height; no scatter, the fixture clears it) over the
    ///     terrain's rectangle, then the navigation, placement and entry layers; the WLD grid; every RGM row as a marker in
    ///     its category: 2 MPMK slots (slot 1 the WORLD.INI start), ENTGATE, two world entries, the object, the sound point,
    ///     emitter, light object and other row, the static, the flat, world 1's light and the world-0 light (not world 7's),
    ///     the rope and three navigation nodes with two routes (the route to node 9 is omitted).
    /// </summary>
    [Fact]
    public async Task TestUnderWorld1_PlacesEveryRowInItsCategory()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadMapAsync(Entry(catalog, "redguard/map/TEST"), token);

        Assert.NotNull(map);
        var document = map.Document;
        Assert.Equal(
            new[]
            {
                RedguardWorldMapBuilder.SurfaceLayerId, RedguardWorldMapBuilder.HeightLayerId,
                RedguardWorldMapBuilder.NavigationLayerId, RedguardWorldMapBuilder.PlacementsLayerId,
                RedguardWorldMapBuilder.EntriesLayerId
            },
            document.Layers.Select(static layer => layer.Id));
        var surface = document.Layers[0];
        Assert.True(surface.Visible);
        Assert.False(document.Layers[1].Visible);
        Assert.Equal(RedguardWorldMapBuilder.TerrainGroupId, surface.ExclusiveGroupId);
        Assert.Equal(new MapRectangle(0, 0, 65_536, 65_536), Assert.Single(surface.Rasters).Bounds);
        Assert.StartsWith("Surface texture index (diagnostic hues: the install holds no TEXTURE.302", surface.Label,
            StringComparison.Ordinal);
        Assert.False(document.Layers[2].Visible);
        Assert.NotNull(document.Grid);
        Assert.Equal(1, map.OmittedRoutes);
        Assert.Equal(2, document.Layers[2].Shapes.Count);

        var markers = document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(document.Domain.TargetCount, markers.Count);
        Assert.Equal(3, Count(markers, RedguardWorldLegend.NavigationNode));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Start));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Marker));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Entrance));
        Assert.Equal(2, Count(markers, RedguardWorldLegend.WorldEntry));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Object));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.PointMarker));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Emitter));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.LightObject));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.OtherObject));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Static));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Flat));
        Assert.Equal(2, Count(markers, RedguardWorldLegend.Light));
        Assert.Equal(1, Count(markers, RedguardWorldLegend.Rope));
        Assert.Equal(18, markers.Count);

        var start = Assert.Single(markers, static marker => marker.CategoryIndex == RedguardWorldLegend.Start);
        Assert.Equal(new MapPoint(7872, 65_536 - 55_232), start.Position);
        Assert.Equal(RedguardWorldLegend.Element(RedguardWorldLegend.Start, 1), start.Id);
        var wall = Assert.Single(markers, static marker => marker.CategoryIndex == RedguardWorldLegend.Static);
        Assert.Equal(new MapPoint(896, 1408), wall.Position);
        Assert.True(document.Grid.TryGetCell(wall.Position, out var cell));
        Assert.Equal(new MapGridCell(3, 5), cell);
        var rope = Assert.Single(markers, static marker => marker.CategoryIndex == RedguardWorldLegend.Rope);
        Assert.Equal(new MapPoint(6400, 65_536 - 47_000), rope.Position);
        var lights = markers.Where(static marker => marker.CategoryIndex == RedguardWorldLegend.Light)
            .Select(static marker => marker.Position.X).Order();
        Assert.Equal(World1LightXs, lights);
    }

    /// <summary>
    ///     The object's MPSZ box is its footprint, (-30, -20)-(10, 40) about (4000, 15536), and a 512-unit yaw turns the mesh's
    ///     +X to native +z, map up: heading -pi/2 (worked by hand: the engine's M = Ry(-y) maps (1, 0, 0) to (0, 0, 1)).
    ///     Rows without a box are dots.
    /// </summary>
    [Fact]
    public async Task Object_CarriesItsMeshBox_TurnedByItsYaw()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadMapAsync(Entry(catalog, "redguard/map/TEST"), token);

        Assert.NotNull(map);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        var door = Assert.Single(markers, static marker => marker.CategoryIndex == RedguardWorldLegend.Object);
        Assert.Equal(new MapPoint(4000, 15_536), door.Position);
        Assert.Equal("DOORLOCK (DOOR.3D)", door.Label);
        Assert.Equal(new MapMarkerFootprint(-30, -20, 10, 40), door.Footprint);
        Assert.NotNull(door.Heading);
        Assert.Equal(-Math.PI / 2, door.Heading.Value, 6);
        Assert.All(markers.Where(static marker => marker.CategoryIndex != RedguardWorldLegend.Object),
            static marker => Assert.Null(marker.Footprint));
    }

    /// <summary>
    ///     TEST under world 7 differs where the worlds differ: slot 1 is an ordinary marker (world 7 is not the start
    ///     world), and the lights are world 7's and the world-0 one; the frame and everything else are the same.
    /// </summary>
    [Fact]
    public async Task TestUnderWorld7_ShowsItsOwnLightsAndNoStart()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadMapAsync(Entry(catalog, "redguard/world/7"), token);
        var plan = await source.LoadMapAsync(Entry(catalog, "redguard/map/TEST"), token);

        Assert.NotNull(map);
        Assert.NotNull(plan);
        var markers = map.Document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(0, Count(markers, RedguardWorldLegend.Start));
        Assert.Equal(2, Count(markers, RedguardWorldLegend.Marker));
        var lights = markers.Where(static marker => marker.CategoryIndex == RedguardWorldLegend.Light)
            .Select(static marker => marker.Position.X).Order();
        Assert.Equal(World7LightXs, lights);
        Assert.True(map.Document.Coordinates.HasSameFrame(plan.Document.Coordinates));
        Assert.Equal("redguard/map/TEST/world/7", map.Document.Domain.CatalogIdentity);
    }

    /// <summary>
    ///     With TEXTURE.302 the surface is drawn from its records through the document's palette: cell (3, 5), record 42, is
    ///     index 142 at pixels (24..31, 40..47) of the 2,048-pixel image, test.COL's (142, 113, 7) under world 1 and
    ///     night.COL's (7, 142, 113) under world 7; cell (0, 0), record 0, index 100.
    /// </summary>
    [Fact]
    public async Task Surface_IsDrawnThroughEachWorldsPalette()
    {
        using var install = RedguardWorldTestData.CreateInstall(surfaceTextures: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var day = await source.LoadMapAsync(Entry(catalog, "redguard/world/1"), token);
        var night = await source.LoadMapAsync(Entry(catalog, "redguard/world/7"), token);

        Assert.NotNull(day);
        Assert.NotNull(night);
        var dayImage = Assert.Single(day.Document.Layers[0].Rasters).Image;
        var nightImage = Assert.Single(night.Document.Layers[0].Rasters).Image;
        Assert.Equal("Surface (TEXTURE.302 through test.COL)", day.Document.Layers[0].Label);
        Assert.Equal("Surface (TEXTURE.302 through night.COL)", night.Document.Layers[0].Label);
        Assert.Equal(256 * RedguardWorldMapBuilder.SurfaceScale, dayImage.Width);
        Assert.Equal(new byte[] { 142, 113, 7, 255 }, Pixel(dayImage.Pixels.Span, dayImage.Width, 27, 44));
        Assert.Equal(new byte[] { 7, 142, 113, 255 }, Pixel(nightImage.Pixels.Span, nightImage.Width, 27, 44));
        Assert.Equal(new byte[] { 100, 155, 7, 255 }, Pixel(dayImage.Pixels.Span, dayImage.Width, 0, 0));
        Assert.Equal(new byte[] { 7, 100, 155, 255 }, Pixel(nightImage.Pixels.Span, nightImage.Width, 0, 0));
    }

    /// <summary>
    ///     The Inspection text is read back from the row: the start marker names its world position (7872, 10, 55232) in
    ///     world units with the height up, its WLD cell (7872 &gt;&gt; 8, (65,536 - 55,232) &gt;&gt; 8) = (30, 40) and its MPMK
    ///     slot; the world entry names its MPOB row, type and world.
    /// </summary>
    [Fact]
    public async Task Describe_ReadsTheRowBack()
    {
        using var install = RedguardWorldTestData.CreateInstall();
        await using var documents = RedguardWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);

        var map = await documents.LoadMapAsync(Entry(catalog, "redguard/map/TEST"), token);

        Assert.NotNull(map);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        var start = RedguardWorldLegend.Element(RedguardWorldLegend.Start, 1);
        Assert.True(elements.TryGetTarget(start, out var target));
        var details = map.Describe!(target);
        Assert.Equal("Start (WORLD.INI start_marker 1)", details.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("World position (x, height, z)", "7872, 10, 55232"),
            details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("WLD cell (x, z)", "30, 40"), details.Properties);
        Assert.Contains(new KeyValuePair<string, string>("Source", "MPMK slot 1"), details.Properties);

        var worldEntry = RedguardWorldLegend.Element(RedguardWorldLegend.WorldEntry, 2);
        Assert.True(elements.TryGetTarget(worldEntry, out var entryTarget));
        var entry = map.Describe(entryTarget);
        Assert.Equal("X (world 7)", entry.DisplayName);
        Assert.Contains(new KeyValuePair<string, string>("Source", "MPOB row 2, type 6"), entry.Properties);
        Assert.Contains(new KeyValuePair<string, string>("World", "7"), entry.Properties);
        Assert.Contains(new KeyValuePair<string, string>("World position (x, height, z)", "5100, 0, 49100"),
            entry.Properties);
    }

    private static int Count(List<MapMarker> markers, int category)
    {
        return markers.Count(marker => marker.CategoryIndex == category);
    }

    private static byte[] Pixel(ReadOnlySpan<byte> pixels, int width, int x, int y)
    {
        return pixels.Slice((y * width + x) * 4, 4).ToArray();
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The map documents of the synthetic install (<see cref="DaggerfallWorldTestData" />): the world map's rasters and
///     location markers, and a dungeon's block grid and object markers, each pinned against the fixture's literal values;
///     and the category of a model FALL.EXE deletes off the grid origin, on a synthetic block.
/// </summary>
public sealed class DaggerfallWorldMapDocumentTests
{
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";

    /// <summary>The world map's layers, in drawing order.</summary>
    private static readonly string[] WorldLayers =
    [
        DaggerfallWorldMapBuilder.ElevationLayerId, DaggerfallWorldMapBuilder.ClimateLayerId,
        DaggerfallWorldMapBuilder.PoliticLayerId, DaggerfallWorldMapBuilder.LocationsLayerId
    ];

    /// <summary>The world map layers' default visibility: elevation shown, the overlays hidden, the locations shown.</summary>
    private static readonly bool[] WorldVisibility = [true, false, false, true];

    /// <summary>
    ///     The dungeon map's layers, in drawing order: the top views first ("All" and Test Hold's storeys -1 and 0,
    ///     <see cref="DaggerfallDungeonTopView" />), then the blocks, the objects and the start.
    /// </summary>
    private static readonly string[] DungeonLayers =
    [
        DaggerfallDungeonTopView.AllLayerId, DaggerfallDungeonTopView.StoreyLayerId(-1),
        DaggerfallDungeonTopView.StoreyLayerId(0), DaggerfallDungeonMapBuilder.BlocksLayerId,
        DaggerfallDungeonMapBuilder.DrawnObjectsLayerId, DaggerfallDungeonMapBuilder.ObjectsLayerId,
        DaggerfallDungeonMapBuilder.StartLayerId
    ];

    /// <summary>The block markers' labels, in slot order.</summary>
    private static readonly string[] BlockLabels =
        ["N0000000.RDB (start)", "W0000001.RDB", "N0000099.RDB (not found)"];

    /// <summary>
    ///     With the rasters: elevation (shown), climate and political (hidden) form one exclusive group over the map pixels,
    ///     elevation grey with pixel (613, 382) at 200 and (613, 381) at 0, the political overlay over (-1, 0, 1,001, 500)
    ///     one color at stored column 110 of row 158 and another, the sea's, at 109 and at (0, 0); four location markers,
    ///     Test Manor's at the center of pixel (613, 382), its identity the DLOC FormID 0x11000000, over the climate
    ///     overlay's stored column 614, placed over (-1, 0, 1,001, 500) like the political one, which holds its climate 231
    ///     (near miss: column 613, the fill 223, the pixel the former placement drew under it), in the homes group's
    ///     wealthy-home category, shown by default as the game starts with every filter on (near miss: the former legend's
    ///     ordinal 8, hidden), Test Hold's in the dungeons group's keeps; the map-pixel grid, bounded to the heightmap's
    ///     1,000 x 500 pixels (near miss: the overlays' (-1, 0, 1,001, 500), which would grid the stored column 0).
    /// </summary>
    [Fact]
    public async Task WorldMap_DrawsTheRastersAndOneMarkerPerLocation()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true);
        await using var source = DaggerfallWorldSource.Open(install.Root, 3);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var document = map.Document;
        Assert.Equal(WorldLayers, document.Layers.Select(static layer => layer.Id));
        Assert.Equal(WorldVisibility, document.Layers.Select(static layer => layer.Visible));
        Assert.All(document.Layers.Take(3), static layer =>
            Assert.Equal(DaggerfallWorldMapBuilder.BackgroundGroupId, layer.ExclusiveGroupId));
        var elevation = Assert.Single(document.Layers[0].Rasters);
        Assert.Equal(new MapRectangle(0, 0, 1000, 500), elevation.Bounds);
        Assert.Equal((200, 200, 200, 255), Pixel(elevation, 613, 382));
        Assert.Equal((0, 0, 0, 255), Pixel(elevation, 613, 381));
        var politic = Assert.Single(document.Layers[2].Rasters);
        Assert.Equal(new MapRectangle(-1, 0, 1001, 500), politic.Bounds);
        Assert.Equal(1001, politic.Image.Width);
        Assert.NotEqual(Pixel(politic, 109, 158), Pixel(politic, 110, 158));
        Assert.Equal(Pixel(politic, 0, 0), Pixel(politic, 109, 158));
        var grid = document.Grid;
        Assert.NotNull(grid);
        Assert.Equal(new MapGridCellRange(0, 0, 1000, 500), grid.CellBounds);
        Assert.Equal(DaggerfallWorldFrame.MapPixelUnits, document.Coordinates.Units);

        var markers = document.Layers[3].Markers;
        Assert.Equal(4, markers.Count);
        var manor = Assert.Single(markers, static marker => marker.Label == "Test Manor");
        Assert.Equal(0x1100_0000UL, manor.Id);
        Assert.Equal(new MapPoint(613.5, 382.5), manor.Position);
        var climate = Assert.Single(document.Layers[1].Rasters);
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, climate.Bounds);
        var (climateX, climateY) = ImagePixel(climate, manor.Position);
        Assert.Equal((614, 382), (climateX, climateY));
        Assert.Equal(Hue(231), Pixel(climate, climateX, climateY));
        Assert.Equal(Hue(223), Pixel(climate, climateX - 1, climateY));
        Assert.Equal(6, manor.CategoryIndex);
        Assert.Equal(DaggerfallWorldLegend.Category(DaggerfallLocationType.HomeWealthy), manor.CategoryIndex);
        Assert.Equal("Homes: wealthy homes", document.Legend.Categories[manor.CategoryIndex].Label);
        Assert.True(document.Legend.Categories[manor.CategoryIndex].VisibleByDefault);
        var hold = Assert.Single(markers, static marker => marker.Label == "Test Hold");
        Assert.Equal(0x1111_0000UL, hold.Id);
        Assert.Equal(new MapPoint(109.5, 158.5), hold.Position);
        Assert.Equal("Dungeons: keeps", document.Legend.Categories[hold.CategoryIndex].Label);
    }

    /// <summary>
    ///     The PAK overlays lie one map pixel west of the heightmap, as FALL.EXE reads them (column (X &gt;&gt; 15) + 1;
    ///     retail POLITIC.PAK holds a location's own region at column x + 1 of its map pixel x): the political raster spans
    ///     map x -1 to 1,000, so its stored column 0, a sentinel value 7 here, covers map x -1 to 0 (near miss: the former
    ///     placement put it over map pixel 0, and map x -0.5 under no pixel), and the pixel under Test Hold's marker (109.5,
    ///     158.5) is stored column 110, the fixture's region 17 value 145 (near miss: column 109, the sea's 64), while the
    ///     elevation pixel under it stays column 109.
    /// </summary>
    [Fact]
    public async Task WorldMap_PlacesTheOverlaysOneMapPixelWest()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(rasters: true);
        install.Write("ARENA2/POLITIC.PAK", DaggerfallWorldTestData.Pak(64, (0, 158, 7),
            (DaggerfallWorldTestData.HoldPixel.X + 1, DaggerfallWorldTestData.HoldPixel.Y, 145)));
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        var politic = Assert.Single(map.Document.Layers[2].Rasters);
        var elevation = Assert.Single(map.Document.Layers[0].Rasters);
        var hold = Assert.Single(map.Document.Layers[3].Markers, static marker => marker.Label == "Test Hold");
        Assert.Equal(DaggerfallWorldFrame.OverlayBounds, politic.Bounds);
        Assert.Equal((0, 158), ImagePixel(politic, new MapPoint(-0.5, 158.5)));
        Assert.Equal(Hue(7), Pixel(politic, 0, 158));
        Assert.Equal((1, 158), ImagePixel(politic, new MapPoint(0.5, 158.5)));
        Assert.Equal((110, 158), ImagePixel(politic, hold.Position));
        Assert.Equal(Hue(145), Pixel(politic, 110, 158));
        Assert.Equal(Hue(64), Pixel(politic, 109, 158));
        Assert.Equal((109, 158), ImagePixel(elevation, hold.Position));
    }

    /// <summary>
    ///     With FMAP_PAL.COL the location categories take its dot colors as the travel map shows them: Test Manor's wealthy
    ///     home entry 0x23 and Test Hold's keep entry 0xF0 of the synthetic palette, shifted right by 2 and promoted (near
    ///     miss: the stored components); the ships keep BMT's hue; the Inspection names the dot. Without FMAP_PAL.COL the
    ///     categories show BMT's hues and the Inspection says so.
    /// </summary>
    [Fact]
    public async Task WorldMap_TakesTheTravelMapsColorsFromFmapPal()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(fmapPal: DaggerfallWorldTestData.FmapPal());
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        Assert.Null(map.TravelColorsReason);
        var legend = map.Document.Legend;
        var markers = map.Document.Layers[3].Markers;
        var manor = Assert.Single(markers, static marker => marker.Label == "Test Manor");
        var hold = Assert.Single(markers, static marker => marker.Label == "Test Hold");
        Assert.Equal(Swatch(DaggerfallWorldTestData.FmapPalShown(0x23)), legend.Categories[manor.CategoryIndex].Color);
        Assert.NotEqual(Swatch(DaggerfallWorldTestData.FmapPalStored(0x23)), legend.Categories[manor.CategoryIndex].Color);
        Assert.Equal(Swatch(DaggerfallWorldTestData.FmapPalShown(0xF0)), legend.Categories[hold.CategoryIndex].Color);
        Assert.Equal(DaggerfallWorldLegend.Swatch(185),
            legend.Categories[DaggerfallWorldLegend.Category(DaggerfallLocationType.HomeYourShips)].Color);
        Assert.True(catalog.TryGetEntry("daggerfall/location/0/0", out var entry));
        var presentation = await source.LoadMapAsync(entry, token);
        Assert.NotNull(presentation);
        Assert.True(presentation.ResolveElements()!.TryGetTarget(0x1100_0000UL, out var target));
        Assert.Contains(Property("Travel map",
                "a dot of FMAP_PAL.COL entry 0x23 under the Homes filter (FALL.EXE's tables at 0x188774 and 0x188782)"),
            presentation.Describe!(target).Properties);

        using var plainInstall = DaggerfallWorldTestData.CreateInstall();
        await using var plainSource = DaggerfallWorldSource.Open(plainInstall.Root);
        await plainSource.LoadCatalogAsync(token);
        var plain = await plainSource.LoadWorldMapAsync(token);
        Assert.Equal("the install holds no FMAP_PAL.COL", plain.TravelColorsReason);
        Assert.Equal(DaggerfallWorldLegend.Swatch(170), plain.Document.Legend.Categories[manor.CategoryIndex].Color);
    }

    /// <summary>
    ///     Without the rasters, each raster layer stays in the group, empty and hidden, its label naming the missing file; the
    ///     markers are drawn all the same.
    /// </summary>
    [Fact]
    public async Task WorldMap_WithoutRasters_SaysWhy()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var map = await source.LoadWorldMapAsync(token);

        Assert.All(map.Document.Layers.Take(3), static layer =>
        {
            Assert.Empty(layer.Rasters);
            Assert.False(layer.Visible);
        });
        Assert.Equal("WOODS.WLD: not shown, the install holds no WOODS.WLD", map.Document.Layers[0].Label);
        Assert.Equal(4, map.Document.Layers[3].Markers.Count);
    }

    /// <summary>
    ///     A location marker's inspection reads MAPS.BSA back: Test Manor's type, region, pixel, coordinates, exterior (its
    ///     record header's grid is 0 x 0, so the game loads no block, though its exterior data says 1 x 1), buildings,
    ///     dungeon, flag and record; Test City's exterior names its grid and origin.
    /// </summary>
    [Fact]
    public async Task WorldMap_DescribesALocationFromMapsBsa()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/0/0", out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        Assert.True(map.ResolveElements()!.TryGetTarget(0x1100_0000UL, out var target));
        var details = map.Describe!(target);
        Assert.Equal("Test Manor", details.DisplayName);
        Assert.Contains(Property("Category", "Homes: wealthy homes"), details.Properties);
        Assert.Contains(Property("Type", "Wealthy home"), details.Properties);
        Assert.Contains(Property("Travel map",
                "a dot of FMAP_PAL.COL entry 0x23 under the Homes filter (FALL.EXE's tables at 0x188774 and 0x188782); " +
                "drawn here in BMT's hue (the install holds no FMAP_PAL.COL)"), details.Properties);
        Assert.Contains(Property("Region", "Alik'r Desert (region 0, DREG 0x10000001)"), details.Properties);
        Assert.Contains(Property("Map pixel (x, y)", "613, 382"), details.Properties);
        Assert.Contains(Property("World pixel id", "382613"), details.Properties);
        Assert.Contains(Property("Longitude, latitude",
            "78528, 15040 (128 a map pixel; latitude counts up from the bottom row)"), details.Properties);
        Assert.Contains(details.Properties, static property =>
            property.Key == "Exterior" &&
            property.Value.StartsWith("none: the record header gives a 0 x 0 block grid", StringComparison.Ordinal) &&
            property.Value.EndsWith("say 1 x 1", StringComparison.Ordinal));
        Assert.Contains(Property("Buildings", "2: House1 x1, Tavern x1"), details.Properties);
        Assert.Contains(Property("Dungeon", "none"), details.Properties);
        Assert.Contains(Property("Discovered from the start", "yes"), details.Properties);
        Assert.Contains(Property("Record", "DLOC 0x11000000"), details.Properties);
        Assert.Contains(Property("Element ID", "0x0000000011000000"), details.Properties);

        Assert.True(map.ResolveElements()!.TryGetTarget(0x1111_0001UL, out var cityTarget));
        Assert.Contains(Property("Exterior",
            "2 x 2 RMB blocks from (3620864, 11124736), shown by the location's Exterior entry"),
            map.Describe(cityTarget).Properties);
    }

    /// <summary>
    ///     Test Hold's dungeon: blocks, drawn objects (model, flat, action model), other objects and start layers; three block squares and markers (the start block, the
    ///     other, the absent one) at the centers (1,024, 1,024), (3,072, 3,072) and (1,024, -1,024); the start block's
    ///     objects at (100, 1,948) model, (50, 1,998) flat, (1,000, 1,448) the start marker, (300, 1,748) light; the other
    ///     block's action model at (2,248, 2,196), its record-10 flat an editor flat at (2,748, 3,396), and its list-2 model,
    ///     which FALL.EXE never loads, at (2,548, 3,596); the block grid.
    /// </summary>
    [Fact]
    public async Task DungeonMap_PlacesBlocksAndObjectsInTheirCategories()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));

        var map = await source.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var document = map.Document;
        Assert.Equal(DungeonLayers, document.Layers.Select(static layer => layer.Id));
        Assert.Equal(DaggerfallWorldFrame.BlockUnits, document.Coordinates.Units);
        Assert.NotNull(document.Grid);
        var blocks = DungeonLayer(document, DaggerfallDungeonMapBuilder.BlocksLayerId);
        Assert.Equal(3, blocks.Shapes.Count);
        Assert.Equal(BlockLabels, blocks.Markers.Select(static marker => marker.Label));
        Assert.Equal(new MapPoint(1024, 1024), blocks.Markers[0].Position);
        Assert.Equal(new MapPoint(3072, 3072), blocks.Markers[1].Position);
        Assert.Equal(new MapPoint(1024, -1024), blocks.Markers[2].Position);
        Assert.Equal(DaggerfallDungeonLegend.StartBlock, blocks.Markers[0].CategoryIndex);
        Assert.Equal(DaggerfallDungeonLegend.Block, blocks.Markers[1].CategoryIndex);

        var start = Assert.Single(DungeonLayer(document, DaggerfallDungeonMapBuilder.StartLayerId).Markers);
        Assert.Equal(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.StartMarker, 0, 2), start.Id);
        Assert.Equal(new MapPoint(1000, 1448), start.Position);
        Assert.Equal("Start marker", start.Label);

        var drawn = DungeonLayer(document, DaggerfallDungeonMapBuilder.DrawnObjectsLayerId).Markers;
        var objects = DungeonLayer(document, DaggerfallDungeonMapBuilder.ObjectsLayerId).Markers;
        Assert.Equal(3, drawn.Count);
        Assert.Equal(3, objects.Count);
        AssertObject(drawn, DaggerfallDungeonLegend.Model, 0, 0, new MapPoint(100, 1948), "Model 5090 (DOR)");
        AssertObject(drawn, DaggerfallDungeonLegend.Flat, 0, 1, new MapPoint(50, 1998), "TEXTURE.210 record 0");
        AssertObject(objects, DaggerfallDungeonLegend.Light, 0, 3, new MapPoint(300, 1748), "Light, radius 50");
        AssertObject(drawn, DaggerfallDungeonLegend.ActionModel, 1, 0, new MapPoint(2248, 2196), "Model 5090 (LEV)");
        AssertObject(objects, DaggerfallDungeonLegend.EditorFlat, 1, 1, new MapPoint(2748, 3396),
            "TEXTURE.199 record 10");
        AssertObject(objects, DaggerfallDungeonLegend.Unloaded, 1, 2, new MapPoint(2548, 3596),
            "Not loaded: Model 5090 (LEV)");
        Assert.False(document.Legend.Categories[DaggerfallDungeonLegend.Unloaded].VisibleByDefault);
        Assert.False(document.Legend.Categories[DaggerfallDungeonLegend.EditorFlat].VisibleByDefault);
        Assert.True(document.Bounds.Contains(new MapPoint(2548, 3596)));
    }

    /// <summary>
    ///     Inspection reads the dungeon back: the start block (slot, grid, family and number, flag, object lists), the
    ///     action model (block, object and list, stored position, model id, reference, rotation, action), the model FALL.EXE
    ///     never loads (why), and the absent block (the resolver's reason).
    /// </summary>
    [Fact]
    public async Task DungeonMap_DescribesBlocksAndObjects()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(HoldDungeon, out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        var elements = map.ResolveElements()!;

        Assert.True(elements.TryGetTarget(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.StartBlock, 0, 0),
            out var startBlock));
        var block = map.Describe!(startBlock).Properties;
        Assert.Contains(Property("Block", "N0000000.RDB"), block);
        Assert.Contains(Property("Slot", "0, grid (0, 0), family 0, number 0"), block);
        Assert.Contains(Property("Start flag", "set (the dungeon's start block)"), block);
        Assert.Contains(Property("Objects", "4 in 1 x 1 object lists; FALL.EXE loads lists 0"), block);

        Assert.True(elements.TryGetTarget(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.ActionModel, 1, 0),
            out var actionTarget));
        var action = map.Describe(actionTarget).Properties;
        Assert.Contains(Property("Block", "W0000001.RDB (slot 1, grid (1, -1))"), action);
        Assert.Contains(Property("Object", "0 in the block, list 0"), action);
        Assert.Contains(Property("Position in block (x, y, z)", "200, 0, 1900 (block units, Y down)"), action);
        Assert.Contains(Property("Model", "ARCH3D 5090"), action);
        Assert.Contains(Property("Reference", "slot 0, '05090' LEV"), action);
        Assert.Contains(Property("Rotation (x, y, z)", "0, 0, 0 (2,048 a turn)"), action);
        Assert.Contains(Property("Action", "axis 2, duration 10, magnitude 512"), action);
        Assert.Contains(Property("Map position (x, y)", "2248, 2196"), action);

        Assert.True(elements.TryGetTarget(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.Unloaded, 1, 2),
            out var unloadedTarget));
        Assert.Contains(map.Describe(unloadedTarget).Properties, static property =>
            property.Key == "Loaded by FALL.EXE" && property.Value.Contains("object list 2", StringComparison.Ordinal));

        Assert.True(elements.TryGetTarget(DaggerfallDungeonLegend.Element(DaggerfallDungeonLegend.Block, 2, 0),
            out var absentTarget));
        Assert.Contains(map.Describe(absentTarget).Properties, static property =>
            property.Key == "Resolution" && property.Value.StartsWith("N0000099.RDB is in no block source",
                StringComparison.Ordinal));
    }

    /// <summary>
    ///     A model FALL.EXE deletes off the dungeon's grid origin (its slot reads 703) is mapped in its own category, off by
    ///     default and labeled so: at (1, 0) even in the start slot, and at (0, -1); at (0, 0) it is an ordinary model, and
    ///     so is the 5090 beside it everywhere. The block alone (no slot) cannot see the grid and calls it a model.
    /// </summary>
    [Fact]
    public void DungeonMarkers_MapTheModelsTheEngineDeletesInTheirOwnCategory()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, "70300").Reference(1, "5090");
        builder.AddModel(0, (0, 0, 0), (0, 0, 0), 0);
        builder.AddModel(0, (10, 0, 0), (0, 0, 0), 1);
        var block = DaggerfallSceneBlock.Parse(builder.Build(), "W0000021.RDB");
        var deleted = block.Objects[0];
        var kept = block.Objects[1];

        Assert.Equal(DaggerfallDungeonLegend.Model,
            DaggerfallDungeonMarkers.Category(new DaggerfallScenePlacedBlock(0, block, 0, 0), deleted, false));
        Assert.Equal(DaggerfallDungeonLegend.Deleted,
            DaggerfallDungeonMarkers.Category(new DaggerfallScenePlacedBlock(1, block, 1, 0), deleted, true));
        Assert.Equal(DaggerfallDungeonLegend.Deleted,
            DaggerfallDungeonMarkers.Category(new DaggerfallScenePlacedBlock(2, block, 0, -1), deleted, false));
        Assert.Equal(DaggerfallDungeonLegend.Model,
            DaggerfallDungeonMarkers.Category(new DaggerfallScenePlacedBlock(1, block, 1, 0), kept, true));
        Assert.Equal(DaggerfallDungeonLegend.Model, DaggerfallDungeonMarkers.Category(block, deleted, false));
        Assert.Equal("Deleted off the grid origin: Model 70300 (OBJ)",
            DaggerfallDungeonMarkers.ObjectLabel(block, deleted, DaggerfallDungeonLegend.Deleted));
        var category = DaggerfallDungeonLegend.Legend.Categories[DaggerfallDungeonLegend.Deleted];
        Assert.Equal("daggerfall.dungeon.deleted", category.Id);
        Assert.False(category.VisibleByDefault);
    }

    /// <summary>A dungeon map layer by its identity (review DR-S3: the top views come first, so never by position).</summary>
    private static MapLayer DungeonLayer(MapDocument document, string id)
    {
        return Assert.Single(document.Layers, layer => layer.Id == id);
    }

    private static void AssertObject(IReadOnlyList<MapMarker> markers, int category, int slot, int ordinal,
        MapPoint position, string label)
    {
        var marker = Assert.Single(markers,
            candidate => candidate.Id == DaggerfallDungeonLegend.Element(category, slot, ordinal));
        Assert.Equal(category, marker.CategoryIndex);
        Assert.Equal(position, marker.Position);
        Assert.Equal(label, marker.Label);
    }

    private static (int R, int G, int B, int A) Pixel(MapRaster raster, int x, int y)
    {
        var offset = (y * raster.Image.Width + x) * 4;
        var pixels = raster.Image.Pixels.Span;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    /// <summary>The image pixel a raster draws over a map point, from its placement.</summary>
    private static (int X, int Y) ImagePixel(MapRaster raster, MapPoint point)
    {
        var bounds = raster.Bounds;
        return ((int)Math.Floor((point.X - bounds.X) * raster.Image.Width / bounds.Width),
            (int)Math.Floor((point.Y - bounds.Y) * raster.Image.Height / bounds.Height));
    }

    /// <summary>An overlay value's diagnostic hue, opaque.</summary>
    private static (int R, int G, int B, int A) Hue(byte value)
    {
        var (red, green, blue) = VoxelLayerRasterizer.ColorFor(value);
        return (red, green, blue, 255);
    }

    private static Vector4 Swatch((byte R, byte G, byte B) color)
    {
        return new Vector4(color.R / 255f, color.G / 255f, color.B / 255f, 1f);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}

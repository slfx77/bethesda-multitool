using System.Numerics;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The map documents of the synthetic install (<see cref="BattlespireWorldTestData" />): the floor plan drawn from the
///     scene reader's composition, the structured markers at their POSI, the legend and grid, and the inspection text, each
///     pinned against the fixture's literal values.
/// </summary>
public sealed class BattlespireWorldMapDocumentTests
{
    private static readonly string[] LayerOrder =
    [
        BattlespireWorldMapBuilder.PlanLayerId, BattlespireWorldMapBuilder.PlacementsLayerId,
        BattlespireWorldMapBuilder.FlatsLayerId, BattlespireWorldMapBuilder.MarkersLayerId
    ];

    /// <summary>ONE's placements layer: OBJD 0, 1 and 2, then LITD 0, as (category, ordinal).</summary>
    private static readonly (int, long)[] PlacementIds = [(10, 0L), (10, 1L), (10, 2L), (11, 0L)];

    /// <summary>ONE's placements at map (x, -z) of their POSI.</summary>
    private static readonly MapPoint[] PlacementPoints =
        [new(100, -300), new(500, -500), new(600, -600), new(200, -250)];

    /// <summary>ONE's flat markers' labels, in FLAD order.</summary>
    private static readonly string[] MarkerLabels = ["monster1", "start (first)", "START", "restart"];

    /// <summary>ONE's flat markers as (category, FLAD ordinal): monster1 is test 6, start 0, restart 3.</summary>
    private static readonly (int, long)[] MarkerIds = [(6, 0L), (0, 1L), (0, 3L), (3, 4L)];

    /// <summary>A covered plan pixel: the mid grey of a plan whose surfaces are all at one height, opaque.</summary>
    private static readonly byte[] MidGrey = [144, 144, 144, 255];

    /// <summary>An uncovered plan pixel.</summary>
    private static readonly byte[] Transparent = [0, 0, 0, 0];

    /// <summary>
    ///     ONE: the plan layer, then the placements (three OBJD and the LITD), the drawn torch and the four markers
    ///     (monster1, the first start, a second START and restart), each in its category, at map (x, -z) of its POSI, with
    ///     the identities the reader's numbering gives (category + 1 in the top byte, the row's ordinal below); the markers
    ///     count the inspection domain; the bounds are the content rectangle, which holds the plan; the reference grid is
    ///     laid; and the placements and lights are hidden by default while the markers and drawn flats show.
    /// </summary>
    [Fact]
    public async Task One_PlacesEveryRowInItsCategory()
    {
        var map = await LoadAsync("battlespire/level/ONE");

        var document = map.Document;
        Assert.Equal(LayerOrder, document.Layers.Select(static layer => layer.Id));
        Assert.Equal(new MapRectangle(-462, -1412, 1874, 1874), document.Bounds);
        Assert.NotNull(document.Grid);
        Assert.Equal(BattlespireWorldFrame.GridCellSize, document.Grid.CellWidth);
        var markers = document.Layers.SelectMany(static layer => layer.Markers).ToList();
        Assert.Equal(9, markers.Count);
        Assert.Equal(document.Domain.TargetCount, markers.Count);

        Assert.Equal(PlacementIds, document.Layers[1].Markers.Select(static marker => Decode(marker.Id)));
        Assert.Equal(PlacementPoints, document.Layers[1].Markers.Select(static marker => marker.Position));
        var torch = Assert.Single(document.Layers[2].Markers);
        Assert.Equal(BattlespireWorldLegend.Element(BattlespireWorldLegend.DrawnFlat, 2), torch.Id);
        Assert.Equal(new MapPoint(130, -330), torch.Position);
        Assert.Equal("torch", torch.Label);

        var flatMarkers = document.Layers[3].Markers;
        Assert.Equal(MarkerLabels, flatMarkers.Select(static m => m.Label));
        Assert.Equal(MarkerIds, flatMarkers.Select(static m => Decode(m.Id)));
        Assert.Equal(new MapPoint(120, -310), flatMarkers[1].Position);
        Assert.Equal(0x0100_0000_0000_0001UL, flatMarkers[1].Id);
        Assert.Equal(new MapPoint(50, -50), flatMarkers[3].Position);

        var legend = document.Legend.Categories;
        Assert.Equal("start markers", legend[0].Label);
        Assert.Equal("monster1 markers", legend[6].Label);
        Assert.True(legend[0].VisibleByDefault);
        Assert.True(legend[BattlespireWorldLegend.DrawnFlat].VisibleByDefault);
        Assert.False(legend[BattlespireWorldLegend.Placement].VisibleByDefault);
        Assert.False(legend[BattlespireWorldLegend.Light].VisibleByDefault);
    }

    /// <summary>
    ///     ONE's floor plan is the block's one up-facing triangle, map (100, -300), (200, -300), (100, -400) at height 20:
    ///     a 100 x 100 raster at one world unit per pixel over (100, -400, 100, 100), row 0 at map y -400. The triangle covers
    ///     the pixels whose map y exceeds x - 500, so pixel (90, 95) and (10, 50) are grey (one height: the mid grey 144)
    ///     and (90, 5) and (50, 10) transparent. A vertically mirrored map would cover (90, 5) and leave (90, 95), a
    ///     horizontally mirrored one leave (10, 50); the torch billboard is not drawn.
    /// </summary>
    [Fact]
    public async Task One_FloorPlan_IsTheComposedGeometryFromAbove()
    {
        var map = await LoadAsync("battlespire/level/ONE");

        var plan = map.Plan;
        Assert.NotNull(plan);
        Assert.Null(map.PlanReason);
        Assert.Equal(1, plan.Triangles);
        Assert.Equal(1d, plan.UnitsPerPixel);
        Assert.Equal(20d, plan.LowestHeight, 3);
        Assert.Equal(20d, plan.HighestHeight, 3);
        var layer = map.Document.Layers[0];
        Assert.True(layer.Visible);
        Assert.Equal(
            "Floor plan (up-facing surfaces of the 3D level, grey by height 20 to 20 world units; diagnostic)",
            layer.Label);
        var raster = Assert.Single(layer.Rasters);
        Assert.Equal(new MapRectangle(100, -400, 100, 100), raster.Bounds);
        Assert.Equal(100, raster.Image.Width);
        Assert.Equal(100, raster.Image.Height);
        var pixels = raster.Image.Pixels;
        Assert.Equal(MidGrey, Pixel(pixels, 100, 90, 95));
        Assert.Equal(MidGrey, Pixel(pixels, 100, 10, 50));
        Assert.Equal(Transparent, Pixel(pixels, 100, 90, 5));
        Assert.Equal(Transparent, Pixel(pixels, 100, 50, 10));
    }

    /// <summary>
    ///     The plan's up-facing test is the stored winding in the document frame (+Y up), within 60 degrees of vertical: the
    ///     block's triangle in document order, (0, 0, 0), (25,600, 0, 0), (0, 0, -25,600), faces up; the same corners in the
    ///     other order face down (a ceiling seen from the room); a wall, normal +X, does not count; a slope whose normal
    ///     leans 59 degrees from +Y does, one leaning 61 degrees does not.
    /// </summary>
    [Fact]
    public void FacesUp_IsTheStoredWindingWithinSixtyDegrees()
    {
        Assert.True(BattlespireWorldPlanRaster.FacesUp(Vector3.Zero, new Vector3(25_600, 0, 0),
            new Vector3(0, 0, -25_600)));
        Assert.False(BattlespireWorldPlanRaster.FacesUp(Vector3.Zero, new Vector3(0, 0, -25_600),
            new Vector3(25_600, 0, 0)));
        Assert.False(BattlespireWorldPlanRaster.FacesUp(Vector3.Zero, new Vector3(0, 0, -1), new Vector3(0, 1, 0)));
        Assert.True(BattlespireWorldPlanRaster.FacesUp(Vector3.Zero, Leaning(59), new Vector3(0, 0, -1)));
        Assert.False(BattlespireWorldPlanRaster.FacesUp(Vector3.Zero, Leaning(61), new Vector3(0, 0, -1)));
    }

    /// <summary>
    ///     The Inspection text is read back from the rows: the first start marker names its source FLAD 1 and its chunk at
    ///     byte 945 (the writer's layout: GNRL 8, OBJS 8, LFIL 528, three 84-byte OBJD, LITS 8 and a 64-byte LITD, FLAS 8,
    ///     the 69-byte monster1 FLAD), its world position (120, 40, 310) with the height up, its POSI as stored, its sprite,
    ///     what GAME.EXE does with it and that the 3D view opens there; the out-of-range placement names its IDFI and chunk
    ///     712; the light its brightness, radius and chunk 804; the torch that GAME.EXE draws it.
    /// </summary>
    [Fact]
    public async Task Describe_ReadsTheRowBack()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var documents = BattlespireWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("battlespire/level/ONE", out var entry));

        var map = await documents.LoadMapAsync(entry, token);

        Assert.NotNull(map);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        var start = Describe(map, elements, BattlespireWorldLegend.Element(0, 1));
        Assert.Equal("start (first)", start.DisplayName);
        Assert.Contains(Property("Category", "start markers"), start.Properties);
        Assert.Contains(Property("Source", "FLAD 1, chunk@945"), start.Properties);
        Assert.Contains(Property("World position (x, height, z)", "120, 40, 310"), start.Properties);
        Assert.Contains(Property("POSI (x, y, z; y down)", "120, -40, 310"), start.Properties);
        Assert.Contains(Property("Sprite (FILN)", "start"), start.Properties);
        Assert.Contains(Property("3D view", BattlespireWorldInspection.OpensHereNote), start.Properties);
        Assert.Contains(Property("IDNB", "31"), start.Properties);
        Assert.Contains(Property("Element ID", "0x0100000000000001"), start.Properties);
        Assert.StartsWith("object type 0x22, a start marker it never draws",
            start.Properties.Single(static property => property.Key == "GAME.EXE").Value, StringComparison.Ordinal);
        var second = Describe(map, elements, BattlespireWorldLegend.Element(0, 3));
        Assert.DoesNotContain(second.Properties, static property => property.Key == "3D view");

        var outside = Describe(map, elements, BattlespireWorldLegend.Element(BattlespireWorldLegend.Placement, 2));
        Assert.Equal("IDFI 7 (outside the 2-name mesh list)", outside.DisplayName);
        Assert.Contains(Property("Source", "OBJD 2, chunk@712"), outside.Properties);
        Assert.Contains(Property("World position (x, height, z)", "600, 0, 600"), outside.Properties);
        Assert.Contains(Property("IDFI", "7"), outside.Properties);

        var light = Describe(map, elements, BattlespireWorldLegend.Element(BattlespireWorldLegend.Light, 0));
        Assert.Equal("Light, brightness 49, radius 256", light.DisplayName);
        Assert.Contains(Property("Source", "LITD 0, chunk@804"), light.Properties);
        Assert.Contains(Property("Brightness (BRIT)", "49"), light.Properties);
        Assert.Contains(Property("Radius (RADI)", "256"), light.Properties);

        var torch = Describe(map, elements, BattlespireWorldLegend.Element(BattlespireWorldLegend.DrawnFlat, 2));
        Assert.Contains(Property("GAME.EXE", "object type 0x21, drawn as a flat centered on its POSI"),
            torch.Properties);
        Assert.DoesNotContain(torch.Properties, static property => property.Key == "Other game states");
    }

    /// <summary>
    ///     The edge (cos t, -sin t, 0): with the edge (0, 0, -1) from the origin it spans a plane whose normal
    ///     (sin t, cos t, 0) leans t degrees from +Y.
    /// </summary>
    private static Vector3 Leaning(double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Vector3((float)Math.Cos(radians), (float)-Math.Sin(radians), 0);
    }

    private static async Task<BattlespireWorldMapResult> LoadAsync(string entryId)
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        return map;
    }

    private static MapInspectionDetails Describe(WorldMapPresentation map, IWorldElementTargets elements, ulong id)
    {
        Assert.True(elements.TryGetTarget(id, out var target), "the map holds element " + id);
        return map.Describe!(target);
    }

    private static (int, long) Decode(ulong id)
    {
        Assert.True(BattlespireWorldLegend.TryDecode(id, out var category, out var ordinal));
        return (category, ordinal);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    private static byte[] Pixel(ReadOnlyMemory<byte> pixels, int width, int x, int y)
    {
        return pixels.Slice((y * width + x) * 4, 4).ToArray();
    }
}

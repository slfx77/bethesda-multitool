using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar layout map over the synthetic two-arm install (<see cref="TravelsWorldTestData" />):
///     its frame, layers, shapes, markers, footprints, legend and grid, and what the Inspection panel says for a map
///     and for a doorway. Positions and footprints are the independent Python mirror's
///     (<c>scratch/travels-world/out_synthetic.txt</c>).
/// </summary>
public sealed class TravelsWorldMapDocumentTests
{
    /// <summary>Map 2's marker: family 1, id 2.</summary>
    private const ulong Map2Element = (1UL << 56) | 2;

    /// <summary>The hub's north opening: family 2, map 1, kind 2 (hub opening), edge 1 (N).</summary>
    private const ulong HubNorthElement = (2UL << 56) | (1 << 8) | (2 << 4) | 1;

    /// <summary>The hub's east opening: edge 2 (E).</summary>
    private const ulong HubEastElement = (2UL << 56) | (1 << 8) | (2 << 4) | 2;

    /// <summary>The hub's south opening: edge 3 (S).</summary>
    private const ulong HubSouthElement = (2UL << 56) | (1 << 8) | (2 << 4) | 3;

    /// <summary>Map 2's return doorway: map 2, kind 1 (return), edge 3 (S).</summary>
    private const ulong Map2ReturnElement = (2UL << 56) | (2 << 8) | (1 << 4) | 3;

    /// <summary>Map 20's return doorway: map 20, kind 1, edge 4 (W).</summary>
    private const ulong Map20ReturnElement = (2UL << 56) | (20 << 8) | (1 << 4) | 4;

    /// <summary>
    ///     The document: the layout's frame (cells, no world mapping), the bounds of every footprint, the 35-cell slot
    ///     grid with no labels, the four-category legend, and the five layers in drawing order, the doorways and the
    ///     maps carrying markers (74 and 37, the domain counting all 111).
    /// </summary>
    [Fact]
    public async Task Document_HasTheLayoutsFrameLayersAndGrid()
    {
        var map = await LoadAsync(TravelsWorldGame.Stormhold);
        var document = map.Document;

        Assert.Equal("travels/dungeons", document.Coordinates.WorldId);
        Assert.Equal(TravelsWorldFrame.Units, document.Coordinates.Units);
        Assert.False(document.Coordinates.HasWorldMapping);
        Assert.Equal(new MapRectangle(0, -630, 70, 665), document.Bounds);
        Assert.NotNull(document.Grid);
        Assert.Equal((new MapPoint(0, 0), 35d, 35d), (document.Grid.Origin, document.Grid.CellWidth,
            document.Grid.CellHeight));
        Assert.True(double.IsPositiveInfinity(document.Grid.LabelMinimumScale));
        Assert.Equal(["travels.map", "travels.onward-doorway", "travels.return-doorway", "travels.hub-opening"],
            document.Legend.Categories.Select(static category => category.Id));
        Assert.Equal(
        [
            TravelsWorldMapBuilder.FootprintsLayerId, TravelsWorldMapBuilder.UnopenedLinksLayerId,
            TravelsWorldMapBuilder.PassagesLayerId, TravelsWorldMapBuilder.DoorwaysLayerId,
            TravelsWorldMapBuilder.MapsLayerId
        ], document.Layers.Select(static layer => layer.Id));
        Assert.Equal(74, Layer(document, TravelsWorldMapBuilder.DoorwaysLayerId).Markers.Count);
        Assert.Equal(37, Layer(document, TravelsWorldMapBuilder.MapsLayerId).Markers.Count);
        Assert.Equal(111, document.Domain.TargetCount);
        Assert.Empty(Layer(document, TravelsWorldMapBuilder.FootprintsLayerId).Markers);
    }

    /// <summary>
    ///     One filled square per map: the hub's 19 cells 8 in from its slot's corner, a dungeon's 35 filling its slot;
    ///     the link no doorway opens (maps 2 and 21) drawn center to center apart from the 36 passages, the first of
    ///     which runs from the hub's center to map 2's. Control: the hub at its slot's corner would draw from (0, 0).
    /// </summary>
    [Fact]
    public async Task Shapes_DrawTheFootprintsAndTheLinks()
    {
        var document = (await LoadAsync(TravelsWorldGame.Stormhold)).Document;

        var footprints = Layer(document, TravelsWorldMapBuilder.FootprintsLayerId).Shapes;
        Assert.Equal(37, footprints.Count);
        Assert.Equal(MapShapeKind.Rectangle, footprints[0].Kind);
        Assert.Equal([new MapPoint(8, 8), new MapPoint(27, 27)], footprints[0].Points);
        Assert.Equal(TravelsWorldMapBuilder.HubFill, footprints[0].Fill);
        Assert.Equal([new MapPoint(0, -35), new MapPoint(35, 0)], footprints[1].Points);
        Assert.Equal(TravelsWorldMapBuilder.DungeonFill, footprints[1].Fill);

        var unopened = Assert.Single(Layer(document, TravelsWorldMapBuilder.UnopenedLinksLayerId).Shapes);
        Assert.Equal([new MapPoint(17.5, -17.5), new MapPoint(52.5, -17.5)], unopened.Points);
        Assert.Equal(TravelsWorldMapBuilder.NoDoorwayStroke, unopened.Stroke);

        var passages = Layer(document, TravelsWorldMapBuilder.PassagesLayerId).Shapes;
        Assert.Equal(36, passages.Count);
        Assert.Equal([new MapPoint(17.5, 17.5), new MapPoint(17.5, -17.5)], passages[0].Points);
        Assert.Equal([new MapPoint(17.5, 17.5), new MapPoint(52.5, 17.5)], passages[1].Points);
    }

    /// <summary>
    ///     A doorway stands on its edge cell with its passage as the footprint, and the passages of a pair line up
    ///     across the shared edge: the hub's north opening and map 2's return doorway both at x 17.5, the hub's east
    ///     opening and map 20's return doorway both at y 17.5. Control: those two coincidences hold only with the hub 8
    ///     cells in (at its slot's corner its north opening would stand at x 9.5).
    /// </summary>
    [Fact]
    public async Task Doorways_StandOnTheirEdge_AndPairUp()
    {
        var document = (await LoadAsync(TravelsWorldGame.Stormhold)).Document;
        var doorways = Layer(document, TravelsWorldMapBuilder.DoorwaysLayerId).Markers;

        var hubNorth = doorways.Single(static marker => marker.Id == HubNorthElement);
        Assert.Equal(new MapPoint(17.5, 8.5), hubNorth.Position);
        Assert.Equal(new MapMarkerFootprint(-0.5, -0.5, 0.5, 8.5), hubNorth.Footprint);
        Assert.Equal("opening north", hubNorth.Label);
        Assert.Equal(TravelsWorldLegend.HubOpening, hubNorth.CategoryIndex);

        var map2Return = doorways.Single(static marker => marker.Id == Map2ReturnElement);
        Assert.Equal(new MapPoint(17.5, -0.5), map2Return.Position);
        Assert.Equal(new MapMarkerFootprint(-0.5, -4.5, 0.5, 0.5), map2Return.Footprint);
        Assert.Equal("return south", map2Return.Label);
        Assert.Equal(TravelsWorldLegend.ReturnDoorway, map2Return.CategoryIndex);
        Assert.Equal(hubNorth.Position.X, map2Return.Position.X, 9);

        var hubEast = doorways.Single(static marker => marker.Id == HubEastElement);
        var map20Return = doorways.Single(static marker => marker.Id == Map20ReturnElement);
        Assert.Equal(new MapPoint(26.5, 17.5), hubEast.Position);
        Assert.Equal(new MapMarkerFootprint(-8.5, -0.5, 0.5, 0.5), hubEast.Footprint);
        Assert.Equal(new MapPoint(35.5, 17.5), map20Return.Position);
        Assert.Equal(new MapMarkerFootprint(-0.5, -0.5, 4.5, 0.5), map20Return.Footprint);
        Assert.Equal(hubEast.Position.Y, map20Return.Position.Y, 9);
        Assert.Equal(34, doorways.Count(static marker => marker.CategoryIndex == TravelsWorldLegend.OnwardDoorway));
    }

    /// <summary>
    ///     A map stands at the middle of its footprint, labeled with its name; the hub at (17.5, 17.5), map 2 at
    ///     (17.5, -17.5).
    /// </summary>
    [Fact]
    public async Task Maps_StandAtTheMiddle_LabeledWithTheirNames()
    {
        var document = (await LoadAsync(TravelsWorldGame.Stormhold)).Document;
        var maps = Layer(document, TravelsWorldMapBuilder.MapsLayerId).Markers;

        Assert.Equal(new MapPoint(17.5, 17.5), maps[0].Position);
        Assert.Equal("Base Camp", maps[0].Label);
        Assert.Equal(TravelsWorldLegend.Map, maps[0].CategoryIndex);
        var second = maps.Single(static marker => marker.Id == Map2Element);
        Assert.Equal(new MapPoint(17.5, -17.5), second.Position);
        Assert.Equal("Hall 2", second.Label);
        Assert.Equal("Dungeon 36", maps[35].Label);
        Assert.Equal("Last", maps[36].Label);
    }

    /// <summary>
    ///     Map 2's inspection, property by property: its row, name and lines, size, slot and cells, each edge with how
    ///     it is crossed (east to map 21 opened by neither side), its two doorways, its passages from the hub, why its
    ///     interior is not decoded (the seed the engine uses), its SGEO record and its element identity.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesAMap()
    {
        var map = await LoadAsync(TravelsWorldGame.Stormhold);

        var details = Describe(map, Map2Element);

        Assert.Equal("Hall 2", details.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Maps (one per geomin.dat row)"),
            Property("Map id", "2"),
            Property("Source", "geomin.dat row 1: 3 21 1 -1 1 3 (N E S W, exit, return)"),
            Property("Name", "Hall 2 (dungnamesin.dat lines \"Hall\" and \"2\")"),
            Property("Size", "35 x 35 cells"),
            Property("Layout position", "slot (0, -1); cells x 0 to 34, y -35 to -1"),
            Property("Beyond the north edge", "3 (Hall 3), a passage (both maps open the shared edge)"),
            Property("Beyond the east edge", "21 (Hall 21), neither map opens the shared edge"),
            Property("Beyond the south edge", "1 (Base Camp), a passage (both maps open the shared edge)"),
            Property("Beyond the west edge", "none"),
            Property("Onward doorway", "north edge (code 1), to 3 (Hall 3)"),
            Property("Return doorway", "south edge (code 3), to 1 (Base Camp)"),
            Property("Passages from the hub", "1"),
            Property("Interior",
                "not decoded: the MIDlet generates its rooms, monsters and items at run time " +
                "(java.util.Random seeded with 2 x 5,000); no data file holds them"),
            Property("Record", "SGEO 0x40080001"),
            Property("Element ID", "0x0100000000000002")
        ], details.Properties);

        var hub = Describe(map, (1UL << 56) | 1);
        Assert.Contains(Property("Size", "19 x 19 cells, the hub"), hub.Properties);
        Assert.Contains(Property("Layout position", "slot (0, 0); cells x 8 to 26, y 8 to 26"), hub.Properties);
        Assert.Contains(Property("Doorways",
            "an opening at the middle of every edge (cell 9): the hub is open across its middle row and column"),
            hub.Properties);
        Assert.Contains(Property("Interior",
            "not decoded: the hub's layout and its people are code compiled into the MIDlet"), hub.Properties);
        Assert.Contains(Property("Onward doorway", "none (code -1)"), Describe(map, (1UL << 56) | 19).Properties);
        Assert.Contains(Property("Name", "none: dungnamesin.dat's lines for it are empty"),
            Describe(map, (1UL << 56) | 36).Properties);
    }

    /// <summary>
    ///     A doorway's inspection: the hub's south opening names its map and edge, says no code opens it, that no map
    ///     lies beyond (the engine treats the edge as wall) and which cells its passage covers; map 2's return doorway
    ///     leads to the hub through a passage.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesADoorway()
    {
        var map = await LoadAsync(TravelsWorldGame.Stormhold);

        var south = Describe(map, HubSouthElement);
        Assert.Equal("opening south", south.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Hub openings (its middle row and column reach every edge)"),
            Property("Map", "1 (Base Camp)"),
            Property("Edge", "south"),
            Property("Opened by", "the hub's own layout (no code)"),
            Property("Leads to", "no map: the row names none beyond this edge, so the engine treats it as wall"),
            Property("Passage", "cells x 9 to 9, y 10 to 18 of the map (1 x 9, from the middle of the edge)"),
            Property("Element ID", "0x0200000000000123")
        ], south.Properties);

        var back = Describe(map, Map2ReturnElement);
        Assert.Contains(Property("Opened by", "the return code 3 (geomin.dat column 5)"), back.Properties);
        Assert.Contains(Property("Leads to", "1 (Base Camp): a passage (both maps open the shared edge)"),
            back.Properties);
        Assert.Contains(
            Property("Passage", "cells x 17 to 17, y 30 to 34 of the map (1 x 5, from the middle of the edge)"),
            back.Properties);
    }

    /// <summary>
    ///     Dawnstar's map inspection says its names are not in the data and seeds its dungeons from the id times 8,000,
    ///     with a DGEO record; the layout is drawn the same.
    /// </summary>
    [Fact]
    public async Task Inspection_OfDawnstar_SaysWhereItsNamesAre()
    {
        var map = await LoadAsync(TravelsWorldGame.Dawnstar);

        var details = Describe(map, Map2Element);

        Assert.Equal("Dungeon 2", details.DisplayName);
        Assert.Contains(
            Property("Name", "none in the data: Dawnstar's map names are compiled into the MIDlet and are not read"),
            details.Properties);
        Assert.Contains(Property("Interior",
            "not decoded: the MIDlet generates its rooms, monsters and items at run time " +
            "(java.util.Random seeded with 2 x 8,000); no data file holds them"), details.Properties);
        Assert.Contains(Property("Record", "DGEO 0x44080001"), details.Properties);
        Assert.Equal(new MapRectangle(0, -630, 70, 665), map.Document.Bounds);
    }

    /// <summary>
    ///     An occurrence of another source's map is refused, though the same element exists there: the bridge is the
    ///     document's own.
    /// </summary>
    [Fact]
    public async Task Inspection_RefusesAnotherMapsOccurrence()
    {
        var first = await LoadAsync(TravelsWorldGame.Stormhold);
        var second = await LoadAsync(TravelsWorldGame.Stormhold);
        var elements = first.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(Map2Element, out var foreign));
        Assert.NotNull(second.Describe);

        Assert.Throws<ArgumentException>(() => second.Describe(foreign));
    }

    private static async Task<WorldMapPresentation> LoadAsync(TravelsWorldGame game)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = game == TravelsWorldGame.Dawnstar
            ? TravelsWorldTestData.DawnstarJar()
            : TravelsWorldTestData.StormholdJar();
        await using var source = game == TravelsWorldGame.Dawnstar
            ? TravelsWorldDocumentSource.OpenDawnstar(install.Root, 3)
            : TravelsWorldDocumentSource.OpenStormhold(install.Root, 3);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("travels/dungeons", out var layout));
        var map = await source.LoadMapAsync(layout, token);
        Assert.NotNull(map);
        return map;
    }

    private static MapInspectionDetails Describe(WorldMapPresentation map, ulong element)
    {
        Assert.NotNull(map.Describe);
        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(element, out var target), "the map holds element " + element);
        return map.Describe(target);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}

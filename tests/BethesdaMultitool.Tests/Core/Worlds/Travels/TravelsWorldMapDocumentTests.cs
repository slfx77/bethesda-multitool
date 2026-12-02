using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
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

    // From the specification's mirror for synthetic door codes; the same rules are confirmed against the game on all
    // 72 shipped inputs. Retained record: docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar:
    // generated interiors'. Dated pointer: TRAVELS-3D/mirror/out-extra-2.txt section A (the two-arm rows), lines 2
    // (Stormhold map 2), 19 (map 19), 20 (map 20) and 38 (Dawnstar map 2), 2026-11-15.
    private const string TwoArmMap2Digest = "4286e60c921a3665a65d21ff7e9da155ce2f3501955bfae94b27f335110c269a";

    private const string TwoArmMap2Generation =
        "15 rooms in 37 attempts and 238 random draws; special cell at (12, 7), value 8";

    private const string TwoArmMap19Digest = "e91053c93f33f48ed0bbe247a718362cdbe463b405d9ead87b908c52f4c16468";
    private const string TwoArmMap20Digest = "616c06d6d833dcb4ac41fb6cd13d39720bc33dcd58c4c04ac610b3b61acff846";
    private const string DawnstarTwoArmMap2Digest = "0194d4be1900b2a851283fba79207cb9ca53faa96651bd85f908e7b11d7b90a3";

    private const string DawnstarTwoArmMap2Generation =
        "15 rooms in 27 attempts and 178 random draws; special cell at (17, 24), value 8";

    // The digests: Confirmed against the game's own generator (run of 2026-11-15). Retained record:
    // docs/formats/reference/travels-mobile.md, section 'Stormhold and Dawnstar: generated interiors'. Dated pointer:
    // the id= lines of TRAVELS-3D/mirror/out-stormhold.txt (id 2) and out-dawnstar.txt (ids 2 and 3), 2026-11-15.
    // Stormhold's attempts and draws: Follows from the confirmed next draws. Dawnstar's: Confirmed through the
    // cross-check of the run of 2026-11-15 (Stormhold's wall class with Dawnstar's seeds). The special cells are cells
    // of the confirmed grids (TRAVELS-3D/mirror/out-extra-2.txt lines 75, 78 and 81, 2026-11-15).
    private const string StormholdMap2Digest = "f0f651638ac1755266559bc9c8162701aff0e42ad9b48494bb404a8ab4ff497a";
    private const string DawnstarMap2Digest = "cce360a764850319d29619ab51fd1d358f9941604e6e5a7aa92239074e08308b";
    private const string DawnstarMap3Digest = "92122aedbc1f8b4d905ae551952215d4ded4f847daa0395e3e811e272e9c6e86";

    private const string StormholdMap2Generation =
        "15 rooms in 35 attempts and 226 random draws; special cell at (4, 21), value 8";

    private const string DawnstarMap2Generation =
        "15 rooms in 27 attempts and 178 random draws; special cell at (17, 24), value 8";

    private const string DawnstarMap3Generation =
        "15 rooms in 43 attempts and 274 random draws; special cell at (24, 19), value 32";

    // From the written rules (two independent readings and a third derivation). Not compared with the game. The
    // SHA-256 of the 361 bytes (order 19 x + y) of the camp's 19 rows in the specification. Dated pointer:
    // TRAVELS-3D/mirror/out-extra-2.txt line 95 (rows of TRAVELS-3D/spec/S4-town.md 2.4), 2026-11-15.
    private const string StormholdHubDigest = "b9f0d7d8a8358edfbd6ce72ec1f00aa4700b0ab8baa23acff1d580df0435158c";

    /// <summary>The floor-plan layer's label when every map has a picture, as a literal.</summary>
    private const string FloorPlansLabel = "Floor plans";

    /// <summary>The in-game map layer's label when every map has a picture, as a literal.</summary>
    private const string InGameMapLabel = "In-game map (game colors)";

    /// <summary>The eight layer identities in drawing order, as literals.</summary>
    private static readonly string[] LayerIds =
    [
        "travels.footprints", "travels.interior", "travels.game-map", "travels.unopened-links", "travels.passages",
        "travels.doorways", "travels.objects", "travels.maps"
    ];

    /// <summary>The layers the in-game map supersedes while it is shown, as literals: the floor plans.</summary>
    private static readonly string[] InGameMapSupersedes = ["travels.interior"];

    /// <summary>The seven legend categories in ordinal order, as literals.</summary>
    private static readonly string[] CategoryIds =
    [
        "travels.map", "travels.onward-doorway", "travels.return-doorway", "travels.hub-opening", "travels.monster",
        "travels.chest", "travels.person"
    ];

    /// <summary>
    ///     One room attempt whose origin x draw is the minimum int: the room lies at x -13 to -12, outside the grid, and
    ///     the generator refuses the map (no door code, so these are the map's first draws).
    /// </summary>
    private static readonly int[] RefusedRoomDraws = [0, 0, int.MinValue, 0, 0, 0];

    // The floor-plan colors, as literals.
    private static readonly (byte R, byte G, byte B, byte A) RockPixel = (22, 26, 33, 255);
    private static readonly (byte R, byte G, byte B, byte A) OpenPixel = (150, 158, 170, 255);
    private static readonly (byte R, byte G, byte B, byte A) SpecialPixel = (64, 200, 208, 255);
    private static readonly (byte R, byte G, byte B, byte A) PersonPixel = (240, 176, 64, 255);

    // The games' own in-game map colors, as literals (TRAVELS-3D javap/stormhold/e.txt 2713-2798, javap/dawnstar/e.txt
    // 3018-3074): rock black, open white, a chest or person blue, the special cell 0xCC00FF.
    private static readonly (byte R, byte G, byte B, byte A) GameRockPixel = (0, 0, 0, 255);
    private static readonly (byte R, byte G, byte B, byte A) GameOpenPixel = (255, 255, 255, 255);
    private static readonly (byte R, byte G, byte B, byte A) GameObjectPixel = (0, 0, 255, 255);
    private static readonly (byte R, byte G, byte B, byte A) GameSpecialPixel = (204, 0, 255, 255);

    /// <summary>
    ///     The document: the layout's frame (cells, 144 world units a cell, shared with the scenes), the bounds of
    ///     every footprint, the 35-cell slot
    ///     grid with no labels, the seven-category legend, the eight layers in drawing order, the floor plans second
    ///     (37 opaque pictures, no shape, no marker, no group, shown by default), the in-game map third (37 opaque
    ///     pictures, no shape, no marker, no group, hidden by default, superseding the floor plans while shown), the
    ///     doorways, the objects and the maps carrying markers (74, 6 and 37, the domain counting all 117: a picture
    ///     adds no target; the objects are the hub's 6 people, since the synthetic install holds no object table).
    ///     Control: a layer with a group or a streamed source would make the PNG export move its grid or refuse the
    ///     document; the in-game map, marker-less and in no group, keeps the grid after the passages.
    /// </summary>
    [Fact]
    public async Task Document_HasTheLayoutsFrameLayersAndGrid()
    {
        var map = await LoadAsync(TravelsWorldGame.Stormhold);
        var document = map.Document;

        Assert.Equal("travels/dungeons", document.Coordinates.WorldId);
        Assert.Equal(TravelsWorldFrame.Units, document.Coordinates.Units);
        Assert.True(document.Coordinates.HasWorldMapping);
        Assert.Equal(Vector3.Zero, document.Coordinates.WorldOrigin);
        Assert.Equal(new Vector3(144, 0, 0), document.Coordinates.HorizontalAxis);
        Assert.Equal(new Vector3(0, 0, 144), document.Coordinates.VerticalAxis);
        Assert.Equal(new MapRectangle(0, -630, 70, 665), document.Bounds);
        Assert.NotNull(document.Grid);
        Assert.Equal((new MapPoint(0, 0), 35d, 35d), (document.Grid.Origin, document.Grid.CellWidth,
            document.Grid.CellHeight));
        Assert.True(double.IsPositiveInfinity(document.Grid.LabelMinimumScale));
        Assert.Equal(CategoryIds, document.Legend.Categories.Select(static category => category.Id));
        Assert.Equal(LayerIds, document.Layers.Select(static layer => layer.Id));
        Assert.Equal("Map footprints", Layer(document, TravelsWorldMapBuilder.FootprintsLayerId).Label);
        var plans = Layer(document, TravelsWorldMapBuilder.InteriorLayerId);
        Assert.Equal(FloorPlansLabel, plans.Label);
        Assert.Equal(37, plans.Rasters.Count);
        Assert.All(plans.Rasters, static raster => Assert.Equal(MapRasterAlpha.Opaque, raster.Alpha));
        Assert.Empty(plans.Shapes);
        Assert.Empty(plans.Markers);
        Assert.True(plans.Visible);
        Assert.Null(plans.ExclusiveGroupId);
        Assert.Null(plans.TileSource);
        Assert.Null(plans.ViewRasterSource);
        Assert.Null(plans.ShapeSource);
        Assert.Null(plans.MarkerSource);
        Assert.Empty(plans.SupersedesLayerIds);
        var gameMap = Layer(document, TravelsWorldMapBuilder.GameMapLayerId);
        Assert.Equal(InGameMapLabel, gameMap.Label);
        Assert.False(gameMap.Visible);
        Assert.Null(gameMap.ExclusiveGroupId);
        Assert.Equal(InGameMapSupersedes, gameMap.SupersedesLayerIds);
        Assert.Equal(37, gameMap.Rasters.Count);
        Assert.All(gameMap.Rasters, static raster => Assert.Equal(MapRasterAlpha.Opaque, raster.Alpha));
        Assert.Empty(gameMap.Shapes);
        Assert.Empty(gameMap.Markers);
        Assert.Null(gameMap.TileSource);
        Assert.Null(gameMap.ViewRasterSource);
        Assert.Null(gameMap.ShapeSource);
        Assert.Null(gameMap.MarkerSource);
        Assert.Equal(74, Layer(document, TravelsWorldMapBuilder.DoorwaysLayerId).Markers.Count);
        Assert.Equal(6, Layer(document, TravelsWorldMapBuilder.ObjectsLayerId).Markers.Count);
        Assert.Equal(37, Layer(document, TravelsWorldMapBuilder.MapsLayerId).Markers.Count);
        Assert.Equal(117, document.Domain.TargetCount);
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
    ///     it is crossed (east to map 21 opened by neither side), its two doorways, its passages from the hub, how its
    ///     interior was generated (the seed the engine uses, the attempts, draws and special cell, the grid's digest),
    ///     its SGEO record and its element identity; the hub's fixed pattern with its counts and digest. The map's
    ///     generation and digest are the specification's mirror's for these synthetic door codes (a consistency check
    ///     of the port against the specification); F2 pins the games' own on two retail rows.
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
            Property("Interior", "generated walls; seed 2 x 5,000"),
            Property("Interior generation", TwoArmMap2Generation),
            Property("Interior grid", DungeonGrid(TwoArmMap2Digest)),
            Property("Objects", "none placed: the install holds no itemsin.dat"),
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
            "fixed pattern; 62/361 open cells; 6 person cells (occupants in the People row)"),
            hub.Properties);
        Assert.Contains(Property("People",
            "Arantamo at (12, 3); Celegil at (3, 7); Favela Dralor at (15, 7); Vander at (6, 13); Beneca at (7, 2); " +
            "Helga at (12, 13)"), hub.Properties);
        Assert.Contains(Property("Interior grid", "SHA-256 " + StormholdHubDigest +
            "; 361 bytes; x-major"), hub.Properties);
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
    ///     Dawnstar's map inspection says why no names were read and seeds its dungeons from the id times 8,000,
    ///     with a DGEO record; the layout is drawn the same; its town has its own counts (90 cells not rock, 5 people).
    /// </summary>
    [Fact]
    public async Task Inspection_OfDawnstar_SaysWhereItsNamesAre()
    {
        var map = await LoadAsync(TravelsWorldGame.Dawnstar);

        var details = Describe(map, Map2Element);

        Assert.Equal("Dungeon 2", details.DisplayName);
        Assert.Contains(
            Property("Name", "none read, the map keeps its number: no class file of the MIDlet holds a list of 37 names; " +
                             "ESGame.class does not read as a class file"),
            details.Properties);
        Assert.Contains(Property("Interior", "generated walls; seed 2 x 8,000"), details.Properties);
        Assert.Contains(
            Property("Objects", "none placed: the install holds no itemsin.dat (neither loose nor in datfiles.lmp)"),
            details.Properties);
        Assert.Contains(Property("Interior generation", DawnstarTwoArmMap2Generation), details.Properties);
        Assert.Contains(Property("Interior grid", DungeonGrid(DawnstarTwoArmMap2Digest)), details.Properties);
        Assert.Contains(Property("Interior",
            "fixed pattern; 90/361 open cells; 5 person cells (occupants in the People row)"),
            Describe(map, (1UL << 56) | 1).Properties);
        Assert.Contains(Property("Record", "DGEO 0x44080001"), details.Properties);
        Assert.Equal(new MapRectangle(0, -630, 70, 665), map.Document.Bounds);
    }

    /// <summary>
    ///     A named Dawnstar install (<c>zz.class</c>, <see cref="TravelsWorldTestData.NameClass" />): map 2's inspection
    ///     gives its name and the class it comes from, map 36's empty entry says so, and a doorway's facts quote its maps
    ///     by name.
    /// </summary>
    [Fact]
    public async Task Inspection_OfANamedDawnstar_SaysWhereItsNameIs()
    {
        var map = await LoadAsync(TravelsWorldGame.Dawnstar,
            new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["zz.class"] = TravelsWorldTestData.NameClass() });

        var details = Describe(map, Map2Element);

        Assert.Equal("Ice Cave 2", details.DisplayName);
        Assert.Contains(Property("Name", "Ice Cave 2 (zz.class: name 2 of the 37 compiled into the MIDlet)"),
            details.Properties);
        Assert.Contains(Property("Name", "none: zz.class's name for it is empty"),
            Describe(map, (1UL << 56) | 36).Properties);
        var doorway = Describe(map, Map20ReturnElement);
        Assert.Contains(Property("Map", "20 (Ice Cave 20)"), doorway.Properties);
        Assert.StartsWith("1 (Frost Town)",
            doorway.Properties.Single(static property => property.Key == "Leads to").Value, StringComparison.Ordinal);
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

    /// <summary>
    ///     One opaque picture per map on its footprint, one pixel a cell, north up and east right: the hub's 19 x 19 at
    ///     (8, 8), map 2's 35 x 35 at (0, -35); map 20 (codes 1 and 4) open at its north and west passages and rock at
    ///     the middles of the other two edges, map 19 (code 3 only) open at its south passage alone; the named cells of
    ///     both hubs. Control: a flipped or turned picture (map 20 catches every turn and mirror but the transpose, map
    ///     19 the transpose, the hubs both); a row-major read of a grid. Consistency checks only: every pixel against
    ///     the port's own grid, and the digests of maps 19 and 20 against the specification's mirror for these
    ///     synthetic door codes.
    /// </summary>
    [Fact]
    public async Task FloorPlans_LieOnTheirFootprints_NorthUpEastRight()
    {
        using var stormholdInstall = TravelsWorldTestData.StormholdJar();
        var stormhold = await LoadResultAsync(TravelsWorldGame.Stormhold, stormholdInstall);
        var plans = Layer(stormhold.Document, TravelsWorldMapBuilder.InteriorLayerId).Rasters;

        Assert.Equal(37, plans.Count);
        Assert.Equal(new MapRectangle(8, 8, 19, 19), plans[0].Bounds);
        Assert.Equal(new MapRectangle(0, -35, 35, 35), plans[1].Bounds);
        for (var index = 0; index < plans.Count; index++)
        {
            var placed = stormhold.Layout.Maps[index];
            var grid = stormhold.Interiors.Map(placed.Id).Grid;
            Assert.NotNull(grid);
            Assert.Equal(TravelsWorldFrame.Footprint(placed), plans[index].Bounds);
            Assert.Equal((placed.Size, placed.Size), (plans[index].Image.Width, plans[index].Image.Height));
            Assert.Equal(MapRasterAlpha.Opaque, plans[index].Alpha);
            Assert.Equal(ExpectedPixels(grid), plans[index].Image.Pixels.ToArray());
        }

        var map20 = plans[19];
        Assert.Equal(OpenPixel, Pixel(map20, 17, 0));
        Assert.Equal(OpenPixel, Pixel(map20, 0, 17));
        Assert.Equal(RockPixel, Pixel(map20, 17, 34));
        Assert.Equal(RockPixel, Pixel(map20, 34, 17));
        var map19 = plans[18];
        Assert.Equal(OpenPixel, Pixel(map19, 17, 34));
        Assert.Equal(RockPixel, Pixel(map19, 17, 0));
        Assert.Equal(RockPixel, Pixel(map19, 0, 17));
        Assert.Equal(RockPixel, Pixel(map19, 34, 17));
        Assert.Equal(TwoArmMap20Digest, stormhold.Interiors.Map(20).Grid?.Sha256);
        Assert.Equal(TwoArmMap19Digest, stormhold.Interiors.Map(19).Grid?.Sha256);

        var camp = plans[0];
        Assert.Equal(PersonPixel, Pixel(camp, 12, 3));
        Assert.Equal(RockPixel, Pixel(camp, 6, 3));
        Assert.Equal(OpenPixel, Pixel(camp, 12, 14));
        Assert.Equal(RockPixel, Pixel(camp, 14, 12));
        Assert.Equal(OpenPixel, Pixel(camp, 9, 9));

        using var dawnstarInstall = TravelsWorldTestData.DawnstarJar();
        var dawnstar = await LoadResultAsync(TravelsWorldGame.Dawnstar, dawnstarInstall);
        var town = Layer(dawnstar.Document, TravelsWorldMapBuilder.InteriorLayerId).Rasters[0];
        Assert.Equal(new MapRectangle(8, 8, 19, 19), town.Bounds);
        Assert.Equal(OpenPixel, Pixel(town, 7, 5));
        Assert.Equal(RockPixel, Pixel(town, 11, 5));
        Assert.Equal(PersonPixel, Pixel(town, 12, 6));
        Assert.Equal(OpenPixel, Pixel(town, 6, 6));
        Assert.Equal(OpenPixel, Pixel(town, 13, 6));
        Assert.Equal(RockPixel, Pixel(town, 6, 13));
    }

    /// <summary>
    ///     The in-game map lies on the floor plans' footprints, one picture per map in the same order, in the games' own
    ///     colors. Stormhold's camp: Arantamo's cell (12, 3), people-table row 0, blue; (6, 3) rock, black; (12, 14)
    ///     open, white; the Warden's cell (9, 9) white, since a new game does not start with him visiting (the cells:
    ///     the hub pattern, TRAVELS-3D spec/S4-town.md 2.3 and 2.4). Map 2's special cell (12, 7), value 8, 0xCC00FF.
    ///     Dawnstar's town: Eustacia's cell (12, 6), row 4, blue; (7, 5) white; (11, 5) black (S4-town.md 1.3); map 2's
    ///     special cell (17, 24) 0xCC00FF, no chest standing there since the install holds no object table. Controls:
    ///     the floor plans' own pixels at the same cells are amber (240, 176, 64) and teal (64, 200, 208), so a builder
    ///     reusing the floor plan's colors fails; (9, 9) white fails a Stormhold that marks a people table of its own
    ///     (the game's seven rows) instead of the people the objects list. Every pin here has the same color under both
    ///     games' rules, so this test cannot see the wrong game: <see cref="FloorPlans_OfRetailRows_AreTheGamesGrids" />
    ///     sees Stormhold's rule handed to Dawnstar, and
    ///     <see cref="GameMap_OfStormhold_ColorsTheCampsPeopleFromTheirRecords" /> Dawnstar's handed to Stormhold.
    /// </summary>
    [Fact]
    public async Task GameMap_LiesOnTheFootprints_InTheGamesColors()
    {
        using var stormholdInstall = TravelsWorldTestData.StormholdJar();
        var stormhold = await LoadResultAsync(TravelsWorldGame.Stormhold, stormholdInstall);
        var plans = Layer(stormhold.Document, TravelsWorldMapBuilder.InteriorLayerId).Rasters;
        var game = Layer(stormhold.Document, TravelsWorldMapBuilder.GameMapLayerId).Rasters;

        Assert.Equal(37, game.Count);
        for (var index = 0; index < game.Count; index++)
        {
            Assert.Equal(plans[index].Bounds, game[index].Bounds);
            Assert.Equal((plans[index].Image.Width, plans[index].Image.Height),
                (game[index].Image.Width, game[index].Image.Height));
        }

        Assert.Equal(GameObjectPixel, Pixel(game[0], 12, 3));
        Assert.Equal(GameRockPixel, Pixel(game[0], 6, 3));
        Assert.Equal(GameOpenPixel, Pixel(game[0], 12, 14));
        Assert.Equal(GameOpenPixel, Pixel(game[0], 9, 9));
        Assert.Equal(GameSpecialPixel, Pixel(game[1], 12, 7));
        Assert.Equal(PersonPixel, Pixel(plans[0], 12, 3));
        Assert.Equal(SpecialPixel, Pixel(plans[1], 12, 7));

        using var dawnstarInstall = TravelsWorldTestData.DawnstarJar();
        var dawnstar = await LoadResultAsync(TravelsWorldGame.Dawnstar, dawnstarInstall);
        var town = Layer(dawnstar.Document, TravelsWorldMapBuilder.GameMapLayerId).Rasters;
        Assert.Equal(37, town.Count);
        Assert.Equal(new MapRectangle(8, 8, 19, 19), town[0].Bounds);
        Assert.Equal(GameObjectPixel, Pixel(town[0], 12, 6));
        Assert.Equal(GameOpenPixel, Pixel(town[0], 7, 5));
        Assert.Equal(GameRockPixel, Pixel(town[0], 11, 5));
        Assert.Equal(GameSpecialPixel, Pixel(town[1], 17, 24));
    }

    /// <summary>
    ///     Two rows patched to retail rows (map 2 codes (2, 3), map 3 codes (1, 4)) give the games' own grids in the
    ///     floor plans and in the inspection: Stormhold's map 2 with its special cell at (4, 21), Dawnstar's map 2 and
    ///     its person map 3, whose special cell holds 32. Dawnstar's in-game map draws that champion cell (24, 19) blue:
    ///     Dawnstar reads bit 32 from the grid as an object, where Stormhold's rule, which reads only a dungeon's chest
    ///     records (none here: no object table), would draw it white and the floor plan draws it amber. Control: the
    ///     wrong game's profile; the return code taken first (Dawnstar's map 3 catches it for certain, Stormhold's map 2
    ///     may not); a picture built from another map's grid; the in-game map drawn by the other game's rule.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FloorPlans_OfRetailRows_AreTheGamesGrids(bool dawnstar)
    {
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[1][4] = 2;
        rows[1][5] = 3;
        rows[2][4] = 1;
        rows[2][5] = 4;
        var geomin = TravelsWorldTestData.Geomin(rows);
        using var install = dawnstar
            ? TravelsWorldTestData.WriteJar(TravelsWorldTestData.DawnstarFiles(geomin))
            : TravelsWorldTestData.StormholdJar(geomin);
        var result = await LoadResultAsync(dawnstar ? TravelsWorldGame.Dawnstar : TravelsWorldGame.Stormhold, install);
        var plans = Layer(result.Document, TravelsWorldMapBuilder.InteriorLayerId).Rasters;

        if (dawnstar)
        {
            Assert.Equal(DawnstarMap2Digest, result.Interiors.Map(2).Grid?.Sha256);
            Assert.Equal(DawnstarMap3Digest, result.Interiors.Map(3).Grid?.Sha256);
            Assert.Equal(PersonPixel, Pixel(plans[2], 24, 19));
            Assert.Equal(OpenPixel, Pixel(plans[2], 10, 19));
            Assert.Equal(RockPixel, Pixel(plans[2], 19, 24));
            Assert.Equal(GameObjectPixel,
                Pixel(Layer(result.Document, TravelsWorldMapBuilder.GameMapLayerId).Rasters[2], 24, 19));
            var map2 = DescribeMap(result, 2);
            Assert.Contains(Property("Interior generation", DawnstarMap2Generation), map2.Properties);
            Assert.Contains(Property("Interior grid", DungeonGrid(DawnstarMap2Digest)), map2.Properties);
            var map3 = DescribeMap(result, 3);
            Assert.Contains(Property("Interior generation", DawnstarMap3Generation), map3.Properties);
            Assert.Contains(Property("Interior grid", DungeonGrid(DawnstarMap3Digest)), map3.Properties);
        }
        else
        {
            Assert.Equal(StormholdMap2Digest, result.Interiors.Map(2).Grid?.Sha256);
            Assert.Equal(SpecialPixel, Pixel(plans[1], 4, 21));
            Assert.Equal(RockPixel, Pixel(plans[1], 30, 21));
            Assert.Equal(RockPixel, Pixel(plans[1], 21, 4));
            Assert.Equal(OpenPixel, Pixel(plans[1], 34, 17));
            var map2 = DescribeMap(result, 2);
            Assert.Contains(Property("Interior generation", StormholdMap2Generation), map2.Properties);
            Assert.Contains(Property("Interior grid", DungeonGrid(StormholdMap2Digest)), map2.Properties);
        }
    }

    /// <summary>
    ///     A map the generator refuses (map 5, replaced by the refusal of a room drawn outside the grid) gets no
    ///     picture: 36 pictures over 37 footprints, none on map 5's; the layer's label and the export's line count it;
    ///     the in-game map likewise has 36 pictures, none on map 5's footprint, and its label counts it; its inspection
    ///     gives the generator's reason and no generation or grid line; the target count is unchanged. Control: a
    ///     builder that draws an all-rock picture for a refused map, or drops the map's footprint.
    /// </summary>
    [Fact]
    public async Task FloorPlans_ARefusedMap_KeepsItsPlainFootprintAndSaysWhy()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogResultAsync(token);
        Assert.NotNull(catalog.Layout);
        var built = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, catalog.Layout.Graph, token);
        var next = 0;
        var refused = TravelsWallGenerator.Generate(TravelsGeneratorProfile.Stormhold, 5, 0, 0,
            () => RefusedRoomDraws[next++], TravelsWallGenerator.AttemptCap);
        Assert.Null(refused.Grid);
        var maps = built.Maps.ToList();
        maps[4] = refused;
        var interiors = new TravelsWorldInteriors(TravelsWorldGame.Stormhold, maps);

        var objects = TravelsWorldObjects.Build(TravelsWorldGame.Stormhold, catalog.Layout.Graph, interiors,
            catalog.Data.ObjectTables, token);
        var result = TravelsWorldMapBuilder.Build(catalog.Data, catalog.Layout, catalog.Labels, interiors, objects,
            source, 0);
        var plans = Layer(result.Document, TravelsWorldMapBuilder.InteriorLayerId);
        var gameMap = Layer(result.Document, TravelsWorldMapBuilder.GameMapLayerId);

        Assert.Equal(36, interiors.GeneratedCount);
        Assert.Equal(36, plans.Rasters.Count);
        Assert.DoesNotContain(plans.Rasters, static raster => raster.Bounds == new MapRectangle(0, -140, 35, 35));
        Assert.Equal(36, gameMap.Rasters.Count);
        Assert.DoesNotContain(gameMap.Rasters, static raster => raster.Bounds == new MapRectangle(0, -140, 35, 35));
        Assert.Equal(37, Layer(result.Document, TravelsWorldMapBuilder.FootprintsLayerId).Shapes.Count);
        Assert.Equal("Floor plans (36/37)", plans.Label);
        Assert.Equal("In-game map (game colors, 36/37)", gameMap.Label);
        Assert.Equal("Dungeon layout with generated floor plans (36/37)",
            TravelsWorldMapBuilder.ExportLabel(result.Document));
        var details = DescribeMap(result, 5);
        Assert.Contains(Property("Interior", "not generated"), details.Properties);
        Assert.Contains(Property("Interior reason",
            "attempt 1 draws a room at x -13 to -12, y 3 to 4, outside the 35 x 35 grid; the game's " +
            "own generator fails on such a draw and builds no map"),
            details.Properties);
        Assert.DoesNotContain(details.Properties,
            static property => property.Key is "Interior generation" or "Interior grid" or "Objects");
        Assert.Equal(117, result.Document.Domain.TargetCount);
    }

    /// <summary>
    ///     Stormhold's in-game map colors the camp's people from their records, never from the grid: the camp's grid,
    ///     substituted with Arantamo's cell (12, 3) cleared from 32 to 0 (byte 19 x 12 + 3 = 231) while his record
    ///     (people-table row 0) still stands there, draws (12, 3) blue, (0, 0, 255, 255), in the in-game map; the floor
    ///     plan draws the substituted cell open, which shows the substitution took. Built through the public
    ///     constructors as the refused-map test is: the hub never passes the objects' wall digest check, and its people
    ///     come from the hub rule, not from the grid (the cells: TravelsHubPattern's camp, TRAVELS-3D spec/S4-town.md 2.3
    ///     and 2.4). Control: a builder that hands the value rule Dawnstar (hard-coded in place of the objects' game),
    ///     or any rule that reads a person from grid bit 32, draws (12, 3) white (255, 255, 255, 255); the rock cell
    ///     (6, 3) stays black under every rule.
    /// </summary>
    [Fact]
    public async Task GameMap_OfStormhold_ColorsTheCampsPeopleFromTheirRecords()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogResultAsync(token);
        Assert.NotNull(catalog.Layout);
        var built = TravelsWorldInteriors.Build(TravelsWorldGame.Stormhold, catalog.Layout.Graph, token);
        var camp = built.Maps[0];
        var campGrid = camp.Grid;
        Assert.NotNull(campGrid);
        var cells = campGrid.Cells.ToArray();
        var arantamo = TravelsInteriorGrid.Offset(19, 12, 3);
        Assert.Equal(231, arantamo);
        Assert.Equal((byte)32, cells[arantamo]);
        cells[arantamo] = 0;
        var maps = built.Maps.ToList();
        maps[0] = camp with { Grid = new TravelsInteriorGrid(19, cells) };
        var interiors = new TravelsWorldInteriors(TravelsWorldGame.Stormhold, maps);

        var objects = TravelsWorldObjects.Build(TravelsWorldGame.Stormhold, catalog.Layout.Graph, interiors,
            catalog.Data.ObjectTables, token);
        var result = TravelsWorldMapBuilder.Build(catalog.Data, catalog.Layout, catalog.Labels, interiors, objects,
            source, 0);
        var plan = Layer(result.Document, TravelsWorldMapBuilder.InteriorLayerId).Rasters[0];
        var game = Layer(result.Document, TravelsWorldMapBuilder.GameMapLayerId).Rasters[0];

        Assert.Contains(objects.Map(1).People, static person => (person.Row, person.X, person.Y) == (0, 12, 3));
        Assert.Equal(new MapRectangle(8, 8, 19, 19), game.Bounds);
        Assert.Equal(OpenPixel, Pixel(plan, 12, 3));
        Assert.Equal(GameObjectPixel, Pixel(game, 12, 3));
        Assert.Equal(GameRockPixel, Pixel(game, 6, 3));
    }

    /// <summary>
    ///     The export's line names the floor plans when every map has one. Control: today's "no generated interiors".
    /// </summary>
    [Fact]
    public async Task ExportLabel_NamesTheFloorPlans()
    {
        var map = await LoadAsync(TravelsWorldGame.Stormhold);

        Assert.Equal("Dungeon layout with generated floor plans",
            TravelsWorldMapBuilder.ExportLabel(map.Document));
    }

    /// <summary>
    ///     A value the walls and the hub never write has no color: a monster's bit, and rock with the special bit (9).
    ///     Control: a default color for an unknown value.
    /// </summary>
    [Fact]
    public void InteriorColor_RefusesAValueTheWallsNeverWrite()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsWorldMapBuilder.InteriorColor(TravelsCellBits.Monster));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsWorldMapBuilder.InteriorColor((TravelsCellBits)9));
    }

    /// <summary>Loads the layout map of an install through the world source, with what it was built from.</summary>
    private static async Task<TravelsWorldMapResult> LoadResultAsync(TravelsWorldGame game,
        TravelsWorldTestData.Install install)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = TravelsWorldSource.Open(game, install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("travels/dungeons", out var layout));
        var map = await source.LoadMapAsync(layout, token);
        Assert.NotNull(map);
        return map;
    }

    /// <summary>A map marker's inspection, read straight from the built map.</summary>
    private static MapInspectionDetails DescribeMap(TravelsWorldMapResult result, int id)
    {
        var element = (1UL << 56) | (ulong)id;
        var marker = Layer(result.Document, TravelsWorldMapBuilder.MapsLayerId).Markers
            .Single(candidate => candidate.Id == element);
        return TravelsWorldInspection.DescribeMarker(result, marker);
    }

    /// <summary>The "Interior grid" text of a dungeon (1,225 cells).</summary>
    private static string DungeonGrid(string digest)
    {
        return "SHA-256 " + digest + "; 1,225 bytes; x-major";
    }

    /// <summary>The RGBA pixels a grid's picture must hold: row y, column x, the test's own colors.</summary>
    private static byte[] ExpectedPixels(TravelsInteriorGrid grid)
    {
        var pixels = new byte[grid.Size * grid.Size * 4];
        for (var y = 0; y < grid.Size; y++)
        {
            for (var x = 0; x < grid.Size; x++)
            {
                var (red, green, blue, alpha) = Color(grid[x, y]);
                var at = (y * grid.Size + x) * 4;
                pixels[at] = red;
                pixels[at + 1] = green;
                pixels[at + 2] = blue;
                pixels[at + 3] = alpha;
            }
        }

        return pixels;
    }

    /// <summary>The test's color of a cell value.</summary>
    private static (byte R, byte G, byte B, byte A) Color(TravelsCellBits cell)
    {
        return cell switch
        {
            TravelsCellBits.Rock => RockPixel,
            TravelsCellBits.Open => OpenPixel,
            TravelsCellBits.Warp => SpecialPixel,
            TravelsCellBits.Person => PersonPixel,
            _ => throw new ArgumentOutOfRangeException(nameof(cell), cell, "Not a value a floor plan draws.")
        };
    }

    /// <summary>The RGBA of pixel (x, y) of a raster.</summary>
    private static (byte R, byte G, byte B, byte A) Pixel(MapRaster raster, int x, int y)
    {
        var pixels = raster.Image.Pixels.Span;
        var at = (y * raster.Image.Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    private static async Task<WorldMapPresentation> LoadAsync(TravelsWorldGame game,
        IReadOnlyDictionary<string, byte[]>? extra = null)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = game == TravelsWorldGame.Dawnstar
            ? TravelsWorldTestData.DawnstarJar(extra)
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

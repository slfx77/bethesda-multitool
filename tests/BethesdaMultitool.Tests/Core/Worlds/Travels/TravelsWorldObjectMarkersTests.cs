using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.MapExport;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Formats.Travels.Generation;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The objects of the Stormhold and Dawnstar layout map: the <c>travels.objects</c> layer, its three legend
///     categories, the markers of the hub's people, the monsters and the chests, the inspection rows of a map and of an
///     object, the PNG export that draws them, and the in-game map's colors for them. The installs are the synthetic
///     two-arm installs of <see cref="TravelsWorldTestData" /> WITH the three object tables of
///     <see cref="TravelsObjectTestData" /> (<c>itemsin.dat</c>, <c>droppeditemsin.dat</c> and the 41-type
///     <c>monstersin.dat</c> of a whole world): loose in Stormhold's JAR, members of <c>datfiles.lmp</c> in Dawnstar's.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is hand-derived and what is a consistency value.</b> The walls are the real generator's, so a
///         monster's or a chest's cell, a monster's type, a chest's room and its lock tier are read back from the records
///         under test: consistency values, labeled so. Worked by hand from the specifications (TRAVELS-3D): the people's
///         names and cells (S4-town.md lines 95-99, Dawnstar rows 0 to 4; lines 299-304, Stormhold rows 0 to 5), the hub
///         at layout cells (8, 8) (its footprint, <c>TravelsWorldMapDocumentTests.Shapes_DrawTheFootprintsAndTheLinks</c>)
///         and map 2 at (0, -35); the marker rule (the middle of the cell: origin + x + 0.5); the identities (family 3,
///         map id, kind, index); map 2's level 1 and map 5's level 13 (S3-objects-dawnstar.md line 229, the same table
///         in S3-objects-stormhold.md 2.2), so map 2's types are 1, 2 or 3 (S3-objects-dawnstar.md line 161, row 0) and
///         its first chest holds item 2, 3, 4 or 5 (level 1 looks for value 1, line 153; the test items of type 11 and
///         value 1 are items 2 and 5, so the span is items 2 to 5); the serials 1 of map 2 (Stormhold's group 0 opens
///         with map 2, S3-objects-stormhold.md line 187; Dawnstar numbers from map 2); a test monster's table byte 100 +
///         its type (the test table); the counts 36 x (15 + 5) + 6 (Stormhold keeps every monster; five chests stand in
///         five rooms).
///     </para>
/// </remarks>
public sealed class TravelsWorldObjectMarkersTests
{
    private const string Layout = "travels/dungeons";
    private const string ObjectsLayer = "travels.objects";
    private const string GameMapLayer = "travels.game-map";
    private const string AtStart = "in play monsters move and chests can be emptied";
    private const string NewGame = "as a new game places them";

    private const string OnOpening =
        "as the game places them when it opens this dungeon (by the same rules; not compared with a running game)";

    private const string StormholdSerialTail = " (as a new game numbers them; not compared with a running game)";
    private const string OnPlaySerial = "depends on play: the game numbers it when it opens this dungeon";

    /// <summary>The end of the layout entry's detail when the three object tables read, as a literal.</summary>
    private const string ObjectsDetailTail =
        ", floor plans, monsters, chests and people generated from the game's rules";

    /// <summary>Arantamo's marker: family 3, map 1, kind 3 (a person), people-table row 0.</summary>
    private const ulong ArantamoElement = (3UL << 56) | (1UL << 16) | (3UL << 8);

    /// <summary>The legend ordinals of the three object categories, as literals.</summary>
    private const int MonsterCategory = 4;

    private const int ChestCategory = 5;
    private const int PersonCategory = 6;

    /// <summary>The eight layer identities in drawing order, as literals.</summary>
    private static readonly string[] LayerIds =
    [
        "travels.footprints", "travels.interior", "travels.game-map", "travels.unopened-links", "travels.passages",
        "travels.doorways", "travels.objects", "travels.maps"
    ];

    /// <summary>The seven legend categories in ordinal order, as literals.</summary>
    private static readonly string[] CategoryIds =
    [
        "travels.map", "travels.onward-doorway", "travels.return-doorway", "travels.hub-opening", "travels.monster",
        "travels.chest", "travels.person"
    ];

    /// <summary>The rows that follow a placed dungeon's "Interior grid" row, in order.</summary>
    private static readonly string[] PlacedDungeonRows = ["Objects", "Monsters", "Chests", "Record"];

    /// <summary>Map 2's monster types: row 0 of the type table (S3-objects-dawnstar.md line 161: 1, 2, 1, 3).</summary>
    private static readonly int[] MapTwoTypes = [1, 2, 3];

    /// <summary>The floor plan's person cell color (<c>TravelsWorldMapBuilder.InteriorPerson</c>), as a literal.</summary>
    private static readonly byte[] AmberPixel = [240, 176, 64, 255];

    /// <summary>
    ///     The in-game map's object color, a chest's or a person's (TRAVELS-3D javap/stormhold/e.txt 2764-2781,
    ///     javap/dawnstar/e.txt 3053), as a literal.
    /// </summary>
    private static readonly byte[] BluePixel = [0, 0, 255, 255];

    /// <summary>
    ///     The in-game map's color for a monster the game has seen (javap/stormhold/e.txt 2746-2763,
    ///     javap/dawnstar/e.txt 3039), as a literal.
    /// </summary>
    private static readonly byte[] RedPixel = [255, 0, 0, 255];

    /// <summary>Bytes no reader of the adapter parses.</summary>
    private static readonly byte[] Placeholder = [0x50, 0x48];

    /// <summary>Arantamo's cell (12, 3) in the hub at layout (8, 8): its middle.</summary>
    private static readonly MapPoint ArantamoPoint = new(20.5, 11.5);

    /// <summary>A style that draws nothing at scale 4 (thresholds are exclusive): the export test's control.</summary>
    private static readonly MapMarkerStyle NotAtScaleFour = new()
    {
        Diameter = 3,
        MinimumScale = 4
    };

    /// <summary>Stormhold's camp people, rows 0 to 5 (TRAVELS-3D S4-town.md lines 299-304).</summary>
    private static readonly (string Name, int X, int Y)[] StormholdPeople =
    [
        ("Arantamo", 12, 3), ("Celegil", 3, 7), ("Favela Dralor", 15, 7), ("Vander", 6, 13), ("Beneca", 7, 2),
        ("Helga", 12, 13)
    ];

    /// <summary>Dawnstar's town people, rows 0 to 4 (TRAVELS-3D S4-town.md lines 95-99).</summary>
    private static readonly (string Name, int X, int Y)[] DawnstarPeople =
    [
        ("Weapon Peddler", 12, 12), ("Heavy Armor Peddler", 6, 11), ("Light Armor Peddler", 7, 7), ("Jakar's", 12, 8),
        ("Eustacia", 12, 6)
    ];

    /// <summary>Dawnstar's champions: map, people-table row, name (TRAVELS-3D S4-town.md lines 100-103).</summary>
    private static readonly (int MapId, int Row, string Name)[] Champions =
    [
        (3, 5, "Alhavara"), (12, 6, "Beatrice"), (21, 7, "Chung"), (30, 8, "Delacroix")
    ];

    /// <summary>
    ///     The object layer stands between the doorways and the map names, with its label and style: dots of 3 DIPs
    ///     drawn at every scale (minimum scale 0, so the default export's 4 pixels a cell draws them), labeled above 16
    ///     DIPs a cell, hit before the doorways (priority 3), no footprints, materialized and in no group. Why there: the
    ///     PNG export puts its grid after the leading run of layers without markers, so any place after the passages
    ///     keeps the grid where it is, and after the doorways keeps the families in order. Control: a builder that puts
    ///     the object layer first (it always carries the hub's people) fails the pinned order (the export's private
    ///     grid position would move from after the passages to before every layer).
    /// </summary>
    [Fact]
    public async Task Layer_SitsAfterTheDoorwaysWithItsStyle()
    {
        using var install = StormholdWithTables();
        var document = (await LoadAsync(TravelsWorldGame.Stormhold, install)).Document;

        Assert.Equal(LayerIds, document.Layers.Select(static layer => layer.Id));
        var objects = Layer(document, ObjectsLayer);
        Assert.Equal("Monsters, chests and people (where the game puts them at the start)", objects.Label);
        Assert.True(objects.Visible);
        Assert.Null(objects.ExclusiveGroupId);
        Assert.Null(objects.MarkerSource);
        Assert.Empty(objects.Rasters);
        Assert.Empty(objects.Shapes);
        var style = objects.MarkerStyle;
        Assert.Equal(0d, style.MinimumScale);
        Assert.Equal(3d, style.Diameter);
        Assert.Equal(16d, style.LabelMinimumScale);
        Assert.Equal(3, style.HitPriority);
        Assert.True(double.IsPositiveInfinity(style.FootprintMinimumScale));
    }

    /// <summary>
    ///     The legend has seven categories, the three object categories after the four of the layout, each shown by
    ///     default with its label (the monster and chest labels carry the "at the start" sentence). Control: the same
    ///     document with the person category hidden by default draws no dot on Arantamo's cell in the PNG export, which
    ///     then shows the floor plan's amber (so the category's default is what the export obeys).
    /// </summary>
    [Fact]
    public async Task Legend_HasThreeObjectCategories_ShownByDefault()
    {
        using var install = StormholdWithTables();
        var document = (await LoadAsync(TravelsWorldGame.Stormhold, install)).Document;
        var categories = document.Legend.Categories;

        Assert.Equal(CategoryIds, categories.Select(static category => category.Id));
        Assert.Equal("Monsters (where the game puts them at the start; they move in play)",
            categories[MonsterCategory].Label);
        Assert.Equal("Chests (where the game puts them at the start; they can be emptied in play)",
            categories[ChestCategory].Label);
        Assert.Equal("People (the hub's people and Dawnstar's champions)", categories[PersonCategory].Label);
        Assert.All(categories, static category => Assert.True(category.VisibleByDefault));

        var hidden = new MapLegend(
        [
            .. categories.Select(static (category, ordinal) => ordinal == PersonCategory
                ? new MapCategory(category.Id, category.Label, category.Color, false)
                : category)
        ]);
        var control = new MapDocument(document.Domain, document.Coordinates, document.Bounds, document.Layers, hidden,
            document.Grid);
        Assert.Equal(AmberPixel, CenterPixel(control, ArantamoPoint));
    }

    /// <summary>
    ///     The hub's people stand on the middles of their cells, labeled with their names, in the person category, with
    ///     the identities (3 &lt;&lt; 56) | (1 &lt;&lt; 16) | (3 &lt;&lt; 8) | row: Stormhold's six, Arantamo at
    ///     (20.5, 11.5); Dawnstar's five; each Dawnstar champion on its map's special cell (that cell is the generator's:
    ///     a consistency value). Arantamo's inspection rows are pinned as literals, and a champion's Person and Placed
    ///     rows. Control: x and y swapped would put Arantamo at (11.5, 20.5); a hub person given the champion's sentence,
    ///     or a champion given the hub's, fails its Placed row.
    /// </summary>
    [Fact]
    public async Task HubPeople_StandOnTheirCells()
    {
        using var stormholdInstall = StormholdWithTables();
        var stormhold = await LoadAsync(TravelsWorldGame.Stormhold, stormholdInstall);
        AssertHubPeople(stormhold, StormholdPeople);
        var arantamo = Marker(stormhold.Document, ArantamoElement);
        Assert.Equal(ArantamoPoint, arantamo.Position);
        Assert.Equal("Arantamo", arantamo.Label);
        Assert.Equal(PersonCategory, arantamo.CategoryIndex);
        Assert.Equal(ArantamoElement, TravelsWorldLegend.ObjectElement(1, 3, 0));
        Assert.True(TravelsWorldLegend.TryDecodeObject(ArantamoElement, out var mapId, out var kind, out var row));
        Assert.Equal((1, 3, 0), (mapId, kind, row));
        Assert.True(TravelsWorldLegend.TryDecode(ArantamoElement, out var family, out _));
        Assert.Equal(3, family);
        var arantamoDetails = Describe(stormhold, ArantamoElement);
        Assert.Equal("Arantamo", arantamoDetails.DisplayName);
        Assert.Equal(
        [
            Property("Category", "People (the hub's people and Dawnstar's champions)"),
            Property("Map", "1 (Base Camp)"),
            Property("Cell", "(12, 3)"),
            Property("Person", "Arantamo (people table row 0)"),
            Property("Placed", NewGame),
            Property("Element ID", "0x0300000000010300")
        ], arantamoDetails.Properties);

        using var dawnstarInstall = DawnstarWithTables();
        var dawnstar = await LoadAsync(TravelsWorldGame.Dawnstar, dawnstarInstall);
        AssertHubPeople(dawnstar, DawnstarPeople);
        foreach (var (championMap, championRow, name) in Champions)
        {
            var placed = dawnstar.Layout.Map(championMap);
            Assert.NotNull(placed);
            var special = dawnstar.Interiors.Map(championMap).Special ?? new TravelsCell(1, 1);
            var marker = Marker(dawnstar.Document, Id(championMap, 3, championRow));
            Assert.Equal(new MapPoint(placed.OriginX + special.X + 0.5, placed.OriginY + special.Y + 0.5),
                marker.Position);
            Assert.Equal(name, marker.Label);
            Assert.Equal(PersonCategory, marker.CategoryIndex);
        }

        var alhavara = Describe(dawnstar, Id(3, 3, 5)).Properties;
        Assert.Contains(Property("Person", "Alhavara (people table row 5)"), alhavara);
        Assert.Contains(Property("Placed", dawnstar.Interiors.Map(3).Special is null
            ? "at (1, 1): the map has no special cell, and the game puts the champion there"
            : "on this map's special cell, where the walls put the champion"), alhavara);
    }

    /// <summary>
    ///     Every monster of map 2 stands on the middle of its record's cell (map 2 at layout (0, -35)), labeled with its
    ///     type's name, in the monster category, its identity decoding back to (2, 1, room); every chest likewise in the
    ///     chest category, labeled "chest". The layer holds 36 x (15 + 5) + 6 = 726 markers and the domain 74 + 37 + 726
    ///     = 837 targets. The cells are the records' (a consistency check); the frame rule, the identities and the
    ///     counts are hand-derived. Control: a marker on the cell's corner (no + 0.5) or on the map's own frame (no
    ///     origin) fails the positions.
    /// </summary>
    [Fact]
    public async Task Monsters_AreOnePerRoomPoint()
    {
        using var install = StormholdWithTables();
        var result = await LoadAsync(TravelsWorldGame.Stormhold, install);
        var layer = Layer(result.Document, ObjectsLayer);

        Assert.Equal(36 * 20 + 6, layer.Markers.Count);
        Assert.Equal(74 + 37 + 36 * 20 + 6, result.Document.Domain.TargetCount);
        var map2 = result.Objects.Map(2);
        Assert.Equal(Enumerable.Range(0, 15), map2.Monsters.Select(static monster => monster.Room));
        Assert.Equal(5, map2.Chests.Length);
        foreach (var monster in map2.Monsters)
        {
            var id = Id(2, 1, monster.Room);
            var marker = Marker(result.Document, id);
            Assert.Equal(new MapPoint(monster.X + 0.5, -35 + monster.Y + 0.5), marker.Position);
            Assert.Equal("M" + monster.Type.ToString(CultureInfo.InvariantCulture), marker.Label);
            Assert.Equal(MonsterCategory, marker.CategoryIndex);
            Assert.True(TravelsWorldLegend.TryDecodeObject(id, out var mapId, out var kind, out var room));
            Assert.Equal((2, 1, monster.Room), (mapId, kind, room));
        }

        foreach (var chest in map2.Chests)
        {
            var marker = Marker(result.Document, Id(2, 2, chest.Position));
            Assert.Equal(new MapPoint(chest.X + 0.5, -35 + chest.Y + 0.5), marker.Position);
            Assert.Equal("chest", marker.Label);
            Assert.Equal(ChestCategory, marker.CategoryIndex);
        }
    }

    /// <summary>
    ///     A CONSISTENCY CHECK of the inspection rows: map 2's monster 0 and chest 0 (Stormhold group 0, placed as a new
    ///     game places them), their values taken from the records under test, their row names, order and fixed texts
    ///     pinned; the hand-derived parts are map 2's level 1, its types 1 to 3, its first chest's item 2 to 5, the
    ///     serial 1 with Stormhold's caveat, a monster's table byte 100 + type, the record bytes assembled here, and the
    ///     identities. Map 2's own rows (Objects, Monsters, Chests) follow its "Interior grid" row; the hub lists its
    ///     people. Control: a group-1 map (map 5, level 13) gives the "depends on play" serial and record texts and the
    ///     opening label, not a number; Dawnstar's map 2 gives the serial with no caveat.
    /// </summary>
    [Fact]
    public async Task Inspection_DescribesAChestAndAMonster()
    {
        using var install = StormholdWithTables();
        var result = await LoadAsync(TravelsWorldGame.Stormhold, install);
        var map2 = result.Objects.Map(2);

        var monster = map2.Monsters[0];
        Assert.Contains(monster.Type, MapTwoTypes);
        var type = monster.Type.ToString(CultureInfo.InvariantCulture);
        var monsterDetails = Describe(result, Id(2, 1, 0));
        Assert.Equal("M" + type, monsterDetails.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Monsters (where the game puts them at the start; they move in play)"),
            Property("Map", "2 (Hall 2)"),
            Property("Cell", Cell(monster.X, monster.Y)),
            Property("Type", string.Create(CultureInfo.InvariantCulture,
                $"{monster.Type} (M{monster.Type}, monstersin.dat row {monster.Type - 1})")),
            Property("Room", "room 0 of 15 in the game's order; a monster stands on its room's point"),
            Property("Byte 3", string.Create(CultureInfo.InvariantCulture,
                $"{100 + monster.Type} (monstersin.dat byte 14 of that row)")),
            Property("Serial", "1" + StormholdSerialTail),
            Property("Placed", NewGame + "; " + AtStart),
            Property("Record", "28 bytes: " + Hex(
            [
                0, 1, (byte)monster.Type, (byte)(100 + monster.Type), (byte)monster.X, (byte)monster.Y, 0, 2,
                .. new byte[20]
            ])),
            Property("Element ID", "0x0300000000020100")
        ], monsterDetails.Properties);

        var chest = map2.Chests[0];
        Assert.InRange(chest.LockTier, 0, 2);
        Assert.InRange(chest.ContentsByte, (byte)2, (byte)5);
        var lockByte = (chest.LockTier << 6) | 1;
        var chestDetails = Describe(result, Id(2, 2, 0));
        Assert.Equal("chest", chestDetails.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Chests (where the game puts them at the start; they can be emptied in play)"),
            Property("Map", "2 (Hall 2)"),
            Property("Cell", Cell(chest.X, chest.Y)),
            Property("Room", string.Create(CultureInfo.InvariantCulture,
                $"room {chest.Room}; chest 1 of 5 in the game's order")),
            Property("Lock byte", string.Create(CultureInfo.InvariantCulture,
                $"0x{lockByte:x2}: tier {chest.LockTier}, level 1")),
            Property("Contents", string.Create(CultureInfo.InvariantCulture,
                $"item {chest.ContentsByte} (I{chest.ContentsByte})")),
            Property("Serial", "1" + StormholdSerialTail),
            Property("Placed", NewGame + "; " + AtStart),
            Property("Record", "8 bytes: " + Hex(
            [
                (byte)chest.X, (byte)chest.Y, 0, (byte)lockByte, chest.ContentsByte, 0, 1, 0
            ])),
            Property("Element ID", "0x0300000000020200")
        ], chestDetails.Properties);

        var mapDetails = DescribeMap(result, 2).Properties;
        var keys = mapDetails.Select(static property => property.Key).ToList();
        Assert.Equal(PlacedDungeonRows, keys.Skip(keys.IndexOf("Interior grid") + 1).Take(4));
        Assert.Contains(Property("Objects", "15 monsters and 5 chests, " + NewGame + "; " + AtStart), mapDetails);
        Assert.Contains(Property("Monsters", string.Join("; ", map2.Monsters.Select(static candidate =>
            string.Create(CultureInfo.InvariantCulture,
                $"type {candidate.Type} M{candidate.Type} at ({candidate.X}, {candidate.Y})")))), mapDetails);
        Assert.Contains(Property("Chests", string.Join("; ", map2.Chests.Select(static candidate =>
            string.Create(CultureInfo.InvariantCulture,
                $"({candidate.X}, {candidate.Y}) item {candidate.ContentsByte} {candidate.ContentsName}")))),
            mapDetails);

        // Chests 1 to 4 draw loot rows 0 to 9 at level 1, where the test table's only cells are row 8's 77 and 33:
        // no contents byte is an item id 1 to 6.
        Assert.All(map2.Chests.Skip(1), static candidate => Assert.Equal("no item", candidate.ContentsName));
        var hub = DescribeMap(result, 1).Properties;
        Assert.Contains(Property("People",
            "Arantamo at (12, 3); Celegil at (3, 7); Favela Dralor at (15, 7); Vander at (6, 13); Beneca at (7, 2); " +
            "Helga at (12, 13)"), hub);
        Assert.DoesNotContain(hub, static property => property.Key == "Objects");

        var later = result.Objects.Map(5).Chests[0];
        var laterLock = (later.LockTier << 6) | 13;
        var laterChest = Describe(result, Id(5, 2, 0)).Properties;
        Assert.Contains(Property("Serial", OnPlaySerial), laterChest);
        Assert.Contains(Property("Record", "8 bytes; bytes 5 and 6 (the serial) depend on play"), laterChest);
        Assert.Contains(Property("Placed", OnOpening + "; " + AtStart), laterChest);
        Assert.Contains(Property("Lock byte", string.Create(CultureInfo.InvariantCulture,
            $"0x{laterLock:x2}: tier {later.LockTier}, level 13")), laterChest);
        var laterMonster = Describe(result, Id(5, 1, 0)).Properties;
        Assert.Contains(Property("Serial", OnPlaySerial), laterMonster);
        Assert.Contains(Property("Record", "28 bytes; bytes 0 and 1 (the serial) depend on play"), laterMonster);

        using var dawnstarInstall = DawnstarWithTables();
        var dawnstar = await LoadAsync(TravelsWorldGame.Dawnstar, dawnstarInstall);
        Assert.Contains(Property("Serial", "1"), Describe(dawnstar, Id(2, 1, 0)).Properties);
    }

    /// <summary>
    ///     The PNG export (<c>classic map export</c>'s renderer) draws the object markers at its default 4 pixels a
    ///     cell: the pixel at Arantamo's marker center is NOT the floor plan's amber (240, 176, 64), which the cell
    ///     shows without the marker. The dot's color is the category's at 200/255 opacity over the floor plan with a
    ///     white outline (the export's marker painter), so its exact value is not pinned. Control: the same layer with a
    ///     minimum scale of 4 (thresholds are exclusive) draws nothing there, and the pixel is amber.
    /// </summary>
    [Fact]
    public async Task Export_DrawsTheObjectMarkers()
    {
        using var install = StormholdWithTables();
        var document = (await LoadAsync(TravelsWorldGame.Stormhold, install)).Document;

        Assert.NotEqual(AmberPixel, CenterPixel(document, ArantamoPoint));

        var layers = document.Layers.Select(static layer => layer.Id == ObjectsLayer
            ? new MapLayer(layer.Id, layer.Label, layer.Rasters, layer.Shapes)
            {
                Markers = layer.Markers,
                MarkerStyle = NotAtScaleFour
            }
            : layer).ToList();
        var control = new MapDocument(document.Domain, document.Coordinates, document.Bounds, layers,
            document.Legend, document.Grid);
        Assert.Equal(AmberPixel, CenterPixel(control, ArantamoPoint));
    }

    /// <summary>
    ///     The in-game map (<c>travels.game-map</c>) colors every chest record's cell of every map blue,
    ///     (0, 0, 255, 255), in both games, and no pixel of any map red: the objects are a new game's (and Stormhold's
    ///     groups 1 to 8 as the game places them when they open), which no view pass of the game has seen, so no
    ///     monster record's cell is red either. Every dungeon places five chests, 36 x 5 in all (the counts of
    ///     <see cref="Monsters_AreOnePerRoomPoint" />; Dawnstar's, TravelsWorldObjectsTests'). A consistency check plus
    ///     D20: the colors' independent pins are <c>TravelsGameMapTests</c>'. Controls, per arm: the Dawnstar arm fails a
    ///     builder that hands the value rule the walls' grid instead of the object grid (Dawnstar reads a chest from grid
    ///     bit 16, never from a record, so its chests turn white); the Stormhold arm fails a rule that ignores the chest
    ///     records (Stormhold drops grid bit 16 and colors a chest from its record, so its chests stay blue even over the
    ///     walls' grid, and turn white without the records).
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GameMap_ColorsEveryChestAndNoMonster(bool dawnstar)
    {
        using var install = dawnstar ? DawnstarWithTables() : StormholdWithTables();
        var result = await LoadAsync(dawnstar ? TravelsWorldGame.Dawnstar : TravelsWorldGame.Stormhold, install);
        var rasters = Layer(result.Document, GameMapLayer).Rasters;

        Assert.Equal(37, rasters.Count);
        var chests = 0;
        foreach (var placed in result.Layout.Maps)
        {
            var footprint = TravelsWorldFrame.Footprint(placed);
            var raster = Assert.Single(rasters, candidate => candidate.Bounds == footprint);
            var objects = result.Objects.Map(placed.Id);
            foreach (var chest in objects.Chests)
            {
                Assert.Equal(BluePixel, CellPixel(raster, chest.X, chest.Y));
                chests++;
            }

            foreach (var monster in objects.Monsters)
            {
                Assert.NotEqual(RedPixel, CellPixel(raster, monster.X, monster.Y));
            }

            var pixels = raster.Image.Pixels.ToArray();
            for (var at = 0; at < pixels.Length; at += 4)
            {
                Assert.False(pixels[at] == 255 && pixels[at + 1] == 0 && pixels[at + 2] == 0,
                    string.Create(CultureInfo.InvariantCulture, $"map {placed.Id} pixel {at / 4} is red"));
            }
        }

        Assert.Equal(36 * 5, chests);
    }

    /// <summary>A Stormhold install with the three object tables loose beside the map tables, as a JAR.</summary>
    private static TravelsWorldTestData.Install StormholdWithTables()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        files[TravelsObjectTestData.ItemFile] = TravelsObjectTestData.Items();
        files[TravelsObjectTestData.DropFile] = TravelsObjectTestData.Drops();
        files[TravelsObjectTestData.MonsterFile] =
            TravelsObjectTestData.Monsters(TravelsObjectTestData.WorldMonsterTypes);
        return TravelsWorldTestData.WriteJar(files);
    }

    /// <summary>A Dawnstar install with the three object tables as members of <c>datfiles.lmp</c>, as a JAR.</summary>
    private static TravelsWorldTestData.Install DawnstarWithTables()
    {
        var geomin = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows());
        var files = TravelsWorldTestData.DawnstarFiles(geomin);
        files["datfiles.lmp"] = TravelsWorldTestData.Lump(
        [
            ("charin.dat", Placeholder),
            ("geomin.dat", geomin),
            (TravelsObjectTestData.ItemFile, TravelsObjectTestData.Items()),
            (TravelsObjectTestData.DropFile, TravelsObjectTestData.Drops()),
            (TravelsObjectTestData.MonsterFile, TravelsObjectTestData.Monsters(TravelsObjectTestData.WorldMonsterTypes))
        ]);
        return TravelsWorldTestData.WriteJar(files);
    }

    /// <summary>Loads the layout map of an install through the world source, with what it was built from.</summary>
    private static async Task<TravelsWorldMapResult> LoadAsync(TravelsWorldGame game,
        TravelsWorldTestData.Install install)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = TravelsWorldSource.Open(game, install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(Layout, out var layout));

        // The three tables read, so the layout's detail names the objects (the default suite's only pin of it).
        Assert.EndsWith(ObjectsDetailTail, layout.Detail, StringComparison.Ordinal);
        var map = await source.LoadMapAsync(layout, token);
        Assert.NotNull(map);
        return map;
    }

    /// <summary>A hub's people markers, in people-table order, on the hub at layout (8, 8).</summary>
    private static void AssertHubPeople(TravelsWorldMapResult result, (string Name, int X, int Y)[] people)
    {
        for (var row = 0; row < people.Length; row++)
        {
            var marker = Marker(result.Document, Id(1, 3, row));
            Assert.Equal(new MapPoint(8 + people[row].X + 0.5, 8 + people[row].Y + 0.5), marker.Position);
            Assert.Equal(people[row].Name, marker.Label);
            Assert.Equal(PersonCategory, marker.CategoryIndex);
        }
    }

    /// <summary>The RGBA of the middle pixel (32, 32) of a 64 x 64 export at 4 pixels a cell centered on a point.</summary>
    private static byte[] CenterPixel(MapDocument document, MapPoint center)
    {
        var image = MobileMapPngExport.Render(document, new MapViewportState(center, 4, 64, 64), null,
            TestContext.Current.CancellationToken);
        return image.Pixels.Slice((32 * image.Width + 32) * 4, 4).ToArray();
    }

    /// <summary>The RGBA of a map picture's pixel for cell (x, y): byte <c>(y * width + x) * 4</c>.</summary>
    private static byte[] CellPixel(MapRaster raster, int x, int y)
    {
        return raster.Image.Pixels.Slice((y * raster.Image.Width + x) * 4, 4).ToArray();
    }

    /// <summary>An object's identity, written here: family 3, map id, kind, index.</summary>
    private static ulong Id(int mapId, int kind, int index)
    {
        return (3UL << 56) | ((ulong)(uint)mapId << 16) | ((ulong)(uint)kind << 8) | (ulong)(uint)index;
    }

    /// <summary>An object marker by identity.</summary>
    private static MapMarker Marker(MapDocument document, ulong id)
    {
        return Layer(document, ObjectsLayer).Markers.Single(candidate => candidate.Id == id);
    }

    /// <summary>An object marker's inspection.</summary>
    private static MapInspectionDetails Describe(TravelsWorldMapResult result, ulong id)
    {
        return TravelsWorldInspection.DescribeMarker(result, Marker(result.Document, id));
    }

    /// <summary>A map marker's inspection.</summary>
    private static MapInspectionDetails DescribeMap(TravelsWorldMapResult result, int id)
    {
        var element = (1UL << 56) | (ulong)(uint)id;
        var marker = Layer(result.Document, "travels.maps").Markers.Single(candidate => candidate.Id == element);
        return TravelsWorldInspection.DescribeMarker(result, marker);
    }

    /// <summary>Bytes as lower-case hex pairs separated by spaces.</summary>
    private static string Hex(byte[] bytes)
    {
        return string.Join(" ", bytes.Select(static value => value.ToString("x2", CultureInfo.InvariantCulture)));
    }

    /// <summary>A cell as the inspection writes it.</summary>
    private static string Cell(int x, int y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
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

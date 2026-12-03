using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The words DF-PLACE-TYPE-WORDS gives Daggerfall's records (DaggerfallRecordWords, DaggerfallRecordViews): a
///     location type as its FALL.EXE travel map group in the singular and its own word, "Town (City)", as the reader of
///     December 2 asked ("Town City" read as two words); building type 23 as FALL.EXE's own "City Wall"; a book's
///     header word +0xE4 as its minimum random-book tier; and a quest place's word at +8 as the quest marker it
///     selects, in the listing (DaggerfallQbnDumpWriter). The groups are FALL.EXE 1.07's filter table at 0x188782
///     (DaggerfallTravelMapColors: 3, 3, 3, 1, 0, 2, 3, 0, 1, 2, 0, 1, 0, 0; 0 dungeons, 1 homes, 2 temples, 3 towns;
///     type 14 is past it); every expected text below is written out by hand from that table and the labels
///     Foundation-aux read (Multitool.Shared/TestOutput/foundation-aux/record-labels/classic/DAGGERFALL.md), never
///     taken from the code under test.
/// </summary>
public sealed class DaggerfallPlaceTypeWordsTests
{
    // Types 4, 7, 10, 12 and 13 (dungeons), 3, 8 and 11 (homes), 5 and 9 (temples), 0, 1, 2 and 6 (towns), then 14.
    private static readonly string[] GroupOrder =
    [
        "Dungeon (Labyrinth)", "Dungeon (Keep)", "Dungeon (Ruin)", "Dungeon (Graveyard)", "Dungeon (Coven)",
        "Home (Farm)", "Home (Wealthy)", "Home (Poor)", "Temple", "Temple (Cult)", "Town (City)", "Town (Hamlet)",
        "Town (Village)", "Town (Tavern)", "Your ship"
    ];

    // Types 0 to 14 in type order.
    private static readonly string[] TypeOrder =
    [
        "Town (City)", "Town (Hamlet)", "Town (Village)", "Home (Farm)", "Dungeon (Labyrinth)", "Temple",
        "Town (Tavern)", "Dungeon (Keep)", "Home (Wealthy)", "Temple (Cult)", "Dungeon (Ruin)", "Home (Poor)",
        "Dungeon (Graveyard)", "Dungeon (Coven)", "Your ship"
    ];

    private static readonly string[] OneEach = [.. Enumerable.Repeat("1", 15)];

    // Tavern=2 first (the counts in the stored order), then the three of count 1 by their shown words: City Wall,
    // Ship, Town 4 (the source stores them by name: Ship, Town23, Town4).
    private static readonly string[] LocationBuildings = ["Tavern", "City Wall", "Ship", "Town 4"];

    private static readonly string[] LocationBuildingCounts = ["2", "1", "1", "1"];

    private static readonly string[] BlockBuildings = ["City Wall", "Tavern"];

    // MarkerQuest's places in the listing, L0 to L3: their words at +8 are 0, 1, -1 and 7.
    private static readonly string[] ListedPlaces =
    [
        "local building, type random, marker selector 0 (Quest marker), ",
        "remote dungeon, type 3, marker selector 1 (Quest item marker), ",
        "local dungeon, type random, marker selector -1 (Any quest marker), ",
        "remote building, type 2, marker selector 7 (not -1, 0 or 1), "
    ];

    /// <summary>
    ///     A location's Type row, from the raw type number in the MAPS.BSA table entry (bits 25 to 29) through the
    ///     source: its travel map group in the singular, then its own word; the word alone where it is its group's own
    ///     (5, "Temple") or where FALL.EXE's 14-entry tables give the type no group (14, the player's ships); "Type"
    ///     and the number for a value the enum does not name. Near misses: the old spaced names ("Town City", "Home
    ///     Farms", "Home Your Ships"); a group taken from the enum's name ("Home (Your ship)", "Religion (Temple)");
    ///     "Temple (Temple)"; "Home (Wealthy home)".
    /// </summary>
    /// <param name="stored">The table entry's type number.</param>
    /// <param name="shown">The Type row's value.</param>
    [Theory]
    [InlineData(0, "Town (City)")]
    [InlineData(1, "Town (Hamlet)")]
    [InlineData(2, "Town (Village)")]
    [InlineData(3, "Home (Farm)")]
    [InlineData(4, "Dungeon (Labyrinth)")]
    [InlineData(5, "Temple")]
    [InlineData(6, "Town (Tavern)")]
    [InlineData(7, "Dungeon (Keep)")]
    [InlineData(8, "Home (Wealthy)")]
    [InlineData(9, "Temple (Cult)")]
    [InlineData(10, "Dungeon (Ruin)")]
    [InlineData(11, "Home (Poor)")]
    [InlineData(12, "Dungeon (Graveyard)")]
    [InlineData(13, "Dungeon (Coven)")]
    [InlineData(14, "Your ship")]
    [InlineData(20, "Type 20")]
    public void Location_ShowsItsTypeAsItsTravelMapGroupThenItsOwnWord(int stored, string shown)
    {
        var region = Region(17, DaggerfallMapsFixture.Make("Somewhere", 26504, 36664, stored));
        var location = DaggerfallRecordSource.BuildLocationRecord(region, region.Locations[0]);

        var rows = Rows(location, Collection(location));

        Assert.Equal(shown, Named(rows, "Type").Value);
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
    }

    /// <summary>
    ///     A region of one location of each type 0 to 14 lists its types by group in the order of FALL.EXE's filter
    ///     buttons (dungeons, homes, temples, towns), each group's types in type order, the ships last; its locations
    ///     stay in table order, each with its type's words. This pins every type's group: a type in the wrong group
    ///     moves in the first list. Near miss: the type order (0, 1, 2, ...) of the old list.
    /// </summary>
    [Fact]
    public void Region_ListsItsTypesByGroup_AndItsLocationsInTableOrder()
    {
        var locations = Enumerable.Range(0, 15)
            .Select(type => DaggerfallMapsFixture.Make("Place " + type.ToString(CultureInfo.InvariantCulture),
                1280 + 128 * type, 1280, type, (ushort)(100 + type)))
            .ToArray();
        var region = Region(17, locations);
        var records = Collection([
            DaggerfallRecordSource.BuildRegionRecord(region),
            .. region.Locations.Select(location => DaggerfallRecordSource.BuildLocationRecord(region, location))
        ]);

        var rows = Rows(records.GenericRecords[0], records);

        var byType = Named(rows, "By type");
        Assert.Equal(GroupOrder, byType.SubItems!.Select(item => item.Name));
        Assert.Equal(OneEach, byType.SubItems!.Select(item => item.Value));
        var listed = Named(rows, "Locations");
        Assert.Equal(TypeOrder, listed.SubItems!.Select(item => item.Value));
    }

    /// <summary>
    ///     A location's buildings by type, from MAPS.BSA building records whose byte +0x18 is the type: 23 (0x17) is
    ///     FALL.EXE's own "City Wall"; 24 (0x18, Ship) and 4 (Town4) keep their stored names in words. The counts keep
    ///     their stored order (Tavern's 2 first) and equal counts read in the order of their shown words. Near misses:
    ///     "Town 23"; "City Wall" for 0x18, the next value; "Ship", "City Wall" (the stored-name order of the 1s, where
    ///     "Town23" sorts).
    /// </summary>
    [Fact]
    public void Location_NamesBuildingType23CityWall_InTheOrderOfTheShownWords()
    {
        var region = Region(17, DaggerfallMapsFixture.Make("Westwall", 26504, 36664, 0, locationId: 50026,
            buildings:
            [
                new DaggerfallMapsFixture.Building(0x0F, 9, 1), new DaggerfallMapsFixture.Building(0x17, 1, 0),
                new DaggerfallMapsFixture.Building(0x0F, 9, 1), new DaggerfallMapsFixture.Building(0x04, 3, 0),
                new DaggerfallMapsFixture.Building(0x18, 1, 0)
            ]));
        var location = DaggerfallRecordSource.BuildLocationRecord(region, region.Locations[0]);

        var rows = Rows(location, Collection(location));

        var buildings = Named(rows, "Buildings");
        Assert.Equal(LocationBuildings, buildings.SubItems!.Select(item => item.Name));
        Assert.Equal(LocationBuildingCounts, buildings.SubItems!.Select(item => item.Value));
    }

    /// <summary>
    ///     An RMB block's buildings by type (its own 26-byte building records, the type at +0x18 as in MAPS.BSA) read
    ///     "City Wall" for type 23. Near miss: "Town 23". The header name is a control only: it is the RMB block's own
    ///     name (WALLAA00, or none), never a building's instance name, which no view shows; the type word leaves the
    ///     record's name as stored.
    /// </summary>
    /// <param name="headerName">The block's own name in its header, empty for none.</param>
    [Theory]
    [InlineData("WALLAA00")]
    [InlineData("")]
    public void Block_NamesBuildingType23CityWall_AndKeepsTheBlocksOwnName(string headerName)
    {
        ArgumentNullException.ThrowIfNull(headerName);
        var empty = new DaggerfallBlockFixture.BlockData([], []);
        var rmb = DaggerfallBlockFixture.Rmb(headerName,
        [
            new DaggerfallBlockFixture.SubRecord(0, 0, 0, 0x17, 1, empty, empty),
            new DaggerfallBlockFixture.SubRecord(0, 0, 0, 0x17, 1, empty, empty),
            new DaggerfallBlockFixture.SubRecord(0, 0, 0, 0x0F, 5, empty, empty)
        ]);
        var block = DaggerfallRecordSource.BuildLooseBlockRecord(0, "WALLAA00.RMB", rmb);

        var rows = Rows(block, Collection(block));

        var buildings = Named(rows, "Buildings");
        Assert.Equal(BlockBuildings, buildings.SubItems!.Select(item => item.Name));
        Assert.Equal("2", buildings.SubItems![0].Value);
        Assert.Equal(headerName.Length == 0 ? null : headerName, block.FullName);
    }

    /// <summary>
    ///     A book's header word +0xE4 is its minimum random-book tier, one-based as stored (FALL.EXE subtracts one when
    ///     it indexes the titles), in Advanced; the two words after it (+0xE6 and +0xE8, 1234 and 2345 in this fixture
    ///     as in 90 of the 91 retail books) stay unknown and are not shown. Near misses: "Unknown header word"; "3"
    ///     (the tier less one).
    /// </summary>
    [Fact]
    public void Book_ShowsItsMinimumRandomBookTier()
    {
        var book = DaggerfallBookFile.Parse(
            DaggerfallTextFixture.Book("The Real Barenziah", "Anonymous", string.Empty, 250, 4,
                DaggerfallTextFixture.Page("Part one")),
            "BOK00011.TXT");
        var record = DaggerfallRecordSource.BuildBookRecord(book);

        var rows = Rows(record, Collection(record));

        var tier = Named(rows, "Minimum random-book tier");
        Assert.Equal("4", tier.Value);
        Assert.True(tier.IsAdvanced);
        Assert.DoesNotContain(rows, row => row.Name == "Unknown header word");
        Assert.DoesNotContain(rows, row => row.Value is "1234" or "2345");
    }

    /// <summary>
    ///     A place's word at +8 in the stored bytes and what it selects: 0 a quest marker, 1 a quest item marker, -1
    ///     any quest marker, any other value none of them.
    /// </summary>
    /// <param name="word">The word at +8.</param>
    /// <param name="marker">What it selects, by name.</param>
    [Theory]
    [InlineData(0, "Quest")]
    [InlineData(1, "QuestItem")]
    [InlineData(-1, "Any")]
    [InlineData(7, "Unknown")]
    [InlineData(-2, "Unknown")]
    public void Place_ReadsItsMarkerSelector(int word, string marker)
    {
        var stored = (short)word;
        var place = new DaggerfallQbnPlace(0, DaggerfallQbnFixture.Place(0, 1, 0, -1, stored, 0));

        Assert.Equal(stored, place.Word8);
        Assert.Equal(marker, place.Marker.ToString());
    }

    /// <summary>
    ///     The quest listing (the DQST record's Listing, the quest page's text and <c>classic text</c>) writes each
    ///     local or remote place's selector with what it selects. Near misses: the old ", filter 0"; "(Quest marker)"
    ///     on the place whose word is 1.
    /// </summary>
    [Fact]
    public void Listing_NamesEachPlacesMarkerSelector()
    {
        var lines = DaggerfallQbnDumpWriter.Write(DaggerfallQuestDocumentTests.MarkerQuest()).Split('\n');

        for (var place = 0; place < ListedPlaces.Length; place++)
        {
            var label = "  L" + place.ToString(CultureInfo.InvariantCulture) + " ";
            var expected = ListedPlaces[place];
            Assert.Contains(lines, line => line.StartsWith(label, StringComparison.Ordinal) &&
                                           line.Contains(expected, StringComparison.Ordinal));
        }

        Assert.DoesNotContain(lines, line => line.Contains(", filter ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The new words as the English resources write them, each format with its arguments. Near misses: "Town City"
    ///     for the type format; "Unknown header word".
    /// </summary>
    [Fact]
    public void Words_AreTheAuthoredEnglish()
    {
        Assert.Equal("Town (City)",
            ClassicRecordWords.Format(DaggerfallRecordWords.LocationTypeValue, "Town", "City"));
        Assert.Equal("City Wall", ClassicRecordWords.Get(DaggerfallRecordWords.CityWall));
        Assert.Equal("Minimum random-book tier", ClassicRecordWords.Get(DaggerfallRecordWords.BookTier));
        Assert.Equal("Dungeon", ClassicRecordWords.Get(DaggerfallRecordWords.LocationGroupDungeon));
        Assert.Equal("Home", ClassicRecordWords.Get(DaggerfallRecordWords.LocationGroupHome));
        Assert.Equal("Temple", ClassicRecordWords.Get(DaggerfallRecordWords.LocationGroupTemple));
        Assert.Equal("Town", ClassicRecordWords.Get(DaggerfallRecordWords.LocationGroupTown));
        Assert.Equal("Your ship", ClassicRecordWords.Get(DaggerfallRecordWords.LocationTypeYourShip));
    }

    private static DaggerfallRegion Region(int index, params DaggerfallMapsFixture.Location[] locations)
    {
        return DaggerfallMapsFile.ParseRegion(
            index,
            DaggerfallMapsFixture.Names(locations),
            DaggerfallMapsFixture.Table(locations),
            DaggerfallMapsFixture.Exteriors(locations),
            DaggerfallMapsFixture.Dungeons(locations));
    }

    private static RecordCollection Collection(params GenericEsmRecord[] records)
    {
        var collection = new RecordCollection { Game = BethesdaGame.Daggerfall };
        collection.GenericRecords.AddRange(records);
        return collection;
    }

    private static List<EsmPropertyEntry> Rows(GenericEsmRecord record, RecordCollection records)
    {
        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static EsmPropertyEntry Named(IEnumerable<EsmPropertyEntry> rows, string name)
    {
        return Assert.Single(rows, row => row.Name == name);
    }
}

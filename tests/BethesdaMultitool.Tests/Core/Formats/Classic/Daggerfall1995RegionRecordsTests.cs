using System.Globalization;
using System.Reflection;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The 1995 demos' region and location records and their views (DF95-REGION-TABLES) through
///     <see cref="DaggerfallRecordSource.Populate" /> over a 1995-shaped data directory: the standard tables of
///     <see cref="Daggerfall1995TableBytes" /> (region 7, startMap 5), Z.CFG beside the directory, no MAPS.BSA and two
///     loose RDB files, B0000000.RDB and N0000005.RDB (DBLK 0x15000000 and 0x15000001 in name order). One DREG and
///     three DLOC result, each holding the tables' own fields, and the record panel shows them through the panel's own
///     adapter and rules (RecordDetailPropertyAdapter.Convert); the dungeon's blocks link to the DBLK records the
///     install holds.
/// </summary>
public sealed class Daggerfall1995RegionRecordsTests : IDisposable
{
    private const string KeyPrefix = "DaggerfallRecord_";

    private static readonly string[] RegionRows =
        ["Index", "Name", "Region tables", "Z.CFG", "Map mode", "Authored world", "Dungeons", "By type", "Locations"];

    private static readonly string[] LocationRows =
    [
        "Region", "Type", "Location ID", "Region tables", "Position (X, Z)", "Authored map pixel", "Map index key",
        "Size in blocks", "Entered within", "Doors", "Buildings", "By type", "RMB blocks", "Name", "Location ID",
        "Position (X, Z)", "Doors", "Blocks"
    ];

    private static readonly string[] LocationAdvanced =
        ["Form ID", "Editor ID", "Record Type", "Table index", "Serial", "MAPTABLE bit 25", "Name letter"];

    private static readonly string[] DungeonBlockLabels = ["0, 0", "1, 0", "1, 2", "-1, 0", "0, -1", "2, 0"];

    private static readonly string[] DungeonBlockValues =
    [
        "N0000005.RDB, start block", "N0000006.RDB", "N0000007.RDB", "B0000000.RDB", "W0000000.RDB", "L0000000.RDB"
    ];

    private static readonly uint?[] DungeonBlockLinks = [0x15000001u, null, null, 0x15000000u, null, null];

    private static readonly string[] TownRmbLabels = ["0, 0", "1, 0", "0, 1", "1, 1", "0, 2", "1, 2"];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-df95-records-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     One DREG (FormID 0x10000008, the region + 1; EditorId REGION007; no name) and three DLOC (0x11070000 to
    ///     0x11070002, the region in the high byte and the table index below) with the fields the tables hold:
    ///     Testtown's table fields, header position, footprint (X 65,536 to 81,920, Z 102,400 to 122,880, exclusive),
    ///     authored pixel (2, 1) of the 7 x 5 world, key 9, buildings by raw type, and its six RMB slots (four names,
    ///     two reasons, none shipped); exterior 1 carries the dungeon, its six blocks named from startMap 5, their
    ///     stored cells, the start flag on slot 0, and DBLK links for the two blocks the install holds. Near misses: a
    ///     region index without the + 1 (0x10000007); the retail namer's B0000003.RDB for slot 3; a counter from 0
    ///     (N0000000.RDB).
    /// </summary>
    [Fact]
    public void Populate_AddsTheRegionAndItsLocations()
    {
        var records = Load();

        var region = Assert.Single(records.GenericRecords,
            static record => record.RecordType == DaggerfallRecordSource.RegionRecordType);
        Assert.Equal(0x10000008u, region.FormId);
        Assert.Equal("REGION007", region.EditorId);
        Assert.Null(region.FullName);
        Assert.Equal("MAPTABLE.007, MAPINDEX.007, MAPPITEM.007, MAPDITEM.007", region.Fields["RegionTables"]);
        Assert.Equal((7, 7, 5, "d"), (region.Fields["RegionIndex"], region.Fields["ConfigRegion"],
            region.Fields["ConfigStartMap"], region.Fields["ConfigMapFile"]));
        Assert.Equal((3, 1, "2=1, 6=1, 10=1"), (region.Fields["Locations"], region.Fields["Dungeons"],
            region.Fields["Types"]));
        Assert.Equal((7, 5), (region.Fields["AuthoredWidth"], region.Fields["AuthoredHeight"]));
        Assert.False(region.Fields.ContainsKey("OrphanDungeons"));

        var locations = records.GenericRecords
            .Where(static record => record.RecordType == DaggerfallRecordSource.LocationRecordType)
            .ToList();
        Assert.Equal([0x11070000u, 0x11070001u, 0x11070002u], locations.Select(static record => record.FormId));
        Assert.Equal(["007_Testtown", "007_LOCATION2002", "007_LOCATION2003"],
            locations.Select(static record => record.EditorId));
        Assert.Equal(["Testtown", null, null], locations.Select(static record => record.FullName));

        var town = locations[0].Fields;
        Assert.Equal("MAPTABLE.007 entry 0, MAPPITEM.007 record 0 at byte 12 (stored offset 0)", town["RegionTables"]);
        Assert.Equal((7, 0, 2001, 1, 2, 0, "B"), (town["Region"], town["TableIndex"], town["LocationId"],
            town["Serial"], town["TypeNumber"], town["TableBit25"], town["NameLetter"]));
        Assert.Equal((0x11000, 0x1A000), (town["X"], town["Z"]));
        Assert.False(town.ContainsKey("MapTableX"));
        Assert.Equal((65536, 81920, 102400, 122880), (town["FootprintX0"], town["FootprintX1"], town["FootprintZ0"],
            town["FootprintZ1"]));
        Assert.Equal((2, 1, 7, 5, 9), (town["PixelColumn"], town["PixelRow"], town["AuthoredWidth"],
            town["AuthoredHeight"], town["MapIndexKey"]));
        Assert.Equal((2, 3, 0, 2, "0=1, 6=1"), (town["BlocksWide"], town["BlocksHigh"], town["Doors"],
            town["Buildings"], town["BuildingTypes"]));
        Assert.Equal(("THEFAA00.RMB", "TEMPAA00.RMB", "TVRNBA07.RMB", "WEAPAM42.RMB"),
            (town["RmbBlock00"], town["RmbBlock01"], town["RmbBlock02"], town["RmbBlock03"]));
        Assert.Equal("template 40 is past FALL.EXE 1995's 40-row table", town["RmbBlockReason04"]);
        Assert.False(town.ContainsKey("RmbBlock04"));
        Assert.Equal(0, town["RmbBlocksShipped"]);
        Assert.False(town.ContainsKey("DungeonName"));

        var shrine = locations[1].Fields;
        Assert.Equal((1, "d", 1, "17=1"), (shrine["TableBit25"], shrine["NameLetter"], shrine["Doors"],
            shrine["BuildingTypes"]));
        Assert.Equal(("Jagadha", "", 2009, 0x2B800, 0xD800, 6, 0), (shrine["DungeonName"], shrine["DungeonNameStored"],
            shrine["DungeonLocationId"], shrine["DungeonX"], shrine["DungeonZ"], shrine["DungeonBlocks"],
            shrine["DungeonDoors"]));
        Assert.Equal(DungeonBlockValues.Select(static value => value.Replace(", start block", string.Empty,
                StringComparison.Ordinal)),
            Enumerable.Range(0, 6).Select(k => (string)shrine[Numbered("DungeonBlock", k)]!));
        Assert.Equal(DungeonBlockLabels,
            Enumerable.Range(0, 6).Select(k => (string)shrine[Numbered("DungeonBlockCell", k)]!));
        Assert.True(shrine["DungeonBlockStart00"] is true);
        Assert.False(shrine.ContainsKey("DungeonBlockStart01"));
        Assert.Equal((0x15000001u, 0x15000000u), (shrine["DungeonBlockRecord00"], shrine["DungeonBlockRecord03"]));
        Assert.False(shrine.ContainsKey("DungeonBlockRecord01"));
        Assert.False(locations[2].Fields.ContainsKey("DungeonName"));
    }

    /// <summary>
    ///     The region's view: its index, a name row saying the tables hold none, the four tables, Z.CFG's keys, dungeon
    ///     mode from mapfile d, the 7 x 5 authored world, one dungeon, its locations by raw type, and its three
    ///     locations linked to their DLOC records, the nameless ones as "Location" and their id. Near misses: the
    ///     retail view's "Town (City)" type words; a link to a location of another region.
    /// </summary>
    [Fact]
    public void RegionView_ShowsTheTablesInTheirOwnTerms()
    {
        var records = Load();
        var region = Assert.Single(records.GenericRecords,
            static record => record.RecordType == DaggerfallRecordSource.RegionRecordType);

        var rows = Rows(region, records);

        Assert.Equal(RegionRows, rows.Where(static row => !row.IsAdvanced).Select(static row => row.Name));
        Assert.Equal("7", Row(rows, "Region", "Index").Value);
        Assert.Equal("Not in the region tables", Row(rows, "Region", "Name").Value);
        Assert.Equal("region 7, startMap 5, mapfile d", Row(rows, "Region", "Z.CFG").Value);
        Assert.Equal("Dungeon mode: FALL.EXE reads MAPDITEM only", Row(rows, "Region", "Map mode").Value);
        Assert.Equal("7 x 5 map pixels, the size the MAPINDEX keys solve to",
            Row(rows, "Region", "Authored world").Value);
        var types = Row(rows, "Region", "By type");
        Assert.Equal(["Type 2", "Type 6", "Type 10"], types.SubItems!.Select(static item => item.Name));
        var locations = Row(rows, "Locations", "Locations");
        Assert.Equal(3, locations.TotalCount);
        Assert.Equal(["Testtown", "Location 2002", "Location 2003"],
            locations.SubItems!.Select(static item => item.Name));
        Assert.Equal(["Type 2", "Type 10", "Type 6"], locations.SubItems!.Select(static item => item.Value));
        Assert.Equal([0x11070000u, 0x11070001u, 0x11070002u],
            locations.SubItems!.Select(static item => item.LinkedFormId!.Value));
        Assert.DoesNotContain(rows, static row => row.Category == "Fields");
    }

    /// <summary>
    ///     A location's view: its region linked to the DREG, its type number, location id and tables, its table index,
    ///     serial, bit 25 and name letter in Advanced; its position, authored pixel ("5, 3 of a 7 x 5 world") and key;
    ///     its exterior's size, footprint, doors, buildings and RMB slots labeled "column, row" and valued with their
    ///     names "not in this install" or the reason; and the dungeon: FALL.EXE's name, location id, position, doors
    ///     and its six blocks labeled by their STORED cells, slot 0 the start block, the two the install holds linked
    ///     to their DBLK records.
    /// </summary>
    [Fact]
    public void LocationView_ShowsItsExteriorAndItsDungeon()
    {
        var records = Load();
        var locations = records.GenericRecords
            .Where(static record => record.RecordType == DaggerfallRecordSource.LocationRecordType)
            .ToList();

        var rows = Rows(locations[1], records);

        Assert.Equal(LocationRows, rows.Where(static row => !row.IsAdvanced).Select(static row => row.Name));
        Assert.Equal(LocationAdvanced, rows.Where(static row => row.IsAdvanced).Select(static row => row.Name));
        var link = Row(rows, "Location", "Region");
        Assert.Equal("7", link.Value);
        Assert.Equal(0x10000008u, link.LinkedFormId);
        Assert.Equal("Type 10", Row(rows, "Location", "Type").Value);
        Assert.Equal("2002", Row(rows, "Location", "Location ID").Value);
        Assert.Equal("1", Row(rows, "Location", "MAPTABLE bit 25").Value);
        Assert.Equal("d", Row(rows, "Location", "Name letter").Value);
        Assert.Equal("178176, 55296", Row(rows, "Map", "Position (X, Z)").Value);
        Assert.Equal("5, 3 of a 7 x 5 world", Row(rows, "Map", "Authored map pixel").Value);
        Assert.Equal("26", Row(rows, "Map", "Map index key").Value);
        Assert.Equal("1 x 1", Row(rows, "Exterior", "Size in blocks").Value);
        Assert.Equal("X 174080 to 186368, Z 51200 to 63488", Row(rows, "Exterior", "Entered within").Value);
        Assert.Equal("1", Row(rows, "Exterior", "Doors").Value);
        Assert.Equal(["Type 17"], Row(rows, "Exterior", "By type").SubItems!.Select(static item => item.Name));
        var rmb = Assert.Single(Row(rows, "Exterior", "RMB blocks").SubItems!);
        Assert.Equal(("0, 0", "SHRIAA00.RMB, not in this install"), (rmb.Name, rmb.Value));
        Assert.Equal("Jagadha (FALL.EXE's own name; the table stores none)", Row(rows, "Dungeon", "Name").Value);
        Assert.Equal("2009", Row(rows, "Dungeon", "Location ID").Value);
        Assert.Equal("0", Row(rows, "Dungeon", "Doors").Value);
        var blocks = Row(rows, "Dungeon", "Blocks");
        Assert.Equal(6, blocks.TotalCount);
        Assert.Equal(DungeonBlockLabels, blocks.SubItems!.Select(static item => item.Name));
        Assert.Equal(DungeonBlockValues, blocks.SubItems!.Select(static item => item.Value));
        Assert.Equal(DungeonBlockLinks, blocks.SubItems!.Select(static item => item.LinkedFormId));
        Assert.DoesNotContain(rows, static row => row.Category == "Fields");

        var townRmb = Row(Rows(locations[0], records), "Exterior", "RMB blocks").SubItems!;
        Assert.Equal(TownRmbLabels, townRmb.Select(static item => item.Name));
        Assert.Equal("THEFAA00.RMB, not in this install", townRmb[0].Value);
        Assert.Equal("block number 100 has more than the two digits the name holds (unread)", townRmb[5].Value);
    }

    /// <summary>
    ///     A location whose MAPPITEM header X (0x12000) is not its MAPTABLE X (0x11000) keeps both: the header's as
    ///     its position and MAPTABLE's X and Z as a "MAPTABLE position (X, Z)" row in the Map section, never under
    ///     Fields; the footprint FALL.EXE enters it within follows MAPTABLE's, as before. Control: the standard
    ///     Testtown, whose two agree, stores no MapTableX (<see cref="Populate_AddsTheRegionAndItsLocations" />).
    /// </summary>
    [Fact]
    public void ALocationWhoseHeaderMovesIt_ShowsTheMapTablePosition()
    {
        var exteriors = Daggerfall1995TableBytes.StandardExteriors();
        exteriors[0] = exteriors[0] with { HeaderX = 0x12000 };
        var records = Load(exteriors);
        var town = Assert.Single(records.GenericRecords, static record => record.FormId == 0x11070000u);

        var rows = Rows(town, records);

        Assert.Equal((0x12000, 0x11000, 0x1A000), (town.Fields["X"], town.Fields["MapTableX"],
            town.Fields["MapTableZ"]));
        Assert.Equal("73728, 106496", Row(rows, "Map", "Position (X, Z)").Value);
        Assert.Equal("69632, 106496", Row(rows, "Map", "MAPTABLE position (X, Z)").Value);
        Assert.Equal("X 65536 to 81920, Z 102400 to 122880", Row(rows, "Exterior", "Entered within").Value);
        Assert.DoesNotContain(rows, static row => row.Category == "Fields");
    }

    /// <summary>
    ///     Control: a DLOC without the tables' mark (a retail-shaped record, no <c>RegionTables</c>) still takes the
    ///     retail view, its map pixel row and type in words; near miss: the same install without Z.CFG adds no DREG and
    ///     no DLOC (the tables do not read, and the load goes on).
    /// </summary>
    [Fact]
    public void RetailShapedRecords_AndAnInstallWithoutZcfg_AreUnchanged()
    {
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        var retail = new GenericEsmRecord
        {
            FormId = 0x11110000,
            RecordType = DaggerfallRecordSource.LocationRecordType,
            EditorId = "Daggerfall_Test",
            FullName = "Test",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Type"] = "TownCity",
                ["MapX"] = 3,
                ["MapY"] = 4
            }
        };
        records.GenericRecords.Add(retail);

        var rows = Rows(retail, records);

        Assert.Equal("Town (City)", Row(rows, "Location", "Type").Value);
        Assert.Equal("3, 4", Row(rows, "Map", "Map pixel").Value);
        Assert.DoesNotContain(rows, static row => row.Name == "Region tables");

        var arena2 = Path.Combine(_root, "ARENA2");
        Daggerfall1995TableBytes.Write(arena2, null);
        var bare = new RecordCollection { Game = BethesdaGame.Daggerfall };
        DaggerfallRecordSource.Populate(arena2, bare, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(bare.GenericRecords, static record =>
            record.RecordType is DaggerfallRecordSource.RegionRecordType or DaggerfallRecordSource.LocationRecordType);
    }

    /// <summary>
    ///     Every word of <see cref="DaggerfallRecordWords" /> is an authored "DaggerfallRecord_" resource without an em
    ///     or en dash, and the catalog holds no other key of that prefix; the value formats read as the views use them.
    /// </summary>
    [Fact]
    public void EveryWord_IsAnAuthoredResource()
    {
        var keys = typeof(DaggerfallRecordWords)
            .GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(static field => field is { IsLiteral: true, FieldType.Name: nameof(String) })
            .Select(static field => (string)field.GetRawConstantValue()!)
            .ToList();

        // DF95-REGION-TABLES' 27 and DF-PLACE-TYPE-WORDS' 22 (DaggerfallPlaceTypeWordsTests pins their words).
        Assert.Equal(49, keys.Count);
        Assert.All(keys, static key => Assert.StartsWith(KeyPrefix, key, StringComparison.Ordinal));
        Assert.Equal(keys.Order(StringComparer.Ordinal),
            EnglishResources.All.Keys.Where(static key => key.StartsWith(KeyPrefix, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
        foreach (var key in keys)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        }

        Assert.Equal("5, 3 of a 7 x 5 world",
            ClassicRecordWords.Format(DaggerfallRecordWords.AuthoredPixelValue, "5", "3", "7", "5"));
        Assert.Equal("X 1 to 2, Z 3 to 4",
            ClassicRecordWords.Format(DaggerfallRecordWords.FootprintValue, "1", "2", "3", "4"));
        Assert.Equal("Location 1005", ClassicRecordWords.Format(DaggerfallRecordWords.UnnamedValue, "1005"));
        Assert.Equal("mapfile x: its mode was not read",
            ClassicRecordWords.Format(DaggerfallRecordWords.UnknownModeValue, "x"));
    }

    private RecordCollection Load(IReadOnlyList<Daggerfall1995TableBytes.Exterior>? exteriors = null)
    {
        var arena2 = Path.Combine(_root, "ARENA2");
        Daggerfall1995TableBytes.Write(arena2, Daggerfall1995TableBytes.StandardConfig(), exteriors);
        File.WriteAllBytes(Path.Combine(arena2, "B0000000.RDB"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(arena2, "N0000005.RDB"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_root, "FALL.EXE"), "MZ"u8.ToArray());
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        DaggerfallRecordSource.Populate(arena2, records, TestContext.Current.CancellationToken);
        return records;
    }

    private static string Numbered(string prefix, int k)
    {
        return prefix + k.ToString("D2", CultureInfo.InvariantCulture);
    }

    private static List<EsmPropertyEntry> Rows(GenericEsmRecord record, RecordCollection records)
    {
        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static EsmPropertyEntry Row(IEnumerable<EsmPropertyEntry> rows, string category, string name)
    {
        return Assert.Single(rows, row => row.Category == category && row.Name == name);
    }
}

using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Mesh;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Daggerfall's records (DaggerfallRecordViews, CLASSIC-RECORD-VIEWS), through the
///     panel's own adapter and rules (RecordDetailPropertyAdapter.Convert, PanelRowRules): labeled, formatted rows; a
///     region's locations and a location's region as links to the records the analysis built; raw ids for the Advanced
///     area only, and no file offset or byte order. Records come from DaggerfallRecordSource itself (its builders, or
///     Populate over synthetic files), so a field the source renames shows here as a row under "Fields"; only the
///     movie record (no VID fixture exists) and a quest's references (an install's reference index is not built
///     here) are written by hand, with the source's field names.
/// </summary>
public sealed class DaggerfallRecordViewsTests
{
    private static readonly string[] RegionRows = ["Dungeons", "By type", "Locations"];

    private static readonly string[] RegionLocations = ["Daggerfall", "Betony Farm"];

    // A region lists its types in the travel map's group order (homes before towns); its locations in table order.
    private static readonly string[] RegionTypeList = ["Home (Farm)", "Town (City)"];

    private static readonly string[] RegionLocationTypes = ["Town (City)", "Home (Farm)"];

    private static readonly string[] LocationAdvanced =
        ["Form ID", "Editor ID", "Record Type", "Location ID", "World pixel ID", "Map table key"];

    private static readonly string[] LocationRows =
    [
        "Region", "Type", "Known at the start", "Map pixel", "Longitude", "Latitude", "Size in blocks", "Doors",
        "Buildings"
    ];

    private static readonly string[] BuildingTypes = ["Tavern", "Palace", "Temple"];

    /// <summary>
    ///     A region lists its locations as links to their DLOC records in table order, each with its type as its travel
    ///     map group and its own word, under one heading whose total is the stored count, and its locations by type in
    ///     the travel map's group order; a location links its region's record (the DREG whose id is the region index +
    ///     1), and keeps its location id, world pixel id and map table key for Advanced. Near misses: a location of
    ///     another region in the list (Alpha, region 0); the link to the region index without the + 1 (0x10000011); the
    ///     stored "TownCity" and its spaced "Town City"; separators in an id ("50,026") or a coordinate ("26,504").
    /// </summary>
    [Fact]
    public void Region_AndLocation_LinkEachOther()
    {
        var root = TempDirectory();
        try
        {
            var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>
            {
                [0] = [DaggerfallMapsFixture.Make("Alpha", 1280, 1280, locationId: 1)],
                [17] =
                [
                    DaggerfallMapsFixture.Make("Daggerfall", 26504, 36664, locationId: 50026),
                    DaggerfallMapsFixture.Make("Betony Farm", 26600, 36000, 3, 7)
                ]
            };
            File.WriteAllBytes(Path.Combine(root, "MAPS.BSA"), DaggerfallMapsFixture.Archive(regions));
            var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
            DaggerfallRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
            var region = Assert.Single(records.GenericRecords, record =>
                record.RecordType == DaggerfallRecordSource.RegionRecordType && record.FullName == "Daggerfall");
            var city = Assert.Single(records.GenericRecords, record =>
                record.RecordType == DaggerfallRecordSource.LocationRecordType && record.FullName == "Daggerfall");

            var regionRows = Rows(region, records);

            Assert.Equal(0x10000012u, region.FormId);
            Assert.Equal(RegionRows, regionRows.Where(row => !row.IsAdvanced).Select(row => row.Name));
            Assert.Equal("17", Named(regionRows, "Index").Value);
            Assert.True(Named(regionRows, "Index").IsAdvanced);
            Assert.Equal("0", Named(regionRows, "Dungeons").Value);
            var byType = Named(regionRows, "By type");
            Assert.Equal(RegionTypeList, byType.SubItems!.Select(item => item.Name));
            var locations = Named(regionRows, "Locations");
            Assert.Equal(2, locations.TotalCount);
            Assert.Equal(RegionLocations, locations.SubItems!.Select(item => item.Name));
            Assert.Equal(RegionLocationTypes, locations.SubItems!.Select(item => item.Value));
            Assert.Equal(city.FormId, locations.SubItems![0].LinkedFormId);
            Assert.Equal(0x11110001u, locations.SubItems![1].LinkedFormId);
            AssertNoRawRows(regionRows);

            var cityRows = Rows(city, records);

            Assert.Equal(LocationAdvanced, cityRows.Where(row => row.IsAdvanced).Select(row => row.Name));
            Assert.Equal(LocationRows, cityRows.Where(row => !row.IsAdvanced).Select(row => row.Name));
            var link = Named(cityRows, "Region");
            Assert.Equal("Daggerfall", link.Value);
            Assert.Equal(region.FormId, link.LinkedFormId);
            Assert.Equal("Town (City)", Named(cityRows, "Type").Value);
            Assert.Equal("Yes", Named(cityRows, "Known at the start").Value);
            Assert.Equal("50026", Named(cityRows, "Location ID").Value);
            Assert.Equal("213207", Named(cityRows, "World pixel ID").Value);
            Assert.Equal("0x00000007", Named(cityRows, "Map table key").Value);
            Assert.Equal("207, 213", Named(cityRows, "Map pixel").Value);
            Assert.Equal("26504", Named(cityRows, "Longitude").Value);
            Assert.Equal("36664", Named(cityRows, "Latitude").Value);
            Assert.Equal("1 x 1", Named(cityRows, "Size in blocks").Value);
            Assert.Equal("Map", Named(cityRows, "Map pixel").Category);
            AssertNoRawRows(cityRows);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    ///     A location with an exterior and a dungeon: its buildings by type under one heading whose total is the stored
    ///     count (4, not the 3 types), its dungeon's type in words, blocks and doors in their own section, its exterior
    ///     flags byte only in Advanced; its region named but not linked when the load holds no region record. Near
    ///     misses: a link to a record that is not there; the exterior's 424 doors in the dungeon section.
    /// </summary>
    [Fact]
    public void Location_ShowsItsExteriorAndDungeon_AndNamesAnAbsentRegionWithoutALink()
    {
        var region = Region(17,
            DaggerfallMapsFixture.Make("Daggerfall", 26504, 36664, locationId: 50026, width: 8, height: 8,
                portByte: 0x10, doors: 424,
                dungeonType: 2, key: 31981328,
                buildings:
                [
                    new DaggerfallMapsFixture.Building(0x0F, 9, 1),
                    new DaggerfallMapsFixture.Building(0x0F, 9, 1),
                    new DaggerfallMapsFixture.Building(0x0E, 9, 1),
                    new DaggerfallMapsFixture.Building(0x10, 9, 1)
                ],
                dungeon:
                [
                    new DaggerfallMapsFixture.DungeonBlock(0, 0, 1, 0, true),
                    new DaggerfallMapsFixture.DungeonBlock(1, 0, 2, 0, false)
                ],
                dungeonDoors: 6));
        var location = DaggerfallRecordSource.BuildLocationRecord(region, region.Locations[0]);

        var rows = Rows(location, Collection(location));

        var link = Named(rows, "Region");
        Assert.Equal("Daggerfall", link.Value);
        Assert.Null(link.LinkedFormId);
        Assert.Equal("8 x 8", Named(rows, "Size in blocks").Value);
        var buildings = Named(rows, "Buildings");
        Assert.Equal(4, buildings.TotalCount);
        Assert.Equal(BuildingTypes, buildings.SubItems!.Select(item => item.Name));
        Assert.Equal("Human Stronghold", Named(rows, "Dungeon type").Value);
        Assert.Equal("2", Named(rows, "Blocks").Value);
        Assert.Equal("424", Assert.Single(rows, row => row.Name == "Doors" && row.Category == "Exterior").Value);
        Assert.Equal("6", Assert.Single(rows, row => row.Name == "Doors" && row.Category == "Dungeon").Value);
        var flags = Named(rows, "Exterior flags");
        Assert.True(flags.IsAdvanced);
        Assert.Equal("0x10", flags.Value);
        Assert.Equal("0x01E7FF10", Named(rows, "Map table key").Value);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     A 1996 demo location: its map pixel in its own 28 x 25 world, and that world's size as the source states it.
    ///     Near miss: no world size row (a retail location has none).
    /// </summary>
    [Fact]
    public void DemoLocation_StatesItsWorldsSize()
    {
        var locations = new[] { DaggerfallMapsFixture.Make("Betony", 1280, 1280) };
        var region = DaggerfallMapsFile.ParseRegion(17, DaggerfallMapsFixture.Names(locations),
            DaggerfallMapsFixture.Table(locations), DaggerfallMapsFixture.Exteriors(locations),
            DaggerfallMapsFixture.Dungeons(locations), new DaggerfallWorldDimensions(28, 25));
        var location = DaggerfallRecordSource.BuildLocationRecord(region, region.Locations[0]);

        var rows = Rows(location, Collection(location));

        Assert.Equal("10, 14", Named(rows, "Map pixel").Value);
        Assert.Equal("28 x 25, WOODS.WLD's declared size", Named(rows, "World size").Value);
    }

    /// <summary>
    ///     A TEXT.RSC record: its id, size and input-cursor flag, and its variants numbered from 1 under one heading
    ///     whose total is the stored count. Near miss: variants numbered from 0.
    /// </summary>
    [Fact]
    public void Text_ListsItsVariantsFromOne()
    {
        var text = DaggerfallTextFile.Parse(DaggerfallTextFixture.TextRsc(
            (5, [.. "PERSONALITY"u8, 0xFD, .. " Personality governs"u8, 0xFC, 0xFF, .. "Alt"u8, 0xF8])));
        var record = DaggerfallRecordSource.BuildTextRecord(text.Records[0]);

        var rows = Rows(record, Collection(record));

        Assert.Equal("5", Named(rows, "ID").Value);
        Assert.EndsWith(" bytes", Named(rows, "Size").Value, StringComparison.Ordinal);
        Assert.Equal("Yes", Named(rows, "Input cursor").Value);
        var variants = Named(rows, "Variants");
        Assert.Equal(2, variants.TotalCount);
        Assert.Equal<string>(["1", "2"], variants.SubItems!.Select(item => item.Name));
        Assert.Equal("Alt", variants.SubItems![1].Value);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     A book: its author, its stored price as a number (the source stores a uint, which the fields list wrote as a
    ///     form ID, "0x00000190"), its naughty flag, its pages from 1; its minimum random-book tier (header word +0xE4,
    ///     here 2) only in Advanced.
    /// </summary>
    [Fact]
    public void Book_ShowsItsPriceAsANumber_AndItsPages()
    {
        var book = DaggerfallBookFile.Parse(
            DaggerfallTextFixture.Book("A Tale of Kieran", "Vegepythicus, editor", "naughty", 400, 2,
                DaggerfallTextFixture.Page("Once upon"), [0x00, .. "a time."u8, 0x00, 0xF6]),
            "BOK00001.TXT");
        var record = DaggerfallRecordSource.BuildBookRecord(book);

        var rows = Rows(record, Collection(record));

        Assert.Equal("Vegepythicus, editor", Named(rows, "Author").Value);
        Assert.Equal("400", Named(rows, "Stored price").Value);
        Assert.Equal("Yes", Named(rows, "Marked naughty").Value);
        var tier = Named(rows, "Minimum random-book tier");
        Assert.True(tier.IsAdvanced);
        Assert.Equal("2", tier.Value);
        Assert.DoesNotContain(rows, row => row.Name == "Unknown header word");
        var pages = Named(rows, "Pages");
        Assert.Equal(2, pages.TotalCount);
        Assert.Equal("Once upon", pages.SubItems![0].Value);
        Assert.Equal("1", pages.SubItems![0].Name);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     A mesh: its object id as stored (no separator), version, geometry counts, size, and textures as TEXTURE file
    ///     and record. Near misses: "44,005"; the stored "024:3".
    /// </summary>
    [Fact]
    public void Mesh_NamesItsTexturesByFileAndRecord()
    {
        var record = DaggerfallRecordSource.BuildMeshRecord(17, XnGineMesh.Parse(XnGineMeshFixture.Quad(), 44005));

        var rows = Rows(record, Collection(record));

        Assert.Equal("44005", Named(rows, "Object ID").Value);
        Assert.Equal("v2.7", Named(rows, "Version").Value);
        Assert.Equal("4", Named(rows, "Points").Value);
        Assert.Equal("2", Named(rows, "Triangles").Value);
        Assert.StartsWith("1 x 0 x ", Named(rows, "Size").Value, StringComparison.Ordinal);
        var texture = Assert.Single(Named(rows, "Textures").SubItems!);
        Assert.Equal("TEXTURE.024", texture.Name);
        Assert.Equal("record 3", texture.Value);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     Loose blocks (the 1995 demos'): a decoded RDB's dungeon type, object lists, objects, models, lights and
    ///     actions, its source a loose file; one too short to decode its size and the reason. Near miss: the stored
    ///     "loose".
    /// </summary>
    [Fact]
    public void LooseBlocks_ShowTheirContents_OrWhyTheyDoNotDecode()
    {
        var rdb = DaggerfallBlockFixture.Rdb(1, 1, [("72100", "DOR")],
            new Dictionary<int, IReadOnlyList<DaggerfallBlockFixture.RdbObject>>
            {
                [0] =
                [
                    new DaggerfallBlockFixture.RdbObject(1, 0, 0, 0, ActionNextObject: 1),
                    new DaggerfallBlockFixture.RdbObject(2, 0, 0, 0)
                ]
            });
        var decoded = DaggerfallRecordSource.BuildLooseBlockRecord(0, "B0000000.RDB", rdb);
        var broken = DaggerfallRecordSource.BuildLooseBlockRecord(1, "N0000002.RDB", [1, 2, 3]);
        var records = Collection(decoded, broken);

        var rows = Rows(decoded, records);

        Assert.Equal("RDB", Named(rows, "Kind").Value);
        Assert.Equal("Loose file", Named(rows, "Source").Value);
        Assert.Equal("Border", Named(rows, "Dungeon type").Value);
        Assert.Equal("1 x 1", Named(rows, "Object lists").Value);
        Assert.Equal("2", Named(rows, "Objects").Value);
        Assert.Equal("1", Named(rows, "Models").Value);
        Assert.Equal("1", Named(rows, "Lights").Value);
        Assert.Equal("1", Named(rows, "Actions").Value);
        Assert.DoesNotContain(rows, row => row.Name == "Not decoded");
        AssertNoRawRows(rows);

        var brokenRows = Rows(broken, records);
        Assert.Equal("3 bytes", Named(brokenRows, "Size").Value);
        Assert.Contains("shorter than", Named(brokenRows, "Not decoded").Value, StringComparison.Ordinal);
        AssertNoRawRows(brokenRows);
    }

    /// <summary>
    ///     A sound and two songs read by Populate and the builder: the sound's id, length in seconds and samples; a
    ///     song's length, tracks, largest track in bytes, note-ons, tempo, names, and its loop only when it has one
    ///     ("0 s to 6 s"). Near misses: a loop row for a song with none (its stored nulls); "6.5" with no unit.
    /// </summary>
    [Fact]
    public void SoundAndSongs_ShowTheirLengthsInSeconds()
    {
        var root = TempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(root, "DAGGER.SND"),
                DaggerfallSoundFileTests.Archive((3, new byte[11025]), (220, [128, 128])));
            File.WriteAllBytes(Path.Combine(root, "MIDI.BSA"),
                DaggerfallBlockFixture.Archive(("D1.HMI", HmiFileTests.Song("HMI-MIDISONG061595", 64, 16))));
            var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
            DaggerfallRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
            var vector = DaggerfallRecordSource.BuildMusicRecord(1, "VECTOR.HMI", HmiMidiConverterTests.Vector());
            records.GenericRecords.Add(vector);

            var sound = Rows(records.GenericRecords[0], records);
            Assert.Equal("3", Named(sound, "Sound ID").Value);
            Assert.Equal("1 s", Named(sound, "Length").Value);
            Assert.Equal("11,025", Named(sound, "Samples").Value);
            Assert.Equal("11025 Hz, 8-bit unsigned, mono", Named(sound, "Format").Value);
            AssertNoRawRows(sound);

            var song = Rows(records.GenericRecords[2], records);
            Assert.Equal("6.5 s", Named(song, "Length").Value);
            Assert.DoesNotContain(song, row => row.Name == "Loop");
            Assert.Equal("2", Named(song, "Tracks").Value);
            Assert.Equal("508 bytes", Named(song, "Largest track").Value);
            Assert.Equal("80", Named(song, "Note-ons").Value);
            Assert.Equal("780", Named(song, "End tick").Value);
            Assert.Equal("120 BPM", Named(song, "Tempo").Value);
            Assert.Equal("test.mid", Named(song, "Source name").Value);
            Assert.Equal("HMI-MIDISONG061595", Named(song, "Tag").Value);
            AssertNoRawRows(song);

            var looped = Rows(vector, records);
            Assert.Equal("0 s to 6 s", Named(looped, "Loop").Value);
            Assert.Equal("6.05 s", Named(looped, "Length").Value);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    ///     A movie, its fields written by hand under the source's names (BuildVideoRecord): its frame size, frames,
    ///     audio length and its header delay in the 185-sample units the player waits in (media-video.md), never
    ///     milliseconds. Near miss: "3" with no unit.
    /// </summary>
    [Fact]
    public void Movie_StatesItsHeaderDelayIn185SampleUnits()
    {
        var record = new GenericEsmRecord
        {
            FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.VideoDomain, 0),
            RecordType = DaggerfallRecordSource.VideoRecordType,
            EditorId = "ANIM0001",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Width"] = 320,
                ["Height"] = 200,
                ["Frames"] = 4,
                ["DeclaredFrames"] = 4,
                ["AudioSamples"] = 22050,
                ["AudioSeconds"] = 2.0,
                ["HeaderDelay"] = 3,
                ["EndsCleanly"] = true
            }
        };

        var rows = Rows(record, Collection(record));

        Assert.Equal("320 x 200", Named(rows, "Frame size").Value);
        Assert.Equal("2 s", Named(rows, "Audio length").Value);
        Assert.Equal("22,050", Named(rows, "Samples").Value);
        Assert.Equal("3 x 185 samples", Named(rows, "Header delay").Value);
        Assert.Equal("Yes", Named(rows, "Ends on its end block").Value);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     A quest's Fields view: the decoded program's counts, its opcodes by number and name with their counts, its
    ///     messages by id under a total of what is listed, the text file's own record count beside them when it
    ///     differs (here a second, empty message, which the source does not keep), its listing as code; an undecoded
    ///     one its program size and header words (Advanced). Near misses: the stored "51 say=2, 6 end quest=1" as one
    ///     line; the listing as a plain value; a Messages total of 2 over one listed message (the stored count folded
    ///     in); a "Message records" row when the counts agree.
    /// </summary>
    [Fact]
    public void Quest_ListsItsOpcodesAndMessages_AndShowsItsListingAsCode()
    {
        var qbn = DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] =
                [DaggerfallQbnFixture.Item(0, 0, 9, 5, DaggerfallQbnFixture.Hash("letter"), 0, 1000)],
            [DaggerfallQbnSection.State] =
            [
                DaggerfallQbnFixture.State(0, false, 0, DaggerfallQbnFixture.Hash("s0")),
                DaggerfallQbnFixture.State(1, false, 0, DaggerfallQbnFixture.Hash("s1"))
            ],
            [DaggerfallQbnSection.Action] =
            [
                DaggerfallQbnFixture.ActionRecord(51, 1, 1000, DaggerfallQbnFixture.Reference(9, 0)),
                DaggerfallQbnFixture.ActionRecord(51, 1, -1, DaggerfallQbnFixture.Reference(9, 1)),
                DaggerfallQbnFixture.ActionRecord(6, 1, -1, DaggerfallQbnFixture.Reference(9, 1))
            ]
        });
        var quest = DaggerfallRecordSource.BuildQuestRecord(DaggerfallQuestFile.Create("S0000002",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Read the _letter_.")), (1001, [])),
            qbn));

        var rows = Rows(quest, Collection(quest));

        Assert.Equal(2, Assert.IsType<int>(quest.Fields["Messages"]));
        Assert.Equal("1", Named(rows, "Items").Value);
        Assert.Equal("2", Named(rows, "States").Value);
        Assert.Equal("3", Named(rows, "Actions").Value);
        var opcodes = Named(rows, "Opcodes");
        Assert.Equal<string>(["51 say", "6 end quest"], opcodes.SubItems!.Select(item => item.Name));
        Assert.Equal<string>(["2", "1"], opcodes.SubItems!.Select(item => item.Value));
        var messages = Named(rows, "Messages");
        Assert.Equal(1, messages.TotalCount);
        var message = Assert.Single(messages.SubItems!);
        Assert.Equal("1000", message.Name);
        Assert.Equal("Read the _letter_.", message.Value);
        Assert.Equal("2", Named(rows, "Message records").Value);
        var listing = Named(rows, "Listing");
        Assert.True(listing.IsCode);
        Assert.StartsWith("QBN S0000002: ", listing.Value, StringComparison.Ordinal);
        AssertNoRawRows(rows);

        var undecoded = DaggerfallRecordSource.BuildQuestRecord(DaggerfallQuestFile.Create("S0000003",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("You must find the vampire."))),
            [0, 0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 0x3C, 0x00, .. new byte[100]]));
        var undecodedRows = Rows(undecoded, Collection(undecoded));
        Assert.Equal("114 bytes", Named(undecodedRows, "Program size").Value);
        var header = Named(undecodedRows, "Header words");
        Assert.True(header.IsAdvanced);
        Assert.StartsWith("0000 0000 0000 0000 0002", header.Value, StringComparison.Ordinal);
        Assert.Equal(1, Named(undecodedRows, "Messages").TotalCount);
        Assert.DoesNotContain(undecodedRows, row => row.Name == "Message records");
        AssertNoRawRows(undecodedRows);
    }

    /// <summary>
    ///     A quest's references, stored as the source joins them ("; " between summaries), one item per summary even
    ///     when a summary's own text holds "; ": a repeated sound id's other entry (retail repeats id 220), an
    ///     ambiguous place's candidates, a missing sound's reason (DaggerfallQuestReferenceIndex's texts). The record
    ///     is written by hand under the source's field names. Near misses: a split at every "; " (eight items, the
    ///     second "the id is also entry 18, ..." without its lead); a summary led by "U10" or "#7" not split off.
    /// </summary>
    [Fact]
    public void Quest_ListsEachReferenceOnce_ThoughItsTextHoldsSemicolons()
    {
        string[] summaries =
        [
            "#61 sound 220 = DAGGER.SND entry 17, 6.89 s; the id is also entry 18, and the engine plays the first",
            "L0 place 7 (2 MAPS.BSA locations carry the id: Alpha (exterior, Daggerfall region); "
            + "Beta (dungeon, Wayrest region))",
            "U10 quest 3 = S0000003",
            "#7 sound 9 (not in DAGGER.SND; the engine stops with an internal error when sound is on)",
            "P2 faction 40 = The Mages Guild"
        ];
        var record = new GenericEsmRecord
        {
            FormId = DaggerfallRecordSource.QuestFormId("B0B71Y03"),
            RecordType = DaggerfallRecordSource.QuestRecordType,
            EditorId = "B0B71Y03",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Messages"] = 0,
                ["CompiledBytes"] = 0,
                ["References"] = string.Join("; ", summaries)
            }
        };

        var rows = Rows(record, Collection(record));

        var references = Named(rows, "References");
        Assert.Equal(summaries, references.SubItems!.Select(item => item.Value));
        Assert.All(references.SubItems!, item => Assert.Equal(string.Empty, item.Name));
        Assert.DoesNotContain(rows, row => row.Name is "Messages" or "Message records");
        AssertNoRawRows(rows);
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

    private static string TempDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-df-views-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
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

    /// <summary>
    ///     What the reflection route showed and the view never does: a second record type row, the offset and byte
    ///     order rows, the "Subrecords" list, and a stored field no row read (the "Fields" section).
    /// </summary>
    private static void AssertNoRawRows(List<EsmPropertyEntry> rows)
    {
        Assert.Single(rows, row => row.Name == "Record Type");
        Assert.DoesNotContain(rows, row => row.Name is "Offset" or "Is Big Endian" ||
                                           row.Name.StartsWith("Subrecords", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
    }
}

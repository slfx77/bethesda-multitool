using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Arena's records (ArenaRecordViews, CLASSIC-RECORD-VIEWS), through the panel's own
///     adapter and rules (RecordDetailPropertyAdapter.Convert, PanelRowRules): labeled, formatted rows; a location's
///     province and a province's locations as links to the records the analysis built; the form ID, editor ID and
///     signature once each for the Advanced area, and no file offset or byte order. Every record is built by
///     ArenaRecordSource itself, so a field the source renames shows here as a row under "Fields".
/// </summary>
public sealed class ArenaRecordViewsTests
{
    private static readonly string[] IdentityNames = ["Form ID", "Editor ID", "Record Type"];

    private static readonly string[] ProvinceAdvanced = ["Form ID", "Editor ID", "Record Type", "Index"];

    private static readonly string[] ProvinceRows = ["World map position", "World map size", "By kind", "Locations"];

    private static readonly string[] SkyrimLocations = ["Solitude", "Dragonstar", "Labyrinthian"];

    private static readonly string[] SkyrimKinds = ["City State", "Town", "Staff Dungeon"];

    private static readonly string[] KindNames = ["City State", "Town", "Staff Dungeon"];

    private static readonly string[] LevelRows =
        ["Floor textures", "Wall textures", "Flats", "Text entries", "Sounds", "Texts"];

    /// <summary>
    ///     A province lists its named locations as links to their ALOC records, in slot order, each with its kind in
    ///     words, under one heading whose total is the stored count; the kinds' counts in words; its world map
    ///     rectangle as a position and a size; its index only in Advanced. Near misses: another province's location
    ///     in the list (Sentinel), the raw stored names ("MapX", "CityState"), the record type twice, an offset or byte
    ///     order row, a field no row reads (a "Fields" row).
    /// </summary>
    [Fact]
    public void Province_ListsItsLocationsAsLinks_AndKeepsItsIndexForAdvanced()
    {
        var records = Collection(out var skyrim, out _);
        var province = Single(records, ArenaRecordSource.ProvinceRecordType, "Skyrim");

        var rows = Rows(province, records);

        Assert.Equal(ProvinceAdvanced, rows.Where(row => row.IsAdvanced).Select(row => row.Name));
        Assert.Equal("0x04000003", Named(rows, "Form ID").Value);
        Assert.Equal("APRV", Named(rows, "Record Type").Value);
        Assert.Equal("2", Named(rows, "Index").Value);
        Assert.Equal(ProvinceRows, rows.Where(row => !row.IsAdvanced).Select(row => row.Name));
        Assert.Equal("12, 22", Named(rows, "World map position").Value);
        Assert.Equal("30 x 40", Named(rows, "World map size").Value);
        Assert.Equal("Province", Named(rows, "World map position").Category);

        var kinds = Named(rows, "By kind");
        Assert.Equal(KindNames, kinds.SubItems!.Select(item => item.Name));
        Assert.All(kinds.SubItems!, item => Assert.Equal("1", item.Value));

        var locations = Named(rows, "Locations");
        Assert.Equal(3, locations.TotalCount);
        Assert.Equal(SkyrimLocations, locations.SubItems!.Select(item => item.Name));
        Assert.Equal(SkyrimKinds, locations.SubItems!.Select(item => item.Value));
        var linked = skyrim.NamedLocations.Select(location =>
            (uint?)ArenaRecordSource.BuildLocationRecord(skyrim, location).FormId);
        Assert.Equal(linked, locations.SubItems!.Select(item => item.LinkedFormId));

        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     A dungeon location links its province's record (the APRV whose id is the province index + 1), words its
    ///     kind, states its position on the province map and whether the map shows it, and keeps its slot for
    ///     Advanced; a city has no "Shown on the map" row (the source stores no flag for a settlement). Near misses: a
    ///     link to the province index without the + 1 (0x04000002), the stored kind "StaffDungeon".
    /// </summary>
    [Fact]
    public void Location_LinksItsProvince_AndWordsItsKind()
    {
        var records = Collection(out var skyrim, out _);
        var dungeon = Single(records, ArenaRecordSource.LocationRecordType, "Labyrinthian");
        var city = Single(records, ArenaRecordSource.LocationRecordType, "Solitude");

        var rows = Rows(dungeon, records);

        var province = Named(rows, "Province");
        Assert.Equal("Skyrim", province.Value);
        Assert.Equal(ArenaRecordSource.BuildProvinceRecord(skyrim).FormId, province.LinkedFormId);
        Assert.Equal(0x04000003u, province.LinkedFormId);
        Assert.Equal("Staff Dungeon", Named(rows, "Kind").Value);
        Assert.Equal("132, 232", Named(rows, "Province map position").Value);
        Assert.Equal("Yes", Named(rows, "Shown on the map").Value);
        var slot = Named(rows, "Slot");
        Assert.True(slot.IsAdvanced);
        Assert.Equal("32", slot.Value);
        Assert.Equal("Skyrim_Labyrinthian", Named(rows, "Editor ID").Value);
        AssertNoRawRows(rows);

        var cityRows = Rows(city, records);
        Assert.Equal("City State", Named(cityRows, "Kind").Value);
        Assert.DoesNotContain(cityRows, row => row.Name == "Shown on the map");
    }

    /// <summary>
    ///     A location whose province record the load does not hold keeps the province's name, as text: the view never
    ///     links a record that is not there. Near miss: a link to the composed id regardless.
    /// </summary>
    [Fact]
    public void Location_WithoutItsProvinceRecord_NamesTheProvinceWithoutALink()
    {
        var hammerfell = Province("Hammerfell", 3, ("Sentinel", 0));
        var records = new RecordCollection { Game = BethesdaGame.Arena };
        var sentinel = ArenaRecordSource.BuildLocationRecord(hammerfell, hammerfell.Locations[0]);
        records.GenericRecords.Add(sentinel);

        var province = Named(Rows(sentinel, records), "Province");

        Assert.Equal("Hammerfell", province.Value);
        Assert.Null(province.LinkedFormId);
    }

    /// <summary>
    ///     A level's .INF: its counts, its sounds by the id the level data uses with the .VOC, its texts by their *TEXT
    ///     id (7, not the position 2), its door keys by text id with the key; the "Texts" count is the entries' count
    ///     ("Text entries": a door key or riddle entry has no text), never the list's total. Near misses: a text
    ///     labeled by position, the sound's stored "12=DOOR.VOC".
    /// </summary>
    [Fact]
    public void Level_ListsItsSoundsTextsAndDoorKeys_ByTheirIds()
    {
        var level = ArenaRecordSource.BuildInfRecord("AGTEMPL.INF", Inf(
            "@FLOORS\nfloora.set #4\n@WALLS\nwall.img\n@FLATS\nking.img\n@SOUND\ndoor.voc 12\n" +
            "@TEXT\n*TEXT 0\nA nearby sign reads:\n*TEXT 7\nThe floor is oddly patterned.\n"));
        var records = new RecordCollection { Game = BethesdaGame.Arena };
        records.GenericRecords.Add(level);

        var rows = Rows(level, records);

        Assert.Equal(LevelRows, rows.Where(row => !row.IsAdvanced).Select(row => row.Name));
        Assert.Equal("1", Named(rows, "Floor textures").Value);
        Assert.Equal("2", Named(rows, "Text entries").Value);
        var sounds = Named(rows, "Sounds");
        Assert.Equal(1, sounds.TotalCount);
        var sound = Assert.Single(sounds.SubItems!);
        Assert.Equal("12", sound.Name);
        Assert.Equal("DOOR.VOC", sound.Value);
        var texts = Named(rows, "Texts");
        Assert.Null(texts.TotalCount);
        Assert.Equal<string>(["0", "7"], texts.SubItems!.Select(item => item.Name));
        Assert.Equal("The floor is oddly patterned.", texts.SubItems![1].Value);
        AssertNoRawRows(rows);

        var keyed = ArenaRecordSource.BuildInfRecord("T.INF",
            Inf("@TEXT\n*TEXT 3\n+123\nLocked.\n*TEXT 4\n^2 5\nRiddle?\n:yes\n"));
        records.GenericRecords.Add(keyed);
        var keyedRows = Rows(keyed, records);
        var key = Assert.Single(Named(keyedRows, "Door keys").SubItems!);
        Assert.Equal("3", key.Name);
        Assert.Equal("Key 123", key.Value);
        Assert.Equal("1", Named(keyedRows, "Riddles").Value);
    }

    /// <summary>
    ///     A TEMPLATE.DAT entry: its variant letter, the % codes its strings use in first-use order, each once, a
    ///     code's digits kept ("%cn2"), a '%' with no letter after it no code ("50%"), each code with what it stands
    ///     for (%cn2 not %cn's meaning); its strings from 1 under one heading whose total is the stored count; its key
    ///     only in Advanced. Near misses: "%cn, %ra" (digits dropped), "%cn2, %cn, %ra, %cn2" (no dedupe), a code for
    ///     "50%", strings numbered from 0.
    /// </summary>
    [Fact]
    public void Template_ListsItsCodesAndItsStrings()
    {
        var entry = Assert.Single(ArenaTemplateDat
            .ParseText("#0042b\r\nIn %cn2, %cn's neighbor&The %ra of %cn2 50%&\r\n").Entries);
        var template = ArenaRecordSource.BuildTemplateRecord(entry);
        var records = new RecordCollection { Game = BethesdaGame.Arena };
        records.GenericRecords.Add(template);

        var rows = Rows(template, records);

        Assert.Equal("0x02002A02", Named(rows, "Form ID").Value);
        var key = Named(rows, "Key");
        Assert.True(key.IsAdvanced);
        Assert.Equal("#0042", key.Value);
        Assert.Equal("b", Named(rows, "Variant").Value);
        var codes = Named(rows, "% codes").SubItems!;
        Assert.Equal<string>(["%cn2", "%cn", "%ra"], codes.Select(item => item.Name));
        Assert.Equal<string>(["the nearest place of the same kind",
                "the current city's name (outside a city, the province's)", "the player's race"],
            codes.Select(item => item.Value));
        var strings = Named(rows, "Strings");
        Assert.Equal(2, strings.TotalCount);
        Assert.Equal<string>(["1", "2"], strings.SubItems!.Select(item => item.Name));
        Assert.Equal("The %ra of %cn2 50%", strings.SubItems![1].Value);
        AssertNoRawRows(rows);
    }

    /// <summary>
    ///     The repair entries #1424 to #1426 are filled by the game itself, %t the days and %a the cost (2194:CCFD);
    ///     the same codes in any other entry go through the expander: %t the ruler's title.
    /// </summary>
    [Theory]
    [InlineData("#1425\r\nDone in %t days for %a gold.&\r\n", "the days the repair takes", "the repair's cost in gold")]
    [InlineData("#1430\r\nDone in %t days for %a gold.&\r\n", "the ruler's title", "the quest's reward in gold")]
    public void Template_RepairEntriesNameTheRepairsNumbers(string text, string days, string cost)
    {
        var entry = Assert.Single(ArenaTemplateDat.ParseText(text).Entries);
        var template = ArenaRecordSource.BuildTemplateRecord(entry);
        var records = new RecordCollection { Game = BethesdaGame.Arena };
        records.GenericRecords.Add(template);

        var codes = Named(Rows(template, records), "% codes").SubItems!;

        Assert.Equal<string>(["%t", "%a"], codes.Select(item => item.Name));
        Assert.Equal<string>([days, cost], codes.Select(item => item.Value));
    }

    /// <summary>
    ///     The code rule alone: letters then digits, first use, once; no code from a lone '%' or one before a space.
    /// </summary>
    [Fact]
    public void TemplateCodes_AreLettersThenDigits_InFirstUseOrder()
    {
        Assert.Equal<string>(["%g3", "%g2", "%t"],
            ArenaRecordViews.TemplateCodes(["%g3 and %g2.", "100% sure %t", "%g3?"]));
        Assert.Empty(ArenaRecordViews.TemplateCodes(["50%", "% off", string.Empty]));
    }

    /// <summary>An Arena collection of two provinces, Skyrim (index 2, three locations) and Hammerfell (3).</summary>
    private static RecordCollection Collection(out ArenaProvince skyrim, out ArenaProvince hammerfell)
    {
        skyrim = Province("Skyrim", 2, ("Solitude", 0), ("Dragonstar", 8), ("Labyrinthian", 32));
        hammerfell = Province("Hammerfell", 3, ("Sentinel", 0));
        var records = new RecordCollection { Game = BethesdaGame.Arena };
        foreach (var province in new[] { skyrim, hammerfell })
        {
            records.GenericRecords.Add(ArenaRecordSource.BuildProvinceRecord(province));
            foreach (var location in province.NamedLocations)
            {
                records.GenericRecords.Add(ArenaRecordSource.BuildLocationRecord(province, location));
            }
        }

        return records;
    }

    /// <summary>
    ///     A province of 48 slots, the named ones given; slot s at (100 + s, 200 + s), every dungeon shown on the map;
    ///     the province's world map rectangle at (10 + index, 20 + index), 30 x 40.
    /// </summary>
    private static ArenaProvince Province(string name, int index, params (string Name, int Slot)[] locations)
    {
        var slots = new List<ArenaLocation>();
        for (var slot = 0; slot < ArenaCityDataFile.LocationsPerProvince; slot++)
        {
            var authored = locations.FirstOrDefault(location => location.Slot == slot);
            slots.Add(new ArenaLocation(
                authored.Name ?? string.Empty,
                ArenaCityDataFile.KindOfSlot(slot),
                slot,
                100 + slot,
                200 + slot,
                ArenaLocation.VisibleFlag));
        }

        return new ArenaProvince(name, index, 10 + index, 20 + index, 30, 40, slots);
    }

    private static GenericEsmRecord Single(RecordCollection records, string type, string name)
    {
        return Assert.Single(records.GenericRecords, record => record.RecordType == type && record.FullName == name);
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
        Assert.Equal(IdentityNames, rows.Where(row => row.Category == "Identity").Select(row => row.Name));
        Assert.Single(rows, row => row.Name == "Record Type");
        Assert.DoesNotContain(rows, row => row.Name is "Offset" or "Is Big Endian" ||
                                           row.Name.StartsWith("Subrecords", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
    }

    private static byte[] Inf(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }
}

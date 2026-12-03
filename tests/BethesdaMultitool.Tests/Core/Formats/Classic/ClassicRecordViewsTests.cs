using System.Reflection;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Which records take a classic record view (ClassicRecordViews, CLASSIC-RECORD-VIEWS) and what the fields list
///     shows; the record panel's reach (RecordDetailPresenter.TryBuildForRecord, the GUI's one caller) and its
///     Advanced mark (RecordDetailEntry.IsAdvanced through RecordDetailPropertyAdapter); the value formats and the
///     words, every one an authored English resource.
/// </summary>
public sealed class ClassicRecordViewsTests
{
    private const string KeyPrefix = "ClassicRecord_";

    // An item table of two items as Battlespire's TXT.BSA writes one (BattlespireItemTableTests' shape): 16 lines.
    private const string TwoItems =
        "Name\tof the Typos Sophia\n" +
        "ID#\t1010\n" +
        "Item\t1\n" +
        "Spell\t-1, 16, -1, 4, 0\n" +
        "App\t100\n" +
        "Adv\t36, 37\n" +
        "Uses\t30\n" +
        "Level\t1\n" +
        "\n\t\n" +
        "Name\tof Lord Methats\n" +
        "ID#\t1011\n" +
        "Item\t0\n" +
        "Spell\t-1, -1, -1, -1, -1\n" +
        "App\t4, 15, 100\n" +
        "Adv\t-1\n" +
        "Uses\t10\n" +
        "Level\t0\n";

    private static readonly string[] AdvancedNames = ["Form ID", "Editor ID", "Record Type", "Resource Type"];

    private static readonly string[] GenericNames =
        ["Template", "Entry", "Resource Type", "Second Description Id", "Chunks", "Usable", "Raw"];

    private static readonly string[] GenericValues =
        ["Weapons9mm_Autoloader.WEA", "0", "Weapon template", "0x0000014F", "EEOV GENT", "Yes", "3 bytes"];

    private static readonly string[] TextRows =
    [
        "Bytes", "Lines", "Items", "Item", "Item Id", "Item Item", "Item Spell", "Item App", "Item Adv", "Item Uses",
        "Item Level", "Line"
    ];

    private static readonly string[] ItemNames = ["of the Typos Sophia", "of Lord Methats"];

    private static readonly string[] ItemIds = ["1010", "1011"];

    private static readonly string[] HandRows = ["Unknown 1", "Slot", "Map 1 X 2"];

    private static readonly string[] SlotNumbers = ["1", "2", "10"];

    private static readonly string[] SlotValues = ["a", "b", "c"];

    private static readonly int[] ASequence = [1, 2];

    /// <summary>
    ///     A Van Buren template record (the picture of look 105 had the record type twice and an offset and byte order
    ///     row) takes the fields list: its form ID, editor ID and signature once each, all for Advanced; every stored
    ///     field under "Fields" in stored order, labeled by its spaced name, a uint as a form ID is written (as the
    ///     fields list did), a flag Yes, bytes by their size; a null field no row. Near misses: "Subrecords (8
    ///     fields)", a second "Record Type", "Offset", "Is Big Endian", the raw key "SecondDescriptionId", a "null"
    ///     row.
    /// </summary>
    [Fact]
    public void AVanBurenRecord_TakesTheFieldsList_WithOneIdentityForAdvanced()
    {
        var record = new GenericEsmRecord
        {
            FormId = 0x63284841,
            RecordType = "VWEA",
            EditorId = "Weapons9mm_Autoloader",
            FullName = "9mm Autoloader",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Template"] = "Weapons9mm_Autoloader.WEA",
                ["Entry"] = 0,
                ["ResourceType"] = 0x960u,
                ["SecondDescriptionId"] = 0x14Fu,
                ["Chunks"] = "EEOV GENT",
                ["Usable"] = true,
                ["Raw"] = new byte[] { 1, 2, 3 },
                ["Unset"] = null
            }
        };
        var records = new RecordCollection { Game = BethesdaGame.VanBuren };

        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        var rows = RecordDetailPropertyAdapter.Convert(model!);

        Assert.Equal(AdvancedNames, rows.Where(row => row.IsAdvanced).Select(row => row.Name));
        Assert.Equal("0x00000960", Assert.Single(rows, row => row.IsAdvanced && row.Name == "Resource Type").Value);
        Assert.Equal("0x63284841", rows[0].Value);
        Assert.Equal(GenericNames, rows.Where(row => !row.IsAdvanced).Select(row => row.Name));
        Assert.Equal(GenericValues, rows.Where(row => !row.IsAdvanced).Select(row => row.Value));
        Assert.All(rows.Where(row => !row.IsAdvanced), row => Assert.Equal("Fields", row.Category));
        Assert.DoesNotContain(rows, row => row.Name is "Offset" or "Is Big Endian" ||
                                           row.Name.StartsWith("Subrecords", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A numbered run of fields no view reads is one list where its first field stands, never a row per field (the
    ///     review's measure: Steam's MEMLOG.TXT stores 4,674 lines, 4,676 rows before): the fields of a Battlespire
    ///     text built by its source (BattlespireRecordSource.BuildTextRecord), an item table of two items and 1,200
    ///     more lines, under a signature no view reads (a BTXT itself takes its own view since BS-RECORD-VIEWS:
    ///     BattlespireRecordViewsTests), show its Line000 to Line1215 as one "Line" list of 1,216 items in number
    ///     order, collapsed (more than 8), its Item000, Item001 and Item000Id, Item001Id as the lists "Item" and "Item
    ///     Id", and each other stored item key (Item000Spell, Item001Spell) as a list of its own. In a record written
    ///     by hand a number alone (Unknown1) and a name of two numbers (Map1X2) stay rows, and a run stored out of
    ///     order lists in number order. Near misses: 1,235 rows (a row per field); "Item" and "Item Id" as one list;
    ///     item 1,000 named "1000" only by number order (a text order puts "Line1000" after "Line100"); the stored
    ///     order "10", "2", "1"; a list of one item.
    /// </summary>
    [Fact]
    public void ANumberedRunOfFields_IsOneList()
    {
        var text = new StringBuilder(TwoItems);
        for (var i = 0; i < 1200; i++)
        {
            text.Append("Line ").Append(i).Append('\n');
        }

        var bytes = Encoding.Latin1.GetBytes(text.ToString());
        var record = BattlespireRecordSource.BuildTextRecord(0, "MEMLOG.TXT", bytes) with { RecordType = "ZTXT" };
        var battlespire = new RecordCollection { Game = BethesdaGame.Battlespire };

        Assert.True(ClassicRecordViews.TryBuild(record, battlespire, out var model));
        var rows = RecordDetailPropertyAdapter.Convert(model!).Where(row => !row.IsAdvanced).ToList();

        Assert.Equal(TextRows, rows.Select(row => row.Name));
        Assert.All(rows, row => Assert.Equal("Fields", row.Category));
        Assert.Equal("1216", rows[1].Value);
        Assert.Equal(ItemNames, rows[3].SubItems!.Select(item => item.Value));
        Assert.Equal(ItemIds, rows[4].SubItems!.Select(item => item.Value));
        Assert.True(rows[^1].IsExpandable);
        Assert.False(rows[^1].IsExpandedByDefault);
        var lines = rows[^1].SubItems!;
        Assert.Equal(1216, lines.Count);
        Assert.Equal("0", lines[0].Name);
        Assert.Equal("Name\tof the Typos Sophia", lines[0].Value);
        Assert.Equal("999", lines[999].Name);
        Assert.Equal("1000", lines[1000].Name);
        Assert.Equal("Line 984", lines[1000].Value);
        Assert.Equal("1215", lines[^1].Name);

        var hand = Record("RTST", ("Unknown1", 5), ("Slot10", "c"), ("Map1X2", 3), ("Slot2", "b"), ("Slot1", "a"));
        Assert.True(ClassicRecordViews.TryBuild(hand, new RecordCollection { Game = BethesdaGame.Redguard },
            out var handModel));
        var handRows = RecordDetailPropertyAdapter.Convert(handModel!).Where(row => !row.IsAdvanced).ToList();

        Assert.Equal(HandRows, handRows.Select(row => row.Name));
        Assert.Equal("5", handRows[0].Value);
        Assert.Equal(SlotNumbers, handRows[1].SubItems!.Select(item => item.Name));
        Assert.Equal(SlotValues, handRows[1].SubItems!.Select(item => item.Value));
        Assert.True(handRows[1].IsExpandedByDefault);
        Assert.Equal("3", handRows[2].Value);
    }

    /// <summary>
    ///     What a numbered field name is (ClassicRecordViewBuilder.TrySplitNumbered): one run of digits after a name
    ///     that starts with a letter, split into the name before, the number and the name after. Near misses: a name of
    ///     no digit, one that starts with a digit, one of two runs of digits, a number past int.
    /// </summary>
    [Theory]
    [InlineData("Line042", true, "Line", 42, "")]
    [InlineData("Item003Id", true, "Item", 3, "Id")]
    [InlineData("Line1215", true, "Line", 1215, "")]
    [InlineData("Unknown", false, "", 0, "")]
    [InlineData("3D", false, "", 0, "")]
    [InlineData("Map1X2", false, "", 0, "")]
    [InlineData("Line99999999999", false, "", 0, "")]
    public void TrySplitNumbered_SplitsANameOfOneNumber(
        string key, bool numbered, string prefix, int number, string suffix)
    {
        Assert.Equal(numbered, ClassicRecordViewBuilder.TrySplitNumbered(key, out var name, out var value,
            out var rest));
        Assert.Equal(prefix, name);
        Assert.Equal(number, value);
        Assert.Equal(suffix, rest);
    }

    /// <summary>
    ///     The games the views cover: Arena, Daggerfall and Battlespire typed (a type they do not know, the fields
    ///     list), and the other classic games of this session's lane the fields list; every other collection, a missing
    ///     one, a Travels game (another session's) and a Morrowind record none. Near miss: a view for every generic
    ///     record.
    /// </summary>
    [Fact]
    public void Views_CoverTheClassicGamesOfThisLane_Only()
    {
        var record = Record("ZZZZ", ("Count", 2));

        foreach (var game in new[]
                 {
                     BethesdaGame.Arena, BethesdaGame.Daggerfall, BethesdaGame.Battlespire, BethesdaGame.Redguard,
                     BethesdaGame.Fallout1, BethesdaGame.Fallout2, BethesdaGame.FalloutTactics,
                     BethesdaGame.FalloutBrotherhoodOfSteel, BethesdaGame.VanBuren
                 })
        {
            Assert.True(ClassicRecordViews.TryBuild(record, new RecordCollection { Game = game }, out var model),
                game.ToString());
            var row = Assert.Single(RecordDetailPropertyAdapter.Convert(model!), entry => !entry.IsAdvanced);
            Assert.Equal("Count", row.Name);
        }

        foreach (var game in new[]
                 {
                     BethesdaGame.Stormhold, BethesdaGame.Dawnstar, BethesdaGame.Shadowkey, BethesdaGame.OblivionMobile,
                     BethesdaGame.OblivionPsp, BethesdaGame.Morrowind, BethesdaGame.FalloutNewVegas,
                     BethesdaGame.Skyrim, BethesdaGame.Unknown
                 })
        {
            Assert.False(ClassicRecordViews.TryBuild(record, new RecordCollection { Game = game }, out var model),
                game.ToString());
            Assert.Null(model);
        }

        Assert.False(ClassicRecordViews.TryBuild(record, null, out _));
    }

    /// <summary>
    ///     A Daggerfall creature (DCRT, the actors analysis's record) takes the fields list under its spaced names, and
    ///     the kind line names it a creature. Near miss: the raw "SpriteArchive".
    /// </summary>
    [Fact]
    public void ADaggerfallCreature_TakesTheFieldsList()
    {
        var record = Record(DaggerfallRecordSource.CreatureRecordType,
            ("CreatureId", 3),
            ("SpriteArchive", "TEXTURE.258"),
            ("RecordCount", 12));
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };

        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        var rows = RecordDetailPropertyAdapter.Convert(model!);

        Assert.Equal("TEXTURE.258", Assert.Single(rows, row => row.Name == "Sprite Archive").Value);
        Assert.Equal("12", Assert.Single(rows, row => row.Name == "Record Count").Value);
        Assert.Equal("Creature",
            RecordKindNames.For(DaggerfallRecordSource.CreatureRecordType, BethesdaGame.Daggerfall));
    }

    /// <summary>
    ///     The panel's one caller reaches the views for a classic record and nothing changes for a plugin game's
    ///     generic record (it keeps the reflection route: false). Near miss: the view's case placed for every generic
    ///     record.
    /// </summary>
    [Fact]
    public void TheRecordPanelsPresenter_ReachesTheViews_ForClassicRecordsOnly()
    {
        var record = Record("AINF", ("Flats", 1));
        var arenaRecords = new RecordCollection { Game = BethesdaGame.Arena };
        var pluginRecords = new RecordCollection { Game = BethesdaGame.FalloutNewVegas };

        Assert.True(RecordDetailPresenter.TryBuildForRecord(record, arenaRecords, FormIdResolver.Empty, out var arena));
        Assert.NotNull(arena);
        Assert.False(
            RecordDetailPresenter.TryBuildForRecord(record, pluginRecords, FormIdResolver.Empty, out var plugin));
        Assert.Null(plugin);
    }

    /// <summary>
    ///     An entry its producer marks advanced lands in the Advanced area, under any label; the same entry unmarked
    ///     stays in its section. Near miss: the adapter dropping the mark (the label is not one PanelRowRules knows).
    /// </summary>
    [Fact]
    public void AnAdvancedEntry_LeavesItsSectionForTheAdvancedArea()
    {
        RecordDetailEntry Entry(bool advanced) => new()
        {
            Kind = RecordDetailEntryKind.Scalar,
            Label = "Location ID",
            Value = "50026",
            IsAdvanced = advanced
        };

        foreach (var advanced in new[] { true, false })
        {
            var model = RecordDetailHelpers.Model("DLOC", 1, null, null,
                [RecordDetailHelpers.Section("Location", [Entry(advanced)])]);

            var row = Assert.Single(RecordDetailPropertyAdapter.Convert(model));
            var section = Assert.Single(PropertySectionLayout.Build([row]));

            Assert.Equal(advanced, row.IsAdvanced);
            Assert.Equal(advanced, section.IsAdvanced);
            Assert.Equal(advanced ? null : "Location", section.Title);
        }
    }

    /// <summary>
    ///     The words a stored name is shown in (ours): a space before a word's capital or a number after a letter;
    ///     capitals in a run stay together. Near misses: "R M B", "Town4", "HomeYourShips".
    /// </summary>
    [Theory]
    [InlineData("TownCity", "Town City")]
    [InlineData("HomeYourShips", "Home Your Ships")]
    [InlineData("House1", "House 1")]
    [InlineData("Town23", "Town 23")]
    [InlineData("RMB", "RMB")]
    [InlineData("SecondDescriptionId", "Second Description Id")]
    [InlineData("Section3", "Section 3")]
    public void SpacedWords_SpaceTheStoredName(string stored, string shown)
    {
        Assert.Equal(shown, ClassicRecordViewBuilder.SpacedWords(stored));
    }

    /// <summary>
    ///     The value formats, invariant: counts with separators, ids without, seconds and bytes with their unit, a
    ///     uint as a form ID, a map and a sequence joined, nothing for null. Near misses: "1833" for a count, "50,026"
    ///     for an id, a culture's decimal comma.
    /// </summary>
    [Fact]
    public void Values_AreFormattedInvariantly()
    {
        Assert.Equal("1,833", ClassicRecordViewBuilder.CountText(1833));
        Assert.Equal("50026", ClassicRecordViewBuilder.NumberText((ushort)50026));
        Assert.Equal("31981328", ClassicRecordViewBuilder.NumberText(31981328u));
        Assert.Equal("6.89 s", ClassicRecordViewBuilder.SecondsText(6.89));
        Assert.Equal("12,288 bytes", ClassicRecordViewBuilder.BytesText(12288));
        Assert.Equal("0x00000960", ClassicRecordViewBuilder.ValueText(0x960u));
        Assert.Equal("1.5", ClassicRecordViewBuilder.ValueText(1.5f));
        Assert.Equal("a=1, b=Yes", ClassicRecordViewBuilder.ValueText(new Dictionary<string, object?>
        {
            ["a"] = 1,
            ["b"] = true
        }));
        Assert.Equal("1, 2", ClassicRecordViewBuilder.ValueText(ASequence));
        Assert.Null(ClassicRecordViewBuilder.ValueText(null));
        Assert.Equal("No", ClassicRecordViewBuilder.ValueText(false));
    }

    /// <summary>
    ///     Every word of the views is an authored English resource with no em or en dash, the catalog holds no
    ///     ClassicRecord_ key the views do not name (the set the resource file was given, exactly), and every value
    ///     format takes its arguments. Near misses: a key added to the code and not to the resource file (the row would
    ///     show the key), a key left in the file after its use went.
    /// </summary>
    [Fact]
    public void EveryWord_IsAnAuthoredResource()
    {
        var keys = typeof(ClassicRecordWords)
            .GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(field => field is { IsLiteral: true, FieldType.Name: nameof(String) })
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, key => Assert.StartsWith(KeyPrefix, key, StringComparison.Ordinal));
        Assert.Equal(keys.Order(StringComparer.Ordinal),
            EnglishResources.All.Keys.Where(key => key.StartsWith(KeyPrefix, StringComparison.Ordinal))
                .Order(StringComparer.Ordinal));
        foreach (var key in keys)
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        }

        Assert.Equal("1, 2", ClassicRecordWords.Format(ClassicRecordWords.PointValue, "1", "2"));
        Assert.Equal("8 x 8", ClassicRecordWords.Format(ClassicRecordWords.SizeValue, "8", "8"));
        Assert.Equal("1 x 0 x 1", ClassicRecordWords.Format(ClassicRecordWords.Size3Value, "1", "0", "1"));
        Assert.Equal("0 s to 6 s", ClassicRecordWords.Format(ClassicRecordWords.LoopValue, "0 s", "6 s"));
        Assert.Equal("TEXTURE.024", ClassicRecordWords.Format(ClassicRecordWords.TextureFileValue, "024"));
        Assert.Equal("Form ID", ClassicRecordWords.Get(ClassicRecordWords.FormId));
        Assert.Equal("Record Type", ClassicRecordWords.Get(ClassicRecordWords.RecordType));
    }

    private static GenericEsmRecord Record(string type, params (string Name, object? Value)[] fields)
    {
        return new GenericEsmRecord
        {
            FormId = 0x7F000001,
            RecordType = type,
            EditorId = "Sample",
            Fields = fields.ToDictionary(field => field.Name, field => field.Value, StringComparer.Ordinal)
        };
    }
}

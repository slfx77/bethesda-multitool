using System.Reflection;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The record panel's views of Fallout Tactics' records (TacticsRecordViews, TAC-RECORDS-2), through the panel's own
///     adapter and rules (RecordDetailPropertyAdapter.Convert): records from TacticsRecordSource over
///     <see cref="TacticsRecordFixture" />'s install, so a field the source renames shows here under "Fields".
/// </summary>
public sealed class TacticsRecordViewsTests
{
    private const string KeyPrefix = "TacticsRecord_";

    private const string MissionTeams = "BOS, Tribals (T), Raiders (R), Sentries (B), Hostages, Brahmin";

    private const string MissionSpeechFile = "locale/missions/mission01/MIS_01_Speech.txt";

    private static readonly string[] TemplateRows = ["Class", "Path", "Read from"];

    private static readonly string[] RaiderPropertyRows = ["Display Name", "XP Reward", "Is RecruitMaster", "Hair", "Hand1"];

    private static readonly string[] Hand1Items = ["EntPath", "Minimum Damage"];

    private static readonly string[] TriggerRows = ["Name", "Mission", "Position in the mission"];

    private static readonly string[] TriggerAdvanced =
        ["Form ID", "Editor ID", "Record Type", "Version", "Check interval", "Next check at", "Stored byte 1", "Stored byte 2"];

    private static readonly string[] MissionTriggerNames = ["Exit Grid On", "Exit Grid On", "before_first_tick"];

    private static readonly string[] AttachedItems = ["nextEngineThink", "Last Think"];

    /// <summary>
    ///     A template shows its class, path and layer, then its properties under their own names: an embedded entity
    ///     as its class and template, linked to that template's record; a stored byte that is no flag as its number;
    ///     code 6 said to be not decoded, with its code and bytes (look 114, T1: the retail data is no 8-bit color);
    ///     each nested block and embedded entity as a list under its path. Near misses: a "Fields" section of raw keys
    ///     ("Attributes / Stats / luck" as a row); Hand1 without a link; 229 as "Yes"; Hair as a color or as five
    ///     numbers.
    /// </summary>
    [Fact]
    public void ATemplate_ShowsItsPropertiesAndLinksTheTemplatesItHolds()
    {
        var records = Load();
        var raider = Record(records, "raider");
        var pistol = Record(records, "pistol");

        var rows = Rows(raider, records);

        Assert.Equal(TemplateRows, rows.Where(row => row.Category == "Template").Select(row => row.Name));
        Assert.Equal("Actor", Named(rows, "Class").Value);
        Assert.Equal(@"entities\Actors\raider.ent", Named(rows, "Path").Value);
        Assert.Equal("entities_0.bos", Named(rows, "Read from").Value);
        Assert.Equal(RaiderPropertyRows,
            rows.Where(row => row.Category == "Properties" && row.SubItems is null).Select(row => row.Name));
        Assert.Equal("CORE_raider", Named(rows, "Display Name").Value);
        Assert.Equal("40", Named(rows, "XP Reward").Value);
        Assert.Equal("229", Named(rows, "Is RecruitMaster").Value);
        Assert.Equal("Not decoded (type 6): 00 00 00 00 00 00 00 00 00 00 00 00 00 00 80 3F 00 00 80 3F",
            Named(rows, "Hair").Value);
        var hand = Assert.Single(rows, row => row.Name == "Hand1" && row.SubItems is null);
        Assert.Equal(pistol.FormId, hand.LinkedFormId);

        var handList = Assert.Single(rows, row => row.Name == "Hand1" && row.SubItems is not null);
        Assert.Equal(Hand1Items, handList.SubItems!.Select(item => item.Name));
        Assert.Equal(TacticsRecordFixture.Pistol, handList.SubItems![0].Value);
        Assert.Null(handList.SubItems![0].LinkedFormId);
        Assert.Equal("Weapon: " + TacticsRecordFixture.Pistol, hand.Value);
        Assert.Equal("6", Assert.Single(Named(rows, "Attributes").SubItems!).Value);
        Assert.Equal("luck", Assert.Single(Named(rows, "Attributes / Stats").SubItems!).Name);
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
        Assert.Single(rows, row => row.Name == "Record Type");
    }

    /// <summary>
    ///     The loose override names the archive it hides; a <c>.chr</c> keeps its flag byte for Advanced. Near miss:
    ///     the flag among the visible rows.
    /// </summary>
    [Fact]
    public void AnOverride_AndACharacterFile_ShowWhereTheyComeFrom()
    {
        var records = Load();

        var bagRows = Rows(Record(records, "doctorsBag"), records);
        Assert.Equal("core", Named(bagRows, "Read from").Value);
        Assert.Equal("entities_0.bos", Named(bagRows, "Overrides").Value);
        Assert.Equal("SkillConsumable", Named(bagRows, "Class").Value);

        var heroRows = Rows(Record(records, "hero"), records);
        Assert.True(Named(heroRows, "Character flag").IsAdvanced);
        Assert.Equal("0", Named(heroRows, "Character flag").Value);
    }

    /// <summary>
    ///     A trigger shows its name, its mission (linked) and place; its conditions and actions as lists, each item its
    ///     class with its properties; for Advanced its check interval and next check time as the floats the game keeps
    ///     (FUN_00679050 adds the word at +4 to the clock; 0x3F800000 is 1.0, 0x40000000 is 2.0) and the stored bytes.
    ///     Near misses: <c>Always</c> under Actions; a raw "Action1 / Variable" row; the word as hex (look 114, T12).
    /// </summary>
    [Fact]
    public void ATrigger_ShowsItsConditionsAndActions()
    {
        var records = Load();
        var mission = Assert.Single(records.GenericRecords,
            record => record.RecordType == TacticsRecordSource.MissionRecordType);
        var trigger = records.GenericRecords.First(record => record.RecordType == TacticsTriggerRecords.RecordType);

        var rows = Rows(trigger, records);

        Assert.Equal(TriggerRows, rows.Where(row => row.Category == "Trigger" && !row.IsAdvanced).Select(row => row.Name));
        Assert.Equal(TriggerAdvanced, rows.Where(row => row.IsAdvanced).Select(row => row.Name));
        Assert.Equal(mission.FormId, Named(rows, "Mission").LinkedFormId);
        Assert.Equal("1", Named(rows, "Position in the mission").Value);
        Assert.Equal("1", Named(rows, "Check interval").Value);
        Assert.Equal("0", Named(rows, "Next check at").Value);
        var condition = Assert.Single(Named(rows, "Conditions").SubItems!);
        Assert.Equal("Always", condition.Name);
        Assert.Equal(string.Empty, condition.Value);
        var action = Assert.Single(Named(rows, "Actions").SubItems!);
        Assert.Equal("Set Variable", action.Name);
        Assert.Equal("Variable: CVAR_M01_DONE; Value: TRUE", action.Value);
        Assert.DoesNotContain(rows, row => row.Category == "Fields");

        var last = records.GenericRecords.Last(record => record.RecordType == TacticsTriggerRecords.RecordType);
        Assert.Equal("before_first_tick", last.FullName);
        Assert.Equal("2", Named(Rows(last, records), "Check interval").Value);
    }

    /// <summary>
    ///     A stored word is written as the float its bits hold, to three places at most; one that is no finite float,
    ///     or a nonzero word those places would write as 0 (the denormal 5, -0), stays hex, and a value that is no word
    ///     is written as any other. Near misses: "0x3F800000" (look 114, T12); 1065353216, the word read as an integer;
    ///     "NaN"; "0" for a word that is not 0; "-0".
    /// </summary>
    [Fact]
    public void AStoredWord_IsTheFloatItHolds()
    {
        Assert.Equal("1", TacticsRecordViews.FloatWordText(0x3F80_0000u));
        Assert.Equal("2", TacticsRecordViews.FloatWordText(0x4000_0000u));
        Assert.Equal("0", TacticsRecordViews.FloatWordText(0u));
        Assert.Equal("0.1", TacticsRecordViews.FloatWordText(0x3DCC_CCCDu));
        Assert.Equal("0x7FC00000", TacticsRecordViews.FloatWordText(0x7FC0_0000u));
        Assert.Equal("0x7F800000", TacticsRecordViews.FloatWordText(0x7F80_0000u));
        Assert.Equal("0x00000005", TacticsRecordViews.FloatWordText(5u));
        Assert.Equal("0x80000000", TacticsRecordViews.FloatWordText(0x8000_0000u));
        Assert.Equal("0.001", TacticsRecordViews.FloatWordText(0x3A83_126Fu));
        Assert.Equal("5", TacticsRecordViews.FloatWordText(5));
        Assert.Null(TacticsRecordViews.FloatWordText(null));
    }

    /// <summary>History entries keep the list and each trigger independently, including duplicate labels.</summary>
    [Fact]
    public void Mission_trigger_history_restores_the_open_set_by_record_id()
    {
        var records = Load();
        var mission = Assert.Single(records.GenericRecords,
            record => record.RecordType == TacticsRecordSource.MissionRecordType);
        var list = Named(Rows(mission, records), "Triggers");
        var first = list.SubItems![0];
        var second = list.SubItems[1];

        Assert.Equal(first.Name, second.Name);
        var firstId = Assert.IsType<uint>(TriggerListExpansion.Key(first));
        var secondId = Assert.IsType<uint>(TriggerListExpansion.Key(second));
        Assert.Equal(first.LinkedFormId, firstId);
        Assert.Equal(second.LinkedFormId, secondId);
        Assert.NotEqual(firstId, secondId);
        Assert.Equal(TriggerListExpansion.ListKey, TriggerListExpansion.Key(list));
        Assert.Null(TriggerListExpansion.Key(Named(first.SubItems!, "Open trigger record")));

        var visit = new TriggerListExpansion();
        Assert.False(visit.IsOpen(firstId, first.IsExpandedByDefault));
        visit.SetOpen(TriggerListExpansion.ListKey, true);
        visit.SetOpen(firstId, true);
        visit.SetOpen(secondId, true);
        var bothOpen = visit.Copy();

        visit.SetOpen(firstId, false);
        visit.SetOpen(TriggerListExpansion.ListKey, false);
        Assert.False(visit.IsOpen(firstId, true));
        Assert.False(visit.IsOpen(TriggerListExpansion.ListKey, true));
        Assert.True(visit.IsOpen(secondId, false));
        Assert.True(bothOpen.IsOpen(TriggerListExpansion.ListKey, false));
        Assert.True(bothOpen.IsOpen(firstId, false));
        Assert.True(bothOpen.IsOpen(secondId, false));

        var restored = bothOpen.Copy();
        restored.SetOpen(secondId, false);
        Assert.True(bothOpen.IsOpen(secondId, false));
        Assert.False(restored.IsOpen(secondId, true));
    }

    /// <summary>
    ///     A mission lists its triggers (each linked, with what it tests and does) and the templates its entities were
    ///     made from (linked when the mount holds one), each list with its count beside its heading (look 114, T6: 3
    ///     triggers and 2 templates, the raider's two spellings being one); the rest of its fields stay the fields
    ///     list, the bounds as two corners and stored lists of numbers spaced (T7; the world writer's bounds
    ///     0, 0, 0, 512, 256, 256, team ids 1 and 2, extents 228, 128, 228, 804, 128, 804, and its region grid 2 by 1).
    ///     Near misses: the missing template linked to something; "1 entities"; a list with no count, or a count row
    ///     of its own beside it; "0,0,0,512,256,256"; "2x1".
    /// </summary>
    [Fact]
    public void AMission_ListsItsTriggersAndTemplates()
    {
        var records = Load();
        var mission = Assert.Single(records.GenericRecords,
            record => record.RecordType == TacticsRecordSource.MissionRecordType);
        var raider = Record(records, "raider");

        var rows = Rows(mission, records);

        var triggers = Named(rows, "Triggers");
        Assert.Equal(3, triggers.TotalCount);
        Assert.True(PropertySectionLayout.ShowsCount(triggers));
        Assert.Equal(MissionTriggerNames, triggers.SubItems!.Select(item => item.Name));
        var expected = records.GenericRecords.Where(record => record.RecordType == TacticsTriggerRecords.RecordType)
            .OrderBy(record => (int)record.Fields[TacticsTriggerRecords.OrderField]!).ToList();
        for (var i = 0; i < expected.Count; i++)
        {
            var item = triggers.SubItems![i];
            Assert.True(item.IsExpandable);
            Assert.False(item.IsExpandedByDefault);
            Assert.Empty(item.Value);
            var link = Named(item.SubItems!, "Open trigger record");
            Assert.Equal(expected[i].FormId, link.LinkedFormId);
        }

        var first = triggers.SubItems![0].SubItems!;
        Assert.Equal("1", Named(first, "Conditions").Value);
        Assert.Equal("1", Named(first, "Actions").Value);
        Assert.Equal(string.Empty, Named(first, "Always").Value);
        Assert.Equal("Variable: CVAR_M01_DONE; Value: TRUE", Named(first, "Set Variable").Value);
        var last = triggers.SubItems![2].SubItems!;
        Assert.Equal("0", Named(last, "Conditions").Value);
        Assert.Equal("0", Named(last, "Actions").Value);

        Assert.Equal(1, Named(first, "Conditions").HeadingCount);
        Assert.Equal(1, Named(first, "Actions").HeadingCount);
        Assert.Null(Named(first, "Always").HeadingCount);
        Assert.Null(Named(first, "Set Variable").HeadingCount);
        Assert.Equal(0, Named(last, "Conditions").HeadingCount);
        Assert.Equal(0, Named(last, "Actions").HeadingCount);

        var templates = Named(rows, "Templates");
        Assert.Null(TriggerListExpansion.Key(templates));
        Assert.Equal(2, templates.TotalCount);
        Assert.True(PropertySectionLayout.ShowsCount(templates));
        Assert.Equal(TacticsRecordFixture.Raider, templates.SubItems![0].Name);
        Assert.Equal("2 entities", templates.SubItems![0].Value);
        Assert.Equal(raider.FormId, templates.SubItems![0].LinkedFormId);
        Assert.Equal(TacticsRecordFixture.Missing, templates.SubItems![1].Name);
        Assert.Equal("1 entity", templates.SubItems![1].Value);
        Assert.Null(templates.SubItems![1].LinkedFormId);
        Assert.DoesNotContain(rows, row => row.Name.StartsWith("Template0", StringComparison.Ordinal));
        Assert.Contains(rows, row => row.Category == "Fields" && row.Name == "Tile Instances");
        Assert.Equal("from (0, 0, 0) to (512, 256, 256)", Named(rows, "Bounds").Value);
        Assert.Equal("1, 2", Named(rows, "Team Ids").Value);
        Assert.Equal("228, 128, 228, 804, 128, 804", Named(rows, "Extents").Value);
        Assert.Equal("2 x 1", Named(rows, "Regions").Value);
        Assert.Equal("0, 0", Named(rows, "Region Origin").Value);
    }

    /// <summary>
    ///     A mission's stored fields as look 114 read mission01's (05-trigger-back.png), written as T7 asks: the bounds
    ///     as two corners, the lists of numbers spaced, the region grid spaced, counts grouped by thousands; names,
    ///     paths and flags as before. Near misses: five bounds read as corners; a name list split at its commas; "69"
    ///     written any other way.
    /// </summary>
    [Fact]
    public void MissionFields_AreWrittenForReading()
    {
        Assert.Equal("from (0, 0, 0) to (1024, 256, 1024)",
            TacticsRecordViews.MissionFieldText("Bounds", "0,0,0,1024,256,1024"));
        Assert.Equal("0, 0, 0, 1024, 256", TacticsRecordViews.MissionFieldText("Bounds", "0,0,0,1024,256"));
        Assert.Equal("228, 128, 228, 804, 128, 804",
            TacticsRecordViews.MissionFieldText("Extents", "228,128,228,804,128,804"));
        Assert.Equal("1, 2, 3, 5, 6, 7", TacticsRecordViews.MissionFieldText("TeamIds", "1,2,3,5,6,7"));
        Assert.Equal("0, 0", TacticsRecordViews.MissionFieldText("RegionOrigin", "0,0"));
        Assert.Equal("4 x 4", TacticsRecordViews.MissionFieldText("Regions", "4x4"));
        Assert.Equal("17,671", TacticsRecordViews.MissionFieldText("TileInstances", 17_671));
        Assert.Equal("12,950", TacticsRecordViews.MissionFieldText("FloorTiles", 12_950));
        Assert.Equal("69", TacticsRecordViews.MissionFieldText("Version", 69));
        Assert.Equal("Yes", TacticsRecordViews.MissionFieldText("HasMinimap", true));
        Assert.Equal(MissionTeams, TacticsRecordViews.MissionFieldText("Teams", MissionTeams));
        Assert.Equal(MissionSpeechFile, TacticsRecordViews.MissionFieldText("SpeechFile", MissionSpeechFile));
        Assert.Equal("BOS", TacticsRecordViews.MissionFieldText("Squad", "BOS"));
    }

    /// <summary>
    ///     An embedded entity's property with an empty value is left out of its list, as a row with none is (look 114,
    ///     T3: jimGrimm's Attached BaseAI showed a blank "Item Type"; the values are that picture's). Near miss: a
    ///     blank "Item Type" item.
    /// </summary>
    [Fact]
    public void AListItemWithNoValue_IsLeftOut()
    {
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };
        var template = new GenericEsmRecord
        {
            FormId = 0x5900_0001,
            RecordType = TacticsTemplateRecords.ActorRecordType,
            EditorId = "jimGrimm",
            Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Path"] = "entities\\recruits\\jimGrimm.ent",
                ["Class"] = "Actor",
                ["Item Type"] = string.Empty,
                ["Attached"] = new TacticsEntityReference("BaseAI"),
                ["Attached / Item Type"] = string.Empty,
                ["Attached / nextEngineThink"] = 1.5f,
                ["Attached / Last Think"] = 0
            }
        };
        records.GenericRecords.Add(template);

        var rows = Rows(template, records);

        Assert.Equal("BaseAI", Assert.Single(rows, row => row.Name == "Attached" && row.SubItems is null).Value);
        var attached = Assert.Single(rows, row => row.Name == "Attached" && row.SubItems is not null);
        Assert.Equal(AttachedItems, attached.SubItems!.Select(item => item.Name));
        Assert.Equal("1.5", attached.SubItems![0].Value);
        Assert.DoesNotContain(rows, row => row.Name == "Item Type");
    }

    /// <summary>
    ///     The kind line names each type in the singular, in a Tactics load only. Near misses: the kind in another
    ///     game's load (Fallout 2 names no TACR); an actor template signed TACT, the plugin games' Talking Activator,
    ///     which a Tactics load leaves to the plugin table.
    /// </summary>
    [Fact]
    public void EachType_HasAKind()
    {
        Assert.Equal("Actor template", RecordKindNames.For("TACR", BethesdaGame.FalloutTactics));
        Assert.Equal("Character file", RecordKindNames.For("TCHR", BethesdaGame.FalloutTactics));
        Assert.Equal("Entity template", RecordKindNames.For("TENT", BethesdaGame.FalloutTactics));
        Assert.Equal("Mission", RecordKindNames.For("TMIS", BethesdaGame.FalloutTactics));
        Assert.Equal("Trigger", RecordKindNames.For("TTRG", BethesdaGame.FalloutTactics));
        Assert.Equal("TACR", RecordKindNames.For("TACR", BethesdaGame.Fallout2));
        Assert.Equal("Talking Activator", RecordKindNames.For("TACT", BethesdaGame.FalloutTactics));
    }

    /// <summary>
    ///     Every word of the views is an authored English resource with no em or en dash, the catalog holds no
    ///     TacticsRecord_ key the views do not name, and every value format takes its arguments. Near misses: a key
    ///     added to the code and not to the resource file (the row would show the key), a key left in the file.
    /// </summary>
    [Fact]
    public void EveryWord_IsAnAuthoredResource()
    {
        var keys = typeof(TacticsRecordWords)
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

        Assert.Equal("3 entities", ClassicRecordWords.Format(TacticsRecordWords.EntitiesValue, "3"));
        Assert.Equal("Not decoded (type 6): 00", ClassicRecordWords.Format(TacticsRecordWords.NotDecoded, "6", "00"));
        Assert.Equal("Weapon: a.ent", ClassicRecordWords.Format(TacticsRecordWords.TemplateValue, "Weapon", "a.ent"));
        Assert.Equal("If Always, then Wait", ClassicRecordWords.Format(TacticsRecordWords.TriggerValue, "Always", "Wait"));
    }

    private static RecordCollection Load()
    {
        using var install = TacticsRecordFixture.CreateInstall();
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };
        TacticsRecordSource.Populate(install.Root, records, TestContext.Current.CancellationToken);
        return records;
    }

    private static GenericEsmRecord Record(RecordCollection records, string editorId)
    {
        return Assert.Single(records.GenericRecords, record =>
            ClassicFormIdScheme.DomainOf(record.FormId) == TacticsRecordIds.TemplateDomain &&
            record.EditorId == editorId);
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

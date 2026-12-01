using System.Reflection;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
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

    private static readonly string[] TemplateRows = ["Class", "Path", "Read from"];

    private static readonly string[] RaiderPropertyRows = ["Display Name", "XP Reward", "Is RecruitMaster", "Hair", "Hand1"];

    private static readonly string[] Hand1Items = ["EntPath", "Minimum Damage"];

    private static readonly string[] TriggerRows = ["Name", "Mission", "Position in the mission"];

    private static readonly string[] TriggerAdvanced =
        ["Form ID", "Editor ID", "Record Type", "Version", "Stored word 1", "Stored word 2", "Stored byte 1", "Stored byte 2"];

    private static readonly string[] MissionTriggerNames = ["Exit Grid On", "Exit Grid On", "before_first_tick"];

    /// <summary>
    ///     A template shows its class, path and layer, then its properties under their own names: an embedded entity
    ///     as its class and template, linked to that template's record; a stored byte that is no flag as its number;
    ///     code 6 as its code and bytes; each nested block and embedded entity as a list under its path. Near misses: a
    ///     "Fields" section of raw keys ("Attributes / Stats / luck" as a row); Hand1 without a link; 229 as "Yes".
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
        Assert.Equal("type 6: 00 00 00 00 00 00 00 00 00 00 00 00 00 00 80 3F 00 00 80 3F", Named(rows, "Hair").Value);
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
    ///     class with its properties; the stored words and bytes for Advanced. Near misses: <c>Always</c> under Actions;
    ///     a raw "Action1 / Variable" row.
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
        Assert.Equal("0x3F800000", Named(rows, "Stored word 1").Value);
        var condition = Assert.Single(Named(rows, "Conditions").SubItems!);
        Assert.Equal("Always", condition.Name);
        Assert.Equal(string.Empty, condition.Value);
        var action = Assert.Single(Named(rows, "Actions").SubItems!);
        Assert.Equal("Set Variable", action.Name);
        Assert.Equal("Variable: CVAR_M01_DONE; Value: TRUE", action.Value);
        Assert.DoesNotContain(rows, row => row.Category == "Fields");
    }

    /// <summary>
    ///     A mission lists its triggers (each linked, with what it tests and does) and the templates its entities were
    ///     made from (linked when the mount holds one); the rest of its fields stay the fields list. Near misses: the
    ///     missing template linked to something; "1 entities".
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
        Assert.Equal(MissionTriggerNames, triggers.SubItems!.Select(item => item.Name));
        Assert.Equal("If Always, then Set Variable", triggers.SubItems![0].Value);
        Assert.Equal("If nothing, then nothing", triggers.SubItems![2].Value);
        Assert.All(triggers.SubItems!, item => Assert.NotNull(item.LinkedFormId));

        var templates = Named(rows, "Templates");
        Assert.Equal(TacticsRecordFixture.Raider, templates.SubItems![0].Name);
        Assert.Equal("2 entities", templates.SubItems![0].Value);
        Assert.Equal(raider.FormId, templates.SubItems![0].LinkedFormId);
        Assert.Equal(TacticsRecordFixture.Missing, templates.SubItems![1].Name);
        Assert.Equal("1 entity", templates.SubItems![1].Value);
        Assert.Null(templates.SubItems![1].LinkedFormId);
        Assert.DoesNotContain(rows, row => row.Name.StartsWith("Template0", StringComparison.Ordinal));
        Assert.Contains(rows, row => row.Category == "Fields" && row.Name == "Tile Instances");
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
        Assert.Equal("type 6: 00", ClassicRecordWords.Format(TacticsRecordWords.RawValue, "6", "00"));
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

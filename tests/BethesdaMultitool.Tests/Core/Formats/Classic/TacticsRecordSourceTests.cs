using System.Collections;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Fallout Tactics' records over a synthetic install (TacticsRecordSource, TAC-RECORDS-2;
///     <see cref="TacticsRecordFixture" />): one TMIS per mission, one TTRG per trigger, one template record per
///     <c>.ent</c> and <c>.chr</c> the mount resolves; FormIDs from the install's own names; the categories the record
///     tree and <c>stats</c> place them in. Expected FormID indices come from tools/m10_collision.py, an independent
///     implementation of the name hash.
/// </summary>
public sealed class TacticsRecordSourceTests
{
    private const string MissionKey = @"campaigns\missions\core\mission01.mis";

    private static readonly string[] RaiderFields =
    [
        "Path", "Class", "Layer", "Display Name", "XP Reward", "Is RecruitMaster", "Hair", "Hand1", "Hand1 / EntPath",
        "Hand1 / Minimum Damage", "Attributes / strength", "Attributes / Stats / luck"
    ];

    private static readonly string[] TriggerEditorIds =
        ["mission01_Exit_Grid_On", "mission01_Exit_Grid_On_2", "mission01_before_first_tick"];

    private static readonly string[] CollidingKeys = [@"entities\t537.ent", @"entities\t5044.ent"];

    private static readonly string[] SteppedFields = ["Path", "Class", TacticsRecordIds.CollisionField];

    private static readonly string[] StampedTriggerFields = [TacticsTriggerRecords.MissionField, "Name"];

    /// <summary>
    ///     One record per mission, trigger and template the mount resolves, eight in all: the mission, its three
    ///     triggers, the raider (TACR), the hero (TCHR), the pistol and the loose doctorsBag (TENT); the loose
    ///     doctorsBag.ent and its archived copy are one record. Near miss: a walk of each layer apart gives two
    ///     doctorsBag records (nine).
    /// </summary>
    [Fact]
    public void Populate_MakesOneRecordPerMissionTriggerAndTemplate()
    {
        var records = Load();

        Assert.Equal(1, Count(records, TacticsRecordSource.MissionRecordType));
        Assert.Equal(3, Count(records, TacticsTriggerRecords.RecordType));
        Assert.Equal(1, Count(records, TacticsTemplateRecords.ActorRecordType));
        Assert.Equal(1, Count(records, TacticsTemplateRecords.CharacterRecordType));
        Assert.Equal(2, Count(records, TacticsTemplateRecords.EntityRecordType));
        Assert.Equal(8, records.GenericRecords.Count);
        Assert.Equal(8, records.GenericRecords.Select(record => record.FormId).Distinct().Count());
    }

    /// <summary>
    ///     A template's FormID is its mounted path's hash in domain 0x59, the same in every load. Near misses: the
    ///     path with forward slashes or in another case giving another id (the hash folds case; the path is
    ///     normalized), an enumeration-order index.
    /// </summary>
    [Fact]
    public void TemplateIds_AreTheirPathsHash_AndStable()
    {
        var first = Load();
        var second = Load();

        Assert.Equal(0x5997EDFBu, Template(first, "raider").FormId);
        Assert.Equal(0x594BECFEu, Template(first, "pistol").FormId);
        Assert.Equal(0x594A906Au, Template(first, "doctorsBag").FormId);
        Assert.Equal(0x599BB5CEu, Template(first, "hero").FormId);
        Assert.Equal(0x5838066Au, Mission(first).FormId);
        Assert.Equal(first.GenericRecords.Select(record => record.FormId),
            second.GenericRecords.Select(record => record.FormId));
    }

    /// <summary>
    ///     The loose copy is the one read, its wide type name and property name included, and it names the archive it
    ///     overrides; an archived template names its archive alone. Near misses: the archived copy's class
    ///     (<c>Consumable</c>); a host path for the layer.
    /// </summary>
    [Fact]
    public void ALooseTemplate_WinsAndNamesTheArchiveItOverrides()
    {
        var records = Load();
        var bag = Template(records, "doctorsBag");
        var raider = Template(records, "raider");

        Assert.Equal(TacticsTemplateRecords.EntityRecordType, bag.RecordType);
        Assert.Equal("SkillConsumable", bag.Fields["Class"]);
        Assert.Equal("core", bag.Fields["Layer"]);
        Assert.Equal("entities_0.bos", bag.Fields["Overrides"]);
        Assert.Equal("doctorsBag", bag.FullName);
        Assert.False(bag.Fields.ContainsKey("esbin"));

        Assert.Equal("entities_0.bos", raider.Fields["Layer"]);
        Assert.False(raider.Fields.ContainsKey("Overrides"));
    }

    /// <summary>
    ///     A template's fields are its properties in stored order, decoded, a nested block's and an embedded entity's
    ///     under their container's key: the stored 229 stays 229, code 6 stays its bytes, the empty <c>esbin</c> stores
    ///     nothing. Near misses: <c>Hand1</c>'s whole bytes as text; <c>luck</c> under <c>Attributes</c> alone.
    /// </summary>
    [Fact]
    public void ATemplate_StoresItsPropertiesAsItsBagNestsThem()
    {
        var raider = Template(Load(), "raider");

        Assert.Equal(TacticsTemplateRecords.ActorRecordType, raider.RecordType);
        Assert.Equal(RaiderFields, raider.Fields.Keys);
        Assert.Equal(@"entities\Actors\raider.ent", raider.Fields["Path"]);
        Assert.Equal("CORE_raider", raider.Fields["Display Name"]);
        Assert.Equal("CORE_raider", raider.FullName);
        Assert.Equal("raider", raider.EditorId);
        Assert.Equal(40, raider.Fields["XP Reward"]);
        Assert.Equal((byte)229, raider.Fields["Is RecruitMaster"]);
        Assert.Equal(6u, Assert.IsType<TacticsRawPayload>(raider.Fields["Hair"]).Type);
        Assert.Equal(new TacticsEntityReference("Weapon"), raider.Fields["Hand1"]);
        Assert.Equal(TacticsRecordFixture.Pistol, raider.Fields["Hand1 / EntPath"]);
        Assert.Equal(3, raider.Fields["Hand1 / Minimum Damage"]);
        Assert.Equal(6, raider.Fields["Attributes / strength"]);
        Assert.Equal(5, raider.Fields["Attributes / Stats / luck"]);
    }

    /// <summary>A <c>.chr</c> is a TCHR whatever its class, with its flag byte. Near miss: a TACR for an Actor.</summary>
    [Fact]
    public void ACharacterFile_IsATchrWithItsFlag()
    {
        var hero = Template(Load(), "hero");

        Assert.Equal(TacticsTemplateRecords.CharacterRecordType, hero.RecordType);
        Assert.Equal("Actor", hero.Fields["Class"]);
        Assert.Equal((byte)0, hero.Fields["CharacterFlag"]);
    }

    /// <summary>
    ///     A trigger record per trigger, in its mission's order, its FormID the hash of the mission's path, its name and
    ///     the occurrence of that name, its conditions and actions with their bags. Near misses: the two
    ///     <c>Exit Grid On</c> sharing one id; <c>Always</c> as an action.
    /// </summary>
    [Fact]
    public void Triggers_AreRecordsOfTheirMission()
    {
        var records = Load();
        var mission = Mission(records);
        var triggers = records.GenericRecords
            .Where(record => record.RecordType == TacticsTriggerRecords.RecordType)
            .ToList();

        Assert.Equal(TriggerEditorIds, triggers.Select(trigger => trigger.EditorId));
        Assert.Equal(0x5A236E67u, triggers[0].FormId);
        Assert.Equal(0x5A2367DEu, triggers[1].FormId);
        Assert.Equal(0x5A151D3Au, triggers[2].FormId);
        Assert.All(triggers, trigger => Assert.Equal(mission.FormId, trigger.Fields[TacticsTriggerRecords.MissionField]));
        Assert.Equal(2, triggers[1].Fields[TacticsTriggerRecords.OrderField]);

        var first = triggers[0];
        Assert.Equal("Exit Grid On", first.FullName);
        Assert.Equal(0x3F80_0000u, first.Fields["Word1"]);
        Assert.Equal((byte)1, first.Fields["Byte2"]);
        Assert.Equal("Always", first.Fields["Condition1"]);
        Assert.Equal("Set Variable", first.Fields["Action1"]);
        Assert.Equal("CVAR_M01_DONE", first.Fields["Action1 / Variable"]);
        Assert.Equal("TRUE", first.Fields["Action1 / Value"]);
        Assert.False(first.Fields.ContainsKey("Condition2"));
        Assert.False(triggers[2].Fields.ContainsKey("Condition1"));
        Assert.False(triggers[2].Fields.ContainsKey("Action1"));
    }

    /// <summary>
    ///     A mission names the templates its entities were made from, each once ignoring case and separators, as first
    ///     stored, with how many entities name it; one no layer holds is listed too. Near miss: the raider's two
    ///     spellings as two templates.
    /// </summary>
    [Fact]
    public void AMission_NamesTheTemplatesItsEntitiesWereMadeFrom()
    {
        var mission = Mission(Load());

        Assert.Equal(TacticsRecordFixture.Raider, mission.Fields[TacticsRecordSource.TemplateField(1)]);
        Assert.Equal(2, mission.Fields["Template001" + TacticsRecordSource.TemplateCountSuffix]);
        Assert.Equal(TacticsRecordFixture.Missing, mission.Fields[TacticsRecordSource.TemplateField(2)]);
        Assert.Equal(1, mission.Fields["Template002Entities"]);
        Assert.False(mission.Fields.ContainsKey("Template003"));
        Assert.Equal(3, mission.Fields["Triggers"]);
    }

    /// <summary>
    ///     Two keys of one hash: the earlier in ordinal order ignoring case keeps it, the later steps to the next free
    ///     index and names the key it met, whatever order they come in. The pair collides at 0xFBA4BB
    ///     (tools/m10_collision.py). Near misses: the later key keeping the hash because it came first; a silent step.
    /// </summary>
    [Fact]
    public void ACollision_StepsTheLaterKeyAndNamesTheKeyItMet()
    {
        Assert.Equal(0xFBA4BBu, ClassicNameHash.Of(CollidingKeys[0], 24));
        Assert.Equal(0xFBA4BBu, ClassicNameHash.Of(CollidingKeys[1], 24));

        var assignment = TacticsRecordIds.Assign(TacticsRecordIds.TemplateDomain, CollidingKeys);

        Assert.Equal(0x59FBA4BBu, assignment.Ids[@"entities\t5044.ent"]);
        Assert.Equal(0x59FBA4BCu, assignment.Ids[@"entities\t537.ent"]);
        Assert.Equal(@"entities\t5044.ent", Assert.Single(assignment.CollidedWith).Value);
        Assert.Equal(assignment.Ids, TacticsRecordIds.Assign(TacticsRecordIds.TemplateDomain,
            Enumerable.Reverse(CollidingKeys)).Ids);
        Assert.Equal(@"campaigns\m.mis|Exit Grid On|2", TacticsRecordIds.TriggerKey(@"campaigns\m.mis", "Exit Grid On", 2));
    }

    /// <summary>
    ///     A record is drafted without its FormID and stamped with it once its domain is assigned: a stepped key's
    ///     record names the key it met in its last field, a record that kept its hash keeps the drafted fields, and a
    ///     trigger's mission goes first. Near misses: a silent step (no <c>IdCollidesWith</c>); the step's field before
    ///     the drafted ones; the mission field after them.
    /// </summary>
    [Fact]
    public void AStamp_GivesTheIdAndNamesTheKeyItMetLast()
    {
        var templateIds = TacticsRecordIds.Assign(TacticsRecordIds.TemplateDomain, CollidingKeys);
        var draft = new GenericEsmRecord
        {
            RecordType = TacticsTemplateRecords.EntityRecordType,
            Fields = new Dictionary<string, object?> { ["Path"] = CollidingKeys[0], ["Class"] = "Weapon" }
        };

        var stepped = TacticsRecordIds.Stamp(draft, CollidingKeys[0], templateIds);
        var kept = TacticsRecordIds.Stamp(draft, CollidingKeys[1], templateIds);

        Assert.Equal(0x59FBA4BCu, stepped.FormId);
        Assert.Equal(SteppedFields, stepped.Fields.Keys);
        Assert.Equal(CollidingKeys[1], stepped.Fields[TacticsRecordIds.CollisionField]);
        Assert.Equal(0x59FBA4BBu, kept.FormId);
        Assert.Same(draft.Fields, kept.Fields);

        var triggerKey = TacticsRecordIds.TriggerKey(MissionKey, "Exit Grid On", 1);
        var triggerDraft = new GenericEsmRecord
        {
            RecordType = TacticsTriggerRecords.RecordType,
            Fields = new Dictionary<string, object?> { ["Name"] = "Exit Grid On" }
        };
        var trigger = TacticsTriggerRecords.Stamp(triggerDraft, triggerKey, 0x5838066Au,
            TacticsRecordIds.Assign(TacticsRecordIds.TriggerDomain, [triggerKey]));

        Assert.Equal(0x5A236E67u, trigger.FormId);
        Assert.Equal(StampedTriggerFields, trigger.Fields.Keys);
        Assert.Equal(0x5838066Au, trigger.Fields[TacticsTriggerRecords.MissionField]);
    }

    /// <summary>
    ///     The Tactics table places missions and triggers under Quests &amp; Dialogue, actor templates and character
    ///     files under Characters and the other templates under World Objects; the tree's builder takes them out of the
    ///     catch-all. Near miss: an empty table, every type under "Other Records".
    /// </summary>
    [Fact]
    public void TheCategories_PlaceEveryTacticsType()
    {
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };

        Assert.Equal(
        [
            ("TMIS", "Quests & Dialogue", "Missions", "Quests & Dialogue"),
            ("TTRG", "Quests & Dialogue", "Triggers", "Quests & Dialogue"),
            ("TACR", "Characters", "Actor Templates", "Characters"),
            ("TCHR", "Characters", "Character Files", "Characters"),
            ("TENT", "World Objects", "Entity Templates", "World")
        ], ClassicRecordCategories.RowsFor(records)
            .Select(row => (row.RecordType, row.TreeCategory, row.TypeName, row.StatsCategory)));

        var byType = new Dictionary<string, IList>
        {
            ["TACR"] = new List<object> { new() },
            ["TENT"] = new List<object> { new() }
        };
        var groups = ClassicRecordCategories.TakeTreeGroups(records, "Characters", byType);
        Assert.Equal("Actor Templates", Assert.Single(groups).Name);
        Assert.False(byType.ContainsKey("TACR"));
        Assert.True(byType.ContainsKey("TENT"));
    }

    private static RecordCollection Load()
    {
        using var install = TacticsRecordFixture.CreateInstall();
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };
        TacticsRecordSource.Populate(install.Root, records, TestContext.Current.CancellationToken);
        return records;
    }

    private static int Count(RecordCollection records, string type)
    {
        return records.GenericRecords.Count(record => record.RecordType == type);
    }

    private static GenericEsmRecord Template(RecordCollection records, string editorId)
    {
        return Assert.Single(records.GenericRecords, record =>
            ClassicFormIdScheme.DomainOf(record.FormId) == TacticsRecordIds.TemplateDomain &&
            record.EditorId == editorId);
    }

    private static GenericEsmRecord Mission(RecordCollection records)
    {
        var mission = Assert.Single(records.GenericRecords,
            record => record.RecordType == TacticsRecordSource.MissionRecordType);
        Assert.Equal(MissionKey, mission.Fields["Path"]);
        return mission;
    }
}

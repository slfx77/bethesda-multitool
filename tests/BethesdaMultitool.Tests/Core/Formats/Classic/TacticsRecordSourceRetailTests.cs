using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of Fallout Tactics' records on the Steam install (TacticsRecordSource,
///     TAC-RECORDS-2), every number measured first by TestOutput/matrix-plan-20261116/TAC-RECORDS-2/tools (m03, m06,
///     m07, m08 and m09, read-only Python over the same layered mount: the loose <c>core</c> tree, then
///     <c>core\*.bos</c> by name).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TacticsRecordSourceRetailTests
{
    private static readonly string[] EnhancerStems = ["doctorsBag", "fieldMedicKit", "firstAidKit", "paramedicsBag"];

    /// <summary>
    ///     116 missions, 1,331 triggers, and the 1,537 templates the mount resolves (531 actor templates, 39 character
    ///     files, 967 other entity templates), every FormID distinct and none stepped. Near misses: 128 missions or
    ///     1,644 templates (each layer walked apart); 1,533 templates (the four wide-named loose files refused); 1,310
    ///     triggers (the count over the 103 archived missions alone).
    /// </summary>
    [Fact]
    public void TheSteamInstall_HasItsRecords()
    {
        var records = Load();

        Assert.Equal(116, Count(records, TacticsRecordSource.MissionRecordType));
        Assert.Equal(1_331, Count(records, TacticsTriggerRecords.RecordType));
        Assert.Equal(531, Count(records, TacticsTemplateRecords.ActorRecordType));
        Assert.Equal(39, Count(records, TacticsTemplateRecords.CharacterRecordType));
        Assert.Equal(967, Count(records, TacticsTemplateRecords.EntityRecordType));
        Assert.Equal(2_984, records.GenericRecords.Count);
        Assert.Equal(records.GenericRecords.Count, records.GenericRecords.Select(record => record.FormId).Distinct().Count());
        Assert.DoesNotContain(records.GenericRecords,
            record => record.Fields.ContainsKey(TacticsRecordIds.CollisionField));
        Assert.All(ClassicRecordCategories.RowsFor(records),
            row => Assert.True(Count(records, row.RecordType) > 0, row.RecordType));
    }

    /// <summary>
    ///     The 107 loose templates of the 1.27 patch override their archived copies, the four enhancer kits among them
    ///     read whole though their type name and one property name are wide. Near miss: the archived copies' classes.
    /// </summary>
    [Fact]
    public void TheLooseTemplates_OverrideTheArchive()
    {
        var templates = Load().GenericRecords
            .Where(record => ClassicFormIdScheme.DomainOf(record.FormId) == TacticsRecordIds.TemplateDomain)
            .ToList();

        Assert.Equal(107, templates.Count(record => record.Fields.GetValueOrDefault("Overrides") is "entities_0.bos"));
        foreach (var stem in EnhancerStems)
        {
            var kit = Assert.Single(templates, record => record.EditorId == stem);
            Assert.Equal("SkillConsumable", kit.Fields["Class"]);
            Assert.Equal("core", kit.Fields["Layer"]);
        }
    }

    /// <summary>
    ///     The triggers' first stored lists are their actions and the second their conditions: 3,495 actions of 50
    ///     classes, 1,669 conditions of 16, no class in both, 143 triggers with neither; +4 holds 1.0's bits on 1,292.
    ///     Near miss: the lists the other way round (Always among the actions).
    /// </summary>
    [Fact]
    public void TheTriggers_HoldTheirConditionsAndActions()
    {
        var triggers = Load().GenericRecords
            .Where(record => record.RecordType == TacticsTriggerRecords.RecordType)
            .ToList();

        var actions = Classes(triggers, TacticsTriggerRecords.ActionPrefix);
        var conditions = Classes(triggers, TacticsTriggerRecords.ConditionPrefix);

        Assert.Equal(3_495, actions.Count);
        Assert.Equal(1_669, conditions.Count);
        Assert.Equal(50, actions.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(16, conditions.Distinct(StringComparer.Ordinal).Count());
        Assert.Empty(actions.Intersect(conditions, StringComparer.Ordinal));
        Assert.Contains("Always", conditions);
        Assert.Contains("Set Variable", actions);
        Assert.Equal(143, triggers.Count(trigger =>
            !trigger.Fields.ContainsKey("Action1") && !trigger.Fields.ContainsKey("Condition1")));
        Assert.Equal(1_292, triggers.Count(trigger => trigger.Fields["Word1"] is 0x3F80_0000u));
    }

    /// <summary>
    ///     21,813 of the missions' entities name a template by <c>EntPath</c>, 21,721 of them one the mount holds; of
    ///     the templates' 3,464 embedded entities 2,232 name their own template, 2,226 one the mount holds.
    /// </summary>
    [Fact]
    public void TheMissionsAndTemplates_NameTheirTemplates()
    {
        var records = Load();
        var paths = records.GenericRecords
            .Where(record => ClassicFormIdScheme.DomainOf(record.FormId) == TacticsRecordIds.TemplateDomain)
            .Select(record => (string)record.Fields["Path"]!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var named = 0;
        var held = 0;
        foreach (var mission in records.GenericRecords.Where(r => r.RecordType == TacticsRecordSource.MissionRecordType))
        {
            for (var number = 1; mission.Fields.GetValueOrDefault(TacticsRecordSource.TemplateField(number)) is string stored; number++)
            {
                var count = (int)mission.Fields[TacticsRecordSource.TemplateField(number) + TacticsRecordSource.TemplateCountSuffix]!;
                named += count;
                if (paths.Contains(stored.Replace('/', '\\')))
                {
                    held += count;
                }
            }
        }

        Assert.Equal(21_813, named);
        Assert.Equal(21_721, held);

        var embedded = 0;
        var withPath = 0;
        var resolved = 0;
        foreach (var template in records.GenericRecords.Where(r =>
                     ClassicFormIdScheme.DomainOf(r.FormId) == TacticsRecordIds.TemplateDomain))
        {
            foreach (var (key, value) in template.Fields)
            {
                if (value is not TacticsEntityReference)
                {
                    continue;
                }

                embedded++;
                if (template.Fields.GetValueOrDefault(key + TacticsPropertyFields.Separator + "EntPath") is string path)
                {
                    withPath++;
                    resolved += paths.Contains(path.Replace('/', '\\')) ? 1 : 0;
                }
            }
        }

        Assert.Equal(3_464, embedded);
        Assert.Equal(2_232, withPath);
        Assert.Equal(2_226, resolved);
    }

    private static RecordCollection Load()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };
        TacticsRecordSource.Populate(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(core))!, records,
            TestContext.Current.CancellationToken);
        return records;
    }

    private static int Count(RecordCollection records, string type)
    {
        return records.GenericRecords.Count(record => record.RecordType == type);
    }

    private static List<string> Classes(IEnumerable<GenericEsmRecord> triggers, string prefix)
    {
        var classes = new List<string>();
        foreach (var trigger in triggers)
        {
            for (var number = 1;
                 trigger.Fields.GetValueOrDefault(TacticsTriggerRecords.ObjectKey(prefix, number)) is string name;
                 number++)
            {
                classes.Add(name);
            }
        }

        return classes;
    }
}

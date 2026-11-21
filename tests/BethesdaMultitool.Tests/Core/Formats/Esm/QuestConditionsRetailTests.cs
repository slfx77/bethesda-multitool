using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-CONDITIONS-GUI, retail (<c>RUN_BUCKET_B=1</c>): the New Vegas masters' quest conditions as the typed parse
///     reads them for the Records panel, PC (the installed master), Xbox 360 and PS3 (the 2010 finals, big-endian).
///     The pinned numbers come from the package's own reader (tools/qust_conditions.py: one bounded pass over each
///     master's QUST group, scoping every CTDA by the generated schema; measure/fnv-pc.txt, fnv-x360.txt,
///     fnv-ps3.txt), not from the code under test: the quest's own conditions (before the first INDX or QOBJ), the
///     QSTA targets and the targets' conditions, summed over every quest. What only real data pins: the typed parse's
///     scope routing (QuestConditionScope) on 436 and 431 quests, the big-endian CTDA and QSTA of the console masters,
///     and vDialogueEDE's QSTA flag byte at offset 4.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class QuestConditionsRetailTests
{
    private const string Pc = "pc";
    private const string Xbox360 = "x360";
    private const string Ps3 = "ps3";
    private const uint EdeMyLove = 0x001572E8;
    private const uint Lorenzo = 0x000A41DB;

    private static readonly uint[] EdeOwnSpeakers = [0x0010C769, 0x001694E0, 0x001694E2];

    /// <summary>
    ///     Every quest's own conditions, targets and target conditions summed, and vDialogueEDE ("ED-E My Love") in
    ///     the Quest view: "Conditions, 3" first, its three GetIsID one OR line, 11 target rows, objectives 13 and 15
    ///     pointing at HVKnightEDERef with "Compass Marker Ignores Locks". Near misses: the CTDA after a QSTA given to
    ///     the quest (own 1,475 on PC), the QSTA Form ID read little-endian on a console master (no target named
    ///     HVKnightEDERef), the flag read from byte 5.
    /// </summary>
    [Theory]
    [InlineData(Pc, 246, 1469, 1229)]
    [InlineData(Xbox360, 246, 1442, 1147)]
    [InlineData(Ps3, 246, 1446, 1160)]
    public async Task New_vegas_quest_conditions_read_as_measured(string master, int own, int targets,
        int targetConditions)
    {
        var path = master switch
        {
            Pc => RealAssetPaths.Masters.FalloutNv(),
            Xbox360 => RealAssetPaths.NewVegasBuilds.X360Final2010(),
            _ => RealAssetPaths.NewVegasBuilds.Ps3Final2010()
        };
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"FalloutNV.esm ({master})"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        Assert.Equal(BethesdaGame.FalloutNewVegas, records.Game);
        var quests = records.Quests;
        var allTargets = quests.SelectMany(quest => quest.Objectives).SelectMany(objective => objective.Targets)
            .ToList();

        Assert.Equal(own, quests.Sum(quest => quest.Conditions.Count));
        Assert.Equal(targets, allTargets.Count);
        Assert.Equal(targetConditions, allTargets.Sum(target => target.Conditions.Count));

        var ede = Assert.Single(quests, quest => quest.FormId == EdeMyLove);
        Assert.Equal(EdeOwnSpeakers, ede.Conditions.Select(condition => condition.Parameter1).ToArray());
        Assert.All(ede.Conditions, condition => Assert.True(condition.IsOr));
        var lorenzo = ede.Objectives.Where(objective => objective.Index is 13 or 15)
            .Select(objective => Assert.Single(objective.Targets)).ToList();
        Assert.Equal(2, lorenzo.Count);
        Assert.All(lorenzo, target => Assert.Equal(Lorenzo, target.TargetFormId));
        Assert.All(lorenzo, target => Assert.Equal((byte)0x01, target.Flags));

        var source = QuestSummaryBuilder.TrySource(ede, records.Game, result.Resolver);
        Assert.NotNull(source);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var context = new ResponseWhenContext(records.Game, result.Resolver,
            ConditionDisplayContext.From(records, result.Resolver), strings, null, null);
        var summary = QuestSummaryBuilder.Build(source, context, [], null);

        Assert.Equal("Conditions, 3", summary.Rows[0].ToString());
        Assert.Equal(QuestViewRowKind.Conditions, summary.Rows[1].Kind);
        Assert.Single(summary.Rows[1].When);
        Assert.Equal(11, summary.Rows.Count(row => row.Kind == QuestViewRowKind.ObjectiveTarget));
        Assert.Equal(2, summary.Rows.Count(row => row.FlagText == "Compass Marker Ignores Locks"));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{master}: {summary.Rows[1]}; {quests.Count} quests, own {own}, targets {targets}");
    }
}

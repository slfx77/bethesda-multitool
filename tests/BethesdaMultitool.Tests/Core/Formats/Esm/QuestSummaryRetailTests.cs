using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     P3-4 QUEST-VIEW, retail: the Quest view of two masters' quests, read as the Records tab reads them (the typed
///     QuestRecord of New Vegas, the schema QUST of Oblivion re-read through its stored subrecords). The expected
///     numbers were measured by the package's logs/stage_script_commands.py (one bounded pass over each master:
///     logs/fnv-stage-commands.txt, logs/ob-stage-commands.txt) and by the design (DESIGN-P3 4.4, 9.4,
///     design/p3/ob-mq01-stages.txt). The topic count is the Quest picker's and is bounded, not pinned: at least the
///     9 topics measured with responses naming the quest, at most the 24 DIAL that name it.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class QuestSummaryRetailTests
{
    private static readonly string[] Stage10WhatItDoes = ["shows objective 10"];
    private static readonly int[] Mq01Stage10Conditions = [0, 1, 1];

    /// <summary>
    ///     FalloutNV.esm VES34Vault, Hard Luck Blues: 9 stages, stage 10 "shows objective 10", stage 80 "Fail Quest",
    ///     4 objectives, 3 speakers, the topic count within its bounds. Near misses: the comment line of stage 50 read,
    ///     the topic count of the raw DIAL scan (24 with 16 empty).
    /// </summary>
    [Fact]
    public async Task Hard_luck_blues_reads_as_measured()
    {
        var path = RealAssetPaths.Masters.FalloutNv();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var quest = Assert.Single(records.Quests, candidate => candidate.EditorId == "VES34Vault");
        var summary = Summary(records, result.Resolver, quest, quest.FormId);

        Assert.Equal(9, summary.Stages.Count);
        Assert.Equal(Stage10WhatItDoes, summary.Stages[0].Entries[0].WhatItDoes.ToArray());
        Assert.Empty(summary.Stages.Single(stage => stage.Index == 50).Entries[0].WhatItDoes);
        Assert.Equal("Fail Quest",
            Assert.Single(summary.Stages.Single(stage => stage.Index == 80).Entries[0].FlagWords).Text);
        Assert.Equal(4, summary.Objectives.Count);
        Assert.Equal(3, summary.Speakers.Count);
        Assert.True(summary.TopicCount is >= 9 and <= 24, $"VES34Vault: {summary.TopicCount} topics");
        var names = string.Join(", ", summary.Speakers.Select(speaker => speaker.Name));
        TestContext.Current.TestOutputHelper?.WriteLine($"VES34Vault: {summary.TopicCount} topics; speakers {names}");
    }

    /// <summary>
    ///     Oblivion.esm MQ01, the Tutorial: 43 stages, 15 of them with two or more log entries; stage 10's three
    ///     entries hold 0, 1 and 1 conditions; no Objectives section (Oblivion's QUST has none). Near misses: one row
    ///     per stage (no stage with two entries), the conditions of a stage given to its first entry.
    /// </summary>
    [Fact]
    public async Task Tutorial_reads_as_measured()
    {
        var path = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));

        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var record = Assert.Single(records.GenericRecords,
            candidate => candidate.RecordType == "QUST" && candidate.EditorId == "MQ01");
        var summary = Summary(records, result.Resolver, record, record.FormId);

        Assert.Equal(43, summary.Stages.Count);
        Assert.Equal(15, summary.Stages.Count(stage => stage.Entries.Count >= 2));
        var stage10 = summary.Stages.Single(stage => stage.Index == 10);
        Assert.Equal(Mq01Stage10Conditions, stage10.Entries.Select(entry => entry.Conditions.Count).ToArray());
        Assert.Empty(summary.Objectives);
        Assert.DoesNotContain(summary.Rows, row => row.Kind == QuestViewRowKind.Objective);
    }

    private static QuestSummary Summary(RecordCollection records, FormIdResolver resolver, object record,
        uint formId)
    {
        var source = QuestSummaryBuilder.TrySource(record, records.Game, resolver);
        Assert.NotNull(source);
        var tree = records.DialogueTree;
        Assert.NotNull(tree);
        var group = DialogueQuestTopicIndex.Build(tree, records.Game).Find(formId);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var context = new ResponseWhenContext(records.Game, resolver, ConditionDisplayContext.From(records, resolver),
            strings, null, null);
        return QuestSummaryBuilder.Build(source, context, QuestSummaryBuilder.SpeakersOf(source, group),
            group?.Topics.Count);
    }
}

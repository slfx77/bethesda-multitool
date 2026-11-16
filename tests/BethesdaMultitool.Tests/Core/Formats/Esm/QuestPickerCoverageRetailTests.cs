using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-BROWSE, retail: what the Quest picker reaches. Oblivion, Fallout 3 and New Vegas INFO records each carry
///     their own quest (QSTI is required), so every line sits under a quest node or under Unassigned Topics. A
///     Fallout 4 line has no quest field and takes its topic's DIAL QNAM, so the lines attached to a quest's topics
///     are exactly the lines under quest nodes. The counts it writes are the matrix's numbers.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class QuestPickerCoverageRetailTests
{
    [Theory]
    [InlineData("FalloutNV")]
    [InlineData("Fallout3")]
    [InlineData("Oblivion")]
    [InlineData("Fallout4")]
    public async Task The_quest_picker_reaches_every_line_its_quest_owns(string master)
    {
        var path = master switch
        {
            "FalloutNV" => RealAssetPaths.Masters.FalloutNv(),
            "Fallout3" => RealAssetPaths.Masters.Fallout3(),
            "Oblivion" => RealAssetPaths.Masters.Oblivion(),
            _ => RealAssetPaths.Masters.Fallout4()
        };
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"{master}.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var tree = records.DialogueTree;
        Assert.NotNull(tree);

        var coverage = DialogueQuestTopicIndex.Build(tree, records.Game).MeasureCoverage(tree);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{master}: {coverage.QuestsListed:N0} quests listed ({coverage.QuestsWithoutTreeNode:N0} only through "
            + $"their lines), {coverage.SharedTopics:N0} topics under two or more quests; {coverage.Lines:N0} lines: "
            + $"{coverage.LinesUnderQuests:N0} under a quest node, {coverage.LinesUnassignedOnly:N0} only under "
            + $"Unassigned Topics, {coverage.LinesInNoNode:N0} in no node.");

        if (master == "Fallout4")
        {
            // Near miss: the Skyrim-only rule of b4cbe9e20 puts no Fallout 4 line under a quest node.
            var attached = tree.QuestTrees.Values
                .SelectMany(quest => quest.Topics)
                .Where(topic => topic.TopicFormId != 0 && topic.Topic?.FormId == topic.TopicFormId)
                .Sum(topic => topic.InfoChain.Count(info => info.Info.TopicFormId == topic.TopicFormId));
            Assert.True(attached > 0, "No Fallout 4 line is attached to a topic of a quest node.");
            Assert.Equal(attached, coverage.LinesUnderQuests);
        }
        else
        {
            // The prediction from the required INFO QSTI: no line falls outside the picker.
            Assert.Equal(0, coverage.LinesInNoNode);
        }
    }
}

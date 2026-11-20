using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER C): story order is the Dialogue tab's only; the GECK dialogue tree report keeps
///     the stored order. Heirloom's three responses (StoryOrderFixtures), whose story order would be 0x2E91, 0x2E5A,
///     0x2E56. A pin of what does NOT change: it passes on today's code too, and fails if the report ever takes the
///     tab's order.
/// </summary>
public sealed class GeckDialogueTreeStoredOrderTests
{
    /// <summary>The report lists 0x2E56, 0x2E5A, 0x2E91 as stored. Near miss: "Took my flagon" first.</summary>
    [Fact]
    public void The_dialogue_tree_report_keeps_the_stored_order()
    {
        var tree = new DialogueTreeResult();
        tree.QuestTrees[StoryOrderFixtures.Flagon] = new QuestDialogueNode
        {
            QuestFormId = StoryOrderFixtures.Flagon,
            QuestName = "Newheim's Flagon",
            Topics = [StoryOrderFixtures.Topic(StoryOrderFixtures.Heirloom())]
        };

        var report = GeckDialogueWriter.GenerateDialogueTreeReport(tree, FormIdResolver.Empty, BethesdaGame.Oblivion);

        var thanks = report.IndexOf(StoryOrderFixtures.Thanks, StringComparison.Ordinal);
        var gotIt = report.IndexOf(StoryOrderFixtures.GotIt, StringComparison.Ordinal);
        var tookIt = report.IndexOf(StoryOrderFixtures.TookIt, StringComparison.Ordinal);
        Assert.True(thanks >= 0 && gotIt >= 0 && tookIt >= 0, report);
        Assert.True(thanks < gotIt && gotIt < tookIt, report);
        Assert.DoesNotContain("in the file.", report, StringComparison.Ordinal);
    }
}

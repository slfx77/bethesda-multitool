using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-FO3, retail (RUN_BUCKET_B=1): story order on the installed Fallout3.esm, each topic under its quest as the
///     Dialogue tab's quest view shows it (FilterInfoChain with the quest, strict). Every stored order, speaker and
///     story order here was printed by STORY-MW/tools/tes4_story_print.py (STORY-FO3/measure/fo3_story_print.txt), a
///     reader that mirrors the app's Fallout 3 speaker (DialogueConditionParser: ANAM, else the first positive GetIsID
///     on the subject; then RecordParser's topic, sibling and quest speaker passes) and the staged C#: they are
///     PREDICTIONS until this runs.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout3StoryOrderRetailTests
{
    private static readonly uint[] BettyStored = [0x000C802D, 0x000C802E, 0x000C802F, 0x000C8030];
    private static readonly uint[] BettyStory = [0x000C8030, 0x000C802F, 0x000C802E, 0x000C802D];

    private static readonly uint[] GreetingStored =
    [
        0x00046BAA, 0x00014F7E, 0x0009296A, 0x0009296B, 0x0009296C, 0x0009296D, 0x000426FB, 0x0004839E, 0x000426FC
    ];

    private static readonly uint[] GreetingSpeakers =
    [
        0x000156AA, 0x00014F82, 0x00014F82, 0x00014F82, 0x000500B8, 0x000500B8, 0x000156CC, 0x000156CC, 0x000156CC
    ];

    private static readonly uint[] GreetingStory =
    [
        0x00046BAA, 0x00014F7E, 0x0009296A, 0x0009296B, 0x0009296D, 0x0009296C, 0x000426FB, 0x0004839E, 0x000426FC
    ];

    /// <summary>
    ///     MQ04BettyTLReminder 0x000C8027 (Betty at stages 45, 35, 25, 15): 15, 25, 35, 45. Near miss: the stored
    ///     order.
    /// </summary>
    [Fact]
    public async Task Bettys_reminders_read_earliest_first()
    {
        var (stored, story) = await ArrangeAsync(0x000C8027, 0x000C802D);

        Assert.Equal(BettyStored, Ids(stored.Nodes));
        Assert.All(stored.Nodes, node => Assert.Equal((uint?)0x0002449Cu, node.Info.SpeakerFormId));
        Assert.Equal(BettyStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     GREETING 0x000000C8 under MQ03: only the two Vault 112 Robobrain lines of 0x000500B8 (stages 70, 65) swap;
    ///     every line without a key stays where stored. Near miss: Revision 1's order, Doctor Li's 0x000426FC (no key)
    ///     moved first.
    /// </summary>
    [Fact]
    public async Task Greeting_under_mq03_swaps_only_two_lines()
    {
        var (stored, story) = await ArrangeAsync(0x000000C8, 0x0009296C);

        Assert.Equal(GreetingStored, Ids(stored.Nodes));
        Assert.Equal(GreetingSpeakers, stored.Nodes.Select(node => node.Info.SpeakerFormId ?? 0));
        Assert.Equal(GreetingStory, Ids(story.Nodes));
        Assert.NotEqual(0x000426FCu, story.Nodes[0].Info.FormId);

        // The two that swap, told apart by their Details lines (second fix list D2, A1): rows 5 and 6 name their
        // places in GREETING's whole chain of 2,542 (STORY-FO3/measure/fo3_story_print.txt).
        var plan = ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(),
            ResponseOrderSource.StoredPlugin, id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"),
            _ => ResponseWhen.None, null, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
            game: BethesdaGame.Fallout3, story: story);
        Assert.Equal("1332nd of 2542 in the file.", plan.Rows[4].TestOrderText);
        Assert.Equal("1331st of 2542 in the file.", plan.Rows[5].TestOrderText);
    }

    /// <summary>
    ///     Every (topic, quest) unit of two or more responses, as the quest view shows it: the units, the keyed ones
    ///     and the ones the rule changes, exact both ways against the prediction (2,590; 281; 64; the design's M.5).
    /// </summary>
    [Fact]
    public async Task The_census_matches_the_prediction()
    {
        var records = await RecordsAsync();
        var scales = QuestStageScales.Read(records);
        var units = 0;
        var keyed = 0;
        var changed = 0;
        foreach (var topic in Topics(records).Values.DistinctBy(topic => topic.TopicFormId))
        {
            foreach (var quest in topic.InfoChain.Select(node => node.Info.QuestFormId).Distinct())
            {
                var shown = topic.InfoChain.Where(node => node.Info.QuestFormId == quest).ToList();
                if (shown.Count < 2)
                {
                    continue;
                }

                units++;
                var story = DialogueStoryChain.Arrange(new DialogueStoredChain(shown), scales, BethesdaGame.Fallout3);
                keyed += story.Arranged ? 1 : 0;
                changed += story.StoredPositions.Select((position, row) => position != row).Any(moved => moved)
                    ? 1
                    : 0;
            }
        }

        var report = string.Format(CultureInfo.InvariantCulture,
            "units {0} (predicted 2590), keyed {1} (predicted 281), changed {2} (predicted 64)", units, keyed,
            changed);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(units == 2590 && keyed == 281 && changed == 64, report);
    }

    private static async Task<(DialogueStoredChain Stored, DialogueStoryChain Story)> ArrangeAsync(uint topicId,
        uint storedMember)
    {
        var records = await RecordsAsync();
        var topic = Topics(records)[topicId];
        var quest = topic.InfoChain.Single(node => node.Info.FormId == storedMember).Info.QuestFormId;
        var stored = new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(topic, quest, null,
            BethesdaGame.Fallout3, strictQuestFilter: true), topic, topic.InfoChain);
        return (stored, DialogueStoryChain.Arrange(stored, QuestStageScales.Read(records), BethesdaGame.Fallout3));
    }

    private static async Task<RecordCollection> RecordsAsync()
    {
        var path = RealAssetPaths.Masters.Fallout3();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout3.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static Dictionary<uint, TopicDialogueNode> Topics(RecordCollection records) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(records.DialogueTree!);

    private static uint[] Ids(IEnumerable<InfoDialogueNode> nodes) => [.. nodes.Select(node => node.Info.FormId)];
}

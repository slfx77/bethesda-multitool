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
///     STORY-OB, retail (RUN_BUCKET_B=1): story order on the installed Oblivion.esm, each topic under its quest as the
///     Dialogue tab's quest view shows it (FilterInfoChain with the quest, strict). Every stored order, speaker and
///     story order here was printed by STORY-OB/tools/ob_story_print.py (STORY-OB/measure/ob_story_print.txt), a reader
///     that mirrors the app's speaker rule (OblivionDialogueExtractor.ParseCondition) and the staged C#: they are
///     PREDICTIONS until this runs. The counts differ from the design's (919 keyed units, 624 changed) by the 72 CTDT
///     subrecords of Oblivion.esm, which the design's script read as conditions and the app does not.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionStoryOrderRetailTests
{
    private static readonly uint[] HeirloomStored = [0x00002E56, 0x00002E5A, 0x00002E91];
    private static readonly uint[] HeirloomStory = [0x00002E91, 0x00002E5A, 0x00002E56];

    private static readonly uint[] FromTheDeadStored =
    [
        0x0001E7E6, 0x0001D038, 0x0001E83D, 0x0001D031, 0x0001D032, 0x0001D036, 0x0001D043, 0x0001D0B2, 0x0001CE03,
        0x0001D0B3
    ];

    private static readonly uint[] FromTheDeadSpeakers =
    [
        0x0001FC54, 0x0001FC54, 0x00015E9E, 0x00015E9E, 0x00015E9E, 0x00015E9E, 0x00015EA4, 0x00015EA4, 0x00015EA4,
        0x00015EA4
    ];

    private static readonly uint[] FromTheDeadStory =
    [
        0x0001D038, 0x0001E7E6, 0x0001D036, 0x0001D032, 0x0001D031, 0x0001E83D, 0x0001D0B3, 0x0001CE03, 0x0001D0B2,
        0x0001D043
    ];

    private static readonly uint[] GoodbyeStored =
        [0x00084B3E, 0x00084B3F, 0x00084B40, 0x00084B41, 0x00084B42, 0x00084B45, 0x00084B46];

    private static readonly uint[] GoodbyeStory =
        [0x00084B40, 0x00084B3F, 0x00084B3E, 0x00084B46, 0x00084B45, 0x00084B42, 0x00084B41];

    private static readonly uint[] ErthorStored =
        [0x0002D926, 0x0002D929, 0x0004B8E7, 0x0002D6E8, 0x0002D6E9, 0x0001C1B1, 0x0001C1B2];

    private static readonly uint[] ErthorStory =
        [0x0002D6E9, 0x0002D929, 0x0002D6E8, 0x0004B8E7, 0x0002D926, 0x0001C1B1, 0x0001C1B2];

    private static readonly uint[] LexStored = [0x000352A7, 0x000355D2, 0x000355D3];
    private static readonly uint[] LexSpeakers = [0x0003529A, 0x0003486E, 0x0003529A];

    /// <summary>
    ///     The owner's example, Heirloom 0x00035680 (Newheim the Portly): 0x2E91, 0x2E5A, 0x2E56. Near miss: the
    ///     stored 0x2E56 first.
    /// </summary>
    [Fact]
    public async Task Heirloom_reads_in_story_order()
    {
        var (stored, story) = await ArrangeAsync(0x00035680, 0x00002E56);

        Assert.Equal(HeirloomStored, Ids(stored.Nodes));
        Assert.Equal(HeirloomStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     "Taken from the Dead" 0x0001CEF8 under MS29: three speakers (Agarmir, Thoronir, Jensine), each ordered in
    ///     its own places. Near miss: Revision 1's regrouping, 0x1D0B3 first.
    /// </summary>
    [Fact]
    public async Task Taken_from_the_dead_orders_each_speaker_in_place()
    {
        var (stored, story) = await ArrangeAsync(0x0001CEF8, 0x0001E7E6);

        Assert.Equal(FromTheDeadStored, Ids(stored.Nodes));
        Assert.Equal(FromTheDeadSpeakers, stored.Nodes.Select(node => node.Info.SpeakerFormId ?? 0));
        Assert.Equal(FromTheDeadStory, Ids(story.Nodes));
        Assert.NotEqual(0x0001D0B3u, story.Nodes[0].Info.FormId);
    }

    /// <summary>
    ///     GOODBYE 0x000000D4 under MS16 (Guilbert and Reynald Jemane): each brother reversed in his own places. Near
    ///     miss: regrouped, 0x84B46 first.
    /// </summary>
    [Fact]
    public async Task Goodbye_under_ms16_orders_each_brother_in_place()
    {
        var (stored, story) = await ArrangeAsync(0x000000D4, 0x00084B3E);

        Assert.Equal(GoodbyeStored, Ids(stored.Nodes));
        Assert.Equal(GoodbyeStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     Erthor 0x0002D28C under MG01Destruct: Sulinus's "Rescued him yourself" (0x2D926: GetStage >= 80 and
    ///     GetStageDone(30) == 0) keys 80 and goes after his stage-40 line; Adrienne's two lines swap in her places.
    ///     Near miss: 0x2D926 Impossible (Revision 1's GetStageDone reading). Its order alone cannot tell (a keyless
    ///     line stored before the keyed ones goes last too), so the key is asserted.
    /// </summary>
    [Fact]
    public async Task Erthor_keys_rescued_him_yourself_at_eighty()
    {
        var (stored, story) = await ArrangeAsync(0x0002D28C, 0x0002D926);
        var rescued = stored.Nodes[0].Info;
        var scale = QuestStageScales.Read(await RecordsAsync()).For(rescued.QuestFormId);

        Assert.Equal(ErthorStored, Ids(stored.Nodes));
        Assert.Equal(new StageKey(StageKeyStatus.Key, 80),
            StageKey.For(rescued, rescued.QuestFormId, scale, BethesdaGame.Oblivion));
        Assert.Equal(ErthorStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     "Lex to Myvryna" 0x00035297 under TG03Elven, a scripted exchange (Myvryna, Lex, Myvryna, all at stage 70),
    ///     reads as stored. Near miss: Revision 1's 1, 3, 2.
    /// </summary>
    [Fact]
    public async Task Lex_to_myvryna_reads_as_stored()
    {
        var (stored, story) = await ArrangeAsync(0x00035297, 0x000352A7);

        Assert.Equal(LexStored, Ids(stored.Nodes));
        Assert.Equal(LexSpeakers, stored.Nodes.Select(node => node.Info.SpeakerFormId ?? 0));
        Assert.Equal(LexStored, Ids(story.Nodes));
    }

    /// <summary>
    ///     The known miss the package states: GREETING 0x000000C8 under SE12 shows Haskill's "At this time, you have
    ///     enough to go on" (0x00078975, no stage test, stored after his staged lines) first, though it is met
    ///     mid-quest (DIALOGUE-STORY-ORDER M.5, N1). Pinned so a change of Oblivion's inner order is seen.
    /// </summary>
    [Fact]
    public async Task Greeting_under_se12_shows_the_known_miss_first()
    {
        var (_, story) = await ArrangeAsync(0x000000C8, 0x00016CFD);

        Assert.Equal(0x00078975u, story.Nodes[0].Info.FormId);
    }

    /// <summary>
    ///     The Details line under a strict quest filter names the place in GREETING's whole chain of 3,743 (second fix
    ///     list A1; STORY-OB/measure/ob_whole_print.txt): row 1, 0x00078975, is the topic's 679th; row 2, 0x00016CFD,
    ///     its 6th. Near miss: the places among the eight shown, "6th of 8" and "1st of 8".
    /// </summary>
    [Fact]
    public async Task Greeting_under_se12_names_the_place_in_the_whole_topic()
    {
        var (_, story) = await ArrangeAsync(0x000000C8, 0x00016CFD);

        var plan = ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(),
            ResponseOrderSource.StoredPlugin, id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"),
            _ => ResponseWhen.None, null, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
            game: BethesdaGame.Oblivion, story: story);

        Assert.Equal(3743, story.Source.WholeCount);
        Assert.Equal("679th of 3743 in the file.", plan.Rows[0].TestOrderText);
        Assert.Equal("6th of 3743 in the file.", plan.Rows[1].TestOrderText);
        Assert.NotEqual("6th of 8 in the file.", plan.Rows[0].TestOrderText);
    }

    /// <summary>
    ///     Every (topic, quest) unit of two or more responses, as the quest view shows it: the units, the keyed ones
    ///     and the ones the rule changes, exact both ways against the prediction (1,915; 918; 622), with the report.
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
                var story = DialogueStoryChain.Arrange(new DialogueStoredChain(shown), scales, BethesdaGame.Oblivion);
                keyed += story.Arranged ? 1 : 0;
                changed += story.StoredPositions.Select((position, row) => position != row).Any(moved => moved)
                    ? 1
                    : 0;
            }
        }

        var report = string.Format(CultureInfo.InvariantCulture,
            "units {0} (predicted 1915), keyed {1} (predicted 918), changed {2} (predicted 622)", units, keyed,
            changed);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(units == 1915 && keyed == 918 && changed == 622, report);
    }

    private static async Task<(DialogueStoredChain Stored, DialogueStoryChain Story)> ArrangeAsync(uint topicId,
        uint storedFirst)
    {
        var records = await RecordsAsync();
        var topic = Topics(records)[topicId];
        var quest = topic.InfoChain.Single(node => node.Info.FormId == storedFirst).Info.QuestFormId;
        var stored = new DialogueStoredChain(DialogueViewerHelper.FilterInfoChain(topic, quest, null,
            BethesdaGame.Oblivion, strictQuestFilter: true), topic, topic.InfoChain);
        return (stored, DialogueStoryChain.Arrange(stored, QuestStageScales.Read(records), BethesdaGame.Oblivion));
    }

    private static async Task<RecordCollection> RecordsAsync()
    {
        var path = RealAssetPaths.Masters.Oblivion();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static Dictionary<uint, TopicDialogueNode> Topics(RecordCollection records) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(records.DialogueTree!);

    private static uint[] Ids(IEnumerable<InfoDialogueNode> nodes) => [.. nodes.Select(node => node.Info.FormId)];
}

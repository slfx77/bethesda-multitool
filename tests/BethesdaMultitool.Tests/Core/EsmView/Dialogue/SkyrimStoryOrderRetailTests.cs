using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-SK, retail (RUN_BUCKET_B=1): story order on the installed ORIGINAL Skyrim.esm loaded alone (its QUST
///     records at form versions 25 to 43, STORY-SK/measure/sk_form_versions.txt). Every stored order, speaker and story
///     order here was printed by STORY-MW/tools/tes4_story_print.py (STORY-SK/measure/sk_story_print.txt), a reader
///     that mirrors the app's Skyrim speaker (SkyrimDialogueExtractor: the first positive GetIsID or ANAM in the
///     record's order), the topic's QNAM as the quest and the staged C#: they are PREDICTIONS until this runs.
///     It reads the parse (RealAssetEsmCache's RecordCollection); the GUI reads Skyrim through the load-order selection
///     view, whose records are rebased clones and whose dialogue tree SelectedDialogueViewBuilder rebuilds:
///     <see cref="The_window_route_reads_story_order_and_the_files_places" /> builds that view as the window does
///     (STORY-SK-WINDOW; LOOK steps 2 and 8 still show it in the window).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class SkyrimStoryOrderRetailTests
{
    private static readonly uint[] DragonrendStored = [0x0003FA3F, 0x00055981, 0x0003FA40];
    private static readonly uint[] DragonrendStory = [0x0003FA40, 0x00055981, 0x0003FA3F];
    private static readonly uint[] DragonrendFormIdOrder = [0x0003FA3F, 0x0003FA40, 0x00055981];
    private static readonly uint[] DragonrendSpeakers = [0x0003C57C, 0x0003C57C, 0x0003C57C];
    private static readonly uint[] MaraStored = [0x00026B5C, 0x00026B75, 0x00026B7F];
    private static readonly uint[] MaraStory = [0x00026B5C, 0x00026B7F, 0x00026B75];
    private static readonly uint[] MaraSpeakers = [0x0001335B, 0x0001335B, 0x0001335B];
    private static readonly uint[] PrisonerStored = [0x00016758, 0x00015C74, 0x00015C75, 0x000E173E, 0x00015C73];

    /// <summary>
    ///     0x000556CD (MQ204PaarDragonrend3Topic, Paarthurnax at stages 190, 180, 140): 140, 180, 190; with Skyrim.esm
    ///     alone the Details line is Read. Near miss: the stored order.
    /// </summary>
    [Fact]
    public async Task Dragonrend_reads_in_story_order()
    {
        var (stored, story) = await ArrangeAsync(0x000556CD);

        Assert.Equal(DragonrendStored, Ids(stored.Nodes));
        Assert.Equal(DragonrendSpeakers, stored.Nodes.Select(node => node.Info.SpeakerFormId ?? 0));
        Assert.Equal(DragonrendStory, Ids(story.Nodes));
        Assert.Equal(TestOrderKind.Read, story.TestOrder);
    }

    /// <summary>
    ///     0x00026B2F (RelationshipMarriageIntroSymbolofMaraTopic, Maramal at 10, 15, 10): the two tens keep their
    ///     stored order and 15 goes last. Near miss: the stored order (0x26B75 second).
    /// </summary>
    [Fact]
    public async Task Symbol_of_mara_keeps_equal_keys_in_stored_order()
    {
        var (stored, story) = await ArrangeAsync(0x00026B2F);

        Assert.Equal(MaraStored, Ids(stored.Nodes));
        Assert.Equal(MaraSpeakers, stored.Nodes.Select(node => node.Info.SpeakerFormId ?? 0));
        Assert.Equal(MaraStory, Ids(story.Nodes));
    }

    /// <summary>
    ///     0x00015C71 (CWMission04PrisonerTopic: five lines, no speaker named, one keyed at 30) stays as stored. Near
    ///     miss: Oblivion's placement, 0x15C73 first.
    /// </summary>
    [Fact]
    public async Task Prisoner_topic_stays_as_stored()
    {
        var (stored, story) = await ArrangeAsync(0x00015C71);

        Assert.Equal(PrisonerStored, Ids(stored.Nodes));
        Assert.All(stored.Nodes, node => Assert.Null(node.Info.SpeakerFormId));
        Assert.Equal(PrisonerStored, Ids(story.Nodes));
        Assert.NotEqual(0x00015C73u, story.Nodes[0].Info.FormId);
    }

    /// <summary>
    ///     Every topic of two or more responses (one quest per topic in Skyrim): the units, the keyed ones and the ones
    ///     the rule changes, exact both ways against the prediction (2,757; 837; 164), and the parse is not marked
    ///     Special Edition.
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
            var stored = Stored(topic);
            if (stored.Count < 2)
            {
                continue;
            }

            units++;
            var story = DialogueStoryChain.Arrange(stored, scales, BethesdaGame.Skyrim, orderIsRead: true);
            keyed += story.Arranged ? 1 : 0;
            changed += story.StoredPositions.Select((position, row) => position != row).Any(moved => moved) ? 1 : 0;
        }

        var report = string.Format(CultureInfo.InvariantCulture,
            "units {0} (predicted 2757), keyed {1} (predicted 837), changed {2} (predicted 164)", units, keyed,
            changed);
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.False(scales.SkyrimSpecialEdition);
        Assert.True(units == 2757 && keyed == 837 && changed == 164, report);
    }

    /// <summary>
    ///     Browse by NPC (second fix list A1): TG03Hellos 0x00025D3C (16 lines of 4 speakers) under Maven Black-Briar
    ///     0x0001336A shows her five; row 1 is 0x000C5846 ("About time you showed up.", key 0), which Skyrim walks
    ///     13th of the topic's 16 (STORY-SK/measure/sk_tg03_print.txt). Near miss: "5th of 5", its place among the
    ///     shown rows.
    /// </summary>
    [Fact]
    public async Task Browse_by_npc_names_the_place_in_the_whole_topic()
    {
        var records = await RecordsAsync();
        var story = DialogueStoryChain.Arrange(Stored(Topics(records)[0x00025D3C], 0x0001336A),
            QuestStageScales.Read(records), BethesdaGame.Skyrim, orderIsRead: true);

        var plan = ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(),
            ResponseOrderSource.StoredPlugin, id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"),
            _ => ResponseWhen.None, null, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
            game: BethesdaGame.Skyrim, story: story);

        Assert.Equal(5, story.Nodes.Count);
        Assert.Equal(0x000C5846u, story.Nodes[0].Info.FormId);
        Assert.Equal("The game tests this response 13th of 16.", plan.Rows[0].TestOrderText);
        Assert.NotEqual("The game tests this response 5th of 5.", plan.Rows[0].TestOrderText);
    }

    /// <summary>
    ///     STORY-SK-WINDOW, the WINDOW'S route: Skyrim.esm opened alone is read through the load-order selection view
    ///     (LoadOrder.GetSelectedViewAsync: PrimaryPluginOrder with no supplementary plugin, then
    ///     LoadOrderSelectionView.FromParsedSources with the parse and its scan), the scales from the view's records
    ///     and the Details line's order from StoryOrderRules.OrderIsRead, as the populate reads them.
    ///     MQ204PaarDragonrend3Topic: stored 190, 180, 140 (the file's order), story 140, 180, 190 (Read);
    ///     CWMission04PrisonerTopic in the file's order; TG03Hellos under Maven: row 1 0x000C5846, "13th of 16".
    ///     Near misses, the build 40R window: FormID order (0x3FA3F, 0x3FA40, 0x55981; 0x15C73 first) and no key.
    /// </summary>
    [Fact]
    public async Task The_window_route_reads_story_order_and_the_files_places()
    {
        var path = RealAssetPaths.Masters.Skyrim();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Skyrim.esm"));

        // Never disposed: RealAssetEsmCache owns the result and keeps its file open, as the window's session does.
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var order = PrimaryPluginOrder.Create(path, [], PluginLoadOrder.ReadMasters);
        var records = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], loaded.Records, scan)])
            .Records;
        var scales = QuestStageScales.Read(records);
        var orderIsRead = StoryOrderRules.OrderIsRead(StoryOrderRules.For(records.Game), path, 0, null,
            [Path.GetFileName(path)]);
        var topics = Topics(records);

        var dragonrend = Stored(topics[0x000556CD]);
        var dragonrendStory = DialogueStoryChain.Arrange(dragonrend, scales, records.Game, orderIsRead: orderIsRead);
        var prisoner = Stored(topics[0x00015C71]);
        var maven = DialogueStoryChain.Arrange(Stored(topics[0x00025D3C], 0x0001336A), scales, records.Game,
            orderIsRead: orderIsRead);
        var plan = ResponseRowPlan.Build(maven.Nodes.Select(node => node.Info).ToList(),
            ResponseOrderSource.StoredPlugin, id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"),
            _ => ResponseWhen.None, null, ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
            game: BethesdaGame.Skyrim, story: maven);

        Assert.Equal(BethesdaGame.Skyrim, records.Game);
        Assert.True(orderIsRead);
        Assert.False(scales.SkyrimSpecialEdition);
        Assert.Equal(DragonrendStored, Ids(dragonrend.Nodes));
        Assert.NotEqual(DragonrendFormIdOrder, Ids(dragonrend.Nodes));
        Assert.True(dragonrendStory.Arranged);
        Assert.Equal(DragonrendStory, Ids(dragonrendStory.Nodes));
        Assert.Equal(TestOrderKind.Read, dragonrendStory.TestOrder);
        Assert.Equal(PrisonerStored, Ids(prisoner.Nodes));
        Assert.NotEqual(0x00015C73u, prisoner.Nodes[0].Info.FormId);
        Assert.Equal(5, maven.Nodes.Count);
        Assert.Equal(0x000C5846u, maven.Nodes[0].Info.FormId);
        Assert.Equal("The game tests this response 13th of 16.", plan.Rows[0].TestOrderText);
    }

    private static async Task<(DialogueStoredChain Stored, DialogueStoryChain Story)> ArrangeAsync(uint topicId)
    {
        var records = await RecordsAsync();
        var stored = Stored(Topics(records)[topicId]);
        return (stored, DialogueStoryChain.Arrange(stored, QuestStageScales.Read(records), BethesdaGame.Skyrim,
            orderIsRead: true));
    }

    private static DialogueStoredChain Stored(TopicDialogueNode topic, uint? speaker = null) =>
        new(DialogueViewerHelper.FilterInfoChain(topic, null, speaker, BethesdaGame.Skyrim, strictQuestFilter: false),
            topic, topic.InfoChain);

    private static async Task<RecordCollection> RecordsAsync()
    {
        var path = RealAssetPaths.Masters.Skyrim();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Skyrim.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return result.Records;
    }

    private static Dictionary<uint, TopicDialogueNode> Topics(RecordCollection records) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(records.DialogueTree!);

    private static uint[] Ids(IEnumerable<InfoDialogueNode> nodes) => [.. nodes.Select(node => node.Info.FormId)];
}

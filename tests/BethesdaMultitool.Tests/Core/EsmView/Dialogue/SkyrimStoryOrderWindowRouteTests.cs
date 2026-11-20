using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-SK-WINDOW: the Dialogue tab reads every Skyrim plugin, Skyrim.esm alone included, through the load-order
///     selection view (LoadOrder.GetSelectedViewAsync, LoadOrderSelectionView.FromParsedSources), whose records are
///     clones the FormID rebaser made. A clone has no source of its own (its ReadSubrecords is null; its stored bytes
///     are its RebasedOrigin's), and the view's dialogue tree is rebuilt by SelectedDialogueViewBuilder. Each test
///     takes that route: a parse with a QUST record served from its stored bytes, handed to FromParsedSources as the
///     window hands it. Near misses: the clone's own null subrecords (no key, Dialogue_Story_Note_NoKey) and FormID
///     order where PNAM leaves INFOs unordered.
/// </summary>
public sealed class SkyrimStoryOrderWindowRouteTests
{
    private const uint Quest = 0x000556C0;
    private const uint Topic = 0x000556CD;
    private const uint Paarthurnax = 0x0003C57C;
    private const uint Stage190 = 0x0003FA3F;
    private const uint Stage180 = 0x00055981;
    private const uint Stage140 = 0x0003FA40;

    private static readonly Dictionary<string, RecordDef> NoDefinitions = new(StringComparer.Ordinal);
    private static readonly int[] StoredStages = [10, 140, 180, 190];
    private static readonly uint[] DragonrendStored = [Stage190, Stage180, Stage140];
    private static readonly uint[] DragonrendFormIdOrder = [Stage190, Stage140, Stage180];
    private static readonly uint[] DragonrendStory = [Stage140, Stage180, Stage190];
    private static readonly uint[] Descending = [0x903, 0x902, 0x901];
    private static readonly uint[] Ascending = [0x901, 0x902, 0x903];
    private static readonly uint[] TieThenLink = [0x903, 0x901, 0x902];
    private static readonly uint[] TiedRoots = [0x901, 0x903];

    /// <summary>
    ///     MQ204PaarDragonrend3Topic's shape on the window's route: the view's QUST is a clone whose own subrecords are
    ///     null, and QuestStageScales reads its stages from the origin, so the lines read 140, 180, 190 from the
    ///     stored 190, 180, 140. Near miss: the clone's own null subrecords, which give no scale, no key and the
    ///     stored order (the build 40R window).
    /// </summary>
    [Fact]
    public void A_clone_without_source_reads_its_stages_from_its_origin()
    {
        var view = View(BethesdaGame.Skyrim, QuestRecord(formVersion: 40), Dragonrend());
        var clone = Assert.Single(view.Records.GenericRecords);

        var scales = QuestStageScales.Read(view.Records);
        var stored = Stored(view.Records, Topic);
        var story = DialogueStoryChain.Arrange(stored, scales, BethesdaGame.Skyrim, orderIsRead: true);

        Assert.Null(clone.ReadSubrecords());
        Assert.NotNull(clone.RebasedOrigin);
        Assert.Equal(StoredStages, scales.For(Quest));
        Assert.False(scales.SkyrimSpecialEdition);
        Assert.Equal(DragonrendStored, F.Ids(stored.Nodes));
        Assert.True(story.Arranged);
        Assert.Equal(DragonrendStory, F.Ids(story.Nodes));
        Assert.Equal(TestOrderKind.Read, story.TestOrder);
    }

    /// <summary>
    ///     The Special Edition mark reads the origin's form version on the window's route: 44 is marked and keeps the
    ///     stored order, 43 is not. Near miss: the clone's own null descriptor, which never marks a parse (a Special
    ///     Edition master opened alone would get the original's rule).
    /// </summary>
    [Fact]
    public void A_clone_takes_the_special_edition_mark_from_its_origin()
    {
        var specialEdition = View(BethesdaGame.Skyrim, QuestRecord(formVersion: 44), Dragonrend());
        var original = View(BethesdaGame.Skyrim, QuestRecord(formVersion: 43), Dragonrend());

        var marked = QuestStageScales.Read(specialEdition.Records);
        var story = DialogueStoryChain.Arrange(Stored(specialEdition.Records, Topic), marked, BethesdaGame.Skyrim);

        Assert.Null(Assert.Single(specialEdition.Records.GenericRecords).Descriptor);
        Assert.True(marked.SkyrimSpecialEdition);
        Assert.False(QuestStageScales.Read(original.Records).SkyrimSpecialEdition);
        Assert.Null(story.Rule);
        Assert.Equal(DragonrendStored, F.Ids(story.Nodes));
    }

    /// <summary>
    ///     A topic with no PNAM (Skyrim.esm stores none) whose FormIDs run AGAINST its stored order: the view keeps
    ///     the stored order 0x903, 0x902, 0x901, and Dragonrend's stored 190, 180, 140 stays so before story order is
    ///     applied. Near miss: FormID order, 0x901, 0x902, 0x903 (and 0x3FA3F, 0x3FA40, 0x55981).
    /// </summary>
    [Fact]
    public void Infos_without_pnam_keep_their_stored_order()
    {
        var view = View(BethesdaGame.Skyrim, QuestRecord(formVersion: 40),
            [Info(0x903, 0, null), Info(0x902, 1, null), Info(0x901, 2, null)]);
        var dragonrend = View(BethesdaGame.Skyrim, QuestRecord(formVersion: 40), Dragonrend());

        var chain = F.Ids(Topics(view.Records)[Topic].InfoChain);
        var dragonrendChain = F.Ids(Topics(dragonrend.Records)[Topic].InfoChain);

        Assert.Equal(Descending, chain);
        Assert.NotEqual(Ascending, chain);
        Assert.Equal(DragonrendStored, dragonrendChain);
        Assert.NotEqual(DragonrendFormIdOrder, dragonrendChain);
    }

    /// <summary>
    ///     New Vegas with a load-order entry takes the same view: stored 0x903, 0x901, 0x902 where 0x902's PNAM is
    ///     0x901. The two INFOs ready at once (0x903, 0x901) keep their stored order and 0x902 follows its PNAM: 0x903,
    ///     0x901, 0x902. The tie is still reported, its INFOs by FormID. Near miss: FormID order, 0x901, 0x902, 0x903.
    /// </summary>
    [Fact]
    public void A_pnam_link_still_orders_and_a_tie_keeps_the_stored_order()
    {
        var view = View(BethesdaGame.FalloutNewVegas, null,
            [Info(0x903, 0, null), Info(0x901, 0, null), Info(0x902, 0, 0x901)]);

        var chain = F.Ids(Topics(view.Records)[Topic].InfoChain);
        var issue = Assert.Single(view.Records.DialogueTree!.OrderingIssues);

        Assert.Equal(TieThenLink, chain);
        Assert.NotEqual(Ascending, chain);
        Assert.Equal("unconstrained-display-order", issue.Code);
        Assert.Equal(TiedRoots, issue.InfoFormIds);
    }

    /// <summary>
    ///     The view the window builds for a plugin opened alone: PrimaryPluginOrder with no supplementary plugin, then
    ///     FromParsedSources with the parse and a scan that lists each record's header, as
    ///     LoadOrder.GetSelectedViewAsync does.
    /// </summary>
    private static LoadOrderSelectionView View(BethesdaGame game, GenericEsmRecord? quest, DialogueRecord[] infos)
    {
        var records = new RecordCollection
        {
            Game = game,
            DialogTopics =
            [
                new DialogTopicRecord { FormId = Topic, EditorId = "MQ204PaarDragonrend3Topic", QuestFormId = Quest }
            ],
            Dialogues = [.. infos]
        };
        var headers = new List<DetectedMainRecord>();
        if (quest is not null)
        {
            records.GenericRecords.Add(quest);
            headers.Add(new DetectedMainRecord("QUST", 0, 0, Quest, 100, false));
        }

        headers.Add(new DetectedMainRecord("DIAL", 0, 0, Topic, 200, false));
        headers.AddRange(infos.Select((info, i) => new DetectedMainRecord("INFO", 0, 0, info.FormId, 300 + (i * 100),
            false)));
        var scan = new EsmRecordScanResult { Game = game, MainRecords = headers };
        var order = PrimaryPluginOrder.Create(game == BethesdaGame.Skyrim ? "Skyrim.esm" : "FalloutNV.esm", [],
            _ => []);
        return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);
    }

    /// <summary>The QUST record as the schema parser attaches it: its stored INDX subrecords behind a source.</summary>
    private static GenericEsmRecord QuestRecord(ushort formVersion)
    {
        // Each INDX: the stage index as an unsigned 16-bit value, then its flags and an unused byte.
        var indexes = StoredStages.Select(stage => ("INDX", new byte[] { (byte)stage, (byte)(stage >> 8), 0, 0 }))
            .ToArray();
        var (stored, _) = VmadTestBytes.Record("QUST", Quest, false, NoDefinitions, "MQ204", indexes);
        return stored with { Descriptor = stored.Descriptor! with { FormVersion = formVersion } };
    }

    /// <summary>0x000556CD as Skyrim.esm stores it: GetStage == 190, == 180, == 140, no quest and no PNAM.</summary>
    private static DialogueRecord[] Dragonrend() =>
    [
        Line(Stage190, 0, 190), Line(Stage180, 1, 180), Line(Stage140, 2, 140)
    ];

    private static DialogueRecord Line(uint formId, ushort infoIndex, int stage) =>
        Info(formId, infoIndex, null) with
        {
            SpeakerFormId = Paarthurnax,
            Conditions = [F.Condition(F.GetStage, F.Equal, stage, Quest)]
        };

    private static DialogueRecord Info(uint formId, ushort infoIndex, uint? previous) =>
        new()
        {
            FormId = formId,
            TopicFormId = Topic,
            InfoIndex = infoIndex,
            PreviousInfo = previous,
            Responses = [new DialogueResponse { Text = "Line." }]
        };

    private static DialogueStoredChain Stored(RecordCollection records, uint topicId)
    {
        var topic = Topics(records)[topicId];
        return new DialogueStoredChain(
            DialogueViewerHelper.FilterInfoChain(topic, null, null, BethesdaGame.Skyrim, strictQuestFilter: false),
            topic, topic.InfoChain);
    }

    private static Dictionary<uint, TopicDialogueNode> Topics(RecordCollection records) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(records.DialogueTree!);
}

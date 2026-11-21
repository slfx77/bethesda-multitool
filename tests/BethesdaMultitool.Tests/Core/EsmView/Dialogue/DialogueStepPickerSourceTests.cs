using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     DIALOGUE-STEP-PICKER (look 42, observation 10): the records "This step" shows for a topic opened from the
///     picker. The picker's step carries the topic's first INFO before any filter as its source; New Vegas's GREETING
///     holds 5,300 INFOs of 209 quests and its first is 0x000A471E of Chris Haversam's Dialog (measured on the
///     installed FalloutNV.esm), so under Hard Luck Blues that source is another quest's line and must not be shown as
///     the step. Every case runs the view's route: the entry point (DialogueStepRules.Picker or Reply), Resolve over
///     the index the tab builds with the clicked node, the shown responses as NavigateToDialogueStep filters them
///     (strict under a quest), then StepRecord; when it gives none, the topic's DIAL rows as StepDetailRows builds
///     them. The fixture's ids are the master's.
/// </summary>
public sealed class DialogueStepPickerSourceTests
{
    private const uint Greeting = 0x0000_00C8;
    private const uint ChrisDialog = 0x0008_D243;
    private const uint HardLuckBlues = 0x0015_9FA0;
    private const uint Sewers = 0x0015_64E0;
    private const uint ChrisInfo = 0x000A_471E;
    private const uint MorganInfo = 0x0015_A207;
    private const uint MorganSecond = 0x0015_A208;
    private const uint SewersInfo = 0x0015_6500;
    private const uint Chris = 0x0008_10E9;
    private const uint Morgan = 0x0015_A245;
    private const uint VaultTopic = 0x0015_A205;
    private const uint VaultLine = 0x0015_A206;

    private static readonly uint[] HardLuckLines = [MorganInfo, MorganSecond];

    /// <summary>
    ///     The defect: GREETING opened from the picker under Hard Luck Blues (and under Morgan Blake in the NPC
    ///     picker) carries Chris Haversam's line as its source, which the filters hide; it is not the step's record,
    ///     and the DIAL rows that stand for the step name Hard Luck Blues as their quest, neither Chris Haversam's
    ///     Dialog nor the DIAL's last QSTI (the sewers quest). Oblivion and Fallout 3 share topics the same way. Near
    ///     miss: the source shown whatever the filters (the look's "This step" with INFO 0x000A471E), or the DIAL's
    ///     own quest named under another quest's step.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    public void Picker_under_one_quest_shows_no_other_quests_line(BethesdaGame game)
    {
        var (greeting, _, index) = SharedGreeting();
        var step = DialogueStepRules.Picker(greeting, HardLuckBlues, null);
        var bySpeaker = DialogueStepRules.Picker(greeting, null, Morgan);

        var resolved = DialogueStepRules.Resolve(step, index, greeting);
        var record = StepRecordOf(step, greeting, index, game);
        var rows = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(greeting.Topic!, Name, step.QuestFilter);

        Assert.Equal(ChrisInfo, resolved.Source?.FormId);
        Assert.Equal(HardLuckLines, Shown(step, greeting, game).Select(node => node.Info.FormId));
        Assert.Null(record);
        Assert.Null(StepRecordOf(bySpeaker, greeting, index, game));
        Assert.Contains(rows, row => row.Label == "FormID" && row.Value == "0x000000C8");
        Assert.Contains(rows, row => row.Label == "Quest" && row.LinkFormId == HardLuckBlues);
        Assert.DoesNotContain(rows, row => row.LinkFormId is ChrisDialog or Sewers);
    }

    /// <summary>
    ///     Near misses that must keep their source: a real conversation step (a reply from Morgan Blake's GREETING
    ///     line into the topic it offers) shows that prompting line, which is another topic's and so never among the
    ///     target's shown responses; GREETING opened under Chris Haversam's Dialog shows its first line, which is
    ///     shown there. A rule that drops every source the target's rows do not hold, or every picker source, fails.
    /// </summary>
    [Fact]
    public void A_reply_and_a_shown_first_line_keep_their_source()
    {
        var (greeting, vault, index) = SharedGreeting();
        var morgan = greeting.InfoChain[1];
        var reply = DialogueStepRules.Reply(vault, "Need work?", morgan.Info, HardLuckBlues, null);
        var underChris = DialogueStepRules.Picker(greeting, ChrisDialog, null);

        var replyRecord = StepRecordOf(reply, vault, index, BethesdaGame.FalloutNewVegas);
        var pickerRecord = StepRecordOf(underChris, greeting, index, BethesdaGame.FalloutNewVegas);

        Assert.Equal(MorganInfo, morgan.Info.FormId);
        Assert.Same(morgan.Info, replyRecord);
        Assert.Same(greeting.InfoChain[0].Info, pickerRecord);
    }

    /// <summary>
    ///     Skyrim and Fallout 4: a topic's lines take its quest (DIAL QNAM), so under that quest the picker's first
    ///     line is shown and stays the step's record, as before. Near miss: New Vegas, whose lines do not inherit the
    ///     QNAM: under the same quest the strict filter hides every line and the step shows the DIAL instead.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    public void A_topic_whose_lines_take_its_quest_keeps_the_first_line(BethesdaGame game)
    {
        const uint quest = 0x0001_2345;
        const uint topicId = 0x0002_0000;
        var topic = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord
            {
                FormId = topicId,
                EditorId = "DialogueGhost",
                TopicType = 0,
                QuestFormId = quest
            },
            TopicFormId = topicId,
            TopicName = "DialogueGhost",
            InfoChain =
            [
                Line(0x0002_0001, topicId, null, null, "A ghost? Here?"),
                Line(0x0002_0002, topicId, null, null, "Leave me be.")
            ]
        };
        var index = IndexOf(topic);
        var step = DialogueStepRules.Picker(topic, quest, null);

        Assert.Same(topic.InfoChain[0].Info, StepRecordOf(step, topic, index, game));
        Assert.Null(StepRecordOf(step, topic, index, BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     The DIAL rows' Quest row (the coordinator's ruling). Fallout 3 and New Vegas (QuestOrder stored): under a
    ///     step's quest it names THAT quest when the topic's quests include it (Hard Luck Blues, not the DIAL's last
    ///     QSTI), and no row under a quest the topic does not hold; with no step quest (the NPC picker) a row only for
    ///     a topic of one quest. Near misses: the DIAL's own quest named under Hard Luck Blues; a row under a foreign
    ///     quest; a row for the shared topic with no filter; no row for a one-quest topic with no filter.
    /// </summary>
    [Fact]
    public void Dial_quest_row_names_the_steps_quest_when_the_topic_holds_it()
    {
        const uint foreign = 0x0099_0000;
        var (greeting, _, _) = SharedGreeting();
        var shared = greeting.Topic!;
        var single = shared with { QuestOrder = [Sewers] };

        var underHardLuck = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(shared, Name, HardLuckBlues);
        var underForeign = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(shared, Name, foreign);
        var sharedNoQuest = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(shared, Name);
        var singleNoQuest = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(single, Name);

        Assert.Contains(underHardLuck, row => row.Label == "Quest" && row.Value == "0x00159FA0");
        Assert.Contains(underHardLuck, row => row.Label == "Quest" && row.LinkFormId == HardLuckBlues);
        Assert.DoesNotContain(underHardLuck, row => row.LinkFormId == Sewers);
        Assert.Contains(underHardLuck, row => row.Label == "Priority" && row.Value == "90");
        Assert.DoesNotContain(underForeign, row => row.Label == "Quest");
        Assert.DoesNotContain(sharedNoQuest, row => row.Label == "Quest");
        Assert.Contains(singleNoQuest, row => row.Label == "Quest" && row.LinkFormId == Sewers);
        Assert.Equal(underHardLuck.Count - 1, underForeign.Count);
    }

    /// <summary>
    ///     A DIAL with no QuestOrder (Oblivion's reader keeps its first QSTI only; Skyrim's and Fallout 4's QNAM):
    ///     with no step quest its one stored quest stays, as before; under that quest the row names it; under another
    ///     quest no row. Near misses: the row dropped with no filter, or kept under another quest.
    /// </summary>
    [Fact]
    public void Dial_quest_row_without_a_quest_order_keeps_its_one_quest()
    {
        const uint emfrid = 0x0002_8A34;
        const uint other = 0x0006_1C51;
        var dial = new DialogTopicRecord { FormId = Greeting, EditorId = "GREETING", QuestFormId = emfrid };

        var noQuest = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(dial, Name);
        var underOwn = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(dial, Name, emfrid);
        var underOther = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(dial, Name, other);

        Assert.Contains(noQuest, row => row.Label == "Quest" && row.LinkFormId == emfrid);
        Assert.Contains(underOwn, row => row.Label == "Quest" && row.LinkFormId == emfrid);
        Assert.DoesNotContain(underOther, row => row.Label == "Quest");
    }

    // Fixtures

    /// <summary>
    ///     The view's route after the entry point: Resolve with the clicked or linked node, the shown responses, then
    ///     the step's record.
    /// </summary>
    private static DialogueRecord? StepRecordOf(DialogueStep step, TopicDialogueNode node,
        IReadOnlyDictionary<uint, TopicDialogueNode> index, BethesdaGame game)
    {
        var resolved = DialogueStepRules.Resolve(step, index, node);
        Assert.False(resolved.IsStale);
        return DialogueStepRules.StepRecord(resolved.Source, resolved.SourceTopic, resolved.Topic,
            Shown(step, resolved.Topic!, game));
    }

    /// <summary>The shown responses as NavigateToDialogueStep builds them (strict under a quest filter).</summary>
    private static IReadOnlyList<InfoDialogueNode> Shown(DialogueStep step, TopicDialogueNode topic,
        BethesdaGame game)
    {
        var filtered = DialogueViewerHelper.FilterInfoChain(topic, step.QuestFilter, step.SpeakerFilter, game,
            strictQuestFilter: step.QuestFilter != null);
        return new DialogueStoredChain(filtered, topic, DialogueStoredChain.WholeChainOf(topic, null)).Nodes;
    }

    private static string Name(uint formId) => $"0x{formId:X8}";

    private static InfoDialogueNode Line(uint formId, uint topic, uint? quest, uint? speaker, string text) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                TopicFormId = topic,
                QuestFormId = quest,
                SpeakerFormId = speaker,
                Responses = [new DialogueResponse { Text = text }]
            }
        };

    private static Dictionary<uint, TopicDialogueNode> IndexOf(params TopicDialogueNode[] topics) =>
        DialogueMetadataBuilder.BuildDialogueFormIdIndex(new DialogueTreeResult { OrphanTopics = [.. topics] });

    /// <summary>
    ///     New Vegas's GREETING as the master stores it, cut down: Chris Haversam's line first (his quest's), Morgan
    ///     Blake's two lines (Hard Luck Blues; the first offers a topic of that quest), a sewers line; the DIAL's
    ///     quest is its last QSTI (the sewers quest), priority 90.
    /// </summary>
    private static (TopicDialogueNode Greeting, TopicDialogueNode Vault, Dictionary<uint, TopicDialogueNode> Index)
        SharedGreeting()
    {
        var vault = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord
            {
                FormId = VaultTopic,
                EditorId = "VES34VaultWork",
                TopicType = 0,
                QuestFormId = HardLuckBlues
            },
            TopicFormId = VaultTopic,
            TopicName = "VES34VaultWork",
            InfoChain = [Line(VaultLine, VaultTopic, HardLuckBlues, Morgan, "Grab a shovel.")]
        };
        var morgan = Line(MorganInfo, Greeting, HardLuckBlues, Morgan, "Oh, you here to work?");
        morgan.ChoiceTopics.Add(vault);
        var greeting = new TopicDialogueNode
        {
            Topic = new DialogTopicRecord
            {
                FormId = Greeting,
                EditorId = "GREETING",
                FullName = "GREETING",
                TopicType = 0,
                Priority = 90f,
                QuestFormId = Sewers,
                QuestOrder = [ChrisDialog, HardLuckBlues, Sewers]
            },
            TopicFormId = Greeting,
            TopicName = "GREETING",
            InfoChain =
            [
                Line(ChrisInfo, Greeting, ChrisDialog, Chris, "What do you want?"),
                morgan,
                Line(MorganSecond, Greeting, HardLuckBlues, Morgan, "Talk to Trent."),
                Line(SewersInfo, Greeting, Sewers, null, "Stay out of the sewers.")
            ]
        };
        return (greeting, vault, IndexOf(greeting, vault));
    }
}

using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-SK (DIALOGUE-STORY-ORDER A.2 item 4, D.3): the original Skyrim's story order. A slice is one quest's
///     lines of one speaker; a Skyrim INFO stores no quest, so its quest is its topic's QNAM (DialogueQuestOwnership);
///     a named slice's keyed lines go by key (equal keys: stored order), each keyless line right after the keyed line
///     stored before it (at the front when none is); a slice whose speaker is not named orders only its keyed lines.
///     Every expected order is worked by hand in its comment; every case fails on today's code (Skyrim has no rule;
///     BesideNeighbor throws; the Skyrim INDX reader, the Special Edition mark and MasterAlone do not exist) and states
///     its near miss.
/// </summary>
public sealed class SkyrimStoryOrderTests
{
    private const uint Quest = 0x000556C0;
    private const uint Topic = 0x000556CD;
    private const uint Paarthurnax = 0x0003C57C;
    private const uint Mallus = 0x0002BA8E;

    private static readonly int[] Stages = [10, 20, 30, 60, 80, 140, 180, 190];
    private static readonly int[] CycleOrder = [2, 0, 1];
    private static readonly int[] CycleInverse = [1, 2, 0];
    private static readonly int[] CycleReversed = [2, 1, 0];
    private static readonly int[] FrontKept = [0, 2, 1];
    private static readonly int[] FrontAsOblivion = [2, 1, 0];
    private static readonly int[] EqualKeys = [0, 1];
    private static readonly int[] EqualKeysReversed = [1, 0];
    private static readonly int[] NotNamedKept = [0, 1, 2, 3, 4];
    private static readonly int[] NotNamedAsOblivion = [4, 3, 0, 1, 2];
    private static readonly int[] Interleaved = [0, 1, 2, 3, 6, 7, 5, 4];
    private static readonly int[] InterleavedKeyedOnly = [0, 1, 2, 3, 6, 5, 4, 7];
    private static readonly uint[] DragonrendStored = [0x0003FA3F, 0x00055981, 0x0003FA40];
    private static readonly uint[] DragonrendStory = [0x0003FA40, 0x00055981, 0x0003FA3F];
    private static readonly byte[] MaxIndex = [0xFF, 0xFF, 0x00, 0x00];
    private static readonly int[] UnsignedStages = [65535, 10];

    private static readonly string[] CycleRead =
    [
        "The game tests this response 3rd of 3.", "The game tests this response 1st of 3.",
        "The game tests this response 2nd of 3."
    ];

    private static readonly string[] CycleFile =
        ["3rd of 3 in the file.", "1st of 3 in the file.", "2nd of 3 in the file."];

    /// <summary>
    ///     A 3-CYCLE, one speaker: stored A (20), B (no key), C (10). B follows A, the keyed line stored before it; by
    ///     key C (10), then A (20) with B: 2, 0, 1. Near miss: the inverse 1, 2, 0, or Morrowind's reversed rule
    ///     (C, B, A: 2, 1, 0).
    /// </summary>
    [Fact]
    public void A_three_cycle_puts_a_keyless_line_after_its_stored_neighbor()
    {
        var order = Arrange(Item(0, Paarthurnax, 20), Item(1, Paarthurnax, null), Item(2, Paarthurnax, 10));

        Assert.Equal(CycleOrder, order);
        Assert.NotEqual(CycleInverse, order);
        Assert.NotEqual(CycleReversed, order);
    }

    /// <summary>
    ///     A keyless line stored before every keyed one stays at the front: X, A (20), C (10) gives X, C, A (0, 2, 1).
    ///     Near miss: Oblivion's placement, which puts a line stored before the keyed ones last (2, 1, 0).
    /// </summary>
    [Fact]
    public void A_keyless_line_before_the_keyed_ones_stays_first()
    {
        var order = Arrange(Item(0, Paarthurnax, null), Item(1, Paarthurnax, 20), Item(2, Paarthurnax, 10));

        Assert.Equal(FrontKept, order);
        Assert.NotEqual(FrontAsOblivion, order);
    }

    /// <summary>Equal keys keep the stored order: 0, 1. Near miss: Morrowind's reversed tie, 1, 0.</summary>
    [Fact]
    public void Equal_keys_keep_the_stored_order()
    {
        var order = Arrange(Item(0, Paarthurnax, 10), Item(1, Paarthurnax, 10));

        Assert.Equal(EqualKeys, order);
        Assert.NotEqual(EqualKeysReversed, order);
    }

    /// <summary>
    ///     TG03Hellos's shape (second fix list C4b): Sabjorn's four lines at stored 1 to 4 (40, 70, 70, 110 as the keys
    ///     already stand), Mallus Maccius's at 5 to 8: 80, 60, 30 and a keyless line after the 30. Mallus's lines
    ///     become 7, 8, 6, 5 in his own places; Sabjorn's stay. Near miss: Fallout 3's rule, the keyless line kept in
    ///     its place (7, 6, 5, 8).
    /// </summary>
    [Fact]
    public void Interleaved_speakers_are_ordered_in_their_own_places()
    {
        const uint sabjorn = 0x0002BA8C;
        var order = Arrange(Item(0, sabjorn, 40), Item(1, sabjorn, 70), Item(2, sabjorn, 70), Item(3, sabjorn, 110),
            Item(4, Mallus, 80), Item(5, Mallus, 60), Item(6, Mallus, 30), Item(7, Mallus, null));

        Assert.Equal(Interleaved, order);
        Assert.NotEqual(InterleavedKeyedOnly, order);
    }

    /// <summary>
    ///     0x00015C71's shape (CWMission04PrisonerTopic: five lines whose speaker the app does not name, one of them
    ///     keyed at 30, stored fourth): a not-named slice orders only its keyed lines, so nothing moves. Near miss:
    ///     Oblivion's placement for a named slice, which puts the line stored after the keyed one (0x15C73) first:
    ///     4, 3, 0, 1, 2.
    /// </summary>
    [Fact]
    public void A_not_named_slice_keeps_its_keyless_lines_in_place()
    {
        var order = Arrange(Item(0, null, null), Item(1, null, null), Item(2, null, null), Item(3, null, 30),
            Item(4, null, null));

        Assert.Equal(NotNamedKept, order);
        Assert.NotEqual(NotNamedAsOblivion, order);
    }

    /// <summary>
    ///     0x000556CD's shape through the chain (MQ204PaarDragonrend3Topic: Paarthurnax's lines stored at stages 190,
    ///     180, 140, their INFOs storing no quest): the quest is the topic's QNAM (DialogueQuestOwnership.TopicQuestFor
    ///     on the stored chain's topic), so the lines read 140, 180, 190. Near miss: a chain without its topic, where
    ///     no line has a key and the stored order stays.
    /// </summary>
    [Fact]
    public void A_skyrim_line_takes_its_topics_quest()
    {
        var nodes = Dragonrend();

        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes, TopicOf(nodes), nodes), Scales(),
            BethesdaGame.Skyrim);
        var withoutTopic = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes), Scales(), BethesdaGame.Skyrim);

        Assert.Equal(DragonrendStory, F.Ids(story.Nodes));
        Assert.True(story.Arranged);
        Assert.Equal(DragonrendStored, F.Ids(withoutTopic.Nodes));
        Assert.False(withoutTopic.Arranged);
    }

    /// <summary>
    ///     QuestStageScales.Read marks a Skyrim parse whose QUST record carries form version 44 as Special Edition, and
    ///     Arrange then gives no rule (the stored order); a big-endian Skyrim QUST gets no rule either (second fix list
    ///     A2). Near miss: form version 43 (the original's Update.esm) marked, or Oblivion at 44 marked; the
    ///     original's 140, 180, 190 under the gate.
    /// </summary>
    [Fact]
    public void Special_edition_and_big_endian_masters_keep_the_stored_order()
    {
        var specialEdition = QuestStageScales.Read(Records(BethesdaGame.Skyrim, 44, bigEndian: false));
        var original = QuestStageScales.Read(Records(BethesdaGame.Skyrim, 43, bigEndian: false));
        var oblivion = QuestStageScales.Read(Records(BethesdaGame.Oblivion, 44, bigEndian: false));
        var xbox = QuestStageScales.Read(Records(BethesdaGame.Skyrim, 43, bigEndian: true));
        var nodes = Dragonrend();

        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes, TopicOf(nodes), nodes), specialEdition,
            BethesdaGame.Skyrim);

        Assert.True(specialEdition.SkyrimSpecialEdition);
        Assert.False(original.SkyrimSpecialEdition);
        Assert.False(oblivion.SkyrimSpecialEdition);
        Assert.True(xbox.BigEndianQuests);
        Assert.Null(story.Rule);
        Assert.Equal(DragonrendStored, F.Ids(story.Nodes));
    }

    /// <summary>
    ///     Skyrim's INDX index is UNSIGNED: 0xFFFF reads 65535 (Oblivion's signed reader would give -1). Near miss: -1.
    /// </summary>
    [Fact]
    public void Skyrim_stages_are_unsigned()
    {
        RawSubrecord[] quest = [new("INDX", MaxIndex), new("INDX", BitConverter.GetBytes((ushort)10))];

        Assert.Equal(UnsignedStages, QuestStageScales.FromSkyrimSubrecords([(0x100u, quest)])[0x100]);
    }

    /// <summary>
    ///     Skyrim.esm alone, in any letter case, with no load-order entry, is its master alone (second fix list C3);
    ///     Update.esm alone, one entry, or a dump is not, and Morrowind's rule has no master file. Near miss: the file
    ///     name compared with its case, or an entry ignored.
    /// </summary>
    [Fact]
    public void Master_alone_is_skyrim_esm_with_no_entry()
    {
        var skyrim = StoryOrderRules.For(BethesdaGame.Skyrim);

        Assert.True(StoryOrderRules.MasterAlone(skyrim, @"E:\Games\Skyrim\Data\Skyrim.esm", 0));
        Assert.True(StoryOrderRules.MasterAlone(skyrim, @"E:\Games\Skyrim\Data\SKYRIM.ESM", 0));
        Assert.False(StoryOrderRules.MasterAlone(skyrim, @"E:\Games\Skyrim\Data\Update.esm", 0));
        Assert.False(StoryOrderRules.MasterAlone(skyrim, @"E:\Games\Skyrim\Data\Skyrim.esm", 1));
        Assert.False(StoryOrderRules.MasterAlone(skyrim, @"E:\Dumps\Skyrim.dmp", 0));
        Assert.False(StoryOrderRules.MasterAlone(StoryOrderRules.For(BethesdaGame.Morrowind), "Morrowind.esm", 0));
        Assert.True(StoryOrderRules.OrderIsRead(skyrim, "Skyrim.esm", 0, null, NoFiles));
        Assert.False(StoryOrderRules.OrderIsRead(skyrim, "Skyrim.esm", 1, null, NoFiles));
    }

    /// <summary>
    ///     The Details line: for Skyrim.esm alone the rows say "The game tests this response 3rd of 3." and the tooltip
    ///     says why; with another plugin loaded, "3rd of 3 in the file." and "How Skyrim orders them is not read." The
    ///     (i) note is Skyrim's two sentences. Near miss: Read with another plugin, or the file's words for Skyrim.esm
    ///     alone.
    /// </summary>
    [Fact]
    public void The_details_line_is_read_only_for_skyrim_esm_alone()
    {
        var nodes = Cycle();
        var stored = new DialogueStoredChain(nodes, TopicOf(nodes), nodes);

        var alone = Build(DialogueStoryChain.Arrange(stored, Scales(), BethesdaGame.Skyrim, orderIsRead: true));
        var merged = Build(DialogueStoryChain.Arrange(stored, Scales(), BethesdaGame.Skyrim));

        Assert.Equal(CycleRead, alone.Rows.Select(row => row.TestOrderText));
        Assert.Equal("With Skyrim.esm alone, Skyrim walks a topic's responses in the file's order (read in TESV.exe; " +
                     "Skyrim.esm stores no PNAM).", alone.Rows[0].TestOrderTip);
        Assert.Equal(CycleFile, merged.Rows.Select(row => row.TestOrderText));
        Assert.Equal("The order the file stores them in. How Skyrim orders them is not read.",
            merged.Rows[0].TestOrderTip);
        Assert.Equal("In story order (ours): each person's lines by the quest stage they need, earliest first. Their " +
                     "other lines each stay right after the line of theirs the file has before it, or first.",
            merged.OrderNote);
    }

    private static readonly string[] NoFiles = [];

    private static int[] Arrange(params StoryItem[] items) =>
        StoryOrder.Arrange(items, StoryOrderRules.For(BethesdaGame.Skyrim)!);

    private static StoryItem Item(int stored, uint? speaker, int? key) => new(stored, Quest, speaker, key);

    private static QuestStageScales Scales() => QuestStageScales.From([(Quest, (IEnumerable<int>)Stages)]);

    /// <summary>A Skyrim or Oblivion parse with one QUST record of the given form version and byte order.</summary>
    private static RecordCollection Records(BethesdaGame game, ushort formVersion, bool bigEndian) =>
        new()
        {
            Game = game,
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = Quest,
                    RecordType = "QUST",
                    IsBigEndian = bigEndian,
                    Descriptor = new DetectedMainRecord("QUST", 0, 0, Quest, 0, bigEndian) { FormVersion = formVersion }
                }
            ]
        };

    /// <summary>The topic node whose DIAL names the quest (QNAM), as the tree builds it for Skyrim.</summary>
    private static TopicDialogueNode TopicOf(InfoDialogueNode[] nodes) =>
        new()
        {
            Topic = new DialogTopicRecord
            {
                FormId = Topic,
                EditorId = "MQ204PaarDragonrend3Topic",
                QuestFormId = Quest
            },
            TopicFormId = Topic,
            TopicName = "MQ204PaarDragonrend3Topic",
            InfoChain = [.. nodes]
        };

    /// <summary>0x000556CD as stored: GetStage == 190, == 180, == 140, no quest on the INFOs.</summary>
    private static InfoDialogueNode[] Dragonrend() =>
    [
        Line(0x0003FA3F, F.Condition(F.GetStage, F.Equal, 190, Quest)),
        Line(0x00055981, F.Condition(F.GetStage, F.Equal, 180, Quest)),
        Line(0x0003FA40, F.Condition(F.GetStage, F.Equal, 140, Quest))
    ];

    /// <summary>The 3-cycle as INFOs: A (stage 20), B (no stage test), C (stage 10).</summary>
    private static InfoDialogueNode[] Cycle() =>
    [
        Line(0x3001, F.Condition(F.GetStage, F.Equal, 20, Quest)),
        Line(0x3002, F.Condition(F.GetItemCount, F.Greater, 0, 0x00035750)),
        Line(0x3003, F.Condition(F.GetStage, F.Equal, 10, Quest))
    ];

    private static InfoDialogueNode Line(uint formId, DialogueCondition condition) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                TopicFormId = Topic,
                SpeakerFormId = Paarthurnax,
                Responses = [new DialogueResponse { Text = "Line." }],
                Conditions = [condition]
            }
        };

    private static ResponseListPlan Build(DialogueStoryChain story) =>
        ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(), ResponseOrderSource.StoredPlugin,
            id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"), _ => ResponseWhen.None, null,
            ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")), game: BethesdaGame.Skyrim, story: story);
}

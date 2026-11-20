using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-MW (DIALOGUE-STORY-ORDER A.2 item 4, D.2; review/mwalt.py): Morrowind's story order. A slice is one
///     speaker's lines; a named slice is reversed, then its keyed lines go by key (equal keys: in the reversed order),
///     each keyless line right after the keyed line before it in that reversed order; a named slice with no key is
///     reversed too when the list holds a key; a slice whose speaker is not named orders only its keyed lines. Every
///     expected order below is worked by hand in its comment; every case states its near miss and fails on today's code
///     (StoryOrderRules.For gives Morrowind no rule, ReversedBeside throws), except
///     A_list_without_a_journal_test_keeps_todays_note, which pins what does NOT change and passes on today's code
///     too (a pin of no change).
/// </summary>
public sealed class MorrowindStoryOrderTests
{
    private const string Journal = "TG_Test";
    private const uint Ethys = 0x10;
    private const uint Favel = 0x11;
    private const uint Stacey = 0x12;
    private const uint Elegal = 0x13;

    private static readonly int[] JournalEntries = [10, 20, 50, 100];
    private static readonly int[] CycleOrder = [2, 0, 1];
    private static readonly int[] CycleInverse = [1, 2, 0];
    private static readonly int[] PillowBook = [2, 1, 0];
    private static readonly int[] PillowBookForward = [2, 0, 1];
    private static readonly int[] KeylessReversed = [1, 0, 2, 3];
    private static readonly int[] KeylessStored = [0, 1, 2, 3];
    private static readonly int[] NotNamed = [2, 1, 0, 3];
    private static readonly int[] NotNamedAsNamed = [3, 2, 1, 0];
    private static readonly int[] EqualKeys = [4, 3, 2, 1, 0];
    private static readonly int[] EqualKeysStored = [2, 3, 4, 1, 0];
    private static readonly int[] Interleaved = [2, 3, 0, 1];
    private static readonly int[] InterleavedGathered = [2, 0, 3, 1];
    private static readonly int[] StoredIdSlices = [2, 1, 0, 5, 4, 3];
    private static readonly int[] StoredIdsAsNotNamed = [1, 4, 2, 0, 3, 5];

    private static readonly string[] CycleDetails =
    [
        "The game tests this response 3rd of 3.", "The game tests this response 1st of 3.",
        "The game tests this response 2nd of 3."
    ];

    private static readonly string[] CycleInverseDetails =
    [
        "The game tests this response 2nd of 3.", "The game tests this response 3rd of 3.",
        "The game tests this response 1st of 3."
    ];

    /// <summary>
    ///     A 3-CYCLE, one speaker: stored A (10), B (20), C (no journal test). Reversed: C, B, A; C has no keyed line
    ///     before it and goes to the front; then by key A (10), B (20): C, A, B, the stored positions 2, 0, 1. Near
    ///     miss: the inverse, 1, 2, 0, which a permutation read the wrong way gives.
    /// </summary>
    [Fact]
    public void A_three_cycle_is_reversed_then_ordered_by_key()
    {
        var order = Arrange(Item(0, Ethys, 10), Item(1, Ethys, 20), Item(2, Ethys, null));

        Assert.Equal(CycleOrder, order);
        Assert.NotEqual(CycleInverse, order);
    }

    /// <summary>
    ///     Pillow Book's shape: a Choice reply stored between stages, latest first as Morrowind stores them: A (20),
    ///     B (no key), C (10). Reversed: C, B, A; B follows C, the keyed line before it in that order; by key C (10)
    ///     with B, then A (20): 2, 1, 0. Near miss: B after the line STORED before it (A, the later stage), 2, 0, 1,
    ///     which Oblivion's and Skyrim's neighbor rule gives.
    /// </summary>
    [Fact]
    public void A_choice_reply_between_stages_stays_after_the_earlier_stage()
    {
        var order = Arrange(Item(0, Ethys, 20), Item(1, Ethys, null), Item(2, Ethys, 10));

        Assert.Equal(PillowBook, order);
        Assert.NotEqual(PillowBookForward, order);
    }

    /// <summary>
    ///     Brallion's shape: Gentleman Jim Stacey's two lines test no journal, two other speakers' lines do; Stacey's
    ///     named slice is reversed in its own places (rows 1 and 2 swap), the others stay. Near miss: Stacey's lines as
    ///     stored (the rule applied only to keyed slices).
    /// </summary>
    [Fact]
    public void A_named_slice_without_a_key_is_reversed_where_the_list_holds_a_key()
    {
        var order = Arrange(Item(0, Stacey, null), Item(1, Stacey, null), Item(2, Elegal, 10), Item(3, Favel, 10));

        Assert.Equal(KeylessReversed, order);
        Assert.NotEqual(KeylessStored, order);
    }

    /// <summary>
    ///     A slice whose speaker is not named (stored K20, X, K10, Y): only its keyed lines are ordered, among their
    ///     places (K10 into the first, K20 into the third), and X and Y keep theirs: 2, 1, 0, 3. Near miss: the named
    ///     rule, reversed then beside: Y, K10, X, K20 (3, 2, 1, 0).
    /// </summary>
    [Fact]
    public void A_not_named_slice_orders_only_its_keyed_lines()
    {
        var order = Arrange(Item(0, null, 20), Item(1, null, null), Item(2, null, 10), Item(3, null, null));

        Assert.Equal(NotNamed, order);
        Assert.NotEqual(NotNamedAsNamed, order);
    }

    /// <summary>
    ///     "conspiracy against the Emperor"'s shape: one speaker, keys 100, 50, 10, 10, 10. Reversed: 4, 3, 2, 1, 0;
    ///     the three tens keep that reversed order: 4, 3, 2, then 50 (1), then 100 (0). Near miss: equal keys in stored
    ///     order, 2, 3, 4, 1, 0 (Skyrim's and Fallout 3's tie).
    /// </summary>
    [Fact]
    public void Equal_keys_keep_the_reversed_order()
    {
        var order = Arrange(Item(0, Ethys, 100), Item(1, Ethys, 50), Item(2, Ethys, 10), Item(3, Ethys, 10),
            Item(4, Ethys, 10));

        Assert.Equal(EqualKeys, order);
        Assert.NotEqual(EqualKeysStored, order);
    }

    /// <summary>
    ///     Two speakers stored interleaved (X 20, Y 5, X 10, Y 1) stay interleaved: X's two lines swap in places 1 and
    ///     3, Y's in places 2 and 4: 2, 3, 0, 1. Near miss: the speakers gathered, 2, 0, 3, 1.
    /// </summary>
    [Fact]
    public void Interleaved_speakers_stay_interleaved()
    {
        var order = Arrange(Item(0, Ethys, 20), Item(1, Favel, 5), Item(2, Ethys, 10), Item(3, Favel, 1));

        Assert.Equal(Interleaved, order);
        Assert.NotEqual(InterleavedGathered, order);
    }

    /// <summary>
    ///     "filthy lizard"'s shape through the chain, with speakers known only by their stored ONAM ids (as in a plugin
    ///     opened without the master that holds the actors: the row shows the id): each id is a named slice of its
    ///     own, and each line's key is read on the journal the slice tests most. Per speaker 15, 1, none: reversed
    ///     none, 1, 15, so 2, 1, 0 and 5, 4, 3. Near miss: the ids read as "not named" (one slice, keyed lines only):
    ///     1, 4, 2, 0, 3, 5.
    /// </summary>
    [Fact]
    public void Stored_onam_ids_are_named_speakers()
    {
        InfoDialogueNode[] nodes =
        [
            Node(1, "ethys savil", Filter("3", 15)), Node(2, "ethys savil", Filter("3", 1)),
            Node(3, "Ethys Savil", Filter("3", 1, "A1_Other")), Node(4, "favel gobor", Filter("3", 15)),
            Node(5, "favel gobor", Filter("3", 1)), Node(6, "favel gobor")
        ];

        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes), Scales(), BethesdaGame.Morrowind,
            orderIsRead: true);

        Assert.Equal(StoredIdSlices, story.StoredPositions);
        Assert.NotEqual(StoredIdsAsNotNamed, story.StoredPositions);
        Assert.False(story.NotNamedKeyed);
        Assert.Equal(TestOrderKind.Read, story.TestOrder);
    }

    /// <summary>
    ///     The plan: the 3-cycle's rows say "The game tests this response 3rd of 3.", "1st", "2nd" (each row's place in
    ///     the order Morrowind.exe tests them in), the tooltip names the rules read; the (i) note is Morrowind's story
    ///     sentences and no longer the merged-order note. Near miss: the inverse's "2nd", "3rd", "1st", the file
    ///     wording, or Dialogue_Order_MergedNote in the (i) note.
    /// </summary>
    [Fact]
    public void The_plan_names_the_order_the_game_tests()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(CycleNodes()), Scales(),
            BethesdaGame.Morrowind, orderIsRead: true);

        var plan = Build(story, ResponseOrderSource.MergedLoadOrder, English());

        Assert.Equal(CycleDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.NotEqual(CycleInverseDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.All(plan.Rows, row => Assert.Equal("Morrowind.exe tests a topic's responses in the order this line " +
                                                  "counts and says the first that passes (Morrowind rules 1, 3 and " +
                                                  "4, read in the game's program; two details of the merge are " +
                                                  "inferred).", row.TestOrderTip));
        Assert.Equal(TestOrderKind.Read, plan.TestOrder);
        Assert.Equal("In story order (ours): each person's lines by the journal entry they need, earliest first. A " +
                     "line that needs no entry follows their next line in the list, or comes first if it is their " +
                     "last.",
            plan.OrderNote);
        Assert.DoesNotContain(English().GetString("Dialogue_Order_MergedNote"), plan.InfoNote,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Morrowind list where no line tests a journal keeps its order and today's note (the merged-order note; the
    ///     chain's note for one plugin) and draws no Details line. Near miss: the NoKey sentence ("... its own quest's
    ///     stages": a Morrowind line has no quest), or a Details line.
    /// </summary>
    [Fact]
    public void A_list_without_a_journal_test_keeps_todays_note()
    {
        var stored = new DialogueStoredChain([Node(1, "ethys savil"), Node(2, "ethys savil")]);
        var story = DialogueStoryChain.Arrange(stored, Scales(), BethesdaGame.Morrowind);

        var merged = Build(story, ResponseOrderSource.MergedLoadOrder, English());
        var chain = Build(story, ResponseOrderSource.PluginChain, English());

        Assert.False(story.Arranged);
        Assert.Equal(English().GetString("Dialogue_Order_MergedNote"), merged.OrderNote);
        Assert.Equal(English().GetString("Dialogue_Order_FileOrderNote"), chain.OrderNote);
        Assert.Equal(TestOrderKind.None, merged.TestOrder);
        Assert.All(merged.Rows, row => Assert.Null(row.TestOrderText));
    }

    /// <summary>
    ///     A slice whose speaker is not named holds a key: the (i) note is the first sentence alone (its keyless lines
    ///     keep their places, so the second would not be true). Near miss: the two sentences.
    /// </summary>
    [Fact]
    public void A_keyed_not_named_slice_gets_the_first_sentence_alone()
    {
        var story = DialogueStoryChain.Arrange(
            new DialogueStoredChain([Node(1, null, Filter("3", 50)), Node(2, null), Node(3, null, Filter("3", 10))]),
            Scales(), BethesdaGame.Morrowind);

        var plan = Build(story, ResponseOrderSource.PluginChain, English());

        Assert.True(story.NotNamedKeyed);
        Assert.Equal("In story order (ours): each person's lines by the journal entry they need, earliest first.",
            plan.OrderNote);
    }

    /// <summary>
    ///     A culture without an ordinal rule here gets the plain number: "The game tests this response 3 of 3." Near
    ///     miss: "3rd" in a German display.
    /// </summary>
    [Fact]
    public void A_culture_without_an_ordinal_rule_gets_the_plain_number()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(CycleNodes()), Scales(),
            BethesdaGame.Morrowind, orderIsRead: true);

        var plan = Build(story, ResponseOrderSource.PluginChain,
            ApplicationStrings.Create(CultureInfo.GetCultureInfo("de-DE")));

        Assert.Equal("The game tests this response 3 of 3.", plan.Rows[0].TestOrderText);
    }

    /// <summary>
    ///     A Choice step (second fix list A1): its rows are lines 2, 3 and 5 of a topic of five (the lines testing the
    ///     choice), so each row's Details line names its place in the TOPIC: the 3-cycle's rows read "The game tests
    ///     this response 5th of 5.", "2nd of 5", "3rd of 5". Near miss: the places among the step's three ("3rd of 3",
    ///     "1st of 3", "2nd of 3").
    /// </summary>
    [Fact]
    public void A_choice_step_names_the_place_in_its_topic()
    {
        var cycle = CycleNodes();
        InfoDialogueNode[] topic = [ActorNode(10), cycle[0], cycle[1], ActorNode(11), cycle[2]];

        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(cycle, null, topic), Scales(),
            BethesdaGame.Morrowind, orderIsRead: true);
        var plan = Build(story, ResponseOrderSource.PluginChain, English());

        Assert.Equal(ChoiceDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.NotEqual(CycleDetails, plan.Rows.Select(row => row.TestOrderText));
    }

    /// <summary>
    ///     The order is read only when the load holds every master the opened file names (second fix list B3):
    ///     Tribunal.esm alone (its header names Morrowind.esm) is not; with Morrowind.esm loaded, in any letter case,
    ///     and Morrowind.esm alone (no master) it is; unknown masters are not. Then the line is the file's ("3rd of 3
    ///     in the file.", "How Morrowind orders them is not read."). Near miss: the read claim for Tribunal.esm alone.
    /// </summary>
    [Fact]
    public void The_order_is_read_only_with_every_master_loaded()
    {
        var rule = StoryOrderRules.For(BethesdaGame.Morrowind);
        var masters = Tes3PluginMasters.Read(TribunalHeader);

        Assert.Equal(TribunalMasters, masters);
        Assert.False(StoryOrderRules.OrderIsRead(rule, "Tribunal.esm", 0, masters, TribunalAlone));
        Assert.True(StoryOrderRules.OrderIsRead(rule, "Tribunal.esm", 1, masters, TribunalWithMaster));
        Assert.True(StoryOrderRules.OrderIsRead(rule, "Morrowind.esm", 0, [], MorrowindAlone));
        Assert.False(StoryOrderRules.OrderIsRead(rule, "Morrowind.esm", 0, null, MorrowindAlone));
        Assert.False(StoryOrderRules.OrderIsRead(StoryOrderRules.For(BethesdaGame.Oblivion), "Oblivion.esm", 0,
            [], OblivionAlone));

        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(CycleNodes()), Scales(),
            BethesdaGame.Morrowind, orderIsRead: false);
        var plan = Build(story, ResponseOrderSource.PluginChain, English());

        Assert.Equal(TestOrderKind.File, plan.TestOrder);
        Assert.Equal("3rd of 3 in the file.", plan.Rows[0].TestOrderText);
        Assert.Equal("The order the file stores them in. How Morrowind orders them is not read.",
            plan.Rows[0].TestOrderTip);
    }

    private static readonly string[] ChoiceDetails =
    [
        "The game tests this response 5th of 5.", "The game tests this response 2nd of 5.",
        "The game tests this response 3rd of 5."
    ];

    private static readonly string[] TribunalMasters = ["Morrowind.esm"];
    private static readonly string[] TribunalAlone = ["Tribunal.esm"];
    private static readonly string[] TribunalWithMaster = ["morrowind.ESM", "Tribunal.esm"];
    private static readonly string[] MorrowindAlone = ["Morrowind.esm"];
    private static readonly string[] OblivionAlone = ["Oblivion.esm"];

    /// <summary>
    ///     A TES3 header record: HEDR (300 bytes of zeros), MAST "Morrowind.esm" with its zero, DATA (8 bytes):
    ///     16 + 308 + 22 + 16 bytes, its size word 346.
    /// </summary>
    private static readonly byte[] TribunalHeader = TribunalHeaderBytes();

    private static byte[] TribunalHeaderBytes()
    {
        var bytes = new List<byte>();
        bytes.AddRange("TES3"u8.ToArray());
        bytes.AddRange(BitConverter.GetBytes(346u));
        bytes.AddRange(new byte[8]);
        bytes.AddRange("HEDR"u8.ToArray());
        bytes.AddRange(BitConverter.GetBytes(300u));
        bytes.AddRange(new byte[300]);
        bytes.AddRange("MAST"u8.ToArray());
        bytes.AddRange(BitConverter.GetBytes(14u));
        bytes.AddRange("Morrowind.esm\0"u8.ToArray());
        bytes.AddRange("DATA"u8.ToArray());
        bytes.AddRange(BitConverter.GetBytes(8u));
        bytes.AddRange(new byte[8]);
        return [.. bytes];
    }

    private static int[] Arrange(params StoryItem[] items) =>
        StoryOrder.Arrange(items, StoryOrderRules.For(BethesdaGame.Morrowind)!);

    private static StoryItem Item(int stored, uint? speaker, int? key) => new(stored, null, speaker, key);

    /// <summary>The 3-cycle as INFOs of one actor: A (Journal &gt;= 10), B (&gt;= 20), C (no journal test).</summary>
    private static InfoDialogueNode[] CycleNodes() =>
        [ActorNode(1, Filter("3", 10)), ActorNode(2, Filter("3", 20)), ActorNode(3)];

    private static InfoDialogueNode ActorNode(uint formId, params Tes3InfoCondition[] conditions)
    {
        var node = Node(formId, "ethys savil", conditions);
        return node with { Info = node.Info with { SpeakerFormId = Ethys } };
    }

    private static QuestStageScales Scales() =>
        QuestStageScales.From([], [(Journal, (IEnumerable<int>)JournalEntries), ("A1_Other", JournalEntries)]);

    private static InfoDialogueNode Node(uint formId, string? storedSpeaker, params Tes3InfoCondition[] conditions) =>
        new()
        {
            Info = new DialogueRecord
            {
                FormId = formId,
                Responses = [new DialogueResponse { Text = "Line " + formId.ToString(CultureInfo.InvariantCulture) }],
                Tes3 = new Tes3InfoDetail { Speaker = storedSpeaker, Conditions = conditions }
            }
        };

    private static Tes3InfoCondition Filter(string op, int value, string journal = Journal) =>
        new()
        {
            Stored = "04JX" + op + journal,
            TypeCode = "4",
            FunctionCode = "JX",
            OperatorCode = op,
            Variable = journal,
            IntValue = value
        };

    private static ResponseListPlan Build(DialogueStoryChain story, ResponseOrderSource order,
        IStringCatalog strings) =>
        ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(), order,
            id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"), _ => ResponseWhen.None, null, strings,
            game: BethesdaGame.Morrowind, story: story);

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}

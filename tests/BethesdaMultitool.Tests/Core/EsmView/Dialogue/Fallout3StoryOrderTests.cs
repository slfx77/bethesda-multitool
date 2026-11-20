using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-FO3 (DIALOGUE-STORY-ORDER A.2 item 5, D.4): Fallout 3 orders only its keyed lines, among the places they
///     hold, in every slice (named or not); a line without a key keeps its own place. Every expected order is worked
///     by hand in its comment; every case fails on today's code (Fallout 3 has no rule) and states its near miss.
/// </summary>
public sealed class Fallout3StoryOrderTests
{
    private const uint Quest = 0x000C8020;
    private const uint Betty = 0x0002449C;

    private static readonly int[] Stages = [10, 15, 20, 25, 30, 35, 45];
    private static readonly int[] CycleOrder = [2, 0, 1];
    private static readonly int[] CycleInverse = [1, 2, 0];
    private static readonly int[] KeylessInPlace = [2, 1, 3, 0];
    private static readonly int[] KeylessBeside = [2, 3, 0, 1];
    private static readonly int[] EqualKeys = [0, 1];
    private static readonly int[] EqualKeysReversed = [1, 0];
    private static readonly uint[] BettyStored = [0x000C802D, 0x000C802E, 0x000C802F, 0x000C8030];
    private static readonly uint[] BettyStory = [0x000C8030, 0x000C802F, 0x000C802E, 0x000C802D];

    private static readonly string[] CycleDetails =
        ["3rd of 3 in the file.", "1st of 3 in the file.", "2nd of 3 in the file."];

    /// <summary>
    ///     A 3-CYCLE, one speaker: keys 20, 30, 10. Sorted into the same three places: 10 (stored 2), 20 (0), 30 (1):
    ///     2, 0, 1. Near miss: the inverse, 1, 2, 0.
    /// </summary>
    [Fact]
    public void A_three_cycle_of_keyed_lines()
    {
        var order = Arrange(Item(0, Betty, 20), Item(1, Betty, 30), Item(2, Betty, 10));

        Assert.Equal(CycleOrder, order);
        Assert.NotEqual(CycleInverse, order);
    }

    /// <summary>
    ///     A named slice A (30), X (no key), B (10), C (20): X keeps the second place, the keyed lines fill the others
    ///     by key, B, C, A: 2, 1, 3, 0. Near miss: Skyrim's neighbor rule (X after A, the line stored before it): B, C,
    ///     A, X (2, 3, 0, 1).
    /// </summary>
    [Fact]
    public void A_keyless_line_keeps_its_place_in_a_named_slice()
    {
        var order = Arrange(Item(0, Betty, 30), Item(1, Betty, null), Item(2, Betty, 10), Item(3, Betty, 20));

        Assert.Equal(KeylessInPlace, order);
        Assert.NotEqual(KeylessBeside, order);
    }

    /// <summary>Equal keys keep the stored order: 0, 1. Near miss: Morrowind's reversed tie, 1, 0.</summary>
    [Fact]
    public void Equal_keys_keep_the_stored_order()
    {
        var order = Arrange(Item(0, Betty, 10), Item(1, Betty, 10));

        Assert.Equal(EqualKeys, order);
        Assert.NotEqual(EqualKeysReversed, order);
    }

    /// <summary>
    ///     MQ04BettyTLReminder's shape through the chain and the plan (Betty's four lines at stages 45, 35, 25, 15):
    ///     15, 25, 35, 45; the Details line is the file's, with "How Fallout 3 orders them is not read.", and the (i)
    ///     note is Fallout 3's one sentence. Near miss: the stored order, or the Read wording.
    /// </summary>
    [Fact]
    public void Bettys_reminders_read_earliest_first()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(Betty4()), Scales(), BethesdaGame.Fallout3);

        var plan = Build(story);

        Assert.Equal(BettyStory, F.Ids(story.Nodes));
        Assert.NotEqual(BettyStored, F.Ids(story.Nodes));
        Assert.Equal("4th of 4 in the file.", plan.Rows[0].TestOrderText);
        Assert.Equal("The order the file stores them in. How Fallout 3 orders them is not read.",
            plan.Rows[0].TestOrderTip);
        Assert.Equal("In story order (ours): each person's lines that need a stage of their own quest are put " +
                     "earliest first; the others stay where the file has them.", plan.OrderNote);
    }

    /// <summary>
    ///     The 3-cycle's Details lines through the chain: "3rd", "1st", "2nd" of 3. Near miss: the inverse's "2nd",
    ///     "3rd", "1st".
    /// </summary>
    [Fact]
    public void The_details_lines_name_each_rows_place_in_the_file()
    {
        InfoDialogueNode[] nodes =
        [
            Line(0x3001, 20), Line(0x3002, 30), Line(0x3003, 10)
        ];

        var plan = Build(DialogueStoryChain.Arrange(new DialogueStoredChain(nodes), Scales(), BethesdaGame.Fallout3));

        Assert.Equal(CycleDetails, plan.Rows.Select(row => row.TestOrderText));
    }

    /// <summary>
    ///     Two speakers stored interleaved, A (30), B (20), A (10), B (5): each speaker's keyed lines are ordered in
    ///     that speaker's own places, A's 10 into place 1 and 30 into place 3, B's 5 into place 2 and 20 into place 4:
    ///     2, 3, 0, 1. Near miss: one order over both speakers, 3, 2, 1, 0 (second fix list D3).
    /// </summary>
    [Fact]
    public void Interleaved_speakers_are_ordered_in_their_own_places()
    {
        const uint other = 0x00024000;
        var order = Arrange(Item(0, Betty, 30), Item(1, other, 20), Item(2, Betty, 10), Item(3, other, 5));

        Assert.Equal(InterleavedOrder, order);
        Assert.NotEqual(OneOrder, order);
    }

    /// <summary>
    ///     A list where no line needs a stage keeps the file's order and says so with the NoKey sentence, and draws no
    ///     Details line. Near miss: Fallout 3's story sentence, or a Details line.
    /// </summary>
    [Fact]
    public void A_list_without_a_keyed_line_says_the_file_order()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.NoStageTests()), F.FlagonScales(),
            BethesdaGame.Fallout3);

        var plan = Build(story);

        Assert.Equal("In the order the file stores them: no line here can be ordered by its own quest's stages.",
            plan.OrderNote);
        Assert.All(plan.Rows, row => Assert.Null(row.TestOrderText));
    }

    private static readonly int[] InterleavedOrder = [2, 3, 0, 1];
    private static readonly int[] OneOrder = [3, 2, 1, 0];

    private static int[] Arrange(params StoryItem[] items) =>
        StoryOrder.Arrange(items, StoryOrderRules.For(BethesdaGame.Fallout3)!);

    private static StoryItem Item(int stored, uint? speaker, int? key) => new(stored, Quest, speaker, key);

    private static QuestStageScales Scales() =>
        QuestStageScales.From([(Quest, (IEnumerable<int>)Stages)]);

    private static InfoDialogueNode[] Betty4() =>
        [Line(0x000C802D, 45), Line(0x000C802E, 35), Line(0x000C802F, 25), Line(0x000C8030, 15)];

    private static InfoDialogueNode Line(uint formId, int stage) =>
        F.Node(formId, "Line.", Quest, Betty, F.Condition(F.GetStage, F.Equal, stage, Quest));

    private static ResponseListPlan Build(DialogueStoryChain story) =>
        ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(), ResponseOrderSource.StoredPlugin,
            id => string.Create(CultureInfo.InvariantCulture, $"Speaker {id}"), _ => ResponseWhen.None, null,
            English(), game: BethesdaGame.Fallout3, story: story);

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}

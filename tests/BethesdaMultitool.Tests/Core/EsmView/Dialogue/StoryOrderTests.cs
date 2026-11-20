using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER A.2, Revision 2): story order changes nothing but the order of one speaker's
///     lines of one quest among the places those lines already hold. Each case is a list of items in the source's order
///     and the expected positions; every case fails on today's code (StoryOrder does not exist) and states its near
///     miss.
/// </summary>
public sealed class StoryOrderTests
{
    private const uint Quest = 0x10;
    private const uint OtherQuest = 0x11;
    private const uint Newheim = 0x35740;
    private const uint Myvryna = 0x3529A;
    private const uint Lex = 0x3486E;
    private const uint Agarmir = 0x1FC54;
    private const uint Thoronir = 0x15E9E;

    private static readonly int[] Stored3 = [0, 1, 2];
    private static readonly int[] Reversed3 = [2, 1, 0];
    private static readonly int[] HeirloomStory = [2, 1, 0];
    private static readonly int[] TwoSpeakersInPlace = [2, 1, 0, 5, 4, 3];
    private static readonly int[] TwoSpeakersGathered = [2, 5, 1, 4, 0, 3];
    private static readonly int[] InterleavedSwap = [2, 1, 0];
    private static readonly int[] InterleavedGathered = [2, 0, 1];
    private static readonly int[] QuestsInPlace = [2, 1, 0];
    private static readonly int[] QuestsGathered = [2, 0, 1];
    private static readonly int[] NotNamed = [0, 3, 2, 1];
    private static readonly int[] NotNamedAsNamed = [3, 1, 2, 0];
    private static readonly int[] EqualKeysStored = [2, 0, 1];
    private static readonly int[] EqualKeysReversed = [2, 1, 0];
    private static readonly int[] AfterTheKeyed = [2, 1, 0];
    private static readonly int[] BetweenTheKeyed = [2, 0, 1];
    private static readonly int[] KeylessSliceKept = [0, 1, 3, 2];
    private static readonly int[] OneRow = [0];

    /// <summary>
    ///     The owner's example, Heirloom: no key (stored before the keyed lines: last), 33, 0, one speaker: 3, 2, 1.
    ///     Near miss: the stored 1, 2, 3 (today's order).
    /// </summary>
    [Fact]
    public void Heirloom_comes_out_three_two_one()
    {
        var order = Arrange(Item(0, Quest, Newheim, null), Item(1, Quest, Newheim, 33), Item(2, Quest, Newheim, 0));

        Assert.Equal(HeirloomStory, order);
        Assert.NotEqual(Stored3, order);
    }

    /// <summary>
    ///     Two speakers of one quest, each stored latest first (SE35's shape): each is reversed in its own places:
    ///     3, 2, 1, 6, 5, 4. Near miss: one order by key over both speakers, 3, 6, 2, 5, 1, 4.
    /// </summary>
    [Fact]
    public void Two_speakers_are_each_ordered_in_their_own_places()
    {
        var order = Arrange(Item(0, Quest, Agarmir, 30), Item(1, Quest, Agarmir, 20), Item(2, Quest, Agarmir, 10),
            Item(3, Quest, Thoronir, 30), Item(4, Quest, Thoronir, 20), Item(5, Quest, Thoronir, 10));

        Assert.Equal(TwoSpeakersInPlace, order);
        Assert.NotEqual(TwoSpeakersGathered, order);
    }

    /// <summary>
    ///     A SPEAKER INTERLEAVED AS STORED STAYS INTERLEAVED: "Lex to Myvryna" (Myvryna, Lex, Myvryna, all at stage 70)
    ///     stays 1, 2, 3 (near miss: gathered 1, 3, 2); with Myvryna's second line at an earlier stage her two lines
    ///     swap in her two places, Lex keeps his: 3, 2, 1 (near miss: gathered 3, 1, 2).
    /// </summary>
    [Fact]
    public void An_interleaved_speaker_stays_interleaved()
    {
        var lex = Arrange(Item(0, Quest, Myvryna, 70), Item(1, Quest, Lex, 70), Item(2, Quest, Myvryna, 70));
        var swap = Arrange(Item(0, Quest, Myvryna, 70), Item(1, Quest, Lex, 70), Item(2, Quest, Myvryna, 50));

        Assert.Equal(Stored3, lex);
        Assert.Equal(InterleavedSwap, swap);
        Assert.NotEqual(InterleavedGathered, swap);
    }

    /// <summary>
    ///     A quest's lines keep their places (a shared topic): one speaker's lines of two quests, stored quest A (20),
    ///     quest B (5), quest A (10): A's two lines swap in A's places, B's line stays: 3, 2, 1. Near miss: the quests
    ///     gathered (3, 1, 2), or one order by key over both quests (2, 3, 1).
    /// </summary>
    [Fact]
    public void A_quests_lines_keep_their_places()
    {
        var order = Arrange(Item(0, Quest, Newheim, 20), Item(1, OtherQuest, Newheim, 5),
            Item(2, Quest, Newheim, 10));

        Assert.Equal(QuestsInPlace, order);
        Assert.NotEqual(QuestsGathered, order);
    }

    /// <summary>
    ///     A NOT-NAMED slice (Pell's Gate's shape: lines of two factions, joined GetIsIDs, so no speaker is named): the
    ///     keyed lines are ordered among the keyed lines' places and a keyless line keeps its own place: 1, 4, 3, 2.
    ///     Near miss: the named slice's rule, which moves the first faction's keyless line to the end: 4, 2, 3, 1.
    /// </summary>
    [Fact]
    public void A_not_named_slice_orders_only_its_keyed_lines()
    {
        var order = Arrange(Item(0, Quest, null, null), Item(1, Quest, null, 20), Item(2, Quest, null, null),
            Item(3, Quest, null, 10));

        Assert.Equal(NotNamed, order);
        Assert.NotEqual(NotNamedAsNamed, order);
    }

    /// <summary>Equal keys keep the stored order: 10, 10, 5 is 3, 1, 2. Near miss: 3, 2, 1.</summary>
    [Fact]
    public void Equal_keys_keep_the_stored_order()
    {
        var order = Arrange(Item(0, Quest, Newheim, 10), Item(1, Quest, Newheim, 10), Item(2, Quest, Newheim, 5));

        Assert.Equal(EqualKeysStored, order);
        Assert.NotEqual(EqualKeysReversed, order);
    }

    /// <summary>
    ///     Oblivion's places of a keyless line (A.2 item 4): stored after every keyed line, it comes first (20, 10, no
    ///     key: 3, 2, 1); stored between keyed lines, right after the keyed one stored before it (20, no key, 10: 3, 1,
    ///     2). Near miss: the keyless line last in both, as "no key" would read.
    /// </summary>
    [Fact]
    public void A_keyless_line_goes_first_or_after_its_neighbor()
    {
        var after = Arrange(Item(0, Quest, Newheim, 20), Item(1, Quest, Newheim, 10), Item(2, Quest, Newheim, null));
        var between = Arrange(Item(0, Quest, Newheim, 20), Item(1, Quest, Newheim, null),
            Item(2, Quest, Newheim, 10));

        Assert.Equal(AfterTheKeyed, after);
        Assert.Equal(BetweenTheKeyed, between);
    }

    /// <summary>
    ///     A slice without a key keeps its order beside a keyed slice: speaker A (no keys) stays, speaker B (20, 10)
    ///     swaps: 1, 2, 4, 3. Near miss: A reversed too (Morrowind's rule, not Oblivion's).
    /// </summary>
    [Fact]
    public void A_slice_without_a_key_keeps_its_order()
    {
        var order = Arrange(Item(0, Quest, Myvryna, null), Item(1, Quest, Myvryna, null), Item(2, Quest, Lex, 20),
            Item(3, Quest, Lex, 10));

        Assert.Equal(KeylessSliceKept, order);
    }

    /// <summary>A list with no key, and a list of one row, keep the source's order. Near miss: reversed.</summary>
    [Fact]
    public void No_key_or_one_row_keeps_the_source_order()
    {
        var none = Arrange(Item(0, Quest, Newheim, null), Item(1, Quest, Newheim, null), Item(2, Quest, Newheim, null));
        var one = Arrange(Item(0, Quest, Newheim, 10));

        Assert.Equal(Stored3, none);
        Assert.NotEqual(Reversed3, none);
        Assert.Equal(OneRow, one);
    }

    /// <summary>
    ///     StoryOrderRules.For gives a rule to the games in RuledGames only and null to EVERY other game, so no other
    ///     game's rows move: Oblivion (by stored place, the file's Details line), Morrowind (reversed, then beside the
    ///     neighbor; its order read where the load qualifies), the original Skyrim (beside the stored neighbor; read
    ///     for Skyrim.esm alone), Fallout 3 (keyed lines only, the file's Details line). Near miss: a rule for any game
    ///     not listed, or none for a listed one.
    /// </summary>
    [Fact]
    public void Only_the_listed_games_have_a_rule()
    {
        var oblivion = StoryOrderRules.For(BethesdaGame.Oblivion);
        var morrowind = StoryOrderRules.For(BethesdaGame.Morrowind);

        Assert.NotNull(oblivion);
        Assert.Equal(SliceOrder.ByStoredPlace, oblivion.NamedSlices);
        Assert.Equal("Dialogue_Story_Note_Oblivion", oblivion.NoteKey);
        Assert.False(oblivion.ReadsOrder);
        Assert.Equal("Dialogue_Story_Note_NoKey", oblivion.NoKeyNoteKey);
        Assert.NotNull(morrowind);
        Assert.Equal(SliceOrder.ReversedBeside, morrowind.NamedSlices);
        Assert.Equal("Dialogue_Story_Note_Morrowind", morrowind.NoteKey);
        Assert.True(morrowind.ReadsOrder);
        Assert.Null(morrowind.NoKeyNoteKey);
        var skyrim = StoryOrderRules.For(BethesdaGame.Skyrim);
        Assert.NotNull(skyrim);
        Assert.Equal(SliceOrder.BesideNeighbor, skyrim.NamedSlices);
        Assert.Equal("Dialogue_Story_Note_Skyrim", skyrim.NoteKey);
        Assert.Equal("Skyrim.esm", skyrim.MasterFileName);
        var fallout3 = StoryOrderRules.For(BethesdaGame.Fallout3);
        Assert.NotNull(fallout3);
        Assert.Equal(SliceOrder.KeyedOnly, fallout3.NamedSlices);
        Assert.Equal("Dialogue_Story_Note_Fallout3", fallout3.NoteKey);
        Assert.False(fallout3.ReadsOrder);
        Assert.All(RuledGames, game => Assert.NotNull(StoryOrderRules.For(game)));
        Assert.All(Enum.GetValues<BethesdaGame>().Where(game => !RuledGames.Contains(game)),
            game => Assert.Null(StoryOrderRules.For(game)));
    }

    private static readonly BethesdaGame[] RuledGames =
        [BethesdaGame.Oblivion, BethesdaGame.Morrowind, BethesdaGame.Skyrim, BethesdaGame.Fallout3];

    private static int[] Arrange(params StoryItem[] items) =>
        StoryOrder.Arrange(items, StoryOrderRules.For(BethesdaGame.Oblivion)!);

    private static StoryItem Item(int stored, uint quest, uint? speaker, int? key) => new(stored, quest, speaker, key);
}

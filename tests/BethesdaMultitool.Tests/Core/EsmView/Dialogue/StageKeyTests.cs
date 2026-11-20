using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     STORY-OB (DIALOGUE-STORY-ORDER M.2, Revision 2): a response's story key, the earliest stage of its own quest at
///     which its stage tests can hold, on the quest's stored stages plus 0. Every case fails on today's code (StageKey
///     does not exist) and states its near miss. The functions are Oblivion's (by name from its table).
/// </summary>
public sealed class StageKeyTests
{
    private const uint Quest = 0x0001_0000;
    private const uint OtherQuest = 0x0001_0001;

    private static readonly int[] Stages = [10, 20, 30, 40];
    private static readonly int[] ErthorStages = [10, 17, 30, 40, 80, 100];
    private static readonly int[] GapStages = [30, 40];

    /// <summary>GetStage == 33 on Heirloom's quest (22, 33, 95) is 33. Near miss: no key.</summary>
    [Fact]
    public void An_exact_stage_is_its_key()
    {
        var key = Key(F.FlagonStages, F.Flagon, F.Condition(F.GetStage, F.Equal, 33, F.Flagon));

        Assert.Equal(new StageKey(StageKeyStatus.Key, 33), key);
    }

    /// <summary>
    ///     A lower bound: >= 20 is 20, > 20 the next STORED stage, 30 (near miss: 21, a stage the quest does not
    ///     have, or 20, the bound itself).
    /// </summary>
    [Fact]
    public void A_lower_bound_is_the_earliest_stored_stage_it_allows()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 20),
            Key(Stages, Quest, F.Condition(F.GetStage, F.GreaterOrEqual, 20, Quest)));
        Assert.Equal(new StageKey(StageKeyStatus.Key, 30),
            Key(Stages, Quest, F.Condition(F.GetStage, F.Greater, 20, Quest)));
    }

    /// <summary>
    ///     An upper bound alone (&lt; 10, != 10) keeps key 0, the smallest stage left, marked Upper (the design's S5).
    ///     Near miss: key 10, or no key.
    /// </summary>
    [Fact]
    public void An_upper_bound_alone_keeps_key_zero()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Upper, 0),
            Key(Stages, Quest, F.Condition(F.GetStage, F.Less, 10, Quest)));
        Assert.Equal(new StageKey(StageKeyStatus.Upper, 0),
            Key(Stages, Quest, F.Condition(F.GetStage, F.NotEqual, 10, Quest)));
    }

    /// <summary>
    ///     The operator is the type byte's top three bits: 0x60 is >= (20), 0x80 is &lt; (Upper, 0). Near miss: the
    ///     bits read the other way round.
    /// </summary>
    [Fact]
    public void The_operator_is_the_type_bytes_top_three_bits()
    {
        var greaterOrEqual = F.Condition(F.GetStage, F.GreaterOrEqual, 20, Quest);
        var less = F.Condition(F.GetStage, F.Less, 20, Quest);

        Assert.Equal(0x60, greaterOrEqual.Type);
        Assert.Equal(0x80, less.Type);
        Assert.Equal(new StageKey(StageKeyStatus.Key, 20), Key(Stages, Quest, greaterOrEqual));
        Assert.Equal(new StageKey(StageKeyStatus.Upper, 0), Key(Stages, Quest, less));
    }

    /// <summary>GetStageDone(q, 30) == 1 gives the stages from 30 on: 30. Near miss: no key, or 0.</summary>
    [Fact]
    public void Stage_done_gives_the_stages_from_it()
    {
        Assert.Equal(new StageKey(StageKeyStatus.Key, 30),
            Key(Stages, Quest, F.Condition(F.GetStageDone, F.Equal, 1, Quest, 30)));
    }

    /// <summary>
    ///     GetStageDone(q, 30) == 0 bounds NOTHING (a quest can set its stages out of order: S5): beside GetStage == 40
    ///     the key is 40. Near miss: Impossible, the reading "stages below 30" intersected with 40.
    /// </summary>
    [Fact]
    public void Stage_not_done_bounds_nothing()
    {
        var key = Key(Stages, Quest, F.Condition(F.GetStageDone, F.Equal, 0, Quest, 30),
            F.Condition(F.GetStage, F.Equal, 40, Quest));

        Assert.Equal(new StageKey(StageKeyStatus.Key, 40), key);
        Assert.Equal(new StageKey(StageKeyStatus.Upper, 0),
            Key(Stages, Quest, F.Condition(F.GetStageDone, F.Equal, 0, Quest, 30)));
    }

    /// <summary>
    ///     Erthor's "Rescued him yourself" (0x0002D926 under MG01Destruct: GetStage >= 80 and GetStageDone(30) == 0)
    ///     is 80. Near miss: Impossible (Revision 1's reading, which put it last as a line without a key).
    /// </summary>
    [Fact]
    public void Erthors_shape_is_eighty()
    {
        var key = Key(ErthorStages, Quest, F.Condition(F.GetStage, F.GreaterOrEqual, 80, Quest),
            F.Condition(F.GetStageDone, F.Equal, 0, Quest, 30));

        Assert.Equal(new StageKey(StageKeyStatus.Key, 80), key);
    }

    /// <summary>
    ///     An OR group with a member that is not a stage test bounds nothing (no key); the same two conditions joined
    ///     by AND give 20. Near miss: the OR group read as an AND.
    /// </summary>
    [Fact]
    public void An_or_group_with_another_test_bounds_nothing()
    {
        var or = Key(Stages, Quest, F.Condition(F.GetStage, F.Equal, 20, Quest, or: true),
            F.Condition(F.GetItemCount, F.Greater, 0, 0x5000));
        var and = Key(Stages, Quest, F.Condition(F.GetStage, F.Equal, 20, Quest),
            F.Condition(F.GetItemCount, F.Greater, 0, 0x5000));

        Assert.Equal(StageKey.NoKey, or);
        Assert.Equal(new StageKey(StageKeyStatus.Key, 20), and);
    }

    /// <summary>
    ///     An OR group of stage tests is the union of its members' stages: == 30 OR == 10 is 10. Near miss: 30, the
    ///     first member alone.
    /// </summary>
    [Fact]
    public void An_or_group_of_stage_tests_is_their_union()
    {
        var key = Key(Stages, Quest, F.Condition(F.GetStage, F.Equal, 30, Quest, or: true),
            F.Condition(F.GetStage, F.Equal, 10, Quest));

        Assert.Equal(new StageKey(StageKeyStatus.Key, 10), key);
    }

    /// <summary>A stage test on another quest, and one against a global, give no key. Near miss: 20.</summary>
    [Fact]
    public void Another_quest_or_a_global_gives_no_key()
    {
        Assert.Equal(StageKey.NoKey, Key(Stages, Quest, F.Condition(F.GetStage, F.Equal, 20, OtherQuest)));
        Assert.Equal(StageKey.NoKey,
            Key(Stages, Quest, F.Condition(F.GetStage, F.Equal, 20, Quest, global: true)));
    }

    /// <summary>== 37 on stages 30 and 40 leaves no stage: Impossible, no key. Near miss: 37, or 40.</summary>
    [Fact]
    public void A_stage_the_quest_does_not_have_is_impossible()
    {
        var key = Key(GapStages, Quest, F.Condition(F.GetStage, F.Equal, 37, Quest));

        Assert.Equal(new StageKey(StageKeyStatus.Impossible, null), key);
    }

    /// <summary>
    ///     No quest, or a quest whose stages are not read, gives no key. Near miss: 20 from the test alone.
    /// </summary>
    [Fact]
    public void No_quest_or_no_stages_give_no_key()
    {
        var condition = F.Condition(F.GetStage, F.Equal, 20, Quest);
        var info = new DialogueRecord { FormId = 1, Conditions = [condition] };

        Assert.Equal(StageKey.NoKey, StageKey.For(info, null, Stages, BethesdaGame.Oblivion));
        Assert.Equal(StageKey.NoKey, StageKey.For(info, Quest, null, BethesdaGame.Oblivion));
    }

    private static StageKey Key(int[] stages, uint quest, params DialogueCondition[] conditions) =>
        StageKey.For(new DialogueRecord { FormId = 1, QuestFormId = quest, Conditions = [.. conditions] }, quest,
            stages, BethesdaGame.Oblivion);
}

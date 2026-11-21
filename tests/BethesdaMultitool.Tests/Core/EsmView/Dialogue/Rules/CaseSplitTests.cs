using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules.NewVegasAnswerFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4, fix list M2, M3): the case split, two levels, the leaves
///     joined; and which steps are a conversation (KindFor, AnswerPlanner.Start). Synthetic records only. On the base
///     every test fails to compile (CaseSplit, SplitChoice, WalkLine.Test and KindFor do not exist).
/// </summary>
public sealed class CaseSplitTests
{
    /// <summary>
    ///     Doc Mitchell's shape: response 0x10 tests a variable, 0x11 tests the same variable the same way (so it is
    ///     reached only when 0x10's test fails, and then fails too), 0x12 passes. The split joins to 0x10 and 0x12.
    ///     Near miss: the walk alone names all three (Doc's "1, 5 or 6").
    /// </summary>
    [Fact]
    public void Doc_mitchells_shape_joins_to_the_first_and_the_third()
    {
        var (rules, state) = F.Setup([F.Info(0x10, [F.Variable(13)]), F.Info(0x11, [F.Variable(13)]), F.Info(0x12)]);

        var split = CaseSplit.Choose(rules, F.Node(), state, NewVegasWalkKind.Greeting);

        Assert.NotNull(split);
        Assert.Equal("10,11,12", Ids(split.Base.Candidates));
        Assert.Equal(ChoiceKind.Undetermined, split.Kind);
        Assert.Equal("10,12", Ids(split.MayBeSaid));
        Assert.False(split.LeavesOpen);
        Assert.False(split.MayBeNothing);
        Assert.NotNull(split.Test);
        Assert.Equal("==", split.Test.Operator);
        Assert.Equal("Determined 10", Leaf(split.IfHolds));
        Assert.Equal("Determined 12", Leaf(split.IfNot));
        Assert.Equal(2, split.Leaves.Count);
    }

    /// <summary>
    ///     Two levels and no third: four open responses on three variables, the fourth on the third variable again
    ///     after the third, then one that passes. Level one splits on variable 1, level two on variable 2; the
    ///     response on variable 3 that only a third level would rule out stays named, and a leaf stays open. Near miss:
    ///     a third level (0x14 gone) or none (the same set, but no branches).
    /// </summary>
    [Fact]
    public void The_split_stops_after_two_levels()
    {
        var (rules, state) = F.Setup([
            F.Info(0x11, [F.Variable(1)]), F.Info(0x12, [F.Variable(2)]), F.Info(0x13, [F.Variable(3)]),
            F.Info(0x14, [F.Variable(3)]), F.Info(0x15)
        ]);

        var split = CaseSplit.Choose(rules, F.Node(), state, NewVegasWalkKind.Greeting);

        Assert.NotNull(split);
        Assert.Equal(2, CaseSplit.Levels);
        Assert.Equal(7, CaseSplit.MaxWalks);
        Assert.Equal("11,12,13,14,15", Ids(split.MayBeSaid));
        Assert.True(split.LeavesOpen);
        Assert.Equal(3, split.Leaves.Count);
        Assert.NotNull(split.IfNot);
        Assert.NotNull(split.IfNot.Test);
        Assert.Null(split.IfNot.IfNot!.Test);
        Assert.Equal((uint)2, split.IfNot.Test.Quantity.Parameter2);
    }

    /// <summary>
    ///     Leaves that agree give Determined, and an OR member is split: 0x20's one group is "variable 5 is 0 OR
    ///     variable 5 is not 0"; supposing the first member holds or not decides the second too, so 0x20 passes in both
    ///     leaves. Near miss: Undetermined 0x20 and 0x21 (the walk alone, or a group never split).
    /// </summary>
    [Fact]
    public void Agreeing_leaves_give_determined_and_an_or_member_is_split()
    {
        var either = new[] { F.Variable(5, "==", 0, F.Or), F.Variable(5, "!=", 0) };
        var (rules, state) = F.Setup([F.Info(0x20, either), F.Info(0x21)]);

        var split = CaseSplit.Choose(rules, F.Node(), state, NewVegasWalkKind.Greeting);

        Assert.NotNull(split);
        Assert.Equal("20,21", Ids(split.Base.Candidates));
        Assert.Equal(ChoiceKind.Determined, split.Kind);
        Assert.Equal("20", Ids(split.MayBeSaid));
        Assert.NotNull(split.Test);
        Assert.Equal(2, split.Test.GroupSize);
    }

    /// <summary>
    ///     GetRandomPercent and a test against a clock global (a clock COMPARAND) are never split: the result is the
    ///     walk's own, with no test. A test OF a clock global (GetGlobalValue GameHour &gt; 6) has a fact and is split.
    ///     Near miss: a split on either (two branches).
    /// </summary>
    [Fact]
    public void Random_draws_and_a_clock_comparand_are_never_split()
    {
        var againstClock = F.Variable(13, ">", BitConverter.UInt32BitsToSingle(F.GameHour), F.AgainstGlobal);
        var (rules, state) = F.Setup([F.Info(0x30, [F.Drawn()]), F.Info(0x31, [againstClock]), F.Info(0x32)]);

        var split = CaseSplit.Choose(rules, F.Node(), state, NewVegasWalkKind.Greeting);

        Assert.NotNull(split);
        Assert.Null(split.Test);
        Assert.Null(split.IfHolds);
        Assert.Equal("30,31,32", Ids(split.MayBeSaid));
        Assert.True(split.LeavesOpen);
        Assert.All(split.Base.Walk, line => Assert.Null(line.Test));
    }

    /// <summary>
    ///     In NV-ANSWER only a step from the NPC picker is a conversation: GREETING walks as the greeting, another
    ///     topic as a menu topic whose previous topic is not stated; a reply, a topic button or a record link is none;
    ///     no speaker or no rule set is none. Near miss: a reply step walked (W2's), or every topic walked as the
    ///     greeting.
    /// </summary>
    [Fact]
    public void Only_a_step_from_the_npc_picker_is_a_conversation()
    {
        var (rules, state) = F.Setup([F.Info(0x40, topic: F.Greeting), F.Info(0x41)], F.Greeting);

        Assert.Same(NewVegasWalkKind.Greeting, rules.KindFor(F.Node(F.Greeting), DialogueStepEntry.Picker, state));
        Assert.Same(NewVegasWalkKind.MenuWithoutPreviousTopic,
            rules.KindFor(F.Node(), DialogueStepEntry.Picker, state));
        Assert.Null(rules.KindFor(F.Node(), DialogueStepEntry.Reply, state));
        Assert.Null(rules.KindFor(F.Node(), DialogueStepEntry.TopicButton, state));
        Assert.Null(rules.KindFor(F.Node(), DialogueStepEntry.RecordLink, state));
        Assert.Null(rules.KindFor(F.Node(), DialogueStepEntry.Picker, state with { Speaker = null }));

        Assert.NotNull(AnswerPlanner.Start(rules, F.Node(F.Greeting), DialogueStepEntry.Picker, F.Speaker));
        Assert.False(AnswerPlanner.Start(rules, F.Node(F.Greeting), DialogueStepEntry.Picker, F.Speaker)!.Asked);
        Assert.True(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker)!.Asked);
        Assert.Null(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, null));
        Assert.Null(AnswerPlanner.Start(null, F.Node(), DialogueStepEntry.Picker, F.Speaker));
        Assert.Null(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Reply, F.Speaker));
    }

    /// <summary>
    ///     Fix list S6: the entry is checked before any state is built, and a new-game record the pane already holds
    ///     is reused, not read again. Near miss: a second NewGameState.For over every actor on each step.
    /// </summary>
    [Fact]
    public void A_start_reuses_the_known_new_game_record()
    {
        var (rules, state) = F.Setup([F.Info(0xD0)]);
        var known = state.Quests;

        var start = AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Picker, F.Speaker, known);

        Assert.NotNull(start);
        Assert.Same(known, Assert.IsType<NewVegasConversationState>(start.State).Quests);
        Assert.Null(AnswerPlanner.Start(rules, F.Node(), DialogueStepEntry.Reply, F.Speaker, known));
    }

    /// <summary>
    ///     A dump and a missing master get no rule set (nothing is shown); a TES4 file opened alone counts its own
    ///     masters, a selected view its missing ones. Near miss: a rule set for a DLC without its master.
    /// </summary>
    [Fact]
    public void Only_plugins_with_every_master_get_rules()
    {
        var records = F.Records([F.Info(0x50)]);

        Assert.Null(DialogueRuleSet.For(records, DialogueSourceKind.MemoryDump, true));
        Assert.Null(DialogueRuleSet.For(records, DialogueSourceKind.Plugins, false));
        Assert.True(DialogueRuleSet.MastersComplete(0, null));
        Assert.False(DialogueRuleSet.MastersComplete(1, null));
        Assert.False(DialogueRuleSet.MastersComplete(null, null));
        Assert.False(DialogueRuleSet.MastersComplete(null, Path.Combine(Path.GetTempPath(), "nv-answer-none.esm")));
    }

    private static string Leaf(SplitChoice? branch)
    {
        Assert.NotNull(branch);
        return branch.Kind + " " + Ids(branch.MayBeSaid);
    }

    private static string Ids(IEnumerable<WalkEntry> entries) =>
        string.Join(",", entries.Select(entry => entry.Info.FormId.ToString("X", CultureInfo.InvariantCulture)));
}

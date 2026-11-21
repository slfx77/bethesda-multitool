using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules.NewVegasAnswerFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4, fix list M2): THE FACT RULE, "a fact is a statement about a
///     QUANTITY ..., kept as its (operator, value) statements; every test of that quantity is decided when the
///     statements decide it", and the ONE place that reads statements (NewGameConditionRules.Evaluate with a
///     conversation). On the base every test fails to compile (FactStatements, WalkTest and ConversationState.Facts do
///     not exist); each also names the near miss a plausible wrong rule gives.
/// </summary>
public sealed class FactStatementsTests
{
    /// <summary>
    ///     The review's Chris Haversam case: after "x == 2" holds, "x &lt; 2" does not hold. Near miss: the design's
    ///     first rule ("the same stored condition", no value derived) leaves it open (null).
    /// </summary>
    [Fact]
    public void Equal_two_decides_below_two_as_not_holding()
    {
        var facts = FactStatements.Empty.With("==", 2);

        Assert.False(facts.Decide("<", 2));
        Assert.True(facts.Decide("==", 2));
        Assert.False(facts.Decide("!=", 2));
        Assert.True(facts.Decide(">=", 1));
    }

    /// <summary>
    ///     "x != 0" leaves "x == 1" open: no value is derived (the values allowed are reals). Near miss: a rule that
    ///     derives a flag's other value (true).
    /// </summary>
    [Fact]
    public void Not_zero_leaves_one_open()
    {
        var facts = FactStatements.Empty.With("!=", 0);

        Assert.Null(facts.Decide("==", 1));
        Assert.False(facts.Decide("==", 0));
        Assert.True(facts.Decide("!=", 0));
    }

    /// <summary>"x &gt;= 5" decides "x &gt; 4" and leaves "x == 5" open. Near miss: x == 5 read as holding.</summary>
    [Fact]
    public void At_least_five_decides_above_four_and_leaves_five_open()
    {
        var facts = FactStatements.Empty.With(">=", 5);

        Assert.True(facts.Decide(">", 4));
        Assert.Null(facts.Decide("==", 5));
        Assert.False(facts.Decide("<", 5));
        Assert.Null(facts.Decide(">=", 6));
        Assert.Null(FactStatements.Empty.Decide("==", 5));
    }

    /// <summary>Each operator's negation, both ways; an operator that is not one of the six has none.</summary>
    [Fact]
    public void Each_operator_has_its_negation()
    {
        foreach (var op in new[] { "==", "!=", ">", ">=", "<", "<=" })
        {
            var negation = FactStatements.Negation(op);
            Assert.NotNull(negation);
            Assert.NotEqual(op, negation);
            Assert.Equal(op, FactStatements.Negation(negation));
        }

        Assert.Null(FactStatements.Negation("?"));
        Assert.Throws<ArgumentException>(() => FactStatements.Empty.With("?", 1));
    }

    /// <summary>
    ///     The one place: with a conversation that states the quantity, the open test is decided, both ways; without a
    ///     conversation, or with nothing stated, it stays open, and today's three-argument evaluator (the new-game
    ///     marks) never reads a statement. Near miss: a statement leaking into today's marks (True there too).
    /// </summary>
    [Fact]
    public void A_statement_decides_an_open_test_only_inside_a_conversation()
    {
        var (_, state) = F.Setup([F.Info(0x10)]);
        var rules = NewVegasNewGameConditionRules.Instance;
        var condition = F.Variable(13);
        var test = WalkTest.For(condition, "GetQuestVariable", 1, 0);
        Assert.NotNull(test);
        var holds = state.Suppose(test, true);
        var fails = state.Suppose(test, false);

        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(condition, state.Quests, F.Speaker, state).Outcome.Truth);
        Assert.Equal(ConditionTruth.True, rules.Evaluate(condition, state.Quests, F.Speaker, holds).Outcome.Truth);
        Assert.Equal(ConditionTruth.False, rules.Evaluate(condition, state.Quests, F.Speaker, fails).Outcome.Truth);
        Assert.Equal(ConditionTruth.Unknown, rules.Evaluate(condition, state.Quests, F.Speaker).Truth);
        Assert.Empty(state.Facts);
        Assert.Single(holds.Facts);

        // Another quantity (variable 14) is not decided by the statement about variable 13.
        Assert.Equal(ConditionTruth.Unknown,
            rules.Evaluate(F.Variable(14), state.Quests, F.Speaker, holds).Outcome.Truth);
    }

    /// <summary>
    ///     No fact for GetRandomPercent (a new value at each call) or a comparand that is not known (a clock global
    ///     inside a conversation); a lone condition is one of a group of one. Near miss: a test for either, which the
    ///     case split would then suppose.
    /// </summary>
    [Fact]
    public void Random_draws_and_clock_comparands_have_no_fact()
    {
        var (_, state) = F.Setup([F.Info(0x10)]);
        var rules = NewVegasNewGameConditionRules.Instance;
        var againstClock = F.Variable(13, ">", BitConverter.UInt32BitsToSingle(F.GameHour), F.AgainstGlobal);

        Assert.Null(WalkTest.For(F.Drawn(), "GetRandomPercent", 1, 50));
        Assert.Null(rules.Comparand(againstClock, state.Quests, state));
        Assert.Equal(12f, rules.Comparand(againstClock, state.Quests, null));
        Assert.Null(WalkTest.For(againstClock, "GetQuestVariable", 1, rules.Comparand(againstClock, state.Quests,
            state)));
        Assert.True(WalkTest.For(F.Variable(13), "GetQuestVariable", 1, 0)!.IsLone);
        Assert.False(WalkTest.For(F.Variable(13), "GetQuestVariable", 2, 0)!.IsLone);
    }
}

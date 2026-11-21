using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The case split of DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4 (fix list M2, M3; ours, over read rules): the walk alone
///     names too much (Doc Mitchell's response 5 holds response 1's own test, so at that state it is never said). While
///     a walk's result is Undetermined, its first open test that is a stored condition with a fact (in walk order; lone
///     or a member of an OR group; never GetRandomPercent or a clock comparand: WalkTest.For) is supposed to hold, then
///     not to hold; the fact rule decides every test of that quantity in each rerun; each rerun is split again; the
///     leaves are JOINED: an entry may be said when a leaf says it, and the result is Determined, a pool, Refused or
///     Nothing only when every leaf agrees.
///     <para>
///         THE BOUND: <see cref="Levels" /> levels, so at most <see cref="MaxWalks" /> walks a sentence (ours).
///         Measured on the review's sets (DESIGN-WALK-R3 2.4, r3/out/case_split.txt): two levels take 54 of the 59
///         candidates and 109 of the 125 a third level would remove (120 greetings, 4,000 menu walks); a third doubles
///         the walks. Beyond the bound a named entry is "may be said" by the chooser's own over-approximation
///         (<see cref="SplitChoice.LeavesOpen" />), which the pane's Details says. A person states nothing in
///         NV-ANSWER.
///     </para>
/// </summary>
internal static class CaseSplit
{
    /// <summary>The levels of the split (ours).</summary>
    internal const int Levels = 2;

    /// <summary>The walks a sentence takes at most: 1 + 2 + 4.</summary>
    internal const int MaxWalks = 7;

    /// <summary>
    ///     The joined result for the topic at the state, or null when the rule set gives the topic no verdicts for
    ///     this kind (<see cref="DialogueRuleSet.Choose" /> null).
    /// </summary>
    internal static SplitChoice? Choose(DialogueRuleSet rules, TopicDialogueNode topic, ConversationState state,
        WalkKind kind)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(kind);
        return Split(rules, topic, state, kind, Levels);
    }

    /// <summary>The first open test of a walk that the split may suppose, or null.</summary>
    internal static WalkTest? FirstTest(ResponseChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        foreach (var line in choice.Walk)
        {
            if (line.Test is { } test)
            {
                return test;
            }
        }

        return null;
    }

    /// <summary>A walk with no split: its own kind, entries and whether it may end with nothing said.</summary>
    internal static SplitChoice Leaf(ResponseChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        return new SplitChoice(choice.Kind, MayBeSaidOf(choice), MayBeNothingOf(choice), choice, null, null, null,
            choice.Kind == ChoiceKind.Undetermined)
        {
            Leaves = [choice]
        };
    }

    private static SplitChoice? Split(DialogueRuleSet rules, TopicDialogueNode topic, ConversationState state,
        WalkKind kind, int levels)
    {
        if (rules.Choose(topic, state, kind) is not { } choice)
        {
            return null;
        }

        if (levels == 0 || choice.Kind != ChoiceKind.Undetermined || FirstTest(choice) is not { } test)
        {
            return Leaf(choice);
        }

        var holds = Split(rules, topic, state.Suppose(test, true), kind, levels - 1);
        var fails = Split(rules, topic, state.Suppose(test, false), kind, levels - 1);
        if (holds is null || fails is null)
        {
            return Leaf(choice);
        }

        return Joined(choice, test, holds, fails);
    }

    private static SplitChoice Joined(ResponseChoice choice, WalkTest test, SplitChoice holds, SplitChoice fails)
    {
        List<ResponseChoice> leaves = [.. holds.Leaves, .. fails.Leaves];
        var may = new SortedDictionary<int, WalkEntry>();
        foreach (var leaf in leaves)
        {
            foreach (var entry in MayBeSaidOf(leaf))
            {
                may.TryAdd(entry.Index, entry);
            }
        }

        return new SplitChoice(Agreed(leaves), [.. may.Values], leaves.Exists(MayBeNothingOf), choice, test, holds,
            fails, leaves.Exists(leaf => leaf.Kind == ChoiceKind.Undetermined))
        {
            Leaves = leaves
        };
    }

    /// <summary>The kind every leaf agrees on with the same entries, else Undetermined.</summary>
    private static ChoiceKind Agreed(List<ResponseChoice> leaves)
    {
        var first = leaves[0];
        if (first.Kind == ChoiceKind.Undetermined)
        {
            return ChoiceKind.Undetermined;
        }

        var said = Indices(first.Said);
        return leaves.TrueForAll(leaf => leaf.Kind == first.Kind && Indices(leaf.Said) == said)
            ? first.Kind
            : ChoiceKind.Undetermined;
    }

    private static string Indices(IReadOnlyList<WalkEntry> entries) =>
        string.Join(",", entries.Select(entry => entry.Index));

    /// <summary>Every entry a walk may say: its said entries, or for Undetermined its candidates.</summary>
    private static IReadOnlyList<WalkEntry> MayBeSaidOf(ResponseChoice choice) =>
        choice.Kind == ChoiceKind.Undetermined ? choice.Candidates : choice.Said;

    /// <summary>
    ///     Whether a walk may end with nothing said: Nothing, or Undetermined with nothing passing on some outcome and
    ///     no response kept as refused there (New Vegas rule 9 cannot fire on the master alone).
    /// </summary>
    private static bool MayBeNothingOf(ResponseChoice choice) =>
        choice.Kind == ChoiceKind.Nothing ||
        (choice.Kind == ChoiceKind.Undetermined && choice.MayFallBack &&
         !choice.Walk.Any(line => line.Step == WalkStep.MayBeRefused));
}

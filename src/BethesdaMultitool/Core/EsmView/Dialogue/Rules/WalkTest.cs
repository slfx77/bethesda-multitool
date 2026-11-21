using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     An open test of a walk that is a stored condition with a fact (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4): the
///     quantity it tests, its operator, the value it compares with (the stored value, or the stored value of the global
///     it names) and the size of its OR group (1: a lone condition). The case split supposes each outcome of the walk's
///     first one (<see cref="ConversationState.Suppose" />).
/// </summary>
internal sealed record WalkTest(QuantityKey Quantity, string Operator, float Value, int GroupSize)
{
    /// <summary>GetRandomPercent draws a new value at each call: no statement about it can hold.</summary>
    private const string DrawnEachCall = "GetRandomPercent";

    /// <summary>The stored condition the test is (its OR group may hold others); the split's lines word it
    ///     alone.</summary>
    internal DialogueCondition? Condition { get; init; }

    /// <summary>True for a condition that stands alone in its group.</summary>
    internal bool IsLone => GroupSize == 1;

    /// <summary>
    ///     The test of <paramref name="condition" />, or null when it has no fact: a function that draws anew at each
    ///     call (GetRandomPercent), a comparand that is not known (a clock global, a global not in the load order:
    ///     <paramref name="comparand" /> null), or an operator that is not one of the six.
    /// </summary>
    /// <param name="condition">The stored condition.</param>
    /// <param name="function">Its function's name in the game's condition table.</param>
    /// <param name="groupSize">The size of its OR group.</param>
    /// <param name="comparand">The value it compares with (NewGameConditionRules.Comparand), or null.</param>
    internal static WalkTest? For(DialogueCondition condition, string function, int groupSize, float? comparand)
    {
        ArgumentNullException.ThrowIfNull(condition);
        if (function == DrawnEachCall || comparand is not { } value ||
            FactStatements.Negation(condition.ComparisonOperator) is null)
        {
            return null;
        }

        return new WalkTest(QuantityKey.Of(condition), condition.ComparisonOperator, value, groupSize)
        {
            Condition = condition
        };
    }
}

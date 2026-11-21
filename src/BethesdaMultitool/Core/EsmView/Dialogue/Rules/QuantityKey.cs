using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The quantity a condition tests (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.4, fix list N20): the function's index, its
///     two parameters, its Run On and its reference, as the CTDA stores them. The Subject is the conversation's
///     speaker, so the key holds no speaker. Two conditions with one key test one value; <see cref="FactStatements" />
///     holds what is stated about it. The reference is the raw offset-24 word (DialogueCondition.Reference): two tests
///     whose ignored storage differs are two quantities, which only keeps a statement from deciding a test it could.
/// </summary>
internal readonly record struct QuantityKey(int Function, uint Parameter1, uint Parameter2, int RunOn, uint Reference)
{
    /// <summary>The quantity <paramref name="condition" /> tests.</summary>
    internal static QuantityKey Of(DialogueCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return new QuantityKey(condition.FunctionIndex, condition.Parameter1, condition.Parameter2,
            unchecked((int)condition.RunOn), condition.Reference);
    }
}

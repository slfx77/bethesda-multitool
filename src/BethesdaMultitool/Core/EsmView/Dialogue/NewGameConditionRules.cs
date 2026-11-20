using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     One game's judgment of a dialogue condition at a <see cref="NewGameState" />. Each game's class names the
///     functions it decides, by name through its own condition table (so its own indices), and where each start value
///     comes from; a function it does not name is Unknown, never a guess. This base holds only the comparison.
/// </summary>
internal abstract class NewGameConditionRules
{
    internal abstract BethesdaGame Game { get; }

    /// <summary>Oblivion, Fallout 3 and New Vegas have rules; null for every other game.</summary>
    internal static NewGameConditionRules? For(BethesdaGame game) => game switch
    {
        BethesdaGame.Oblivion => OblivionNewGameConditionRules.Instance,
        BethesdaGame.Fallout3 => Fallout3NewGameConditionRules.Instance,
        BethesdaGame.FalloutNewVegas => NewVegasNewGameConditionRules.Instance,
        _ => null
    };

    /// <summary>
    ///     The condition's truth: its function's value at the state, compared with the stored value (or, with type
    ///     bit 0x04, with the stored value of the global it names). Unknown when the game's rules do not decide the
    ///     function or the global is not in the facts. Today's new-game marks; the same as the overload below with no
    ///     conversation.
    /// </summary>
    internal ConditionOutcome Evaluate(DialogueCondition condition, NewGameState state, uint? speaker) =>
        Evaluate(condition, state, speaker, null).Outcome;

    /// <summary>
    ///     The condition's truth as <see cref="Evaluate(DialogueCondition, NewGameState, uint?)" /> judges it, read for
    ///     a game's chooser when <paramref name="conversation" /> is given (each game decides what its conversation
    ///     state adds; New Vegas: the stated dispositions, and its clock globals Unknown), and whether the condition is
    ///     one whose failure sets New Vegas rule 9's refusal mark (<c>MarksRefusal</c>: "GetDisposition with &gt; or
    ///     &gt;=, or HasFriendDisposition"; false for every other game). A list whose every false group fails on such a
    ///     condition failed only on disposition (rule 9's kept response).
    /// </summary>
    internal (ConditionOutcome Outcome, bool MarksRefusal) Evaluate(DialogueCondition condition, NewGameState state,
        uint? speaker, ConversationState? conversation)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(state);
        var function = ConditionFunctionTable.For(Game).GetName(condition.FunctionIndex);
        var marksRefusal = MarksRefusal(function, condition);
        if (ValueOf(function, condition, state, speaker, conversation) is not { } value)
        {
            return (ConditionOutcome.Unknown, marksRefusal);
        }

        float target;
        if (condition.UsesGlobalComparison)
        {
            if (GlobalValue(condition.ComparisonGlobalFormId, state, conversation) is not { } stored)
            {
                return (ConditionOutcome.Unknown, marksRefusal);
            }

            target = stored;
        }
        else
        {
            target = condition.ComparisonValue;
        }

        if (Compare(value, condition.ComparisonOperator, target) is not { } holds)
        {
            return (ConditionOutcome.Unknown, marksRefusal);
        }

        return (new ConditionOutcome(holds ? ConditionTruth.True : ConditionTruth.False, value), marksRefusal);
    }

    /// <summary>The comparison in single precision, as the CTDA stores both sides; null for another operator.</summary>
    internal static bool? Compare(float value, string comparisonOperator, float target) => comparisonOperator switch
    {
        "==" => value == target,
        "!=" => value != target,
        ">" => value > target,
        ">=" => value >= target,
        "<" => value < target,
        "<=" => value <= target,
        _ => null
    };

    /// <summary>
    ///     The speaker this game's DATA establishes for the response (each class states its steps), or null: then
    ///     every speaker function is Unknown. The card header's speaker (DialogueRecord.SpeakerFormId) is a display aid
    ///     filled by heuristics and is never judged.
    /// </summary>
    internal abstract uint? EstablishedSpeaker(DialogueRecord info);

    /// <summary>The quest the response itself stores (its QSTI, as each class reads it), or null: no gate.</summary>
    internal abstract uint? ResponseQuest(DialogueRecord info);

    /// <summary>Whether the quest runs at the state (the gate of its responses), null when undecided.</summary>
    internal abstract bool? QuestRuns(uint quest, NewGameState state);

    /// <summary>The value of the condition's function at the state, or null when only play decides.</summary>
    protected abstract float? ValueOf(string function, DialogueCondition condition, NewGameState state,
        uint? speaker);

    /// <summary>
    ///     The value read for a chooser with its conversation state (null: today's marks). The base reads no
    ///     conversation: every game but New Vegas keeps today's values.
    /// </summary>
    protected virtual float? ValueOf(string function, DialogueCondition condition, NewGameState state,
        uint? speaker, ConversationState? conversation) => ValueOf(function, condition, state, speaker);

    /// <summary>A global's value for a type bit 0x04 comparison: its stored value (GLOB FLTV), or null.</summary>
    protected virtual float? GlobalValue(uint formId, NewGameState state, ConversationState? conversation) =>
        state.Facts.Globals.TryGetValue(formId, out var stored) ? stored : null;

    /// <summary>Whether a failing condition sets the game's refusal mark; none but New Vegas's (rule 9).</summary>
    protected virtual bool MarksRefusal(string function, DialogueCondition condition) => false;
}

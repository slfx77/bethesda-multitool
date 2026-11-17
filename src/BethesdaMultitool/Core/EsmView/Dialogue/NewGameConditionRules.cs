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
    ///     function or the global is not in the facts.
    /// </summary>
    internal ConditionOutcome Evaluate(DialogueCondition condition, NewGameState state, uint? speaker)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(state);
        var function = ConditionFunctionTable.For(Game).GetName(condition.FunctionIndex);
        if (ValueOf(function, condition, state, speaker) is not { } value)
        {
            return ConditionOutcome.Unknown;
        }

        float target;
        if (condition.UsesGlobalComparison)
        {
            if (!state.Facts.Globals.TryGetValue(condition.ComparisonGlobalFormId, out target))
            {
                return ConditionOutcome.Unknown;
            }
        }
        else
        {
            target = condition.ComparisonValue;
        }

        if (Compare(value, condition.ComparisonOperator, target) is not { } holds)
        {
            return ConditionOutcome.Unknown;
        }

        return new ConditionOutcome(holds ? ConditionTruth.True : ConditionTruth.False, value);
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
}

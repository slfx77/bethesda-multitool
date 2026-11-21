using System.Collections.Immutable;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     The state a game's chooser walks a topic against (DIALOGUE-SYSTEM-RE design A.3): the base record the player
///     talks to and where it came from, the steps taken, and the facts those steps made unknown. Each game with read
///     rules has its own sealed state (<see cref="NewVegasConversationState" />) holding only what its rules read; this
///     base holds no game's rule (no clock: per game only, design G).
/// </summary>
internal abstract record ConversationState
{
    public required BethesdaGame Game { get; init; }

    /// <summary>The base NPC_ or CREA the player talks to; null: none chosen.</summary>
    public uint? Speaker { get; init; }

    public SpeakerSource SpeakerSource { get; init; }

    public ImmutableList<StepNote> Steps { get; init; } = [];

    /// <summary>The facts a step's unmodeled result made unknown, named (ours, design A.6).</summary>
    public ImmutableList<string> MadeUnknown { get; init; } = [];

    /// <summary>True while no step was taken.</summary>
    public bool IsNewGame => Steps.IsEmpty;

    /// <summary>
    ///     What is stated about each quantity (the fact rule, <see cref="FactStatements" />; DIALOGUE-SYSTEM-RE
    ///     DESIGN-WALK-R3 2.4). Read in ONE place: NewGameConditionRules.Evaluate with a conversation, where the state
    ///     gives a function no value. In NV-ANSWER only the case split fills it (CaseSplit); empty at a new game.
    /// </summary>
    public ImmutableDictionary<QuantityKey, FactStatements> Facts { get; init; } =
        ImmutableDictionary<QuantityKey, FactStatements>.Empty;

    /// <summary>
    ///     This state with one more statement: <paramref name="test" /> supposed to hold, or not to hold (its operator
    ///     negated). Every test of the same quantity is then decided where the statements decide it.
    /// </summary>
    internal ConversationState Suppose(WalkTest test, bool holds)
    {
        ArgumentNullException.ThrowIfNull(test);
        var op = holds
            ? test.Operator
            : FactStatements.Negation(test.Operator) ??
              throw new ArgumentException("A test takes one of the six comparison operators.", nameof(test));
        var known = Facts.GetValueOrDefault(test.Quantity) ?? FactStatements.Empty;
        return this with { Facts = Facts.SetItem(test.Quantity, known.With(op, test.Value)) };
    }
}

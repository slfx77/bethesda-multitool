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
}

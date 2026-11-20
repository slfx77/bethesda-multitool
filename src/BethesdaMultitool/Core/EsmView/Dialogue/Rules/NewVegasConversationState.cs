using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     New Vegas's conversation state (DIALOGUE-SYSTEM-RE design A.3): what its rules 4 to 9 read, and rule 13's said
///     marks as state. As <see cref="NewGame" /> makes it (ours where no rule is named): the plugins as stored before
///     any script runs, every quest at stage 0, none completed, start-enabled quests running (New Vegas rule 4),
///     globals at their stored values EXCEPT the clock globals (GameHour, GameDay, GameMonth, GameYear, GameDaysPassed,
///     TimeScale: Unknown, fix list S11), nothing said (rule 13). Unknown: quest variables, the player's values (its
///     Intelligence unless stated), each speaker's disposition unless stated, the clock, the random draw.
/// </summary>
internal sealed record NewVegasConversationState : ConversationState
{
    /// <summary>
    ///     The quests, globals and actors as today's new-game record holds them (stages, running, variables).
    /// </summary>
    public required NewGameState Quests { get; init; }

    /// <summary>
    ///     New Vegas rule 13, said once: "The said byte is set when a response's result step runs ... for every
    ///     response except Info Refusal (0x10) and only with a speaker; it is global per response and saved". The INFO
    ///     FormIDs whose said byte is set; a Say Once response in it fails (rule 5).
    /// </summary>
    public ImmutableHashSet<uint> SaidInfos { get; init; } = [];

    /// <summary>
    ///     New Vegas rules 5 and 13, Say Once a Day: the (speaker, INFO) pairs on a speaker's dated list. No game time
    ///     passes between steps (ours), so an entry never expires here.
    /// </summary>
    public ImmutableHashSet<(uint Speaker, uint Info)> SaidToday { get; init; } = [];

    /// <summary>
    ///     New Vegas rule 11, the player's known topics in their list order; null: not stated (a later package).
    /// </summary>
    public ImmutableList<uint>? KnownTopics { get; init; }

    /// <summary>
    ///     New Vegas rule 7: the topic the player came from, when stated: a reply step's source topic (inferred: the
    ///     topic the menu passes is the one of the response that offered the choice). From the NPC picker the player
    ///     has always heard the greeting first (rule 12) and may have asked other topics: NOT STATED (null with
    ///     <see cref="PreviousTopicStated" /> false), and a response with a non-empty TCLF is Unknown, never passed
    ///     (fix list S2). <see cref="NewVegasWalkKind.MenuIn" /> turns these two members into a walk kind.
    /// </summary>
    public uint? PreviousTopic { get; init; }

    /// <summary>
    ///     Whether <see cref="PreviousTopic" /> is stated (null with this true: no previous topic given).
    /// </summary>
    public bool PreviousTopicStated { get; init; }

    /// <summary>
    ///     Fix list M5: each speaker's disposition toward the player, by the speaker's base FormID; absent = Unknown.
    ///     Set only by a test or a step that states it (no new setting). GetDisposition on the Subject reads it;
    ///     HasFriendDisposition stays Unknown (its handler and iDialogueDispositionFriendValue's use are not read).
    /// </summary>
    public ImmutableDictionary<uint, float> Dispositions { get; init; } = ImmutableDictionary<uint, float>.Empty;

    /// <summary>New Vegas rules 5 and 15: the player's Intelligence; null = Unknown.</summary>
    public float? PlayerIntelligence { get; init; }

    /// <summary>
    ///     The new-game state of a New Vegas load order (see the type), talking to <paramref name="speaker" />.
    /// </summary>
    /// <param name="records">A New Vegas load order.</param>
    /// <param name="speaker">The base NPC_ or CREA talked to, or null when none is chosen.</param>
    /// <param name="source">Where the speaker comes from.</param>
    internal static NewVegasConversationState NewGame(RecordCollection records, uint? speaker, SpeakerSource source)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.Game != BethesdaGame.FalloutNewVegas || NewGameState.For(records) is not { } quests)
        {
            throw new ArgumentException("A New Vegas conversation state needs New Vegas records.", nameof(records));
        }

        return new NewVegasConversationState
        {
            Game = BethesdaGame.FalloutNewVegas,
            Speaker = speaker,
            SpeakerSource = speaker is null ? SpeakerSource.None : source,
            Quests = quests
        };
    }
}

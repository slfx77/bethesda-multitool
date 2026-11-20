namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     New Vegas's two walk kinds, the non-strict callers its rules 6, 7 and 9 were read for (DIALOGUE-SYSTEM-RE design
///     A.5.1): <see cref="Greeting" /> (GREETING or the forced topic, "chosen with fallback allowed", New Vegas rule
///     12) and <see cref="Menu" /> (a listed topic the player picks). Both fall back to the refused response (rule 9).
///     Only the menu kind applies rule 7's context filter: "Menu (non-strict) callers: only when a previous topic of
///     type 0 is given, a response with a non-empty link-from list (TCLF) must list that topic or ANY (0xD3)." (read by
///     one reader for the link-from details). The previous topic is three-valued here: stated as a topic, stated as
///     none, or not stated (from the NPC picker the player has heard the greeting and may have asked other topics: not
///     stated, fix list S2); while it is not stated a response with a TCLF list is Unknown, never passed.
/// </summary>
internal sealed record NewVegasWalkKind : WalkKind
{
    private NewVegasWalkKind(bool isGreeting, bool previousTopicStated, uint? previousTopic)
    {
        IsGreeting = isGreeting;
        PreviousTopicStated = previousTopicStated;
        PreviousTopic = previousTopic;
    }

    /// <summary>The greeting walk: no context filter (none was read for it).</summary>
    internal static NewVegasWalkKind Greeting { get; } = new(true, false, null);

    /// <summary>A menu walk whose previous topic is not stated: a response with a TCLF list is Unknown.</summary>
    internal static NewVegasWalkKind MenuWithoutPreviousTopic { get; } = new(false, false, null);

    /// <summary>True for the greeting walk.</summary>
    internal bool IsGreeting { get; }

    /// <summary>
    ///     Whether the menu walk's previous topic is stated (null <see cref="PreviousTopic" /> then: none).
    /// </summary>
    internal bool PreviousTopicStated { get; }

    /// <summary>The stated previous topic's FormID, or null (none, or not stated).</summary>
    internal uint? PreviousTopic { get; }

    /// <summary>A menu walk with its previous topic stated: a topic's FormID, or null for none given.</summary>
    internal static NewVegasWalkKind Menu(uint? previousTopic) => new(false, true, previousTopic);

    /// <summary>The menu walk for a state: its previous topic when the state states it, else not stated.</summary>
    internal static NewVegasWalkKind MenuIn(NewVegasConversationState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.PreviousTopicStated ? Menu(state.PreviousTopic) : MenuWithoutPreviousTopic;
    }
}

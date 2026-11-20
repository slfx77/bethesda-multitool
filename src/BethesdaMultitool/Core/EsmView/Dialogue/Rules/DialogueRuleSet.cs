using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     One game's dialogue rules, as read from its program, bound to one complete load order (DIALOGUE-SYSTEM-RE design
///     A.5). Only the signatures live here: each game's walk is a method of its own class (design G: per game only, no
///     shared walk that would let one game's rule leak into another). New Vegas is the one game with a rule set so far
///     (<see cref="NewVegasDialogueRules" />); every other game keeps today's behavior.
///     <para>
///         The members that decide whether a topic is asked, the greeting, the topic list and a step (Asked, Greeting,
///         Offered, Apply of design A.5) arrive with the stepping packages (MW-STEP, NV-STEP); this package lays out
///         the walk and chooses.
///     </para>
/// </summary>
internal abstract class DialogueRuleSet
{
    internal abstract BethesdaGame Game { get; }

    /// <summary>
    ///     The rule set of a load order, or null: for every game without read rules (Fallout 3 included: it keeps
    ///     today's behavior until its own reading), for a memory dump ("only forms resident in the dump": missing
    ///     earlier entries would turn into false verdicts), and for a load order missing a master any of its plugins
    ///     names (fix list S10). The caller computes <paramref name="mastersComplete" /> where it builds its load
    ///     order.
    /// </summary>
    /// <param name="records">The load order's merged records.</param>
    /// <param name="source">What the records were read from.</param>
    /// <param name="mastersComplete">Whether every master any plugin names is in the load order.</param>
    internal static DialogueRuleSet? For(RecordCollection records, DialogueSourceKind source, bool mastersComplete)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (source != DialogueSourceKind.Plugins || !mastersComplete)
        {
            return null;
        }

        return records.Game == BethesdaGame.FalloutNewVegas ? new NewVegasDialogueRules(records) : null;
    }

    /// <summary>The new-game state of this load order, talking to <paramref name="speaker" />.</summary>
    internal abstract ConversationState NewGame(uint? speaker, SpeakerSource source);

    /// <summary>The order the game walks the topic's responses in, or null when it cannot be laid out.</summary>
    internal abstract WalkOrder? Order(TopicDialogueNode topic);

    /// <summary>
    ///     What the game says for the topic at the state when walked as <paramref name="kind" />. Null when this game's
    ///     rules give this topic no verdicts for this kind (design A.5.1), for another game's state or kind, and when
    ///     the walk cannot be laid out.
    /// </summary>
    internal abstract ResponseChoice? Choose(TopicDialogueNode topic, ConversationState state, WalkKind kind);
}

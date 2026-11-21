namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     A step that is a conversation (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.1; AnswerPlanner.Start): its rule set, the
///     new-game state of the speaker talked to, the walk kind, the walk order and the case split's joined result, and
///     whether the sentence states the premise (<see cref="Asked" />: a menu topic opened from the NPC picker was not
///     offered by a response the person walked, so it reads "Asked this at a new game").
/// </summary>
internal sealed record ConversationStart(
    DialogueRuleSet Rules,
    ConversationState State,
    WalkKind Kind,
    WalkOrder Order,
    SplitChoice Split,
    bool Asked)
{
    /// <summary>
    ///     The quest whose gate the game applies to an INFO in this walk (the quest of the group it is walked in, its
    ///     first walk entry of the topic's own; New Vegas rules 3 and 4), or null when it is not walked or its group
    ///     has no quest.
    /// </summary>
    internal uint? GateOf(uint infoFormId)
    {
        WalkEntry? linked = null;
        foreach (var entry in Order.Entries)
        {
            if (entry.Info.FormId != infoFormId)
            {
                continue;
            }

            if (entry.LinkedFromTopic is null)
            {
                return entry.Quest;
            }

            linked ??= entry;
        }

        return linked?.Quest;
    }
}

namespace BethesdaMultitool.Core.EsmView.Dialogue.Rules;

/// <summary>
///     Where a conversation state's speaker comes from (ours, DIALOGUE-SYSTEM-RE design A.3 and A.7): none chosen, the
///     NPC picker, or, for a reply step, the speaker of the response the step left from (inferred from New Vegas rule
///     6 and Morrowind rule 5: the response that offered the choice is the speaker's own).
/// </summary>
internal enum SpeakerSource
{
    None,
    NpcPicker,
    ReplySource
}

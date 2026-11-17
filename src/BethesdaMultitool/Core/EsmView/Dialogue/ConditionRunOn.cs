using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Whom a dialogue condition runs on, read as ConditionDescriber reads it: an implicit Run On is the Subject,
///     an explicit one is <see cref="DialogueConditionRunOnPolicy" />'s text (Oblivion's CTDA has no Run On word,
///     so its only explicit value is Target, from type bit 0x02). In dialogue the Subject is the speaker and the
///     Target the player (ours, stated in the reference note).
/// </summary>
internal static class ConditionRunOn
{
    internal const string Subject = "Subject";
    internal const string Target = "Target";

    /// <summary>"Subject", "Target", or the policy's text for any other Run On.</summary>
    internal static string Of(DialogueCondition condition, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return DialogueConditionRunOnPolicy.ShouldDisplay(condition, game)
            ? DialogueConditionRunOnPolicy.Format(condition, game)
            : Subject;
    }
}

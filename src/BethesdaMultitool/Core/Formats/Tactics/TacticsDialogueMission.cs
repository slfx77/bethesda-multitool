using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     One mission of a Fallout Tactics Dialogue view (TAC-SPEECH): its speech, the install it was read from (the TMIS
///     and TTRG FormIDs its Details link), its quest node's view id and the catalog its words were built in. Every row
///     and topic of the mission holds it.
/// </summary>
internal sealed class TacticsDialogueMission
{
    /// <summary>The mission's speech.</summary>
    public required TacticsMissionSpeech Speech { get; init; }

    /// <summary>The install's speech, which knows the records' FormIDs.</summary>
    public required TacticsSpeechInstall Install { get; init; }

    /// <summary>The quest node's view id.</summary>
    public required uint QuestFormId { get; init; }

    /// <summary>The catalog the view's words were built in.</summary>
    public required IStringCatalog Strings { get; init; }

    /// <summary>The mission's TMIS record, or 0.</summary>
    public uint MissionFormId => Install.MissionFormId(Speech);

    /// <summary>The TTRG record of one of the mission's triggers, or 0.</summary>
    /// <param name="trigger">The trigger.</param>
    /// <returns>The FormID, or 0.</returns>
    public uint TriggerFormId(TacticsSpeechTrigger trigger) => Install.TriggerFormId(trigger);
}

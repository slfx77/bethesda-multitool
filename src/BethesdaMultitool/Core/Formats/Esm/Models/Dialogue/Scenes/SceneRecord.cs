namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     A Fallout 4 SCEN record as stored: a conversation is a scene (Fallout 4 rules 1 to 7), its phases in index order
///     and its actions in stored order. Read by <c>Fallout4SceneReader</c> for Fallout 4 alone: Fallout 76 and
///     Starfield scenes are not read until their own program is read.
///     <para>
///         What the game does with it, by rule: per quest update the scene's phase index moves through
///         <see cref="Phases" /> (rules 1 to 6); every action whose phase range holds the index is started in the same
///         update (rule 7); a Player Dialogue action waits for one of its four options (rules 8, 9, 30 to 32).
///     </para>
///     <para>
///         Not read: the order of actions that start in one phase (no rule fixes it; <see cref="SceneAction.Index" />
///         is the stored order), the actor list (ALID, LNAM, DNAM before the actions), VMAD, the camera and distance
///         overrides, keywords, the template scene and the notes.
///     </para>
/// </summary>
public sealed record SceneRecord : IReflectedEsmModel
{
    /// <summary>The scene's FormID.</summary>
    public uint FormId { get; init; }

    /// <summary>EDID; null when not stored.</summary>
    public string? EditorId { get; init; }

    /// <summary>PNAM, the scene's quest; null when not stored.</summary>
    public uint? QuestFormId { get; init; }

    /// <summary>The scene's FNAM as stored (0 when not stored).</summary>
    public uint Flags { get; init; }

    /// <summary>The phases, in index order (rule 3).</summary>
    public List<ScenePhase> Phases { get; init; } = [];

    /// <summary>The actions, in stored order.</summary>
    public List<SceneAction> Actions { get; init; } = [];

    /// <summary>Whether the record was read big-endian.</summary>
    public bool IsBigEndian { get; init; }

    /// <summary>
    ///     FNAM bit 5 (0x20), what rules 2, 13 and 16 call a player dialogue scene. Not the same fact as holding a
    ///     Player Dialogue action: in Fallout4.esm 18 scenes with such an action lack the bit and 245 with the bit hold
    ///     none (design measurement M[1]).
    /// </summary>
    public bool IsPlayerDialogueScene => (Flags & 0x20) != 0;

    /// <summary>
    ///     FNAM bit 6 (0x40), xEdit "Prevent Player Exit Dialogue", which rules 13 and 17 test. Not read: a templated
    ///     scene (TNAM; 469 in the master) may have its bits 5 and 6 read from its template (TESTopicInfo::StartScene
    ///     reads scene +0xB0 when set, else +0xB8; whether +0xB0 is TNAM is not read): this model holds the scene's
    ///     own FNAM only (35 scenes differ from their template on bit 5, 2 on bit 6, the review's census).
    /// </summary>
    public bool PreventsPlayerExit => (Flags & 0x40) != 0;
}

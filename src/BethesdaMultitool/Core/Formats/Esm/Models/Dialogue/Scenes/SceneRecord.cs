using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     A typed SCEN record. In Fallout 4, a conversation is a scene (Fallout 4 rules 1 to 7), its phases in index order
///     and its actions in stored order. Fallout 76 stores the same with choice lists in place of the four options. The
///     Starfield reader shares the phase and action markers and retains its own flag bits and topic lists.
///     <para>
///         What the game does with it, by rule: per quest update the scene's phase index moves through
///         <see cref="Phases" /> (rules 1 to 6); every action whose phase range holds the index is started in the same
///         update (rule 7); a Player Dialogue action waits for one of its four options (rules 8, 9, 30 to 32).
///     </para>
///     <para>
///         Not read: the order of actions that start in one phase (no rule fixes it; <see cref="SceneAction.Index" />
///         is the stored order), the Fallout 4 actor list, VMAD, the camera and distance
///         overrides, keywords, the template scene and the notes.
///     </para>
/// </summary>
public sealed record SceneRecord : IReflectedEsmModel
{
    /// <summary>The source game selects the meanings of the scene flags.</summary>
    public BethesdaGame Game { get; init; } = BethesdaGame.Fallout4;

    /// <summary>Starfield actor declarations preceding the actions.</summary>
    public List<SceneActor> Actors { get; init; } = [];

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
    ///     Starfield FNAM bit 4 (0x10). Fallout 4 uses bit 5 (0x20), what rules 2, 13 and 16 call a player dialogue scene. Not the same fact as holding a
    ///     Player Dialogue action: in Fallout4.esm 18 scenes with such an action lack the bit and 245 with the bit hold
    ///     none (design measurement M[1]). False for Fallout 76, whose bits are not read.
    /// </summary>
    public bool IsPlayerDialogueScene => Game != BethesdaGame.Fallout76 &&
                                         (Flags & (Game == BethesdaGame.Starfield ? 0x10u : 0x20u)) != 0;

    /// <summary>
    ///     Starfield FNAM bit 5 (0x20). Fallout 4 uses bit 6 (0x40), xEdit "Prevent Player Exit Dialogue", which rules 13 and 17 test. Not read: a templated
    ///     scene (TNAM; 469 in the master) may have its bits 5 and 6 read from its template (TESTopicInfo::StartScene
    ///     reads scene +0xB0 when set, else +0xB8; whether +0xB0 is TNAM is not read): this model holds the scene's
    ///     own FNAM only (35 scenes differ from their template on bit 5, 2 on bit 6, the review's census).
    /// </summary>
    public bool PreventsPlayerExit => (Flags & (Game == BethesdaGame.Starfield ? 0x20u : 0x40u)) != 0;
}

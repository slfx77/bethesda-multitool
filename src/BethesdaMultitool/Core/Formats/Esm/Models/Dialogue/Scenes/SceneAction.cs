namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     One action of a Fallout 4 scene as stored between an ANAM pair (the opening ANAM holds the type, the closing one
///     ends the action). Each field is taken from its first occurrence inside the action, as stored. An action runs
///     while the scene's phase index lies in [StartPhase, EndPhase] (Fallout 4 rule 7).
///     <para>
///         The order of actions that start in the same phase is NOT read: rule 7 starts every in-range action in the
///         same update and no rule orders them, so <see cref="Index" /> (the stored order) is ours to list them by,
///         never the order the game says them in.
///     </para>
///     <para>
///         The four player options (rule 8): slot 0 positive, 1 negative, 2 neutral, 3 question. A Player Dialogue
///         action stores the player's topics in PTOP, NTOP, NETO, QTOP and the NPC's answers in NPOT, NNGT, NNUT, NQUT.
///         An NPC Response action stores ITS topics in the PTOP to QTOP 4CCs (xEdit's layout; measured: all 437 NPC
///         Response actions of Fallout4.esm store those and none of the NPOT group), so they are in
///         <see cref="PlayerTopicFormIds" /> for that type. Which INFO of a slot topic is said is not read here
///         (rules 19 to 30, a later package).
///     </para>
///     <para>
///         Not read: the action's FNAM bits beyond the stored word (bit 25's use, rule 9's selection), the
///         headtracking, camera, emotion, subtype keyword and audio fields, the packages of a Package action, a
///         Timer's seconds, the Start Scene entries' phase and conditions.
///     </para>
/// </summary>
public sealed record SceneAction : IReflectedEsmModel
{
    /// <summary>The action's position in the scene's stored action list, from 0.</summary>
    public int Index { get; init; }

    /// <summary>INAM, the index the editor stored for the action; null when not stored.</summary>
    public uint? StoredIndex { get; init; }

    /// <summary>The original game-specific ANAM code.</summary>
    public ushort StoredType { get; init; }

    /// <summary>The opening ANAM: the action type (rule 7).</summary>
    public SceneActionType Type { get; init; }

    /// <summary>ALID, the alias of the scene's quest that performs the action; null when not stored.</summary>
    public int? AliasId { get; init; }

    /// <summary>
    ///     The name the scene's quest stores for <see cref="AliasId" /> (QUST ALST, ALLS or ALCS, then ALID), set
    ///     after the parse; null when the quest or the alias is not in the file. Whether the alias holds a forced
    ///     reference is not read: the alias's own name is shown.
    /// </summary>
    public string? AliasName { get; init; }

    /// <summary>SNAM, the first phase the action runs in (rule 7); null when not stored (read as phase 0).</summary>
    public uint? StartPhase { get; init; }

    /// <summary>ENAM, the last phase the action runs in (rule 7); null when not stored.</summary>
    public uint? EndPhase { get; init; }

    /// <summary>FNAM, the action's flags as stored (0 when not stored).</summary>
    public uint Flags { get; init; }

    /// <summary>DATA, the topic of a Dialogue or Radio action; null when not stored or zero.</summary>
    public uint? TopicFormId { get; init; }

    /// <summary>
    ///     Fallout 4 PTOP, NTOP, NETO, QTOP in four-slot order: the player's topics of a Player
    ///     Dialogue action, the answer topics of an NPC Response action.
    /// </summary>
    public List<uint> PlayerTopicFormIds { get; init; } = [];

    /// <summary>
    ///     Fallout 4 NPOT, NNGT, NNUT, NQUT in slot order: the NPC's answer topics.
    /// </summary>
    public List<uint> NpcTopicFormIds { get; init; } = [];

    /// <summary>Starfield variable-length ESCE/ESCS choices in stored order, with optional subtype and scene links.</summary>
    public List<StarfieldSceneChoice> StarfieldChoices { get; init; } = [];

    /// <summary>Fallout 76 variable-length ESCE/ESCS choices of a Player Dialogue action, in stored order.</summary>
    public List<Fallout76SceneChoice> Fallout76Choices { get; init; } = [];

    /// <summary>DTGT, the alias the player's lines are said to; null when not stored.</summary>
    public int? DialogueTargetAliasId { get; init; }

    /// <summary>
    ///     DMIN, the shortest wait of a looping Dialogue action, in seconds (rule 35); null when not stored.
    /// </summary>
    public float? LoopMin { get; init; }

    /// <summary>
    ///     DMAX, the longest wait of a looping Dialogue action, in seconds (rule 35); null when not stored.
    /// </summary>
    public float? LoopMax { get; init; }

    /// <summary>Every LCEP of a Start Scene action, in stored order: the scenes it starts.</summary>
    public List<uint> StartSceneFormIds { get; init; } = [];
}

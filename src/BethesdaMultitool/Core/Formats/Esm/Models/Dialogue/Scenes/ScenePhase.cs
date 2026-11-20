using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue.Scenes;

/// <summary>
///     One phase of a Fallout 4 scene as stored between an HNAM pair: its name, its start and completion conditions and
///     its flags. The game runs phases in index order (Fallout 4 rule 3); a phase starts only when its start
///     conditions, tested with the player as subject, hold (rule 5), and ends when its completion conditions hold, or,
///     without any, when its actions are done (rule 6). A walk-away phase (flag bit 0) runs only after the player
///     walked away, every other phase only before (rules 5 and 17).
///     <para>
///         Not read: whether a phase's conditions hold (every condition is Unknown until TESCondition::IsTrue is read
///         for Fallout 4), the order of the actions that start in the phase (rule 7 starts them in the same update),
///         the editor width WNAM and the quest stage SCQS.
///     </para>
/// </summary>
public sealed record ScenePhase : IReflectedEsmModel
{
    /// <summary>The phase index: its position among the scene's phases, from 0.</summary>
    public int Index { get; init; }

    /// <summary>NAM0, the phase's name; null when empty or not stored.</summary>
    public string? Name { get; init; }

    /// <summary>The conditions stored before the phase's first NEXT: whether the phase starts (rule 5).</summary>
    public List<DialogueCondition> StartConditions { get; init; } = [];

    /// <summary>The conditions stored after the first NEXT: whether the phase ends (rule 6).</summary>
    public List<DialogueCondition> CompletionConditions { get; init; } = [];

    /// <summary>
    ///     The phase's FNAM as stored, read whatever its width (the master stores two bytes, u16); 0 when not
    ///     stored.
    /// </summary>
    public uint Flags { get; init; }

    /// <summary>
    ///     Phase flag bit 0, xEdit "Start - WalkAway Phase": runs only after the player walked away (rule 5).
    /// </summary>
    public bool IsWalkAway => (Flags & 0x01) != 0;
}

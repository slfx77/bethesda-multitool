namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     The Fallout 76 INFO fields the shared <c>DialogueRecord</c> does not hold, as stored; null for every other game.
///     Fallout 76's program is not read, so what the game does with them is not stated here.
/// </summary>
public sealed record Fallout76InfoData : IReflectedEsmModel
{
    /// <summary>The ENAM flags: four bytes from form version 153 on, two before; 0 when not stored.</summary>
    public uint Flags { get; init; }

    /// <summary>The INFO record header's form flags (0x40 an INFO group).</summary>
    public uint RecordFlags { get; init; }

    /// <summary>GNAM, the INFO group this INFO is a member of; null when not stored or zero.</summary>
    public uint? GroupFormId { get; init; }

    /// <summary>TSCE, the scene this INFO starts; null when not stored or zero.</summary>
    public uint? StartSceneFormId { get; init; }

    /// <summary>
    ///     NAM0, the name of the phase that scene starts at; null when empty or not stored. Unlike Fallout 4's, a
    ///     Fallout 76 scene link is by the phase's name: of 13,168, 11,486 name a phase of the scene.
    /// </summary>
    public string? StartScenePhaseName { get; init; }

    /// <summary>
    ///     INTV, the index of that phase; null when not stored, as in half of the links that name one. Where both are
    ///     stored they name the same phase.
    /// </summary>
    public uint? StartScenePhase { get; init; }

    /// <summary>Form flag 0x40: this INFO is a group, which its members name in GNAM.</summary>
    public bool IsGroup => (RecordFlags & 0x40) != 0;
}

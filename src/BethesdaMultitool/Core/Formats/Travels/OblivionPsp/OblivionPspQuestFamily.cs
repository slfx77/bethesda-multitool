namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The three record layouts of an Oblivion PSP <c>rwID_QUESTS</c> block (little-endian). The names say the shape, never
///     a date: <see cref="OblivionPspQuestReader" /> picks a family from the stored pairs alone.
/// </summary>
/// <remarks>
///     Measured by the layout study of 2026-11-17 (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and
///     quest resources"): 2006-11-21 stores <see cref="H10Quest236" /> on its 5 quest resources, 2007-1-11, 2007-1-31 and
///     2007-2-1 store <see cref="H10Quest248" /> on 17 each, 2007-4-27 stores <see cref="H14" /> on its 20.
/// </remarks>
internal enum OblivionPspQuestFamily
{
    /// <summary>A 0x10-byte type header (Quest, Stage, Objective arrays), a 236-byte Quest and a 68-byte Objective.</summary>
    H10Quest236,

    /// <summary>A 0x10-byte type header (Quest, Stage, Objective arrays), a 248-byte Quest and an 88-byte Objective.</summary>
    H10Quest248,

    /// <summary>A 0x14-byte type header (Quest, Stage list, Stage, Objective arrays), a 248-byte Quest and an 88-byte Objective.</summary>
    H14
}

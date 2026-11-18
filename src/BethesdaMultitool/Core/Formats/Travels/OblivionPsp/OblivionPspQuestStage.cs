namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Stage record of an Oblivion PSP quest resource (56 bytes in every family; little-endian). The record name is the
///     layout study's; the data's own word is task (<c>HU1_SQ1_TASK1</c>). No Stage number is stored: a Stage's place is
///     its position in stored order.
/// </summary>
/// <remarks>
///     Read (the program reading of the 2007-1-31 boot file, rules 15 and 17, Read by both): Stages become current in
///     stored order, and a Stage made current sends its name (<see cref="OblivionPspQuestStage.Name" />) as a message. When a Stage's text is
///     shown is not read. For any other build the name is only the string at +0x0C.
/// </remarks>
/// <param name="IndexInQuest">Its position among its Quest's Stages, stored order, from 0 (in H14 over every list in order).</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The string the pointer at +0x0C names, or null.</param>
/// <param name="Key">The u32 at +0x10, the string-database key of its text.</param>
/// <param name="IdName">The 32-byte id name at +0x14 up to its first 0x00.</param>
/// <param name="ElementNumber">The element number at +0x34 as stored.</param>
/// <param name="Status">
///     The two status bits of <see cref="OblivionPspQuestStage.ElementNumber" /> in its Quest's status bytes, or null when that element lies past
///     them.
/// </param>
/// <param name="Objectives">Its Objectives, stored order.</param>
internal sealed record OblivionPspQuestStage(
    int IndexInQuest,
    int BlockOffset,
    string? Name,
    uint Key,
    string IdName,
    byte ElementNumber,
    byte? Status,
    IReadOnlyList<OblivionPspQuestObjective> Objectives);

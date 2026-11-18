namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Objective record of an Oblivion PSP quest resource (68 bytes in <see cref="OblivionPspQuestFamily.H10Quest236" />,
///     88 in the other two; little-endian). The record name is the layout study's; the data's own word is goal
///     (<c>MSG_Task2Goal1Complete</c>).
/// </summary>
/// <remarks>
///     <para>
///         The five strings are the pool strings the pointers at +0x04, +0x08, +0x0C, +0x10 and +0x14 name (null for a
///         null pointer). Their member names are the meanings of rule 15 of the program reading of the 2007-1-31 boot file
///         (Read by both): a Stage made current makes each Objective listen for its trigger (+0x08) and its fail trigger
///         (+0x10) and prepare the names it sends when met (+0x0C) and when failed (+0x14). For any other build they are
///         only the strings at those offsets: their meaning is not read there.
///     </para>
///     <para>
///         The type stays a byte. Rule 16 (Read by both, 2006-11-21, 2007-1-31 and 2007-4-27): 0 is met on its trigger, 4
///         compares an item and a count (<see cref="OblivionPspQuestObjective.ItemParameter" />), 5 is met the moment it becomes active; 1 and 2 are
///         met when the payload DIFFERS from the parameter (that inversion Read by one) and 3 when a text equals it (no
///         data file uses 1, 2 or 3); 6 and up never (2006-11-21: 5 and up never). Measured: only 0, 4 and 5 occur.
///     </para>
/// </remarks>
/// <param name="IndexInStage">Its position among its Stage's Objectives, stored order, from 0.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Parameter">The string at +0x04 (an item and a count on type 4), or null.</param>
/// <param name="Trigger">The string at +0x08, or null.</param>
/// <param name="SentWhenMet">The string at +0x0C, or null.</param>
/// <param name="FailTrigger">The string at +0x10, or null.</param>
/// <param name="SentWhenFailed">The string at +0x14, or null.</param>
/// <param name="Type">The type byte as stored.</param>
/// <param name="ElementNumber">The element number as stored.</param>
/// <param name="Status">
///     The two status bits of <see cref="OblivionPspQuestObjective.ElementNumber" /> in its Quest's status bytes, or null when that element lies past
///     them.
/// </param>
/// <param name="ZeroRun">The bytes at +0x18 (40 or 60), 0 on every measured objective.</param>
internal sealed record OblivionPspQuestObjective(
    int IndexInStage,
    int BlockOffset,
    string? Parameter,
    string? Trigger,
    string? SentWhenMet,
    string? FailTrigger,
    string? SentWhenFailed,
    byte Type,
    byte ElementNumber,
    byte? Status,
    ReadOnlyMemory<byte> ZeroRun)
{
    /// <summary>
    ///     The <c>NAME, n</c> split of <see cref="Parameter" /> (rule 16, Read by both), or null when there is no parameter
    ///     or it has no comma or no digits after the first space that follows the comma.
    /// </summary>
    public OblivionPspItemParameter? ItemParameter =>
        Parameter is not null && OblivionPspItemParameter.TryParse(Parameter, out var value) ? value : null;
}

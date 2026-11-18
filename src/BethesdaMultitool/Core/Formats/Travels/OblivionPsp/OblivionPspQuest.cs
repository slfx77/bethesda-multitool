namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Quest record of an Oblivion PSP <c>rwID_QUESTS</c> resource (236 or 248 bytes by
///     <see cref="OblivionPspQuestFamily" />; little-endian), with its Stage lists, Stages and Objectives. The data's own
///     words are quest (the wrapper type and the <c>.qst</c> paths), title, description and icon (<c>_TITLE</c>,
///     <c>_DESC</c>, <c>ICON_</c>).
/// </summary>
/// <remarks>
///     <para>
///         The three strings are those the pointers at +0xC0, +0xC4 and +0xC8 name (null for a null pointer). Read (the
///         program reading of the 2007-1-31 boot file, rule 14, Read by both; 2007-4-27 the same shape, Read by one): a
///         quest of status 0 listens for its start name and starts when it hears it; its done and failed names are then
///         prepared for sending, and (rule 17, 2007-1-31) the done name is sent when the last Stage completes and the
///         failed name when a Stage fails. Which offset holds which name is Inferred from the stored texts (Measured, the
///         layout study's message census of 2007-4-27: the 11 strings at +0xC0 end in <c>_Done</c>, the 4 at +0xC4 in
///         <c>FAILED</c>; some strings at +0xC8 are the action texts of conversation lines, such as
///         <c>HU1_SQ1_Start</c>, and the others are sent by no conversation of the pack). For any other build they are
///         only the strings at those offsets.
///     </para>
///     <para>
///         The status bytes hold two bits per element (<see cref="OblivionPspStatusBits" />); element 0 is the Quest, the
///         records after it are numbered in walking order (H14: the Stage list, then each Stage and its Objectives).
///         Measured: every retail quest status is 0.
///     </para>
/// </remarks>
/// <param name="Index">Its index in the resource's Quest array.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The hashed name at +0x00.</param>
/// <param name="SecondName">The hashed name at +0x24 (hash 0 on every measured quest).</param>
/// <param name="Title">The title's key and id name.</param>
/// <param name="Description">The description's key and id name, or hash 0.</param>
/// <param name="Icon">The icon's hashed name.</param>
/// <param name="NameAtC0">The string at +0xC0, or null.</param>
/// <param name="NameAtC4">The string at +0xC4, or null.</param>
/// <param name="NameAtC8">The string at +0xC8, or null.</param>
/// <param name="StageOrListCount">The byte at +0xB8: the Stage count (H10 families) or the Stage list count (H14).</param>
/// <param name="ElementCount">The stored element count.</param>
/// <param name="StatusBytes">The status bytes the status pointer names (ceil(n / 4) bytes for n elements), or empty.</param>
/// <param name="Lists">Its Stage lists (H14), stored order; empty in the other families.</param>
/// <param name="Stages">Its Stages, stored order (H14: the Stages of every list, in list order).</param>
/// <param name="Unknown">The four bytes at +0xBC and the run at +0xCC, as stored.</param>
internal sealed record OblivionPspQuest(
    int Index,
    int BlockOffset,
    OblivionPspHashedName Name,
    OblivionPspHashedName SecondName,
    OblivionPspHashedName Title,
    OblivionPspHashedName Description,
    OblivionPspHashedName Icon,
    string? NameAtC0,
    string? NameAtC4,
    string? NameAtC8,
    byte StageOrListCount,
    byte ElementCount,
    ReadOnlyMemory<byte> StatusBytes,
    IReadOnlyList<OblivionPspQuestStageList> Lists,
    IReadOnlyList<OblivionPspQuestStage> Stages,
    IReadOnlyList<OblivionPspRawField> Unknown);

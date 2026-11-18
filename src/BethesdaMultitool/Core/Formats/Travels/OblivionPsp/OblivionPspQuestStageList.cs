namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Stage list record of an Oblivion PSP quest resource of the <see cref="OblivionPspQuestFamily.H14" /> family
///     (20 bytes; little-endian). The record name is the layout study's.
/// </summary>
/// <remarks>
///     Read (the program reading of the 2007-4-27 boot file, rule 18, Read by both): only list 0 ever runs, and a finished
///     list completes the quest. Measured: every retail quest of that build holds one list, and every list holds
///     <c>FF 00 00 00 00</c> at +0x0C.
/// </remarks>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="StageCount">The byte at +0x08: its Stage count.</param>
/// <param name="BytesAt0C">The five bytes at +0x0C as stored (meaning not read).</param>
/// <param name="ElementNumber">The element number at +0x11 as stored.</param>
/// <param name="Status">
///     The two status bits of <see cref="OblivionPspQuestStageList.ElementNumber" /> in its Quest's status bytes, or null when that element lies past
///     them.
/// </param>
/// <param name="FirstStage">The index in its Quest's <see cref="OblivionPspQuest.Stages" /> of its first Stage.</param>
internal sealed record OblivionPspQuestStageList(
    int BlockOffset,
    byte StageCount,
    ReadOnlyMemory<byte> BytesAt0C,
    byte ElementNumber,
    byte? Status,
    int FirstStage);

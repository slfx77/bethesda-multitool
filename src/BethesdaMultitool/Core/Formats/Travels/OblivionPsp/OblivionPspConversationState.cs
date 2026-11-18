namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One State record of an Oblivion PSP conversation (little-endian): its number, its next, its Lines and its Choice
///     group, as stored. "State", "number" and "next" are the layout study's words for stored values.
/// </summary>
/// <remarks>
///     Measured (the conversation layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md): the number is the
///     value targets and nexts name, not the index; a State holds 0 or 1 Blocks (H24) and 0 or 1 Choice groups in retail;
///     the u32 word is 0 or 1 (its meaning is not read). Read by both readers of the program reading (rule 4, for
///     2007-1-31 and 2007-4-27, and for 2006-11-21 at +0x13): next is applied when a talk ends in this State, 255
///     included; not read for 2007-1-11 and 2007-2-1.
/// </remarks>
/// <param name="Index">The State's index among its conversation's States (stored order).</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Number">The State number (H28 +0x12, H1C and H24 +0x08).</param>
/// <param name="Next">The next byte (H28 +0x13, H1C and H24 +0x09), 255 included.</param>
/// <param name="StoredWord">The u32 at H28 and H1C +0x0C, H24 +0x10, as stored.</param>
/// <param name="ElementNumber">The element number (H1C +0x12, H24 +0x14); null in H28.</param>
/// <param name="Status">The two status bits of the element; null where the family has none.</param>
/// <param name="ByteAt0A">The byte at +0x0A (H24; 0xFF in retail); null elsewhere.</param>
/// <param name="Blocks">H24: its Blocks (0 or 1 in retail); empty in H28 and H1C.</param>
/// <param name="Lines">Its Lines in stored order; in H24 the Lines of every Block, one Block after the other.</param>
/// <param name="Groups">Its Choice groups (0 or 1 in retail).</param>
/// <param name="Unknown">The bytes at +0x10 and +0x11 (H28, H1C; 0 in retail), by place.</param>
internal sealed record OblivionPspConversationState(
    int Index,
    int BlockOffset,
    byte Number,
    byte Next,
    uint StoredWord,
    byte? ElementNumber,
    byte? Status,
    byte? ByteAt0A,
    IReadOnlyList<OblivionPspConversationBlock> Blocks,
    IReadOnlyList<OblivionPspConversationLine> Lines,
    IReadOnlyList<OblivionPspConversationChoiceGroup> Groups,
    IReadOnlyList<OblivionPspRawField> Unknown);

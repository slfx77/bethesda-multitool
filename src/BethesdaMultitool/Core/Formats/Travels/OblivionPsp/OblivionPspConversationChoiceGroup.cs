namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Choice group record of an Oblivion PSP conversation (little-endian; 8 bytes): the Choices a State offers.
///     "Choice group" is the layout study's word.
/// </summary>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="ByteAt04">The byte at +0x04 (0 in retail; meaning not read).</param>
/// <param name="ElementNumber">The element number at +0x06 (H1C, H24); null in H28.</param>
/// <param name="Status">The two status bits of the element; null where the family has none.</param>
/// <param name="Choices">Its Choices in stored order (count at +0x05).</param>
internal sealed record OblivionPspConversationChoiceGroup(
    int BlockOffset,
    byte ByteAt04,
    byte? ElementNumber,
    byte? Status,
    IReadOnlyList<OblivionPspConversationChoice> Choices);

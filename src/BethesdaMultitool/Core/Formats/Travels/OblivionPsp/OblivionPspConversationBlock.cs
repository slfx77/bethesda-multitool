namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Block record of an H24 Oblivion PSP conversation (little-endian; 8 bytes): the run of Lines a State holds.
///     "Block" is the layout study's word.
/// </summary>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="ElementNumber">The element number at +0x07.</param>
/// <param name="Status">The two status bits of the element, or null when the element lies past the element count.</param>
/// <param name="ByteAt04">The byte at +0x04 (0 in retail; meaning not read).</param>
/// <param name="FirstLine">The index, in its State's <see cref="OblivionPspConversationState.Lines" />, of its first Line.</param>
/// <param name="LineCount">The Line count at +0x05.</param>
internal sealed record OblivionPspConversationBlock(
    int BlockOffset,
    byte ElementNumber,
    byte? Status,
    byte ByteAt04,
    int FirstLine,
    int LineCount);

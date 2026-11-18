namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One pair of the fixup table that follows the block of an Oblivion PSP block resource
///     (<see cref="OblivionPspBlockResource" />; little-endian on disk).
/// </summary>
/// <remarks>
///     Both offsets count from the block's first byte (payload offset 0x18). A stored target of 0xFFFFFFFF is a null
///     pointer (Measured: the table lists null pointer fields too). <see cref="StoredWord" /> is the word the block holds
///     at <see cref="FieldOffset" />: the build tool's heap address (Inferred from the measured strides of those words;
///     docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"). It is kept as stored
///     and never needed to resolve the pointer.
/// </remarks>
/// <param name="FieldOffset">The block offset of the pointer field.</param>
/// <param name="TargetOffset">The block offset the pointer names, or null for a stored 0xFFFFFFFF.</param>
/// <param name="StoredWord">The four bytes the block holds at the field, as stored.</param>
internal readonly record struct OblivionPspBlockFixup(int FieldOffset, int? TargetOffset, uint StoredWord);

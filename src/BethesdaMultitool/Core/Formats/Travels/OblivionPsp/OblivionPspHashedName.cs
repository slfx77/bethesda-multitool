namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A hashed name of an Oblivion PSP quest record: a little-endian u32, then a 32-byte text buffer. The u32 is the
///     string-key fold of the text up to its first 0x00 wherever it is not 0 (Measured: the layout study's check C12 holds
///     on all 229 conversation and quest resources of five builds; docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///     conversation and quest resources"); for a title or a description it is the text's string-database key.
/// </summary>
/// <param name="StoredHash">The u32 as stored.</param>
/// <param name="Name">The buffer's bytes before the first 0x00, Latin-1 (<see cref="OblivionPspFixedText" />).</param>
/// <param name="NameTerminated">Whether the buffer holds a 0x00; false gives all 32 bytes (a value finding).</param>
/// <param name="Buffer">
///     The 32 stored bytes, the fill after the name included (Measured: the 2007 builds keep the remains of the default
///     text "Hash Has Been Forcibly Set" there, 2006-11-21 zeros).
/// </param>
internal sealed record OblivionPspHashedName(uint StoredHash, string Name, bool NameTerminated, ReadOnlyMemory<byte> Buffer);

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A hashed name of an Oblivion PSP block resource record that holds one (quests, items, rules, icons): a
///     little-endian u32, then a 32-byte text buffer. Quests: the u32 is the string-key fold of the text up to its first
///     0x00 wherever it is not 0 (Measured: check C12 on all 229 conversation and quest resources of five builds;
///     docs/formats/reference/oblivion-psp.md, "Oblivion PSP: conversation and quest resources"); for a title or a
///     description it is the text's string-database key. Items, rules and icons: the u32 is that fold on every hashed
///     name, 0 for an empty name (Measured: check C10 of the item study on every item, rule and icon resource of five
///     builds; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons").
/// </summary>
/// <param name="StoredHash">The u32 as stored.</param>
/// <param name="Name">The buffer's bytes before the first 0x00, Latin-1 (<see cref="OblivionPspFixedText" />).</param>
/// <param name="NameTerminated">Whether the buffer holds a 0x00; false gives all 32 bytes (a value finding).</param>
/// <param name="Buffer">
///     The 32 stored bytes, the fill after the name included (Measured: 2007 quest records keep the remains of the
///     default text "Hash Has Been Forcibly Set" there, 2006-11-21 quests zeros; item, rule and icon buffers are zero
///     filled in all five builds).
/// </param>
internal sealed record OblivionPspHashedName(uint StoredHash, string Name, bool NameTerminated, ReadOnlyMemory<byte> Buffer);

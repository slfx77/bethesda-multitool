namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One key of an Oblivion PSP string database (<see cref="OblivionPspStringDatabase" />), in TABLE order.
/// </summary>
/// <param name="Key">The key as stored: the hash of the text's id name by the member's rule.</param>
/// <param name="Offset">The text's first unit in the heap, counted in UTF-16 UNITS from the heap's start, never bytes.</param>
/// <param name="Text">
///     The stored units before the ending 0x0000 unit, every one kept (0x0D and 0x0A included). Every entry of one offset
///     holds the same string instance.
/// </param>
/// <param name="KeysAtOffset">How many keys of the table name this entry's offset (1 when the text is its own).</param>
internal sealed record OblivionPspStringEntry(uint Key, int Offset, string Text, int KeysAtOffset);

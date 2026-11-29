namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One <c>JOURNALITEM</c> of the Oblivion PSP member <c>journaldata.xml</c> as <see cref="OblivionPspJournalReader" />
///     read it, every value as stored (no entity is decoded: the reader refuses any '&amp;'), with the two folds computed
///     once (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the journal bullet). A
///     plain-text ASCII member: it holds no binary number, so the PSP's little-endian order (unlike the big-endian J2ME
///     titles) does not apply to it.
/// </summary>
/// <param name="Index">The entry's place in stored order, from 0.</param>
/// <param name="Line">The line of its <c>&lt;JOURNALITEM&gt;</c> start tag, from 1.</param>
/// <param name="ItemName">The ITEMNAME value; never empty.</param>
/// <param name="ItemDescription">The ITEMDESC value; may be empty.</param>
/// <param name="IconTexture">The ICONTEX value; may be empty (Measured: 14 retail entries).</param>
/// <param name="Style">The STYLE value.</param>
/// <param name="Type">The TYPE value.</param>
/// <param name="NameFold">The string-key add fold (<see cref="OblivionPspKeyHash.AddFold31" />) of the ITEMNAME's bytes.</param>
/// <param name="DescriptionFold">The same fold of the ITEMDESC's bytes; 0 for an empty one.</param>
internal sealed record OblivionPspJournalEntry(
    int Index,
    int Line,
    string ItemName,
    string ItemDescription,
    string IconTexture,
    string Style,
    string Type,
    uint NameFold,
    uint DescriptionFold);

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The two record layouts of an Oblivion PSP <c>rwID_ITEMS</c> table (type word 0x1101; little-endian, unlike the
///     big-endian J2ME titles of the same family). Chosen from the stored pairs, never by a build or a date
///     (<see cref="OblivionPspItemReader.ChooseFamily" />).
/// </summary>
/// <remarks>
///     Measured (the item layout study of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules
///     and icons"): <see cref="R212" /> in 2007-1-11, 2007-1-31, 2007-2-1 and 2007-4-27, <see cref="R176" /> in
///     2006-11-21. The 176-byte record is the 212-byte one without the element name at +0x94; everything after it sits
///     36 bytes lower.
/// </remarks>
internal enum OblivionPspItemFamily
{
    /// <summary>212-byte records: name, class, category, asset, icon, element, five u16, two unwritten bytes, three rule strings, a u32.</summary>
    R212,

    /// <summary>176-byte records: the same without the element name.</summary>
    R176
}

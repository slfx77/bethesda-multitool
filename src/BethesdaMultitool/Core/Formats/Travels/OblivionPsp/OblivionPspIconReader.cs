namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the payload of an Oblivion PSP <c>rwID_ICONS</c> resource (type word 0x1400; every number LITTLE-endian, as on
///     the PSP, unlike the big-endian J2ME titles of the same family) into its 40-byte records, strictly, through the walker
///     the rule reader shares (<see cref="OblivionPspNamedTextTable" />: its refusals and findings). A name held twice
///     is a C14 content note (a different name under the same hash, a C14 value finding) of the stored facts and both records are kept (Measured: ICON_SCROLL at records 3 and 71 in
///     2007-1-11, 2007-1-31 and 2007-2-1; ICON_SCROLL, ICON_POTION and ICON_LOCKPICK in 2007-4-27).
/// </summary>
internal static class OblivionPspIconReader
{
    /// <summary>Reads an icon table.</summary>
    /// <param name="payload">Exactly the wrapper's payload (<see cref="OblivionPspBlockPayload.Payload" />).</param>
    /// <param name="error">Why the table is refused, or null.</param>
    /// <returns>The table, or null.</returns>
    public static OblivionPspIconResource? TryRead(ReadOnlyMemory<byte> payload, out string? error)
    {
        var table = OblivionPspNamedTextTable.TryRead(payload, OblivionPspNamedTextLayout.IconsTypeWord, "icon",
            "picture name", true, out error);
        if (table is null)
        {
            return null;
        }

        var icons = table.Entries
            .Select(static entry => new OblivionPspIcon(entry.Index, entry.BlockOffset, entry.Name, entry.Text))
            .ToList();
        return new OblivionPspIconResource(table.Container, icons.AsReadOnly(), table.Findings, table.HeaderFill);
    }
}

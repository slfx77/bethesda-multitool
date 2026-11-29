namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>An Oblivion PSP <c>rwID_ITEMS</c> table as <see cref="OblivionPspItemReader" /> read it (little-endian on disk).</summary>
internal sealed class OblivionPspItemResource
{
    /// <summary>Holds a read item table.</summary>
    /// <param name="family">The record layout the stored pairs named (or the one the caller gave).</param>
    /// <param name="container">The block container.</param>
    /// <param name="items">The records, array order.</param>
    /// <param name="findings">The reader's findings, walking order.</param>
    /// <param name="headerFill">The type header's two unwritten bytes.</param>
    internal OblivionPspItemResource(OblivionPspItemFamily family, OblivionPspBlockResource container,
        IReadOnlyList<OblivionPspItem> items, IReadOnlyList<OblivionPspFinding> findings, ReadOnlyMemory<byte> headerFill)
    {
        Family = family;
        Container = container;
        Items = items;
        Findings = findings;
        HeaderFill = headerFill;
    }

    /// <summary>The record layout.</summary>
    public OblivionPspItemFamily Family { get; }

    /// <summary>The block container; every record's block offset counts from its block's first byte, and every stored byte stays there.</summary>
    public OblivionPspBlockResource Container { get; }

    /// <summary>The records in array order, record 0 (UNDEFINED in every measured table) included, never dropped.</summary>
    public IReadOnlyList<OblivionPspItem> Items { get; }

    /// <summary>
    ///     The reader's value findings, walking order, each under the item study's check id (C8 a null pointer outside a
    ///     record named UNDEFINED, C9 unwritten bytes other than 0xCD, C10 a stored hash other than the fold of its name, C11
    ///     a name buffer not zero after its name or without a 0x00, C14 a name hash held twice, C16 a byte outside printable
    ///     ASCII). The container's own notes are in <see cref="OblivionPspBlockResource.Notes" />.
    /// </summary>
    public IReadOnlyList<OblivionPspFinding> Findings { get; }

    /// <summary>The type header's two unwritten bytes at block offset 2, as stored (0xCD 0xCD measured).</summary>
    public ReadOnlyMemory<byte> HeaderFill { get; }

    /// <summary>
    ///     The first item from index 1 whose STORED name hash equals <paramref name="hash" />, or 0 when none, also when only
    ///     record 0 holds it. This is the program's lookup by name (Read for 2007-1-31 only; not read for the other builds).
    /// </summary>
    /// <param name="hash">A stored name hash.</param>
    /// <returns>The array index, or 0.</returns>
    public int FirstIndexWithNameHash(uint hash)
    {
        for (var index = 1; index < Items.Count; index++)
        {
            if (Items[index].Name.StoredHash == hash)
            {
                return index;
            }
        }

        return 0;
    }
}

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>An Oblivion PSP <c>rwID_ICONS</c> table as <see cref="OblivionPspIconReader" /> read it (little-endian on disk).</summary>
internal sealed class OblivionPspIconResource
{
    /// <summary>Holds a read icon table.</summary>
    /// <param name="container">The block container.</param>
    /// <param name="icons">The records, array order.</param>
    /// <param name="findings">The reader's findings, walking order.</param>
    /// <param name="headerFill">The type header's two unwritten bytes.</param>
    internal OblivionPspIconResource(OblivionPspBlockResource container, IReadOnlyList<OblivionPspIcon> icons,
        IReadOnlyList<OblivionPspFinding> findings, ReadOnlyMemory<byte> headerFill)
    {
        Container = container;
        Icons = icons;
        Findings = findings;
        HeaderFill = headerFill;
    }

    /// <summary>The block container.</summary>
    public OblivionPspBlockResource Container { get; }

    /// <summary>The records in array order; both records of a name held twice are kept.</summary>
    public IReadOnlyList<OblivionPspIcon> Icons { get; }

    /// <summary>
    ///     The reader's findings (<see cref="OblivionPspNamedTextTable" />), walking order: value findings, and one C14
    ///     content note of the stored facts for every record whose name an earlier record holds (a different name under
    ///     the same hash is a value finding). The container's notes
    ///     are in <see cref="OblivionPspBlockResource.Notes" />.
    /// </summary>
    public IReadOnlyList<OblivionPspFinding> Findings { get; }

    /// <summary>The type header's two unwritten bytes at block offset 2, as stored.</summary>
    public ReadOnlyMemory<byte> HeaderFill { get; }

    /// <summary>
    ///     The first icon from index 1 whose STORED name hash equals <paramref name="hash" />, or 0 when none. This is the
    ///     program's icon lookup as read by both program readers for 2007-1-31 and 2007-4-27, except that the 2007-4-27
    ///     program finds nothing for a hash of 0, which this method does not test (the record builder states it); not
    ///     read for the other builds, and 2006-11-21 has no icon table.
    /// </summary>
    /// <param name="hash">A stored name hash.</param>
    /// <returns>The array index, or 0.</returns>
    public int FirstIndexWithNameHash(uint hash)
    {
        for (var index = 1; index < Icons.Count; index++)
        {
            if (Icons[index].Name.StoredHash == hash)
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Every record whose stored name hash equals <paramref name="hash" />, array order, record 0 included.</summary>
    /// <param name="hash">A stored name hash.</param>
    /// <returns>The array indexes; empty when none.</returns>
    public IReadOnlyList<int> IndexesWithNameHash(uint hash)
    {
        var indexes = new List<int>();
        for (var index = 0; index < Icons.Count; index++)
        {
            if (Icons[index].Name.StoredHash == hash)
            {
                indexes.Add(index);
            }
        }

        return indexes.AsReadOnly();
    }
}

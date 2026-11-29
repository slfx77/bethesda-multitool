namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The Oblivion PSP member <c>journaldata.xml</c> as <see cref="OblivionPspJournalReader" /> read it: every entry, in
///     stored order (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the journal bullet). A
///     plain-text ASCII member: it holds no binary number, so the PSP's little-endian order (unlike the big-endian J2ME
///     titles) does not apply to it.
/// </summary>
internal sealed class OblivionPspJournal
{
    private readonly Dictionary<uint, List<int>> _byNameFold = new();

    /// <summary>Holds a read member and indexes its entries by name fold once.</summary>
    /// <param name="bytes">The member's length in bytes.</param>
    /// <param name="entries">The entries, stored order.</param>
    public OblivionPspJournal(int bytes, IReadOnlyList<OblivionPspJournalEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        Bytes = bytes;
        Entries = entries;
        // Bound: the entries, at most OblivionPspJournalLayout.MaximumEntries.
        for (var position = 0; position < entries.Count; position++)
        {
            var fold = entries[position].NameFold;
            if (!_byNameFold.TryGetValue(fold, out var list))
            {
                list = [];
                _byNameFold[fold] = list;
            }

            list.Add(position);
        }
    }

    /// <summary>The member's length in bytes.</summary>
    public int Bytes { get; }

    /// <summary>The entries, stored order.</summary>
    public IReadOnlyList<OblivionPspJournalEntry> Entries { get; }

    /// <summary>Every entry whose name fold equals <paramref name="fold" />, stored order; empty when none.</summary>
    /// <param name="fold">A name fold, or an item's stored name hash.</param>
    /// <returns>The entries' places in stored order.</returns>
    public IReadOnlyList<int> IndexesWithNameFold(uint fold)
    {
        return _byNameFold.TryGetValue(fold, out var list) ? list.AsReadOnly() : Array.Empty<int>();
    }
}

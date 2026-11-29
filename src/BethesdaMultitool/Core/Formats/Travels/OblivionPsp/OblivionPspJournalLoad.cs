namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The journal member of one Oblivion PSP pack as <see cref="OblivionPspJournalSource" /> found it: the members named
///     exactly <c>journaldata.xml</c>, the journal when exactly one was read, or why none was
///     (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons", the journal bullet). A plain-text
///     ASCII member: it holds no binary number, so the PSP's little-endian order (unlike the big-endian J2ME titles) does
///     not apply to it.
/// </summary>
/// <param name="Members">Every pack member of exactly that name, in the pack's table order.</param>
/// <param name="Journal">The read journal; null unless exactly one member was read.</param>
/// <param name="Refusal">The reader's sentence, the size sentence or the two-members sentence; null when read or absent.</param>
internal sealed record OblivionPspJournalLoad(
    IReadOnlyList<OblivionPspArchiveEntry> Members,
    OblivionPspJournal? Journal,
    string? Refusal)
{
    /// <summary>A pack that holds no member of the name.</summary>
    public static OblivionPspJournalLoad None { get; } = new([], null, null);
}

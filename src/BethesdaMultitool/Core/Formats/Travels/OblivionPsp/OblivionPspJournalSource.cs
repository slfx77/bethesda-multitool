using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Finds the Oblivion PSP pack member named exactly <c>journaldata.xml</c> (ordinal) and reads it with
///     <see cref="OblivionPspJournalReader" /> when there is exactly one (docs/formats/reference/oblivion-psp.md, "Oblivion
///     PSP: items, rules and icons", the journal bullet). A plain-text ASCII member: it holds no binary number, so the
///     PSP's little-endian order (unlike the big-endian J2ME titles) does not apply to it.
/// </summary>
/// <remarks>
///     The member is read with the archive record's own size (the payloads are 32-byte aligned, so the bytes up to the
///     next member are alignment, not member), and only after that size is checked against the bound. Two members of the
///     name are both left unread: which one the game opens is not read. The block resource scan never keeps this member
///     (its first word is no chunk), so it is read here, once per load.
/// </remarks>
internal static class OblivionPspJournalSource
{
    /// <summary>Finds and reads the pack's journal member.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cancellationToken">Cancels before the search and after the read.</param>
    /// <returns>The members found and the journal or the refusal; <see cref="OblivionPspJournalLoad.None" /> when none.</returns>
    public static OblivionPspJournalLoad Load(OblivionPspPackSource pack, CancellationToken cancellationToken)
    {
        return Load(pack, OblivionPspJournalLayout.MaximumMemberBytes, cancellationToken);
    }

    /// <summary>
    ///     <see cref="Load(OblivionPspPackSource, CancellationToken)" /> with the size bound given (tests).
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="maximumBytes">The most bytes read.</param>
    /// <param name="cancellationToken">Cancels before the search and after the read.</param>
    /// <returns>The members found and the journal or the refusal.</returns>
    internal static OblivionPspJournalLoad Load(OblivionPspPackSource pack, int maximumBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, 1);
        cancellationToken.ThrowIfCancellationRequested();

        var members = new List<OblivionPspArchiveEntry>();
        // Bound: the pack's records.
        foreach (var entry in pack.Archive.Entries)
        {
            if (string.Equals(entry.Name, OblivionPspJournalLayout.MemberName, StringComparison.Ordinal))
            {
                members.Add(entry);
            }
        }

        if (members.Count == 0)
        {
            return OblivionPspJournalLoad.None;
        }

        if (members.Count > 1)
        {
            return new OblivionPspJournalLoad(members.AsReadOnly(), null, string.Create(CultureInfo.InvariantCulture,
                $"The pack holds {members.Count} members named {OblivionPspJournalLayout.MemberName} (members {JoinIndexes(members)}); which one the game opens is not read, so none is read."));
        }

        var member = members[0];
        if (member.Size > maximumBytes)
        {
            return new OblivionPspJournalLoad(members.AsReadOnly(), null,
                OblivionPspJournalReader.SizeRefusal(member.Size, maximumBytes));
        }

        var bytes = new byte[member.Size];
        pack.ReadAt(member.Offset, bytes);
        cancellationToken.ThrowIfCancellationRequested();
        var journal = OblivionPspJournalReader.TryRead(bytes, maximumBytes, OblivionPspJournalLayout.MaximumEntries,
            out var error);
        return new OblivionPspJournalLoad(members.AsReadOnly(), journal, error);
    }

    /// <summary>The members' table indexes: <c>3 and 7</c>, <c>3, 7 and 9</c>.</summary>
    private static string JoinIndexes(List<OblivionPspArchiveEntry> members)
    {
        var indexes = members.Select(static member => member.Index.ToString(CultureInfo.InvariantCulture)).ToList();
        return indexes.Count == 2
            ? indexes[0] + " and " + indexes[1]
            : string.Join(", ", indexes.Take(indexes.Count - 1)) + " and " + indexes[^1];
    }
}

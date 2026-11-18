namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     What one <see cref="OblivionPspBlockResourceScan" /> of a pack found: the payloads per type name, in pack order, and
///     the members it could not read.
/// </summary>
internal sealed class OblivionPspBlockResourceSet
{
    private readonly Dictionary<string, IReadOnlyList<OblivionPspBlockPayload>> _byType;

    /// <summary>Holds a scan's result.</summary>
    /// <param name="typeNames">The type names the scan was given, in the given order.</param>
    /// <param name="byType">The payloads of each of those names, in pack order.</param>
    /// <param name="memberNotes">The members not read and the resources not kept, with their reasons.</param>
    /// <param name="membersRead">The members read strictly.</param>
    /// <param name="membersNotRead">The entry-shaped members not read (refused, or over the entry bound).</param>
    /// <param name="membersSkipped">The members that are not entry-shaped.</param>
    /// <param name="keptPayloadBytes">The bytes of every kept payload.</param>
    internal OblivionPspBlockResourceSet(IReadOnlyList<string> typeNames,
        Dictionary<string, IReadOnlyList<OblivionPspBlockPayload>> byType,
        IReadOnlyList<OblivionPspBlockMemberNote> memberNotes, int membersRead, int membersNotRead,
        int membersSkipped, long keptPayloadBytes)
    {
        TypeNames = typeNames;
        _byType = byType;
        MemberNotes = memberNotes;
        MembersRead = membersRead;
        MembersNotRead = membersNotRead;
        MembersSkipped = membersSkipped;
        KeptPayloadBytes = keptPayloadBytes;
    }

    /// <summary>The type names the scan was given.</summary>
    public IReadOnlyList<string> TypeNames { get; }

    /// <summary>
    ///     The members not read (refused by the strict entry reader, or over the size bound) and the resources not kept
    ///     (over the kept bound), in pack order. A member that is not entry-shaped is counted in
    ///     <see cref="MembersSkipped" /> instead. A note of a resource not kept belongs to a member counted in
    ///     <see cref="MembersRead" />, so the count of notes is not the count of members not read
    ///     (<see cref="MembersNotRead" /> is).
    /// </summary>
    public IReadOnlyList<OblivionPspBlockMemberNote> MemberNotes { get; }

    /// <summary>The members the strict entry reader read, its resources kept or noted.</summary>
    public int MembersRead { get; }

    /// <summary>
    ///     The entry-shaped members not read: refused by the strict entry reader, or over the entry bound; each has one
    ///     note. <see cref="MembersRead" />, this and <see cref="MembersSkipped" /> add up to the pack's members.
    /// </summary>
    public int MembersNotRead { get; }

    /// <summary>
    ///     The members skipped without a note: under 12 bytes, or whose first word is neither a class registry nor a named
    ///     resource chunk (string databases, images, xml, the June 2006 loose dictionaries); they have no note.
    /// </summary>
    public int MembersSkipped { get; }

    /// <summary>The bytes of every kept payload.</summary>
    public long KeptPayloadBytes { get; }

    /// <summary>The payloads whose wrapper's type name is exactly <paramref name="typeName" />, in pack order.</summary>
    /// <param name="typeName">One of <see cref="TypeNames" />, compared ordinally.</param>
    /// <returns>The payloads; empty when the pack holds none.</returns>
    /// <exception cref="ArgumentException">The scan was not given this name (so a typo is never a silent empty list).</exception>
    public IReadOnlyList<OblivionPspBlockPayload> Of(string typeName)
    {
        ArgumentNullException.ThrowIfNull(typeName);
        if (!_byType.TryGetValue(typeName, out var payloads))
        {
            throw new ArgumentException("The scan was not given the type name '" + typeName + "'.", nameof(typeName));
        }

        return payloads;
    }
}

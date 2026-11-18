using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Finds the block resources of an Oblivion PSP pack (<see cref="OblivionPspBlockResource" />) once per load: every
///     wrapper whose type name is EXACTLY one of the names asked for, its payload copied, with the members that could not
///     be read. Pack entries are little-endian.
/// </summary>
/// <remarks>
///     <para>
///         The scan matches type NAMES only (ordinal, whole name: <c>rwID_CONVERSATIONX</c> and <c>rwid_conversation</c>
///         are not <c>rwID_CONVERSATION</c>) and holds no table of type words: each type's reader checks its own word.
///         Measured (the layout studies of 2026-11-17): no other type name of the retail packs holds CONVERSATION or
///         QUEST; the conversation resources are 0, 18, 35, 35, 35 and 30 and the quest resources 0, 5, 17, 17, 17 and 20
///         in 2006-6-9, 2006-11-21, 2007-1-11, 2007-1-31, 2007-2-1 and 2007-4-27 (June 2006: none of the five type names
///         occurs among the 13 type names of its pack, Measured by the strict wrapper reader).
///     </para>
///     <para>
///         The walk: every record of the pack's table in table order (at most 65,536, the archive's own bound); the token
///         is checked before each member. A member under 12 bytes, or whose first word is neither a class registry
///         (<see cref="OblivionPspResourceReader.ClassRegistryChunk" />) nor a named resource
///         (<see cref="OblivionPspResourceReader.NamedResourceChunk" />), is not entry-shaped (the string databases, the
///         images and xml, the June 2006 loose dictionaries) and is skipped and counted, never noted. A larger member than
///         the entry bound gets a note; any other is read once, whole, by <see cref="OblivionPspEntryContent" />, and a
///         member that reader refuses gets a note with its reason. A payload is kept unless the kept total would pass its
///         bound, and then a note names the resource.
///     </para>
///     <para>
///         Cost (Inferred): one read of every entry-shaped member, one member in memory at a time; the kept payloads are
///         small (Measured: the 18 conversation payloads of 2006-11-21 sum to 94,908 bytes, the sum of the study's L
///         values; the largest single payload is 81,837 bytes).
///     </para>
/// </remarks>
internal static class OblivionPspBlockResourceScan
{
    /// <summary>The type name of a conversation resource.</summary>
    public const string ConversationType = "rwID_CONVERSATION";

    /// <summary>The type name of a quest resource.</summary>
    public const string QuestsType = "rwID_QUESTS";

    /// <summary>The type name of the item table.</summary>
    public const string ItemsType = "rwID_ITEMS";

    /// <summary>The type name of the rule table.</summary>
    public const string RulesType = "rwID_RULES";

    /// <summary>The type name of the icon table.</summary>
    public const string IconsType = "rwID_ICONS";

    /// <summary>
    ///     The largest member the scan reads: 64 MiB, the same bound as the member catalog's
    ///     (<c>OblivionPspMemberCatalog.MaximumEntryBytes</c> in Core/Worlds/OblivionPsp), held here so that this
    ///     namespace does not import the worlds namespace (a test pins the two equal). Measured: the largest member is
    ///     6,363,052 bytes.
    /// </summary>
    public const long MaximumEntryBytes = 64L * 1024 * 1024;

    /// <summary>The bytes of payload one scan keeps at most: 16 MiB.</summary>
    public const long MaximumKeptPayloadBytes = 16L * 1024 * 1024;

    /// <summary>The five type names whose payload is a block container.</summary>
    public static IReadOnlyList<string> BlockTypeNames { get; } =
        [ConversationType, QuestsType, ItemsType, RulesType, IconsType];

    /// <summary>
    ///     Scans a pack for <see cref="BlockTypeNames" /> under <see cref="MaximumEntryBytes" /> and
    ///     <see cref="MaximumKeptPayloadBytes" />.
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cancellationToken">Checked before each member.</param>
    /// <returns>The resources found and the member notes.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static OblivionPspBlockResourceSet Scan(OblivionPspPackSource pack, CancellationToken cancellationToken)
    {
        return Scan(pack, BlockTypeNames, MaximumEntryBytes, MaximumKeptPayloadBytes,
            cancellationToken);
    }

    /// <summary>Scans a pack for the given type names under the given bounds (tests).</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="typeNames">The type names, compared ordinally; a repeated name counts once.</param>
    /// <param name="maximumEntryBytes">The largest member read; a larger one gets a note.</param>
    /// <param name="maximumKeptPayloadBytes">The most payload bytes kept; a payload past it gets a note.</param>
    /// <param name="cancellationToken">Checked before each member.</param>
    /// <returns>The resources found and the member notes.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspBlockResourceSet Scan(OblivionPspPackSource pack, IReadOnlyCollection<string> typeNames,
        long maximumEntryBytes, long maximumKeptPayloadBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(typeNames);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntryBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumEntryBytes, (long)Array.MaxLength);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumKeptPayloadBytes);

        var names = new List<string>(typeNames.Count);
        var kept = new Dictionary<string, List<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var name in typeNames)
        {
            ArgumentNullException.ThrowIfNull(name, nameof(typeNames));
            if (kept.TryAdd(name, []))
            {
                names.Add(name);
            }
        }

        var notes = new List<OblivionPspBlockMemberNote>();
        var membersRead = 0;
        var membersNotRead = 0;
        var membersSkipped = 0;
        long keptBytes = 0;
        Span<byte> head = stackalloc byte[sizeof(uint)];

        // Bound: the pack's records, at most 65,536 (OblivionPspArchive).
        foreach (var entry in pack.Archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Size < OblivionPspResourceReader.ChunkHeaderLength)
            {
                membersSkipped++;
                continue;
            }

            pack.ReadAt(entry.Offset, head);
            var first = BinaryPrimitives.ReadUInt32LittleEndian(head);
            if (first is not (OblivionPspResourceReader.ClassRegistryChunk or OblivionPspResourceReader.NamedResourceChunk))
            {
                membersSkipped++;
                continue;
            }

            if (entry.Size > maximumEntryBytes)
            {
                notes.Add(new OblivionPspBlockMemberNote(entry.Name, entry.Index, string.Create(
                    CultureInfo.InvariantCulture,
                    $"The member is {entry.Size} bytes, more than the scan's {maximumEntryBytes}-byte bound; it is not read.")));
                membersNotRead++;
                continue;
            }

            var bytes = new byte[entry.Size];
            pack.ReadAt(entry.Offset, bytes);
            var content = OblivionPspEntryContent.TryRead(bytes, out var error);
            if (content is null)
            {
                notes.Add(new OblivionPspBlockMemberNote(entry.Name, entry.Index,
                    "The member does not read strictly: " + error));
                membersNotRead++;
                continue;
            }

            membersRead++;

            // Bound: the member's resources, each a chunk of at least 12 bytes of a member of at most the entry bound.
            for (var ordinal = 0; ordinal < content.Resources.Count; ordinal++)
            {
                var wrapper = content.Resources[ordinal];
                if (!kept.TryGetValue(wrapper.TypeName, out var payloads))
                {
                    continue;
                }

                if (keptBytes + wrapper.PayloadLength > maximumKeptPayloadBytes)
                {
                    notes.Add(new OblivionPspBlockMemberNote(entry.Name, entry.Index, string.Create(
                        CultureInfo.InvariantCulture,
                        $"Resource {ordinal} ({wrapper.TypeName}, {wrapper.PayloadLength} bytes) is not kept: the kept payloads would pass the scan's {maximumKeptPayloadBytes}-byte bound.")));
                    continue;
                }

                var payload = bytes.AsSpan(wrapper.PayloadOffset, wrapper.PayloadLength).ToArray();
                payloads.Add(new OblivionPspBlockPayload(entry.Name, entry.Index, ordinal, wrapper, payload));
                keptBytes += payload.Length;
            }
        }

        var byType = new Dictionary<string, IReadOnlyList<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var (name, payloads) in kept)
        {
            byType.Add(name, payloads.AsReadOnly());
        }

        return new OblivionPspBlockResourceSet(names.AsReadOnly(), byType, notes.AsReadOnly(), membersRead,
            membersNotRead, membersSkipped, keptBytes);
    }
}

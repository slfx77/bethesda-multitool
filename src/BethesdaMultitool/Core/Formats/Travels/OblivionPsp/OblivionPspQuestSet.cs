using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The distinct quests of one Oblivion PSP pack: every <c>rwID_QUESTS</c> payload of a scan read by
///     <see cref="OblivionPspQuestReader" /> (little-endian), each quest keyed by <see cref="OblivionPspContentKey" />, and
///     one <see cref="OblivionPspQuestEntry" /> per name and content.
/// </summary>
/// <remarks>
///     <para>
///         Pack order, variants, refusals and bounds as <see cref="OblivionPspConversationSet" /> states them. Measured
///         (the identity census of 2026-11-17, places / names / classes): 7 / 6 / 6 in 2006-11-21; 19 / 18 / 18 in
///         2007-1-11, 2007-1-31 and 2007-2-1; 22 / 22 / 22 in 2007-4-27.
///     </para>
/// </remarks>
internal sealed class OblivionPspQuestSet
{
    private static readonly IReadOnlyList<OblivionPspQuestEntry> NoEntries = [];

    private readonly Dictionary<string, IReadOnlyList<OblivionPspQuestEntry>> _byName;

    private OblivionPspQuestSet(IReadOnlyList<OblivionPspQuestEntry> entries,
        Dictionary<string, IReadOnlyList<OblivionPspQuestEntry>> byName,
        IReadOnlyList<(OblivionPspBlockPayload Payload, OblivionPspQuestResource Resource)> resources,
        IReadOnlyList<OblivionPspTalkRefusal> refusals, int placeCount)
    {
        Entries = entries;
        _byName = byName;
        Resources = resources;
        Refusals = refusals;
        PlaceCount = placeCount;
    }

    /// <summary>One entry per name and content, in the order of their first places.</summary>
    public IReadOnlyList<OblivionPspQuestEntry> Entries { get; }

    /// <summary>Every payload read, with its resource, in pack order.</summary>
    public IReadOnlyList<(OblivionPspBlockPayload Payload, OblivionPspQuestResource Resource)> Resources { get; }

    /// <summary>The payloads not read, in pack order, each with its reason.</summary>
    public IReadOnlyList<OblivionPspTalkRefusal> Refusals { get; }

    /// <summary>The quests read, over every place (copies included): the sum of the entries' places.</summary>
    public int PlaceCount { get; }

    /// <summary>The entries of one name, in variant order; empty when the pack stores no quest of that name.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The entries.</returns>
    public IReadOnlyList<OblivionPspQuestEntry> VariantsOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out var entries) ? entries : NoEntries;
    }

    /// <summary>Reads the payloads and groups their quests (see the type remarks).</summary>
    /// <param name="payloads">The scan's <c>rwID_QUESTS</c> payloads, in pack order.</param>
    /// <param name="cancellationToken">Checked before each payload.</param>
    /// <returns>The set.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspQuestSet Build(IReadOnlyList<OblivionPspBlockPayload> payloads,
        CancellationToken cancellationToken)
    {
        return Build(payloads, OblivionPspContentKey.MaximumSetBytes, cancellationToken);
    }

    /// <summary>Reads the payloads and groups their quests under a given bound on the key bytes in all (tests).</summary>
    /// <param name="payloads">The scan's <c>rwID_QUESTS</c> payloads, in pack order.</param>
    /// <param name="maximumSetBytes">The most key bytes the set makes in all; a resource whose keys would pass it is refused.</param>
    /// <param name="cancellationToken">Checked before each payload.</param>
    /// <returns>The set.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspQuestSet Build(IReadOnlyList<OblivionPspBlockPayload> payloads, long maximumSetBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSetBytes);
        long keyBytes = 0;
        var drafts = new List<Draft>();
        var byName = new Dictionary<string, List<Draft>>(StringComparer.Ordinal);
        var resources = new List<(OblivionPspBlockPayload Payload, OblivionPspQuestResource Resource)>();
        var refusals = new List<OblivionPspTalkRefusal>();
        var places = 0;

        // Bound: the scan's payloads, then each resource's quests.
        foreach (var payload in payloads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resource = OblivionPspQuestReader.TryRead(payload.Payload, out var error);
            if (resource is null)
            {
                refusals.Add(new OblivionPspTalkRefusal(payload, error ?? "The quest reader refused the resource."));
                continue;
            }

            var keys = KeysOf(resource, maximumSetBytes - keyBytes, maximumSetBytes, out var resourceKeyBytes,
                out var keyError);
            if (keys is null)
            {
                refusals.Add(new OblivionPspTalkRefusal(payload, keyError ?? "No content key could be made."));
                continue;
            }

            keyBytes += resourceKeyBytes;
            resources.Add((payload, resource));
            for (var index = 0; index < resource.Quests.Count; index++)
            {
                var quest = resource.Quests[index];
                var name = quest.Name.Name;
                if (!byName.TryGetValue(name, out var variants))
                {
                    variants = [];
                    byName.Add(name, variants);
                }

                var draft = Find(variants, keys[index]);
                if (draft is null)
                {
                    draft = new Draft(name, variants.Count + 1, keys[index], resource, quest);
                    variants.Add(draft);
                    drafts.Add(draft);
                }

                draft.Places.Add(new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal,
                    index));
                places++;
            }
        }

        var entries = new OblivionPspQuestEntry[drafts.Count];
        for (var index = 0; index < drafts.Count; index++)
        {
            var draft = drafts[index];
            var entry = new OblivionPspQuestEntry(draft.Name, draft.Variant, byName[draft.Name].Count,
                draft.Places.AsReadOnly(), draft.Resource, draft.Quest, draft.Content);
            draft.Entry = entry;
            entries[index] = entry;
        }

        var entriesByName = new Dictionary<string, IReadOnlyList<OblivionPspQuestEntry>>(StringComparer.Ordinal);
        foreach (var (name, variants) in byName)
        {
            var named = new OblivionPspQuestEntry[variants.Count];
            for (var index = 0; index < variants.Count; index++)
            {
                named[index] = variants[index].Entry!;
            }

            entriesByName.Add(name, Array.AsReadOnly(named));
        }

        return new OblivionPspQuestSet(Array.AsReadOnly(entries), entriesByName, resources.AsReadOnly(),
            refusals.AsReadOnly(), places);
    }

    /// <summary>
    ///     The content key of every quest of a resource and their bytes in all, or null with the first reason one cannot be
    ///     made, or because they would take more than <paramref name="remaining" /> bytes.
    /// </summary>
    private static OblivionPspContentKey[]? KeysOf(OblivionPspQuestResource resource, long remaining, long maximum,
        out long total, out string? error)
    {
        total = 0;
        var keys = new OblivionPspContentKey[resource.Quests.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            var key = OblivionPspContentKey.TryOf(resource, resource.Quests[index], out error);
            if (key is null)
            {
                return null;
            }

            total += key.Length;
            if (total > remaining)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"The content keys of this resource would take the set past {maximum} bytes; it is not compared.");
                return null;
            }

            keys[index] = key;
        }

        error = null;
        return keys;
    }

    /// <summary>The earlier content of the same name whose key holds the same bytes, or null.</summary>
    private static Draft? Find(List<Draft> variants, OblivionPspContentKey key)
    {
        foreach (var variant in variants)
        {
            if (variant.Content.SameBytes(key))
            {
                return variant;
            }
        }

        return null;
    }

    /// <summary>An entry while its places are gathered.</summary>
    private sealed class Draft
    {
        public Draft(string name, int variant, OblivionPspContentKey content, OblivionPspQuestResource resource,
            OblivionPspQuest quest)
        {
            Name = name;
            Variant = variant;
            Content = content;
            Resource = resource;
            Quest = quest;
        }

        public string Name { get; }

        public int Variant { get; }

        public OblivionPspContentKey Content { get; }

        public OblivionPspQuestResource Resource { get; }

        public OblivionPspQuest Quest { get; }

        public List<OblivionPspPlace> Places { get; } = [];

        public OblivionPspQuestEntry? Entry { get; set; }
    }
}

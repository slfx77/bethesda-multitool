using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The distinct conversations of one Oblivion PSP pack: every <c>rwID_CONVERSATION</c> payload of a scan read by
///     <see cref="OblivionPspConversationReader" /> (little-endian), each conversation keyed by
///     <see cref="OblivionPspContentKey" />, and one <see cref="OblivionPspConversationEntry" /> per name and content.
/// </summary>
/// <remarks>
///     <para>
///         Pack order: the payloads in the scan's order (the pack's record table, then the resource ordinal), the
///         conversations of a resource in stored order. The entries are in the order their first place is met; the
///         variants of one name are numbered in that order (<see cref="VariantsOf" />). A resource the reader refuses, or
///         whose content key cannot be made, is listed in <see cref="Refusals" /> and adds no place; the others are read.
///     </para>
///     <para>
///         Measured (the identity census of 2026-11-17, places / names / classes): 100 / 60 / 60 in 2006-11-21; 95 / 77 /
///         80 in 2007-1-11, 2007-1-31 and 2007-2-1; 91 / 84 / 87 in 2007-4-27. Bounds: the payloads are the scan's (at
///         most its kept bound in all); the keys the set makes are at most <see cref="OblivionPspContentKey.MaximumSetBytes" />
///         in all, and a resource whose keys would take the set past it is refused whole; each conversation's key is
///         compared with the earlier contents of its own name only, byte for byte.
///     </para>
/// </remarks>
internal sealed class OblivionPspConversationSet
{
    private static readonly IReadOnlyList<OblivionPspConversationEntry> NoEntries = [];

    private readonly Dictionary<string, IReadOnlyList<OblivionPspConversationEntry>> _byName;

    private OblivionPspConversationSet(IReadOnlyList<OblivionPspConversationEntry> entries,
        Dictionary<string, IReadOnlyList<OblivionPspConversationEntry>> byName,
        IReadOnlyList<(OblivionPspBlockPayload Payload, OblivionPspConversationResource Resource)> resources,
        IReadOnlyList<OblivionPspTalkRefusal> refusals, int placeCount)
    {
        Entries = entries;
        _byName = byName;
        Resources = resources;
        Refusals = refusals;
        PlaceCount = placeCount;
    }

    /// <summary>One entry per name and content, in the order of their first places.</summary>
    public IReadOnlyList<OblivionPspConversationEntry> Entries { get; }

    /// <summary>Every payload read, with its resource, in pack order.</summary>
    public IReadOnlyList<(OblivionPspBlockPayload Payload, OblivionPspConversationResource Resource)> Resources { get; }

    /// <summary>The payloads not read, in pack order, each with its reason.</summary>
    public IReadOnlyList<OblivionPspTalkRefusal> Refusals { get; }

    /// <summary>The conversations read, over every place (copies included): the sum of the entries' places.</summary>
    public int PlaceCount { get; }

    /// <summary>The entries of one name, in variant order; empty when the pack stores no conversation of that name.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The entries.</returns>
    public IReadOnlyList<OblivionPspConversationEntry> VariantsOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out var entries) ? entries : NoEntries;
    }

    /// <summary>Reads the payloads and groups their conversations (see the type remarks).</summary>
    /// <param name="payloads">The scan's <c>rwID_CONVERSATION</c> payloads, in pack order.</param>
    /// <param name="cancellationToken">Checked before each payload.</param>
    /// <returns>The set.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspConversationSet Build(IReadOnlyList<OblivionPspBlockPayload> payloads,
        CancellationToken cancellationToken)
    {
        return Build(payloads, OblivionPspContentKey.MaximumSetBytes, cancellationToken);
    }

    /// <summary>Reads the payloads and groups their conversations under a given bound on the key bytes in all (tests).</summary>
    /// <param name="payloads">The scan's <c>rwID_CONVERSATION</c> payloads, in pack order.</param>
    /// <param name="maximumSetBytes">The most key bytes the set makes in all; a resource whose keys would pass it is refused.</param>
    /// <param name="cancellationToken">Checked before each payload.</param>
    /// <returns>The set.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static OblivionPspConversationSet Build(IReadOnlyList<OblivionPspBlockPayload> payloads,
        long maximumSetBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumSetBytes);
        long keyBytes = 0;
        var drafts = new List<Draft>();
        var byName = new Dictionary<string, List<Draft>>(StringComparer.Ordinal);
        var resources = new List<(OblivionPspBlockPayload Payload, OblivionPspConversationResource Resource)>();
        var refusals = new List<OblivionPspTalkRefusal>();
        var places = 0;

        // Bound: the scan's payloads, then each resource's conversations.
        foreach (var payload in payloads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resource = OblivionPspConversationReader.TryRead(payload.Payload, out var error);
            if (resource is null)
            {
                refusals.Add(new OblivionPspTalkRefusal(payload,
                    error ?? "The conversation reader refused the resource."));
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
            for (var index = 0; index < resource.Conversations.Count; index++)
            {
                var conversation = resource.Conversations[index];
                if (!byName.TryGetValue(conversation.Name, out var variants))
                {
                    variants = [];
                    byName.Add(conversation.Name, variants);
                }

                var draft = Find(variants, keys[index]);
                if (draft is null)
                {
                    draft = new Draft(conversation.Name, variants.Count + 1, keys[index], resource, conversation);
                    variants.Add(draft);
                    drafts.Add(draft);
                }

                draft.Places.Add(new OblivionPspPlace(payload.MemberName, payload.MemberIndex, payload.ResourceOrdinal,
                    index));
                places++;
            }
        }

        var entries = new OblivionPspConversationEntry[drafts.Count];
        for (var index = 0; index < drafts.Count; index++)
        {
            var draft = drafts[index];
            var entry = new OblivionPspConversationEntry(draft.Name, draft.Variant, byName[draft.Name].Count,
                draft.Places.AsReadOnly(), draft.Resource, draft.Conversation, draft.Content);
            draft.Entry = entry;
            entries[index] = entry;
        }

        var entriesByName =
            new Dictionary<string, IReadOnlyList<OblivionPspConversationEntry>>(StringComparer.Ordinal);
        foreach (var (name, variants) in byName)
        {
            var named = new OblivionPspConversationEntry[variants.Count];
            for (var index = 0; index < variants.Count; index++)
            {
                named[index] = variants[index].Entry!;
            }

            entriesByName.Add(name, Array.AsReadOnly(named));
        }

        return new OblivionPspConversationSet(Array.AsReadOnly(entries), entriesByName, resources.AsReadOnly(),
            refusals.AsReadOnly(), places);
    }

    /// <summary>
    ///     The content key of every conversation of a resource and their bytes in all, or null with the first reason one
    ///     cannot be made, or because they would take more than <paramref name="remaining" /> bytes.
    /// </summary>
    private static OblivionPspContentKey[]? KeysOf(OblivionPspConversationResource resource, long remaining,
        long maximum, out long total, out string? error)
    {
        total = 0;
        var keys = new OblivionPspContentKey[resource.Conversations.Count];
        for (var index = 0; index < keys.Length; index++)
        {
            var key = OblivionPspContentKey.TryOf(resource, resource.Conversations[index], out error);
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
        public Draft(string name, int variant, OblivionPspContentKey content, OblivionPspConversationResource resource,
            OblivionPspConversation conversation)
        {
            Name = name;
            Variant = variant;
            Content = content;
            Resource = resource;
            Conversation = conversation;
        }

        public string Name { get; }

        public int Variant { get; }

        public OblivionPspContentKey Content { get; }

        public OblivionPspConversationResource Resource { get; }

        public OblivionPspConversation Conversation { get; }

        public List<OblivionPspPlace> Places { get; } = [];

        public OblivionPspConversationEntry? Entry { get; set; }
    }
}

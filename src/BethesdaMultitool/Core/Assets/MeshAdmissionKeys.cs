namespace BethesdaMultitool.Core.Assets;

/// <summary>Reuses mesh cache keys after comparing the current source observation to the last one.</summary>
/// <remarks>
///     Two generations bound retention across camera travel: a full young generation becomes the old one and the old
///     one is dropped, and an entry found in the old generation moves to the young one. Until December 22, 2026 there
///     was one replaceable entry per hash slot, and two visible meshes that shared a slot recomputed their keys (two
///     SHA-256 digests and their strings) on every lookup: about a third of the lookups with 4,000 meshes in view.
///     Each immutable entry belongs to the archive set's selection session.
/// </remarks>
/// <param name="generationCapacity">The most entries one generation holds.</param>
internal sealed class MeshAdmissionKeys(int generationCapacity = MeshAdmissionKeys.DefaultGenerationCapacity)
{
    /// <summary>Room for the distinct models of a whole streamed radius, twice over.</summary>
    internal const int DefaultGenerationCapacity = 32768;

    private readonly Lock _gate = new();
    private Dictionary<string, Entry> _young = new(StringComparer.Ordinal);
    private Dictionary<string, Entry> _old = new(StringComparer.Ordinal);

    /// <summary>Finds the prior observation; reusing its key still requires a fresh comparison.</summary>
    internal Entry? Find(string key)
    {
        lock (_gate)
        {
            if (_young.TryGetValue(key, out var entry))
            {
                return entry;
            }

            if (!_old.Remove(key, out entry))
            {
                return null;
            }

            Add(entry);
            return entry;
        }
    }

    internal string Get(AssetSelectionSession selection, string key, string resolvedPath) =>
        Get(selection, key, resolvedPath, null, null, Find(key));

    internal string Get(AssetSelectionSession selection, string key, string resolvedPath,
        AssetSelectionReceipt? probe, string? lookupPath, Entry? prior)
    {
        // The generic qualifier includes alternate texture suffixes and multi-file dependencies.
        // Only the single-source mesh case has exactly one stat identity and an optional retry sequence.
        if (!resolvedPath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) &&
            !resolvedPath.EndsWith(".spt", StringComparison.OrdinalIgnoreCase))
            return AssetCacheIdentity.Qualify(selection, key, resolvedPath, freshness: AssetProbeFreshness.Recent);

        probe ??= selection.Probe(resolvedPath, AssetProbeFreshness.Recent);
        var retry = AssetCacheIdentity.RetrySequence(selection.LastReceipt(probe));
        if (prior is not null && prior.Key == key && prior.Retry == retry && SameObservation(prior.Probe, probe))
        {
            if (!ReferenceEquals(prior.Probe, probe))
            {
                // An equal probe taken afresh: the next comparison is against this object, not field by field.
                Store(prior with { Probe = probe });
            }

            return prior.QualifiedKey;
        }

        var identity = selection.RecentStatIdentity(probe);
        if (retry is { } sequence) identity += ":" + sequence;
        var qualified = AssetCacheIdentity.FromObservation(AssetCacheIdentity.PathOf(key), identity);
        Store(new Entry(key, lookupPath, probe, retry, qualified));
        return qualified;
    }

    private void Store(Entry entry)
    {
        lock (_gate)
        {
            _old.Remove(entry.Key);
            Add(entry);
        }
    }

    private void Add(Entry entry)
    {
        if (_young.Count >= generationCapacity && !_young.ContainsKey(entry.Key))
        {
            _old = _young;
            _young = new Dictionary<string, Entry>(StringComparer.Ordinal);
        }

        _young[entry.Key] = entry;
    }

    private static bool SameObservation(AssetSelectionReceipt left, AssetSelectionReceipt right) =>
        ReferenceEquals(left, right) ||
        (left.RequestedPath == right.RequestedPath && left.PlanIdentity == right.PlanIdentity &&
         left.Status == right.Status && left.Candidates.AsSpan().SequenceEqual(right.Candidates.AsSpan()) &&
         left.Attempts.AsSpan().SequenceEqual(right.Attempts.AsSpan()));

    internal sealed record Entry(string Key, string? LookupPath, AssetSelectionReceipt Probe, long? Retry, string QualifiedKey);
}

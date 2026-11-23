namespace BethesdaMultitool.Core.Assets;

/// <summary>Reuses mesh cache keys after comparing the current source observation to the last one.</summary>
internal sealed class MeshAdmissionKeys
{
    // One replaceable entry per slot bounds retention across camera travel. A collision costs a
    // recomputation. Each immutable entry belongs to the archive set's selection session.
    private readonly Entry?[] _slots = new Entry?[4096];

    /// <summary>Finds the prior observation; reusing its key still requires a fresh comparison.</summary>
    internal Entry? Find(string key)
    {
        var prior = Volatile.Read(ref Slot(key));
        return prior?.Key == key ? prior : null;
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
            return prior.QualifiedKey;

        var identity = selection.RecentStatIdentity(probe);
        if (retry is { } sequence) identity += ":" + sequence;
        var qualified = AssetCacheIdentity.FromObservation(AssetCacheIdentity.PathOf(key), identity);
        Volatile.Write(ref Slot(key), new Entry(key, lookupPath, probe, retry, qualified));
        return qualified;
    }

    private ref Entry? Slot(string key) =>
        ref _slots[(uint)StringComparer.Ordinal.GetHashCode(key) % (uint)_slots.Length];

    private static bool SameObservation(AssetSelectionReceipt left, AssetSelectionReceipt right) =>
        ReferenceEquals(left, right) ||
        (left.RequestedPath == right.RequestedPath && left.PlanIdentity == right.PlanIdentity &&
         left.Status == right.Status && left.Candidates.AsSpan().SequenceEqual(right.Candidates.AsSpan()) &&
         left.Attempts.AsSpan().SequenceEqual(right.Attempts.AsSpan()));

    internal sealed record Entry(string Key, string? LookupPath, AssetSelectionReceipt Probe, long? Retry, string QualifiedKey);
}

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The per-key and global counters (plan section 7.1). Identity is the SHA-256: a file present in two inputs (or
///     twice in one) counts once, under its first record's verdict, block types and tags; a record with no digest (a
///     non-model, a failure before any byte was hashed) counts as itself.
/// </summary>
internal static class MeshCensusAggregates
{
    /// <summary>The counters of every key, in key order.</summary>
    /// <param name="records">Every census record, in census order.</param>
    /// <returns>One aggregate per key.</returns>
    public static IReadOnlyList<MeshCensusKeyAggregate> ByKey(IReadOnlyList<MeshCensusRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var aggregates = new List<MeshCensusKeyAggregate>();
        foreach (var group in Distinct(records).Where(static r => r.Key is not null)
                     .GroupBy(static r => r.Key!, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var files = group.ToList();
            var blockTypes = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (var record in files)
            {
                foreach (var type in record.BlockTypes?.Keys ?? Enumerable.Empty<string>())
                {
                    blockTypes[type] = blockTypes.GetValueOrDefault(type) + 1;
                }
            }

            aggregates.Add(new MeshCensusKeyAggregate(group.Key,
                files.Select(static r => r.Reader).FirstOrDefault(static reader => reader is not null), files.Count,
                files.Count(static r => r.Verdict == MeshCensusVerdict.Supported),
                files.Count(static r => r.Verdict == MeshCensusVerdict.Unsupported),
                files.Count(static r => IsFailure(r.Verdict)), blockTypes, TagCounts(files)));
        }

        return aggregates;
    }

    /// <summary>Per tag, the distinct files carrying it, over every key.</summary>
    /// <param name="records">Every census record.</param>
    /// <returns>The counts in tag order.</returns>
    public static IReadOnlyDictionary<string, int> Tags(IReadOnlyList<MeshCensusRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return TagCounts(Distinct(records));
    }

    /// <summary>The first record of every identity, in census order.</summary>
    /// <param name="records">Every census record.</param>
    /// <returns>The distinct records.</returns>
    public static IReadOnlyList<MeshCensusRecord> Distinct(IReadOnlyList<MeshCensusRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return [.. records.Where(record => seen.Add(record.Identity))];
    }

    /// <summary>True for the verdicts the totals count as failures (Failed, NotAttempted, Canceled).</summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>Whether it is a failure.</returns>
    public static bool IsFailure(MeshCensusVerdict verdict)
    {
        return verdict is MeshCensusVerdict.Failed or MeshCensusVerdict.NotAttempted or MeshCensusVerdict.Canceled;
    }

    /// <summary>Per tag, the records carrying it.</summary>
    private static SortedDictionary<string, int> TagCounts(IEnumerable<MeshCensusRecord> records)
    {
        var tags = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            foreach (var tag in record.Tags)
            {
                tags[tag] = tags.GetValueOrDefault(tag) + 1;
            }
        }

        return tags;
    }
}

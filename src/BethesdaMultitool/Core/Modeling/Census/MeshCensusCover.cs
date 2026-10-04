namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The cover selector (plan section 7.2), the greedy-plus-pruning companion of <c>tools/scripts/nif_cover.py</c>
///     (its rules 1, 2, 4 and 6; the exact MILP, the (game, platform) floor and the pins stay in that tool). Per key the
///     universe is every <c>type:</c> and <c>tag:</c> item of the key's Supported files; the candidates are those files,
///     one per SHA-256, files with identical item sets collapsing to the smallest (size, then SHA-256); greedy picks the
///     candidate with the most uncovered items, ties by fewest bytes, then by the lowest SHA-256; reverse-delete pruning
///     visits the picks largest first (size descending, then pick order) and drops each whose items the rest still
///     cover; a key with no Supported file and at least one declined file gets one declined control, the smallest by
///     (size, SHA-256). Candidates are presented in (size, SHA-256) order and nothing depends on enumeration order, so
///     two runs over the same inputs choose the same files.
/// </summary>
internal static class MeshCensusCover
{
    /// <summary>The method name the JSON states.</summary>
    public const string Method = "greedy+prune";

    /// <summary>The tie rule the JSON states, verbatim.</summary>
    public const string TieRule = "most new items, then fewest bytes, then lowest SHA-256";

    /// <summary>The identity rule the JSON states.</summary>
    public const string Identity = "sha256";

    /// <summary>The item prefix of a block type.</summary>
    public const string TypeItemPrefix = "type:";

    /// <summary>The item prefix of a tag.</summary>
    public const string TagItemPrefix = "tag:";

    /// <summary>Selects a cover over candidates (see the type summary).</summary>
    /// <param name="candidates">The candidates; a repeated SHA-256 keeps its first occurrence.</param>
    /// <returns>The selection.</returns>
    public static MeshCensusCoverSelection Select(IEnumerable<MeshCensusCoverCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var distinct = new List<MeshCensusCoverCandidate>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            if (seen.Add(candidate.Sha256))
            {
                distinct.Add(candidate);
            }
        }

        var groups = new Dictionary<string, MeshCensusCoverCandidate>(StringComparer.Ordinal);
        foreach (var candidate in distinct.OrderBy(static c => c.Size).ThenBy(static c => c.Sha256, StringComparer.Ordinal))
        {
            var signature = string.Join("\n", candidate.Items.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            groups.TryAdd(signature, candidate);
        }

        var universe = distinct.SelectMany(static c => c.Items).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToList();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < universe.Count; i++)
        {
            index[universe[i]] = i;
        }

        var pool = groups.Values.OrderBy(static c => c.Size).ThenBy(static c => c.Sha256, StringComparer.Ordinal)
            .Select(c => (Candidate: c, Items: c.Items.Distinct(StringComparer.Ordinal).Select(item => index[item]).ToArray()))
            .ToList();
        var uncovered = new bool[universe.Count];
        Array.Fill(uncovered, true);
        var remaining = universe.Count;
        var greedy = new List<(MeshCensusCoverCandidate Candidate, int[] Items)>();
        while (remaining > 0)
        {
            (MeshCensusCoverCandidate Candidate, int[] Items)? best = null;
            var bestGain = 0;
            foreach (var entry in pool)
            {
                var gain = entry.Items.Count(item => uncovered[item]);
                if (gain == 0)
                {
                    continue;
                }

                if (best is not { } current || gain > bestGain ||
                    (gain == bestGain && Better(entry.Candidate, current.Candidate)))
                {
                    best = entry;
                    bestGain = gain;
                }
            }

            if (best is not { } pick)
            {
                break;
            }

            greedy.Add(pick);
            foreach (var item in pick.Items)
            {
                if (uncovered[item])
                {
                    uncovered[item] = false;
                    remaining--;
                }
            }
        }

        var keep = Prune(greedy);
        var covered = new bool[universe.Count];
        foreach (var (_, items) in keep)
        {
            foreach (var item in items)
            {
                covered[item] = true;
            }
        }

        var missing = universe.Where((_, i) => !covered[i]).ToList();
        return new MeshCensusCoverSelection(universe, distinct.Count, groups.Count,
            [.. greedy.Select(static g => g.Candidate)], [.. keep.Select(static g => g.Candidate)], missing);
    }

    /// <summary>
    ///     The covers of every key (plan section 7): per key the selection over its Supported records' items, or the
    ///     declined control when the key has no Supported record; each chosen file names its first occurrence and lists
    ///     the others under <c>alsoIn</c>.
    /// </summary>
    /// <param name="records">Every census record, in census order.</param>
    /// <returns>One cover per key that has Supported or Unsupported records, in key order.</returns>
    public static IReadOnlyList<MeshCensusCoverKey> ForKeys(IReadOnlyList<MeshCensusRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var occurrences = new Dictionary<string, List<MeshCensusRecord>>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (record.Sha256 is null)
            {
                continue;
            }

            if (!occurrences.TryGetValue(record.Sha256, out var list))
            {
                list = [];
                occurrences[record.Sha256] = list;
            }

            list.Add(record);
        }

        var keys = new List<MeshCensusCoverKey>();
        foreach (var group in records.Where(static r => r.Key is not null && r.Sha256 is not null)
                     .GroupBy(static r => r.Key!, StringComparer.Ordinal).OrderBy(static g => g.Key, StringComparer.Ordinal))
        {
            var supported = group.Where(static r => r.Verdict == MeshCensusVerdict.Supported).ToList();
            if (supported.Count > 0)
            {
                keys.Add(CoverOf(group.Key, supported, occurrences));
                continue;
            }

            var declined = group.Where(static r => r.Verdict == MeshCensusVerdict.Unsupported)
                .OrderBy(static r => r.Size ?? long.MaxValue).ThenBy(static r => r.Sha256, StringComparer.Ordinal)
                .FirstOrDefault();
            if (declined is not null)
            {
                keys.Add(new MeshCensusCoverKey(group.Key, 0, 0, 0, 0, 0, 0, [],
                    [File(MeshCensusCoverFile.DeclinedControlRole, declined, 0, occurrences)]));
            }
        }

        return keys;
    }

    /// <summary>The items of a record: its block types and its tags, prefixed.</summary>
    /// <param name="record">A Supported record.</param>
    /// <returns>The items.</returns>
    public static IReadOnlyList<string> ItemsOf(MeshCensusRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var items = new List<string>();
        if (record.BlockTypes is not null)
        {
            items.AddRange(record.BlockTypes.Keys.Select(static type => TypeItemPrefix + type));
        }

        items.AddRange(record.Tags.Select(static tag => TagItemPrefix + tag));
        return items;
    }

    /// <summary>The greedy tie rule after equal gain: fewer bytes, then the lower SHA-256.</summary>
    private static bool Better(MeshCensusCoverCandidate candidate, MeshCensusCoverCandidate current)
    {
        return candidate.Size < current.Size ||
               (candidate.Size == current.Size &&
                string.CompareOrdinal(candidate.Sha256, current.Sha256) < 0);
    }

    /// <summary>Reverse-delete: largest pick first (pick order on equal size), dropping any the rest still cover.</summary>
    private static List<(MeshCensusCoverCandidate Candidate, int[] Items)> Prune(
        List<(MeshCensusCoverCandidate Candidate, int[] Items)> chosen)
    {
        var keep = new List<(MeshCensusCoverCandidate Candidate, int[] Items)>(chosen);
        var order = Enumerable.Range(0, chosen.Count).OrderByDescending(i => chosen[i].Candidate.Size).ThenBy(i => i)
            .ToList();
        foreach (var i in order)
        {
            var pick = chosen[i];
            var rest = keep.Where(other => !ReferenceEquals(other.Items, pick.Items)).ToList();
            if (rest.Count == 0 || rest.Count == keep.Count)
            {
                continue;
            }

            var union = new HashSet<int>(rest.SelectMany(static other => other.Items));
            if (pick.Items.All(union.Contains))
            {
                keep = rest;
            }
        }

        return keep;
    }

    /// <summary>One key's cover over its Supported records.</summary>
    private static MeshCensusCoverKey CoverOf(string key, List<MeshCensusRecord> supported,
        Dictionary<string, List<MeshCensusRecord>> occurrences)
    {
        var byIdentity = new Dictionary<string, MeshCensusRecord>(StringComparer.Ordinal);
        var candidates = new List<MeshCensusCoverCandidate>();
        foreach (var record in supported)
        {
            if (byIdentity.TryAdd(record.Sha256!, record))
            {
                candidates.Add(new MeshCensusCoverCandidate(record.Sha256!, record.Size ?? 0, ItemsOf(record)));
            }
        }

        var selection = Select(candidates);
        var files = selection.Chosen
            .Select(c => File(MeshCensusCoverFile.CoverRole, byIdentity[c.Sha256], c.Items.Distinct(StringComparer.Ordinal).Count(),
                occurrences))
            .ToList();
        var typeItems = selection.Universe.Count(static item => item.StartsWith(TypeItemPrefix, StringComparison.Ordinal));
        return new MeshCensusCoverKey(key, typeItems, selection.Universe.Count - typeItems, selection.Candidates,
            selection.DistinctItemSets, selection.Greedy.Count, selection.Chosen.Count, selection.Uncovered, files);
    }

    /// <summary>A cover file for a record: its first occurrence named, every other one under <c>alsoIn</c>.</summary>
    private static MeshCensusCoverFile File(string role, MeshCensusRecord record, int itemCount,
        Dictionary<string, List<MeshCensusRecord>> occurrences)
    {
        var all = occurrences.TryGetValue(record.Sha256!, out var list) ? list : [record];
        var first = all[0];
        var alsoIn = all.Skip(1).Select(static other => (other.InputIndex, other.Entry)).ToList();
        return new MeshCensusCoverFile(role, record.Sha256!, record.Size ?? 0, first.Entry, first.InputIndex, itemCount,
            alsoIn);
    }
}

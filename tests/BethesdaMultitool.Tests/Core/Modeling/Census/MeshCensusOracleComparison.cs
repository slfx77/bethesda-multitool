using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Census;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The census-versus-oracle comparison of plan section 8, shared by the Bucket-B oracle tests and pinned by
///     <see cref="MeshCensusOracleComparisonTests" />: a tag whose family the reader's static vocabulary lists as absent
///     (<see cref="MeshCensusVocabulary.Absent" />) is skipped and counted, a tag whose family the census marked
///     undecidable for the file is skipped and counted, and every other tag must be present on both sides; the block-type
///     census must equal the oracle's header block table as a multiset.
/// </summary>
internal static class MeshCensusOracleComparison
{
    /// <summary>Compares the census tags of one file with the oracle's (see the type summary).</summary>
    /// <param name="formatId">The reader whose absent vocabulary applies.</param>
    /// <param name="expected">The oracle's tags.</param>
    /// <param name="actual">The census tags.</param>
    /// <param name="undecidable">The families the census marked undecidable for the file.</param>
    /// <param name="inScope">The tags both sides are compared on (for example, no <c>anim:</c> tag at the default scope), or null for all.</param>
    /// <returns>The missing and extra tags and the counts.</returns>
    public static MeshCensusTagComparison CompareTags(string formatId, IEnumerable<string> expected,
        IEnumerable<string> actual, IEnumerable<string> undecidable, Func<string, bool>? inScope = null)
    {
        ArgumentNullException.ThrowIfNull(formatId);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(undecidable);
        var scope = inScope ?? (static _ => true);
        var absent = MeshCensusVocabulary.Absent(formatId).Select(static family => family.Family)
            .ToHashSet(StringComparer.Ordinal);
        var undecided = undecidable.ToHashSet(StringComparer.Ordinal);
        var expectedSet = expected.Where(scope).ToHashSet(StringComparer.Ordinal);
        var actualSet = actual.Where(scope).ToHashSet(StringComparer.Ordinal);
        var missing = new List<string>();
        int compared = 0, skippedAbsent = 0, skippedUndecidable = 0;
        foreach (var tag in expectedSet.Order(StringComparer.Ordinal))
        {
            var family = MeshCensusTagFamily.Of(tag);
            if (absent.Contains(family))
            {
                skippedAbsent++;
            }
            else if (undecided.Contains(family))
            {
                skippedUndecidable++;
            }
            else
            {
                compared++;
                if (!actualSet.Contains(tag))
                {
                    missing.Add(tag);
                }
            }
        }

        var extra = actualSet.Where(tag =>
        {
            var family = MeshCensusTagFamily.Of(tag);
            return !absent.Contains(family) && !undecided.Contains(family) && !expectedSet.Contains(tag);
        }).Order(StringComparer.Ordinal).ToList();
        return new MeshCensusTagComparison(missing, extra, compared, skippedAbsent, skippedUndecidable);
    }

    /// <summary>The oracle's block-type multiset: each index of <c>blockTypeIndices</c> names one <c>blockTypeNames</c> entry.</summary>
    /// <param name="expectation">An expectation record with <c>blockTypeNames</c> and <c>blockTypeIndices</c>.</param>
    /// <returns>Type to block count.</returns>
    public static Dictionary<string, int> ExpectedBlockTypes(JsonObject expectation)
    {
        ArgumentNullException.ThrowIfNull(expectation);
        var names = expectation["blockTypeNames"]!.AsArray().Select(static n => n!.GetValue<string>()).ToList();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var index in expectation["blockTypeIndices"]!.AsArray())
        {
            var name = names[index!.GetValue<int>()];
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        return counts;
    }

    /// <summary>The first difference between two block-type multisets, or null when they are equal.</summary>
    /// <param name="expected">The oracle's multiset.</param>
    /// <param name="actual">The census's, or null when the census read none.</param>
    /// <returns>A description of the first difference, or null.</returns>
    public static string? BlockTypeMismatch(IReadOnlyDictionary<string, int> expected,
        IReadOnlyDictionary<string, int>? actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (actual is null)
        {
            return "the census recorded no block types";
        }

        foreach (var name in expected.Keys.Union(actual.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var want = expected.GetValueOrDefault(name);
            var got = actual.GetValueOrDefault(name);
            if (want != got)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{name}: oracle {want}, census {got}");
            }
        }

        return null;
    }
}

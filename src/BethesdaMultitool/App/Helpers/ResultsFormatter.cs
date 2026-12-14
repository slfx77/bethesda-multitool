using System.Text;
using BethesdaMultitool.Core.Coverage;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Recovery;

namespace BethesdaMultitool;

/// <summary>
///     Pure-computation helpers for formatting coverage results, record breakdowns,
///     and filter text. All methods are static and free of UI dependencies.
/// </summary>
internal static class ResultsFormatter
{
    /// <summary>The Coverage tab's summary table (CoverageTables, which <c>dmp coverage -f json</c> writes too).</summary>
    internal static List<string[]> BuildCoverageSummaryRows(CoverageResult coverage) =>
        CoverageTables.SummaryRows(coverage);

    /// <summary>The Coverage tab's classification table (CoverageTables).</summary>
    internal static List<string[]> BuildCoverageClassificationRows(CoverageResult coverage) =>
        CoverageTables.ClassificationRows(coverage);

    /// <summary>
    ///     Builds the list of <see cref="CoverageGapEntry" /> view models from coverage gaps.
    /// </summary>
    internal static List<CoverageGapEntry> BuildCoverageGapEntries(
        CoverageResult coverage,
        Func<long, string> formatSize,
        IReadOnlyList<DmpGapRecoveryCandidate>? recoverableCandidates = null, CancellationToken cancellationToken = default)
    {
        var candidatesByGap = CoverageTables.CandidatesByGap(recoverableCandidates);
        var entries = new List<CoverageGapEntry>(coverage.Gaps.Count);
        for (var i = 0; i < coverage.Gaps.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var gap = coverage.Gaps[i];
            candidatesByGap.TryGetValue((gap.FileOffset, gap.Size), out var candidates);
            var gapDisplayName = CoverageTables.GapDisplayName(gap.Classification);
            entries.Add(new CoverageGapEntry
            {
                Index = i + 1,
                FileOffset = $"0x{gap.FileOffset:X8}",
                Size = formatSize(gap.Size),
                Classification = gapDisplayName,
                Recoverable = CoverageTables.RecoverableSummary(candidates),
                Evidence = CoverageTables.RecoverableEvidence(candidates),
                Context = gap.Context,
                RawFileOffset = gap.FileOffset,
                RawSize = gap.Size
            });
        }

        return entries;
    }

    /// <summary>
    ///     Sorts coverage gap entries by the specified column and direction.
    /// </summary>
    internal static IEnumerable<CoverageGapEntry> SortCoverageGaps(
        List<CoverageGapEntry> gaps, CoverageGapSortColumn column, bool ascending)
    {
        return column switch
        {
            CoverageGapSortColumn.Offset => ascending
                ? gaps.OrderBy(g => g.RawFileOffset)
                : gaps.OrderByDescending(g => g.RawFileOffset),
            CoverageGapSortColumn.Size => ascending
                ? gaps.OrderBy(g => g.RawSize)
                : gaps.OrderByDescending(g => g.RawSize),
            CoverageGapSortColumn.Classification => ascending
                ? gaps.OrderBy(g => g.Classification, StringComparer.OrdinalIgnoreCase)
                : gaps.OrderByDescending(g => g.Classification, StringComparer.OrdinalIgnoreCase),
            _ => ascending
                ? gaps.OrderBy(g => g.Index)
                : gaps.OrderByDescending(g => g.Index)
        };
    }

    /// <summary>
    ///     Advances the coverage gap sort state (column + direction) through the three-state cycle:
    ///     ascending -> descending -> reset to default (Index ascending).
    /// </summary>
    internal static (CoverageGapSortColumn Column, bool Ascending) CycleCoverageSortState(
        CoverageGapSortColumn currentColumn, bool currentAscending, CoverageGapSortColumn clickedColumn)
    {
        if (currentColumn == clickedColumn)
        {
            if (currentAscending)
            {
                return (clickedColumn, false);
            }

            return (CoverageGapSortColumn.Index, true);
        }

        return (clickedColumn, true);
    }

    /// <summary>
    ///     Builds the record breakdown category definitions from a <see cref="Core.Formats.Esm.Models.RecordCollection" />.
    ///     Returns an array of (category name, record label/count pairs).
    /// </summary>
    internal static (string Name, (string Label, int Count)[] Records)[] BuildRecordBreakdownCategories(
        Core.Formats.Esm.Models.RecordCollection r) =>
        RecordBreakdown.Categories(r);

    /// <summary>
    ///     Returns unparsed record types sorted by count descending,
    ///     as (type name, count) tuples suitable for UI display.
    /// </summary>
    internal static (string Label, int Count)[] GetUnparsedRecords(
        Dictionary<string, int> unparsedTypeCounts) =>
        RecordBreakdown.Unparsed(unparsedTypeCounts);
}

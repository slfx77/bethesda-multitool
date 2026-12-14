using System.Collections.Frozen;
using BethesdaMultitool.Core.Recovery;

namespace BethesdaMultitool.Core.Coverage;

/// <summary>
///     The Coverage tab's tables as text, built from a <see cref="CoverageResult" />: the summary and classification
///     rows and each gap's Classification, Recoverable and Evidence columns. The tab (ResultsFormatter) and
///     <c>dmp coverage -f json</c> read them here, so both state the same rows.
/// </summary>
internal static class CoverageTables
{
    /// <summary>The names the Coverage tab and the memory map's legend give the gap classifications.</summary>
    internal static readonly FrozenDictionary<GapClassification, string> GapDisplayNames =
        new Dictionary<GapClassification, string>
        {
            [GapClassification.AsciiText] = "ASCII Text",
            [GapClassification.StringPool] = "String Pool",
            [GapClassification.PointerDense] = "Pointer Dense",
            [GapClassification.AssetManagement] = "Asset Mgmt",
            [GapClassification.RecordSignature] = "Record Signatures",
            [GapClassification.BinaryData] = "Binary Data",
            [GapClassification.ZeroFill] = "Zero Fill"
        }.ToFrozenDictionary();

    /// <summary>A gap classification's display name, else its enum name.</summary>
    internal static string GapDisplayName(GapClassification classification) =>
        GapDisplayNames.GetValueOrDefault(classification, classification.ToString());

    /// <summary>The summary table: a header row, then the file, its regions, the overhead, each category and the gaps.</summary>
    internal static List<string[]> SummaryRows(CoverageResult coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        List<string[]> rows =
        [
            ["Coverage", "Bytes", "Share"],
            ["File size", $"{coverage.FileSize:N0}", ""],
            [$"Memory regions ({coverage.TotalMemoryRegions:N0})", $"{coverage.TotalRegionBytes:N0}", ""],
            ["Minidump overhead", $"{coverage.MinidumpOverhead:N0}", ""],
            ["Recognized data", $"{coverage.TotalRecognizedBytes:N0}", $"{coverage.RecognizedPercent:F1}%"]
        ];
        foreach (var (category, bytes) in coverage.CategoryBytes.OrderByDescending(pair => pair.Value))
        {
            var name = category switch
            {
                CoverageCategory.Header => "Minidump header",
                CoverageCategory.Module => "Modules",
                CoverageCategory.CarvedFile => "Carved files",
                CoverageCategory.EsmRecord => "ESM records",
                _ => category.ToString()
            };
            var percent = coverage.TotalRegionBytes > 0 ? 100.0 * bytes / coverage.TotalRegionBytes : 0;
            rows.Add([name, $"{bytes:N0}", $"{percent:F1}%"]);
        }

        rows.Add(["Uncovered", $"{coverage.TotalGapBytes:N0}", $"{coverage.GapPercent:F1}%"]);
        return rows;
    }

    /// <summary>The classification table: a header row, then one row per classification by bytes, largest first.</summary>
    internal static List<string[]> ClassificationRows(CoverageResult coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        List<string[]> rows = [["Classification", "Bytes", "Share", "Regions"]];
        var totalGapBytes = coverage.TotalGapBytes;
        var groups = coverage.Gaps.GroupBy(gap => gap.Classification)
            .Select(group => (group.Key, Bytes: group.Sum(gap => gap.Size), Count: group.Count()))
            .OrderByDescending(group => group.Bytes);
        foreach (var (classification, bytes, count) in groups)
        {
            var percent = totalGapBytes > 0 ? 100.0 * bytes / totalGapBytes : 0;
            rows.Add([GapDisplayName(classification), $"{bytes:N0}", $"{percent:F1}%", $"{count:N0}"]);
        }

        if (rows.Count == 1)
        {
            rows.Add(["No gaps", "0", "0%", "0"]);
        }

        return rows;
    }

    /// <summary>
    ///     A dump's recoverable gap candidates by the gap they were found in (its file offset and size), as the
    ///     Coverage tab pairs them with its rows.
    /// </summary>
    internal static Dictionary<(long GapFileOffset, long GapSize), List<DmpGapRecoveryCandidate>> CandidatesByGap(
        IReadOnlyList<DmpGapRecoveryCandidate>? candidates) =>
        candidates?
            .GroupBy(c => (c.GapFileOffset, c.GapSize))
            .ToDictionary(g => g.Key, g => g.ToList()) ??
        new Dictionary<(long GapFileOffset, long GapSize), List<DmpGapRecoveryCandidate>>();

    /// <summary>The Recoverable column: the candidates' count and, when any is promoted, how many are eligible.</summary>
    internal static string RecoverableSummary(IReadOnlyList<DmpGapRecoveryCandidate>? candidates)
    {
        if (candidates is not { Count: > 0 })
        {
            return "";
        }

        var promoted = candidates.Count(c => c.Disposition != DmpGapRecoveryDisposition.AuditOnly);
        return promoted > 0
            ? $"{candidates.Count:N0} ({promoted:N0} eligible)"
            : $"{candidates.Count:N0}";
    }

    /// <summary>The Evidence column: the four most frequent candidate families, "Family xN", most frequent first.</summary>
    internal static string RecoverableEvidence(IReadOnlyList<DmpGapRecoveryCandidate>? candidates)
    {
        if (candidates is not { Count: > 0 })
        {
            return "";
        }

        return string.Join(", ",
            candidates
                .GroupBy(c => c.DisplayFamily)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .Take(4)
                .Select(g => $"{g.Key} x{g.Count():N0}"));
    }
}

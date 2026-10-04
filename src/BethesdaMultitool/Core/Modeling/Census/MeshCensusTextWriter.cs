using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Writes the census's text summary (plan section 1): bounded by the aggregates and the cover, never one line per
///     file. One <c>census</c> line per input, one <c>key</c> line per key followed by its cover files (or a
///     <c>declined</c> line naming the key's control), the absent vocabulary of every reader that recognized a file, the
///     undecidable families with their file counts, at most <see cref="MaximumProblemLines" /> problem rows (failures,
///     ambiguities, explicitly named non-models, missing entries), and the totals.
/// </summary>
internal static class MeshCensusTextWriter
{
    /// <summary>The most problem rows the summary prints; the JSON lists every row.</summary>
    public const int MaximumProblemLines = 20;

    private const int Sha256PrefixLength = 12;

    /// <summary>Writes the summary.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="document">The census.</param>
    public static void Write(TextWriter output, MeshCensusDocument document)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(document);
        WriteInputs(output, document);
        WriteKeys(output, document);
        WriteVocabulary(output, document);
        WriteProblems(output, document);
        var totals = document.Totals;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"totals  files {totals.Files:N0}  keys {totals.Keys:N0}  cover files {totals.CoverFiles:N0}  " +
            $"bytes {totals.CoverBytes:N0}  ({Duration(totals.ElapsedSeconds)})"));
        if (document.Stopped)
        {
            output.WriteLine("stopped an item's memory admission, memory observation or input retirement failed; " +
                             "every later item is NotAttempted");
        }
    }

    /// <summary>One line per input: its verdict counts and the time its items took.</summary>
    private static void WriteInputs(TextWriter output, MeshCensusDocument document)
    {
        for (var index = 0; index < document.Inputs.Count; index++)
        {
            var input = document.Inputs[index];
            var rows = document.Files.Where(record => record.InputIndex == index).ToList();
            var read = rows.Count(static r => r.Verdict == MeshCensusVerdict.Supported);
            var declined = rows.Count(static r => r.Verdict == MeshCensusVerdict.Unsupported);
            var notModels = rows.Count(static r => r.Verdict == MeshCensusVerdict.NotAModel);
            var failed = rows.Count(static r => MeshCensusAggregates.IsFailure(r.Verdict));
            var ambiguous = rows.Count(static r => r.Verdict == MeshCensusVerdict.Ambiguous);
            var seconds = rows.Sum(static r => r.ElapsedSeconds);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"census  {input.Path}: {rows.Count:N0} entries, {read:N0} read, {declined:N0} declined, " +
                $"{notModels:N0} not models, {failed:N0} failed, {ambiguous:N0} ambiguous  ({Duration(seconds)})"));
        }
    }

    /// <summary>One line per key, then its cover files, or the key's declined control.</summary>
    private static void WriteKeys(TextWriter output, MeshCensusDocument document)
    {
        var covers = document.Cover.ToDictionary(static key => key.Key, StringComparer.Ordinal);
        foreach (var key in document.Keys)
        {
            covers.TryGetValue(key.Key, out var cover);
            if (key.Supported == 0)
            {
                var control = cover?.Files.FirstOrDefault();
                var named = control is null
                    ? "no control"
                    : string.Create(CultureInfo.InvariantCulture, $"control {control.Entry} ({control.Size:N0} B)");
                var declinedReader = key.Reader ?? "none";
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"declined {key.Key}  reader {declinedReader}  files {key.Files:N0}  failed {key.Failed:N0}  {named}"));
                continue;
            }

            var reader = key.Reader ?? "none";
            var chosen = cover?.Files.Count ?? 0;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"key     {key.Key}  reader {reader}  files {key.Files:N0}  block types {key.BlockTypes.Count:N0}  " +
                $"tags {key.Tags.Count:N0}  cover {chosen:N0} ({MeshCensusCover.Method})"));
            if (cover is null)
            {
                continue;
            }

            if (cover.Uncovered.Count > 0)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"        uncovered {cover.Uncovered.Count:N0} items: {string.Join(", ", cover.Uncovered)}"));
            }

            foreach (var file in cover.Files)
            {
                var prefix = file.Sha256[..Math.Min(Sha256PrefixLength, file.Sha256.Length)];
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"        {file.Role}  {file.Size:N0} B  {file.ItemCount:N0} items  {file.Entry}  {prefix}"));
            }
        }
    }

    /// <summary>The absent families of every reader that recognized a file, and the undecidable families' counts.</summary>
    private static void WriteVocabulary(TextWriter output, MeshCensusDocument document)
    {
        var readers = document.Files.Select(static record => record.Reader).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        foreach (var reader in readers)
        {
            var absent = MeshCensusVocabulary.Absent(reader);
            if (absent.Count > 0)
            {
                output.WriteLine("absent  " + reader + ": " +
                                 string.Join(", ", absent.Select(static family => family.Family)));
            }
        }

        var undecidable = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var record in MeshCensusAggregates.Distinct(document.Files))
        {
            foreach (var family in record.Undecidable)
            {
                undecidable[family] = undecidable.GetValueOrDefault(family) + 1;
            }
        }

        if (undecidable.Count > 0)
        {
            var families = undecidable.Select(static pair =>
                string.Create(CultureInfo.InvariantCulture, $"{pair.Key} ({pair.Value:N0} files)"));
            output.WriteLine("undecidable " + string.Join(", ", families));
        }
    }

    /// <summary>At most <see cref="MaximumProblemLines" /> rows that make the census exit 1, and every missing entry.</summary>
    private static void WriteProblems(TextWriter output, MeshCensusDocument document)
    {
        foreach (var input in document.Inputs)
        {
            foreach (var entry in input.MissingEntries)
            {
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"missing {input.Path}: no entry '{entry}'"));
            }
        }

        var problems = document.Files.Where(static record =>
            MeshCensusAggregates.IsFailure(record.Verdict) || record.Verdict == MeshCensusVerdict.Ambiguous ||
            (record.ExplicitlyNamed && record.Verdict == MeshCensusVerdict.NotAModel)).ToList();
        foreach (var record in problems.Take(MaximumProblemLines))
        {
            var reason = record.Reason ?? "no reader recognized it";
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{record.Verdict} {record.Entry}: {reason}"));
        }

        if (problems.Count > MaximumProblemLines)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"... {problems.Count - MaximumProblemLines:N0} more problem rows (see --json)"));
        }
    }

    /// <summary>A duration as <c>4.2s</c>, or <c>3m 12s</c> from a minute on.</summary>
    private static string Duration(double seconds)
    {
        if (seconds < 60)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{seconds:0.0}s");
        }

        var whole = (long)Math.Round(seconds);
        return string.Create(CultureInfo.InvariantCulture, $"{whole / 60}m {whole % 60}s");
    }
}

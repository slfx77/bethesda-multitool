using System.Text.Encodings.Web;
using System.Text.Json;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Writes the <c>multitool.mesh-census/1</c> document (plan section 2) with <see cref="Utf8JsonWriter" />, by hand,
///     the way Shared's <c>ModelInfoJsonFormatter</c> writes <c>multitool.mesh-info/1</c>: the CLI is trimmed and ships
///     with reflection-based serialization disabled, so no <see cref="JsonSerializer" /> call may sit on this path (the
///     <c>CliJsonReflectionGuardTests</c> scan and the exe smoke test pin it).
/// </summary>
/// <remarks>
///     <para>
///         Property order is fixed and every map is written in ordinal key order, so one document always writes the
///         same bytes. Two runs over the same inputs differ only in the measured fields (<c>elapsedSeconds</c> and
///         <c>memory</c>). Strings use the relaxed escaper: the document is a file, never HTML, and the tags carry
///         <c>+</c> and <c>/</c> that the default escaper would spell as code points.
///     </para>
///     <para>
///         Additions to the plan's sketch: <c>inputs[].missingEntries</c>, <c>files[].explicitlyNamed</c>,
///         <c>files[].stopsCensus</c> and <c>totals.stopped</c>. Omitted: <c>files[].source.sourceId</c>, because an
///         archive source's id is a fresh GUID per run; the input index names the source instead.
///     </para>
/// </remarks>
internal static class MeshCensusJsonWriter
{
    private const int FlushThresholdBytes = 1024 * 1024;

    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    ///     Writes the document as one JSON object, flushing every megabyte so a large census never holds its whole text;
    ///     flushes its own writer but neither closes nor disposes <paramref name="output" />.
    /// </summary>
    /// <param name="output">The caller-owned writable stream.</param>
    /// <param name="document">The census.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    /// <returns>Completion after the last byte was flushed.</returns>
    public static async Task WriteAsync(Stream output, MeshCensusDocument document,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(document);
        await using var writer = new Utf8JsonWriter(output, WriterOptions);
        writer.WriteStartObject();
        writer.WriteString("schema", MeshCensusDocument.Schema);
        WriteOptions(writer, document.Options);
        WriteReaders(writer, document.Readers);
        WriteInputs(writer, document.Inputs);
        writer.WriteStartArray("files");
        foreach (var record in document.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WriteFile(writer, record);
            if (writer.BytesPending > FlushThresholdBytes)
            {
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        writer.WriteEndArray();
        WriteKeys(writer, document.Keys);
        WriteCounts(writer, "tags", document.Tags);
        WriteVocabulary(writer, document.Readers);
        WriteCover(writer, document.Cover);
        WriteTotals(writer, document.Totals);
        writer.WriteEndObject();
        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes <c>options</c>.</summary>
    private static void WriteOptions(Utf8JsonWriter writer, MeshCensusOptions options)
    {
        writer.WriteStartObject("options");
        WriteStringOrNull(writer, "game", options.Game);
        WriteStringOrNull(writer, "platform", options.Platform);
        WriteStringOrNull(writer, "skeleton", options.Skeleton);
        WriteStrings(writer, "dataRoots", options.DataRoots);
        writer.WriteBoolean("all", options.All);
        WriteStrings(writer, "entries", options.Entries);
        writer.WriteEndObject();
    }

    /// <summary>Writes <c>readers</c>, in registration order.</summary>
    private static void WriteReaders(Utf8JsonWriter writer, IReadOnlyList<MeshCensusReaderInfo> readers)
    {
        writer.WriteStartArray("readers");
        foreach (var reader in readers)
        {
            writer.WriteStartObject();
            writer.WriteString("formatId", reader.FormatId);
            WriteStringOrNull(writer, "displayName", reader.DisplayName);
            WriteStrings(writer, "variants", reader.Variants);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes <c>inputs</c>, in command-line order.</summary>
    private static void WriteInputs(Utf8JsonWriter writer, IReadOnlyList<MeshCensusInput> inputs)
    {
        writer.WriteStartArray("inputs");
        foreach (var input in inputs)
        {
            writer.WriteStartObject();
            writer.WriteString("path", input.Path);
            writer.WriteString("kind", KindName(input.Kind));
            writer.WriteNumber("items", input.Items);
            WriteStrings(writer, "missingEntries", input.MissingEntries);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes one <c>files[]</c> row.</summary>
    private static void WriteFile(Utf8JsonWriter writer, MeshCensusRecord record)
    {
        writer.WriteStartObject();
        writer.WriteNumber("input", record.InputIndex);
        writer.WriteString("entry", record.Entry);
        writer.WriteBoolean("explicitlyNamed", record.ExplicitlyNamed);
        writer.WriteStartObject("source");
        writer.WriteString("path", record.SourcePath);
        WriteStringOrNull(writer, "occurrenceId", record.OccurrenceId);
        WriteStringOrNull(writer, "provenance", record.Provenance);
        writer.WriteEndObject();
        WriteNumberOrNull(writer, "size", record.Size);
        WriteStringOrNull(writer, "sha256", record.Sha256);
        WriteStringOrNull(writer, "reader", record.Reader);
        writer.WriteString("verdict", record.Verdict.ToString());
        WriteStringOrNull(writer, "confidence", record.Confidence);
        WriteStringOrNull(writer, "evidence", record.Evidence);
        WriteStringOrNull(writer, "reason", record.Reason);
        WriteStringOrNull(writer, "key", record.Key);
        WriteStrings(writer, "variants", record.Variants);
        if (record.BlockTypes is { } blockTypes)
        {
            WriteCounts(writer, "blockTypes", blockTypes);
        }
        else
        {
            writer.WriteNull("blockTypes");
        }

        WriteStrings(writer, "tags", record.Tags);
        WriteStrings(writer, "undecidable", record.Undecidable);
        if (record.Coverage is { } coverage)
        {
            writer.WriteStartObject("coverage");
            writer.WriteNumber("total", coverage.Total);
            writer.WriteNumber("typed", coverage.Typed);
            writer.WriteNumber("nativeOnly", coverage.NativeOnly);
            writer.WriteNumber("dropped", coverage.Dropped);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("coverage");
        }

        writer.WriteNumber("nativeRows", record.NativeRows);
        writer.WriteNumber("summarizedRows", record.SummarizedRows);
        writer.WriteNumber("diagnostics", record.Diagnostics);
        writer.WriteNumber("elapsedSeconds", Math.Round(record.ElapsedSeconds, 3));
        if (record.Memory is { } memory)
        {
            writer.WriteStartObject("memory");
            writer.WriteNumber("estimatedBytes", memory.EstimatedBytes);
            WriteNumberOrNull(writer, "peakPrivateBytes", memory.PeakPrivateBytes);
            WriteNumberOrNull(writer, "minimumAvailableBytes", memory.MinimumAvailableBytes);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("memory");
        }

        writer.WriteBoolean("stopsCensus", record.StopsCensus);
        writer.WriteEndObject();
    }

    /// <summary>Writes <c>keys</c>, in key order.</summary>
    private static void WriteKeys(Utf8JsonWriter writer, IReadOnlyList<MeshCensusKeyAggregate> keys)
    {
        writer.WriteStartArray("keys");
        foreach (var key in keys)
        {
            writer.WriteStartObject();
            writer.WriteString("key", key.Key);
            WriteStringOrNull(writer, "reader", key.Reader);
            writer.WriteNumber("files", key.Files);
            writer.WriteNumber("supported", key.Supported);
            writer.WriteNumber("declined", key.Declined);
            writer.WriteNumber("failed", key.Failed);
            WriteCounts(writer, "blockTypes", key.BlockTypes);
            WriteCounts(writer, "tags", key.Tags);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes <c>vocabulary</c>: per registered reader, in registration order, its absent families.</summary>
    private static void WriteVocabulary(Utf8JsonWriter writer, IReadOnlyList<MeshCensusReaderInfo> readers)
    {
        writer.WriteStartObject("vocabulary");
        foreach (var reader in readers)
        {
            writer.WriteStartObject(reader.FormatId);
            writer.WriteStartArray("absent");
            foreach (var absent in MeshCensusVocabulary.Absent(reader.FormatId))
            {
                writer.WriteStartObject();
                writer.WriteString("family", absent.Family);
                writer.WriteString("reason", absent.Reason);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes <c>cover</c>: the method, the tie rule, the identity and every key's cover.</summary>
    private static void WriteCover(Utf8JsonWriter writer, IReadOnlyList<MeshCensusCoverKey> cover)
    {
        writer.WriteStartObject("cover");
        writer.WriteString("method", MeshCensusCover.Method);
        writer.WriteString("tieRule", MeshCensusCover.TieRule);
        writer.WriteString("identity", MeshCensusCover.Identity);
        writer.WriteStartArray("keys");
        foreach (var key in cover)
        {
            writer.WriteStartObject();
            writer.WriteString("key", key.Key);
            writer.WriteStartObject("items");
            writer.WriteNumber("blockTypes", key.BlockTypeItems);
            writer.WriteNumber("tags", key.TagItems);
            writer.WriteNumber("total", key.TotalItems);
            writer.WriteEndObject();
            writer.WriteNumber("candidates", key.Candidates);
            writer.WriteNumber("distinctItemSets", key.DistinctItemSets);
            writer.WriteNumber("greedy", key.Greedy);
            writer.WriteNumber("pruned", key.Pruned);
            WriteStrings(writer, "uncovered", key.Uncovered);
            writer.WriteStartArray("files");
            foreach (var file in key.Files)
            {
                writer.WriteStartObject();
                writer.WriteString("role", file.Role);
                writer.WriteString("sha256", file.Sha256);
                writer.WriteNumber("size", file.Size);
                writer.WriteString("entry", file.Entry);
                writer.WriteNumber("input", file.Input);
                writer.WriteNumber("itemCount", file.ItemCount);
                writer.WriteStartArray("alsoIn");
                foreach (var (input, entry) in file.AlsoIn)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("input", input);
                    writer.WriteString("entry", entry);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Writes <c>totals</c>.</summary>
    private static void WriteTotals(Utf8JsonWriter writer, MeshCensusTotals totals)
    {
        writer.WriteStartObject("totals");
        writer.WriteNumber("files", totals.Files);
        writer.WriteNumber("supported", totals.Supported);
        writer.WriteNumber("declined", totals.Declined);
        writer.WriteNumber("notModels", totals.NotModels);
        writer.WriteNumber("failed", totals.Failed);
        writer.WriteNumber("ambiguous", totals.Ambiguous);
        writer.WriteNumber("keys", totals.Keys);
        writer.WriteNumber("coverFiles", totals.CoverFiles);
        writer.WriteNumber("coverBytes", totals.CoverBytes);
        writer.WriteBoolean("stopped", totals.Stopped);
        writer.WriteNumber("elapsedSeconds", Math.Round(totals.ElapsedSeconds, 3));
        writer.WriteEndObject();
    }

    /// <summary>Writes a name-to-count map in ordinal name order.</summary>
    private static void WriteCounts(Utf8JsonWriter writer, string name, IReadOnlyDictionary<string, int> counts)
    {
        writer.WriteStartObject(name);
        foreach (var (key, count) in counts.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            writer.WriteNumber(key, count);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes a string array in the given order.</summary>
    private static void WriteStrings(Utf8JsonWriter writer, string name, IEnumerable<string> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a string property, or a JSON null.</summary>
    private static void WriteStringOrNull(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }

    /// <summary>Writes an integer property, or a JSON null.</summary>
    private static void WriteNumberOrNull(Utf8JsonWriter writer, string name, long? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    /// <summary>The JSON spelling of an input kind.</summary>
    private static string KindName(MeshCensusInputKind kind)
    {
        return kind switch
        {
            MeshCensusInputKind.Directory => "directory",
            MeshCensusInputKind.Archive => "archive",
            _ => "file"
        };
    }
}

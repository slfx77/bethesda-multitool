using System.Globalization;
using System.Text.Json;

namespace BethesdaMultitool.Core.Worlds.Capture;

/// <summary>
///     Writes a <see cref="ClassicCaptureComparison" /> as JSON (schema <see cref="Schema" />) and as a one-line summary.
/// </summary>
/// <remarks>
///     Written by hand with <see cref="Utf8JsonWriter" />: the CLI is trimmed and reflection serialization throws in it.
///     The report carries no clock time, so comparing the same two captures twice writes the same bytes.
/// </remarks>
internal static class ClassicCaptureComparisonReport
{
    /// <summary>The report schema.</summary>
    internal const string Schema = "bmt-classic-capture-comparison-v1";

    /// <summary>What a delta measures.</summary>
    internal const string Measure =
        "Per pixel, the absolute difference of luma (2126 R + 7152 G + 722 B) / 10000 over the stored sRGB bytes " +
        "(Rec. 709 weights), on the 0..255 scale; the 99th percentile is the nearest rank; a pixel counts above the " +
        "threshold when its delta is strictly greater.";

    /// <summary>The control's kind.</summary>
    internal const string ControlKind = "accepted image against its own horizontal mirror";

    /// <summary>The verdict's name in reports and summaries.</summary>
    /// <param name="verdict">The verdict.</param>
    /// <returns>pass, fail or refused.</returns>
    internal static string VerdictName(ClassicCaptureVerdict verdict)
    {
        return verdict switch
        {
            ClassicCaptureVerdict.Pass => "pass",
            ClassicCaptureVerdict.Fail => "fail",
            _ => "refused"
        };
    }

    /// <summary>Writes the report.</summary>
    /// <param name="comparison">The comparison.</param>
    /// <returns>The indented UTF-8 JSON.</returns>
    internal static byte[] Write(ClassicCaptureComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", Schema);
            writer.WriteString("verdict", VerdictName(comparison.Verdict));
            writer.WriteBoolean("exact", comparison.Exact);
            WriteCapture(writer, "accepted", comparison.Accepted);
            WriteCapture(writer, "candidate", comparison.Candidate);
            WriteTolerance(writer, comparison.Tolerance, comparison.Accepted.Width * comparison.Accepted.Height);
            WriteRefusals(writer, comparison.Refusals);
            if (comparison.Delta is { } delta) WriteStatistics(writer, "delta", delta, comparison.Exceeded);
            else writer.WriteNull("delta");
            writer.WriteStartObject("control");
            writer.WriteString("kind", ControlKind);
            writer.WriteBoolean("discriminates", comparison.ControlDiscriminates);
            WriteStatisticsMembers(writer, comparison.Control, comparison.ControlExceeded);
            writer.WriteEndObject();
            WriteContext(writer, comparison);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>One line: the verdict, the entry and what decided it.</summary>
    /// <param name="comparison">The comparison.</param>
    /// <returns>The line.</returns>
    internal static string Summarize(ClassicCaptureComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var entry = comparison.Candidate.Receipt.EntryId;
        var control = "control (" + ControlKind + "): " + ClassicCaptureComparer.Describe(comparison.Control);
        if (comparison.Verdict == ClassicCaptureVerdict.Refused)
        {
            var fields = string.Join(", ", comparison.Refusals.Select(static refusal =>
                refusal.Field + " (" + refusal.Category + ")"));
            return string.Create(CultureInfo.InvariantCulture,
                $"refused {entry}: {comparison.Refusals.Count} refusal(s): {fields}");
        }

        var delta = comparison.Delta!;
        if (comparison.Exact)
            return string.Create(CultureInfo.InvariantCulture,
                $"pass (exact) {entry}: all {delta.Pixels} pixels identical; {control}");
        var limit = comparison.Tolerance.MaximumPixelsAboveThreshold(delta.Pixels);
        var scores = string.Create(CultureInfo.InvariantCulture,
            $"{delta.DifferingPixels} of {delta.Pixels} pixels differ, {ClassicCaptureComparer.Describe(delta)} (limit {limit})");
        return comparison.Verdict == ClassicCaptureVerdict.Pass
            ? "pass (within tolerance) " + entry + ": " + scores + "; " + control
            : "fail " + entry + ": " + scores + "; exceeded: " + string.Join(", ", comparison.Exceeded);
    }

    /// <summary>Writes one capture's identity.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">accepted or candidate.</param>
    /// <param name="image">The capture.</param>
    private static void WriteCapture(Utf8JsonWriter writer, string name, ClassicCaptureImage image)
    {
        var receipt = image.Receipt;
        writer.WriteStartObject(name);
        writer.WriteString("png", image.PngPath);
        writer.WriteString("receipt", ClassicCaptureImage.ReceiptPathFor(image.PngPath));
        writer.WriteString("profile", receipt.Profile);
        writer.WriteString("entry", receipt.EntryId);
        writer.WriteString("adapter", receipt.Adapter);
        writer.WriteString("installRoot", receipt.InstallRoot);
        writer.WriteNumber("width", image.Width);
        writer.WriteNumber("height", image.Height);
        writer.WriteString("pngSha256", image.PngSha256);
        writer.WriteString("rgbaSha256", image.RgbaSha256);
        writer.WriteEndObject();
    }

    /// <summary>Writes the tolerance and its provenance.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="tolerance">The tolerance.</param>
    /// <param name="pixels">The accepted image's pixel count, for the absolute pixel limit.</param>
    private static void WriteTolerance(Utf8JsonWriter writer, ClassicCaptureTolerance tolerance, int pixels)
    {
        writer.WriteStartObject("tolerance");
        writer.WriteString("measure", Measure);
        writer.WriteNumber("threshold", tolerance.Threshold);
        writer.WriteNumber("maximumMean", tolerance.MaximumMean);
        writer.WriteNumber("maximumP99", tolerance.MaximumP99);
        writer.WriteNumber("maximumPixelsAboveThresholdPerMillion", tolerance.MaximumAbovePerMillion);
        writer.WriteNumber("maximumPixelsAboveThreshold", tolerance.MaximumPixelsAboveThreshold(pixels));
        writer.WriteBoolean("alphaMustMatch", true);
        writer.WriteString("provenance", ClassicCaptureTolerance.Provenance);
        writer.WriteEndObject();
    }

    /// <summary>Writes the refusals.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="refusals">The refusals.</param>
    private static void WriteRefusals(Utf8JsonWriter writer, IReadOnlyList<ClassicCaptureRefusal> refusals)
    {
        writer.WriteStartArray("refusals");
        foreach (var refusal in refusals)
        {
            writer.WriteStartObject();
            writer.WriteString("category", refusal.Category);
            writer.WriteString("field", refusal.Field);
            writer.WriteString("expected", refusal.Expected);
            writer.WriteString("actual", refusal.Actual);
            writer.WriteString("reason", refusal.Reason);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes scored statistics as an object.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="name">The member name.</param>
    /// <param name="statistics">The statistics.</param>
    /// <param name="exceeded">The bounds they exceed.</param>
    private static void WriteStatistics(Utf8JsonWriter writer, string name, LuminanceDeltaStatistics statistics,
        IReadOnlyList<string> exceeded)
    {
        writer.WriteStartObject(name);
        WriteStatisticsMembers(writer, statistics, exceeded);
        writer.WriteEndObject();
    }

    /// <summary>Writes scored statistics' members into the open object.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="statistics">The statistics.</param>
    /// <param name="exceeded">The bounds they exceed.</param>
    private static void WriteStatisticsMembers(Utf8JsonWriter writer, LuminanceDeltaStatistics statistics,
        IReadOnlyList<string> exceeded)
    {
        writer.WriteNumber("pixels", statistics.Pixels);
        writer.WriteNumber("differingPixels", statistics.DifferingPixels);
        writer.WriteNumber("alphaDifferingPixels", statistics.AlphaDifferingPixels);
        writer.WriteNumber("mean", statistics.Mean);
        writer.WriteNumber("p99", statistics.P99);
        writer.WriteNumber("maximum", statistics.Maximum);
        writer.WriteNumber("threshold", statistics.Threshold);
        writer.WriteNumber("pixelsAboveThreshold", statistics.PixelsAboveThreshold);
        if (statistics.FirstX >= 0)
        {
            writer.WriteStartObject("firstDifference");
            writer.WriteNumber("x", statistics.FirstX);
            writer.WriteNumber("y", statistics.FirstY);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("firstDifference");
        }

        writer.WriteStartArray("exceeded");
        foreach (var bound in exceeded) writer.WriteStringValue(bound);
        writer.WriteEndArray();
        writer.WriteBoolean("withinTolerance", exceeded.Count == 0);
    }

    /// <summary>Writes the context differences.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="comparison">The comparison.</param>
    private static void WriteContext(Utf8JsonWriter writer, ClassicCaptureComparison comparison)
    {
        writer.WriteStartObject("contextDifferences");
        writer.WriteNumber("count", comparison.ContextDifferenceCount);
        writer.WriteBoolean("truncated", comparison.ContextDifferenceCount > comparison.ContextDifferences.Count);
        writer.WriteStartArray("items");
        foreach (var difference in comparison.ContextDifferences)
        {
            writer.WriteStartObject();
            writer.WriteString("path", difference.Path);
            writer.WriteString("accepted", difference.Accepted);
            writer.WriteString("candidate", difference.Candidate);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}

using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The immutable census row of one item (plan section 2, <c>files[]</c>; section 4): where it came from, what the
///     probe and the read made of it, its version key and variants, its block-type census, its tags and the tag families
///     its rows could not decide, its coverage counts and how long and how much memory its read took. Only these facts
///     are retained per item: the document, coverage and bytes are released before the next item opens (section 9).
/// </summary>
internal sealed record MeshCensusRecord
{
    /// <summary>The index of the command-line input the item came from.</summary>
    public required int InputIndex { get; init; }

    /// <summary>The item's relative path: the file name, the path below a directory, or the archive entry.</summary>
    public required string Entry { get; init; }

    /// <summary>The asset reference's source-relative path.</summary>
    public required string SourcePath { get; init; }

    /// <summary>The asset reference's occurrence token, or null.</summary>
    public string? OccurrenceId { get; init; }

    /// <summary>The asset entry's provenance (a loose file's full path, an archive layer), or null.</summary>
    public string? Provenance { get; init; }

    /// <summary>Whether the item was named on the command line (a file argument or an <c>--entry</c>).</summary>
    public bool ExplicitlyNamed { get; init; }

    /// <summary>The item's byte length: the entry's declared length, else what was read; null when unknown.</summary>
    public long? Size { get; init; }

    /// <summary>The lowercase SHA-256 of the item's bytes; null for a non-model (never read past its probe prefix).</summary>
    public string? Sha256 { get; init; }

    /// <summary>The registered format id that recognized the item, or null (not a model, ambiguous).</summary>
    public string? Reader { get; init; }

    /// <summary>The terminal verdict.</summary>
    public required MeshCensusVerdict Verdict { get; init; }

    /// <summary>The probe's confidence (<c>Confirmed</c> or <c>Tentative</c>), or null.</summary>
    public string? Confidence { get; init; }

    /// <summary>The probe's evidence description, verbatim, or null.</summary>
    public string? Evidence { get; init; }

    /// <summary>The probe's or the read's reason (a decline, a failure, the readers of an ambiguity), or null.</summary>
    public string? Reason { get; init; }

    /// <summary>The version key (for example <c>20.2.0.7/uv11/bs34/LE</c>, or a catalog variant), or null.</summary>
    public string? Key { get; init; }

    /// <summary>Every catalog variant the item matches, in catalog order.</summary>
    public IReadOnlyList<string> Variants { get; init; } = [];

    /// <summary>The block-type census (type to count, ordinal order), or null when the item was not read.</summary>
    public IReadOnlyDictionary<string, int>? BlockTypes { get; init; }

    /// <summary>The item's tags, sorted ordinally.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>The tag families the item's rows could not decide (a summarization marker was met), sorted.</summary>
    public IReadOnlyList<string> Undecidable { get; init; } = [];

    /// <summary>The read's coverage counts, or null when the item was not read.</summary>
    public MeshCensusCoverageCounts? Coverage { get; init; }

    /// <summary>The document's native-state row count.</summary>
    public int NativeRows { get; init; }

    /// <summary>The native rows carrying a summarization marker.</summary>
    public int SummarizedRows { get; init; }

    /// <summary>The document's diagnostic count.</summary>
    public int Diagnostics { get; init; }

    /// <summary>The wall time spent on the item (probe, admission and read), in seconds.</summary>
    public double ElapsedSeconds { get; init; }

    /// <summary>The memory gate's evidence for the item's read, or null when no read was admitted.</summary>
    public MeshCensusMemory? Memory { get; init; }

    /// <summary>
    ///     True when memory admission, the memory watchdog, the gate's own observation or the retirement of the item's
    ///     input and cache failed on this item, so the census attempts nothing after it (Shared's batch rule: every
    ///     later item becomes a NotAttempted row).
    /// </summary>
    public bool StopsCensus { get; init; }

    /// <summary>
    ///     The identity the aggregates and the cover use: the SHA-256 when known, else a per-row identity that never
    ///     equals another row's.
    /// </summary>
    public string Identity =>
        Sha256 ?? string.Create(CultureInfo.InvariantCulture, $"#{InputIndex}:{Entry}:{SourcePath}");
}

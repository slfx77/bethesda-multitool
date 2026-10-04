using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The whole census (plan section 2, schema <see cref="Schema" />): the options, the registered readers, the inputs,
///     one row per item, the per-key and global aggregates, the static absent vocabulary, the cover and the totals; and,
///     outside the JSON, the exit code the command returns.
/// </summary>
internal sealed class MeshCensusDocument
{
    /// <summary>The JSON schema id.</summary>
    public const string Schema = "multitool.mesh-census/1";

    private MeshCensusDocument(MeshCensusOptions options, IReadOnlyList<MeshCensusReaderInfo> readers,
        IReadOnlyList<MeshCensusInput> inputs, IReadOnlyList<MeshCensusRecord> files, bool stopped,
        double elapsedSeconds)
    {
        Options = options;
        Readers = readers;
        Inputs = inputs;
        Files = files;
        Stopped = stopped;
        Keys = MeshCensusAggregates.ByKey(files);
        Tags = MeshCensusAggregates.Tags(files);
        Cover = MeshCensusCover.ForKeys(files);
        var coverFiles = Cover.SelectMany(static key => key.Files).ToList();
        Totals = new MeshCensusTotals(files.Count, files.Count(static f => f.Verdict == MeshCensusVerdict.Supported),
            files.Count(static f => f.Verdict == MeshCensusVerdict.Unsupported),
            files.Count(static f => f.Verdict == MeshCensusVerdict.NotAModel),
            files.Count(static f => MeshCensusAggregates.IsFailure(f.Verdict)),
            files.Count(static f => f.Verdict == MeshCensusVerdict.Ambiguous), Keys.Count, coverFiles.Count,
            coverFiles.Sum(static f => f.Size), stopped, elapsedSeconds);
    }

    /// <summary>The run's options.</summary>
    public MeshCensusOptions Options { get; }

    /// <summary>The registered readers, in registration order.</summary>
    public IReadOnlyList<MeshCensusReaderInfo> Readers { get; }

    /// <summary>The command-line inputs, in command-line order.</summary>
    public IReadOnlyList<MeshCensusInput> Inputs { get; }

    /// <summary>One row per item, in census order (inputs in command-line order, items in enumeration order).</summary>
    public IReadOnlyList<MeshCensusRecord> Files { get; }

    /// <summary>The per-key counters, in key order.</summary>
    public IReadOnlyList<MeshCensusKeyAggregate> Keys { get; }

    /// <summary>Per tag, the distinct files carrying it, over every key.</summary>
    public IReadOnlyDictionary<string, int> Tags { get; }

    /// <summary>The per-key covers, in key order.</summary>
    public IReadOnlyList<MeshCensusCoverKey> Cover { get; }

    /// <summary>The totals.</summary>
    public MeshCensusTotals Totals { get; }

    /// <summary>
    ///     True when an item's memory admission, memory observation or input retirement failed, so every later item is a
    ///     NotAttempted row (<see cref="MeshCensusRecord.StopsCensus" />).
    /// </summary>
    public bool Stopped { get; }

    /// <summary>
    ///     The command's exit code (plan section 1): 1 when an item failed, was not attempted or was ambiguous, when an
    ///     explicitly named item is not a model, when an <c>--entry</c> names nothing, or when the census stopped early;
    ///     otherwise 0 (an explicitly named declined file is a census row, not a failure).
    /// </summary>
    public int ExitCode =>
        Stopped || Inputs.Any(static input => input.MissingEntries.Count > 0) ||
        Files.Any(static f => MeshCensusAggregates.IsFailure(f.Verdict) || f.Verdict == MeshCensusVerdict.Ambiguous ||
                              (f.ExplicitlyNamed && f.Verdict == MeshCensusVerdict.NotAModel))
            ? 1
            : 0;

    /// <summary>Builds the document from the census rows.</summary>
    /// <param name="options">The run's options.</param>
    /// <param name="readers">The registered readers.</param>
    /// <param name="inputs">The inputs.</param>
    /// <param name="files">The rows.</param>
    /// <param name="stopped">Whether an item stopped the census early.</param>
    /// <param name="elapsedSeconds">The census's wall time.</param>
    /// <returns>The document.</returns>
    public static MeshCensusDocument Create(MeshCensusOptions options, IReadOnlyList<MeshCensusReaderInfo> readers,
        IReadOnlyList<MeshCensusInput> inputs, IReadOnlyList<MeshCensusRecord> files, bool stopped,
        double elapsedSeconds)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(readers);
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(files);
        return new MeshCensusDocument(options, readers, inputs, files, stopped, elapsedSeconds);
    }

    /// <summary>The registered readers as the document lists them (catalog display name and variants when declared).</summary>
    /// <param name="registry">The reader registry.</param>
    /// <returns>One entry per registration, in registration order.</returns>
    public static IReadOnlyList<MeshCensusReaderInfo> DescribeReaders(ModelSourceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return
        [
            .. registry.Registrations.Select(static registration =>
            {
                var metadata = (registration.Reader as IModelSourceFormatMetadataProvider)?.FormatMetadata;
                return new MeshCensusReaderInfo(registration.FormatId, metadata?.DisplayName,
                    metadata?.SupportedVariants ?? []);
            })
        ];
    }
}

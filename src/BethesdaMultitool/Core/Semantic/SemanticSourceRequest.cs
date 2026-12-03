using BethesdaMultitool.Core.Analysis;

namespace BethesdaMultitool.Core.Semantic;

/// <summary>
///     Descriptor for loading a semantic source into a shared source set.
/// </summary>
internal sealed record SemanticSourceRequest
{
    public required string FilePath { get; init; }
    public AnalysisFileType? FileType { get; init; }
    /// <summary>Opens the mounted member identified by FilePath for this request.</summary>
    public Func<Stream>? MountedPluginOpenRead { get; init; }

    public bool IncludeMetadata { get; init; } = true;
    public bool VerboseMinidumpAnalysis { get; init; }
    public bool VerboseEsmAnalysis { get; init; }
    /// <summary>Loads these TES3 object definitions for a consumer with a known set of record dependencies.</summary>
    public IReadOnlySet<string>? Tes3DefinitionTypes { get; init; }
}

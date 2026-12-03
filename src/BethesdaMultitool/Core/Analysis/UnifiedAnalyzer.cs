using BethesdaMultitool.Core.Semantic;

namespace BethesdaMultitool.Core.Analysis;

/// <summary>
///     Format-agnostic file analysis. Auto-detects file type (ESM, DMP, save),
///     runs the appropriate analyzer, and produces a unified RecordCollection.
///     Mirrors what the GUI does in SingleFileTab.Analysis.cs.
/// </summary>
public static class UnifiedAnalyzer
{
    /// <summary>
    ///     Analyze a Morrowind or Oblivion disc plugin. The source identity ends in the plugin's own name.
    ///     The loader owns the seekable stream returned by openRead.
    /// </summary>
    public static Task<UnifiedAnalysisResult> AnalyzeMountedPluginAsync(
        string sourceIdentity, Func<Stream> openRead, IProgress<AnalysisProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(openRead);
        return SemanticFileLoader.LoadAsync(sourceIdentity, new SemanticFileLoadOptions
        {
            FileType = AnalysisFileType.EsmFile,
            AnalysisProgress = progress,
            MountedPluginOpenRead = openRead
        }, cancellationToken);
    }

    /// <summary>
    ///     Analyze any supported file and return parsed records.
    ///     The result is IDisposable — caller must dispose when done.
    /// </summary>
    public static async Task<UnifiedAnalysisResult> AnalyzeAsync(
        string filePath,
        IProgress<AnalysisProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        return await SemanticFileLoader.LoadAsync(
            filePath,
            new SemanticFileLoadOptions
            {
                AnalysisProgress = progress
            },
            cancellationToken);
    }
}

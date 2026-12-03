using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Recovery;

namespace BethesdaMultitool.Core.Analysis;

/// <summary>
///     Unified result of analyzing a memory dump.
///     Contains both carved file information (for visualization) and metadata (for reporting).
/// </summary>
public class AnalysisResult
{
    // File identification
    public string FilePath { get; set; } = "";
    /// <summary>The selected cabinet member's snapshot, shared by analysis and deferred record reads.</summary>
    internal byte[]? MountedPluginBytes { get; set; }

    /// <summary>Declared masters in file order. Empty for a mounted base plugin.</summary>
    internal IReadOnlyList<string>? MountedPluginMasters { get; set; }

    /// <summary>Resolves a TES4 voice's original file-local ID against the mounted header.</summary>
    internal string? ResolveMountedPluginOwner(uint formId)
    {
        if (MountedPluginMasters is not { } masters || EsmRecords?.IsTes3 != false)
        {
            return null;
        }
        var slot = (int)(formId >> 24);
        if (slot < masters.Count)
        {
            return masters[slot];
        }
        return slot == masters.Count ? Path.GetFileName(FilePath) : null;
    }

    public long FileSize { get; set; }
    public TimeSpan AnalysisTime { get; set; }

    // Carved files for visualization
    public List<CarvedFileInfo> CarvedFiles { get; } = [];
    public Dictionary<string, int> TypeCounts { get; } = [];

    // Minidump metadata
    public MinidumpInfo? MinidumpInfo { get; set; }
    public string? BuildType { get; set; }

    // ESM record data
    public EsmRecordScanResult? EsmRecords { get; set; }
    public Dictionary<uint, string> FormIdMap { get; set; } = [];

    // Recoverable evidence found in coverage gaps (DMP only)
    public List<DmpGapRecoveryCandidate> RecoverableGapCandidates { get; } = [];
    public DmpGapRecoverySummary? RecoverableGapSummary { get; set; }
    public DmpGapRecoveryPromotionResult? RecoverableGapPromotion { get; set; }

    // Runtime asset scanning results (DMP only)
    public List<ExtractedMesh>? RuntimeMeshes { get; set; }
    public Dictionary<long, SceneGraphInfo>? SceneGraphMap { get; set; }
    public List<ExtractedTexture>? RuntimeTextures { get; set; }
}

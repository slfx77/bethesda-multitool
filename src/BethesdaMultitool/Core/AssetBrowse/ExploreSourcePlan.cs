using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Games.Sources;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>How the shared Explore asset filesystem is mounted.</summary>
internal enum ExploreAssetSourceKind
{
    Folder,
    DataDirectory,
    Archive
}

/// <summary>
///     A source selection with independently identified asset and record entry points, and, where the planner asked
///     <see cref="GameSourceResolver" />, what the opened path turned out to be (null where the plan is today's
///     answer alone).
/// </summary>
internal sealed record ExploreSourcePlan(
    string SourcePath,
    string AssetPath,
    ExploreAssetSourceKind AssetKind,
    string? AnalysisPath,
    AnalysisFileType AnalysisType,
    IReadOnlyList<string> RecordCandidates,
    GameSourceResolution? Resolution = null);

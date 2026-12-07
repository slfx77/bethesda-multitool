using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>How the shared Explore asset filesystem is mounted.</summary>
internal enum ExploreAssetSourceKind
{
    Folder,
    DataDirectory,
    Archive,
    MemoryDump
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
    GameSourceResolution? Resolution = null)
{
    internal static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Installer members are reopenable descriptors. AnalysisPath and RecordCandidates remain host paths.</summary>
    internal IReadOnlyList<InstallerPluginSource> MountedCandidates { get; init; } = [];
    internal InstallerPluginSource? MountedPrimary { get; private init; }

    /// <summary>Looks up the complete member identity in this opening, including its cabinet and descriptor.</summary>
    internal InstallerPluginSource? FindMountedCandidate(string identity) =>
        MountedCandidates.FirstOrDefault(entry => PathComparer.Equals(entry.Identity, identity));

    /// <summary>Accepts a selection only if this plan discovered it, and uses this opening's own descriptor.</summary>
    internal ExploreSourcePlan SelectMountedCandidate(InstallerPluginSource candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var member = FindMountedCandidate(candidate.Identity)
            ?? throw new ArgumentException("The installer member does not belong to this source.", nameof(candidate));
        return this with { MountedPrimary = member, AnalysisPath = null, AnalysisType = AnalysisFileType.EsmFile };
    }
}

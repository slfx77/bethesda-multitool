using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Resolves an Explore selection without opening archive payloads or choosing among plugins.</summary>
internal static class ExploreSourcePlanner
{
    /// <summary>Retains current choices only for a reload of the same normalized physical source.</summary>
    /// <param name="previous">The current in-session source, or null before the first opening.</param>
    /// <param name="candidate">The independently discovered replacement source.</param>
    /// <returns>The primary-selection and load-order decision; no filesystem or ordering state is mutated.</returns>
    internal static ExploreSourceTransition PlanReplacement(ExploreSourcePlan? previous, ExploreSourcePlan candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var sameSource = previous is not null && comparer.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(previous.SourcePath)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate.SourcePath)));
        if (sameSource && previous?.AnalysisPath is { } primary && candidate.RecordCandidates.Contains(primary, comparer))
        {
            candidate = candidate with { AnalysisPath = primary, AnalysisType = AnalysisFileType.EsmFile };
        }

        return new ExploreSourceTransition(candidate, sameSource, previous is null);
    }

    /// <summary>Finds the asset root and the sole record candidate, if one can be selected unambiguously.</summary>
    internal static ExploreSourcePlan Create(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        var isDirectory = Directory.Exists(fullPath);
        if (!isDirectory && !File.Exists(fullPath))
            throw new FileNotFoundException("The selected source does not exist.", fullPath);

        var type = FileTypeDetector.Detect(fullPath);
        if (type == AnalysisFileType.ClassicGameData)
        {
            if (!isDirectory && ClassicGameLocator.DetectRootForFile(fullPath) is { } install)
                return new ExploreSourcePlan(fullPath, install.Root, ExploreAssetSourceKind.Folder,
                    fullPath, type, []);
            return new ExploreSourcePlan(fullPath, fullPath,
                isDirectory ? ExploreAssetSourceKind.Folder : ExploreAssetSourceKind.Archive,
                fullPath, type, []);
        }

        if (!isDirectory)
        {
            if (type == AnalysisFileType.Unknown)
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
                    null, type, []);
            var directory = Path.GetDirectoryName(fullPath)!;
            return new ExploreSourcePlan(fullPath, directory, ExploreAssetSourceKind.DataDirectory,
                fullPath, type, FindPlugins(directory, cancellationToken));
        }

        var assetPath = fullPath;
        var candidates = FindPlugins(assetPath, cancellationToken);
        if (candidates.Count == 0)
        {
            var dataDirectory = Path.Combine(fullPath, "Data");
            if (Directory.Exists(dataDirectory))
            {
                var nestedCandidates = FindPlugins(dataDirectory, cancellationToken);
                if (nestedCandidates.Count > 0)
                {
                    assetPath = dataDirectory;
                    candidates = nestedCandidates;
                }
            }
        }

        // Steam's Arena install wraps the data root in one ARENA directory beside DOSBox. Only this
        // named, marker-confirmed child is eligible; do not search arbitrary descendants or override
        // a plugin selection. The selected wrapper remains the reload identity, while both readers
        // receive the real install root and therefore the existing 2D/3D and generated-world catalog.
        if (candidates.Count == 0)
        {
            var arenaRoot = HostPath.ResolveDirectory(fullPath, "ARENA");
            if (ClassicGameLocator.DetectFromDirectory(arenaRoot)?.Game == BethesdaGame.Arena)
                return new ExploreSourcePlan(fullPath, arenaRoot, ExploreAssetSourceKind.Folder,
                    arenaRoot, AnalysisFileType.ClassicGameData, []);
        }

        var primary = candidates.Count == 1 ? candidates[0] : null;
        return new ExploreSourcePlan(fullPath, assetPath,
            candidates.Count > 0 ? ExploreAssetSourceKind.DataDirectory : ExploreAssetSourceKind.Folder,
            primary, primary is null ? AnalysisFileType.Unknown : AnalysisFileType.EsmFile, candidates);
    }

    /// <summary>Lists supported immediate plugin children; unrelated subdirectories are never scanned.</summary>
    private static List<string> FindPlugins(string directory, CancellationToken cancellationToken)
    {
        var files = new List<string>();
        foreach (var path in Directory.EnumerateFiles(directory))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var extension = Path.GetExtension(path);
            if ((extension.Equals(".esm", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".esp", StringComparison.OrdinalIgnoreCase) ||
                 extension.Equals(".esl", StringComparison.OrdinalIgnoreCase)) &&
                FileTypeDetector.Detect(path) == AnalysisFileType.EsmFile)
                files.Add(path);
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }
}

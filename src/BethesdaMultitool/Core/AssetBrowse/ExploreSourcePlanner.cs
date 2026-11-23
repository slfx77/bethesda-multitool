using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Modeling.Scene;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Resolves an Explore selection without opening archive payloads or guessing among plugins: where its own rules
///     give up (an unknown file, a folder) it asks <see cref="GameSourceResolver" />, which places a game's program,
///     install folder or disc image by its data and picks a game's master only when it is the one game's master there.
/// </summary>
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
                    fullPath, type, [], GameSourceResolver.DescribeClassic(fullPath, install.Profile, install.Root));
            if (isDirectory)
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Folder, fullPath, type, [],
                    ClassicGameLocator.DetectFromDirectory(fullPath) is { } profile
                        ? GameSourceResolver.DescribeClassic(fullPath, profile, fullPath)
                        : null);

            // A disc image is named by the resolver; a refused one (a classic game whose readers need a folder) is
            // a plain archive with no record source, so the records pane states the sentence instead of the
            // analyzer's refusal. A JAR keeps today's plan.
            var disc = SceneDiscImage.IsDiscImage(fullPath) || FloppyImage.IsCandidate(fullPath) ||
                       ArenaInstallerArchive.IsAnchorName(fullPath)
                ? GameSourceResolver.ResolveDiscImage(fullPath, cancellationToken)
                : null;
            if (disc is { Kind: GameSourceKind.DiscImage })
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
                    null, AnalysisFileType.Unknown, [], disc);
            return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
                fullPath, type, [], disc);
        }

        if (!isDirectory)
        {
            if (type == AnalysisFileType.Unknown)
                return PlanUnknownFile(fullPath, cancellationToken);
            var directory = Path.GetDirectoryName(fullPath)!;
            return new ExploreSourcePlan(fullPath, directory, ExploreAssetSourceKind.DataDirectory,
                fullPath, type, GameSourceResolver.FindPlugins(directory, cancellationToken));
        }

        // A folder: plugins at it or at its Data child (a game's master is the primary when it is the one game's master
        // there), then the table's declared wrappers and program-led layouts, never arbitrary descendants
        // (GameSourceResolver.ResolveFolder). The selected wrapper remains the reload identity, while both readers
        // receive the real install root and therefore the existing 2D/3D and generated-world catalog.
        var resolution = GameSourceResolver.ResolveFolder(fullPath, cancellationToken);
        if (resolution.DataDirectory is { } dataDirectory &&
            resolution.Kind is GameSourceKind.Install or GameSourceKind.Plugins or GameSourceKind.SeveralGames)
            return new ExploreSourcePlan(fullPath, dataDirectory, ExploreAssetSourceKind.DataDirectory,
                resolution.PrimaryPath,
                resolution.PrimaryPath is null ? AnalysisFileType.Unknown : AnalysisFileType.EsmFile,
                resolution.RecordCandidates, resolution);
        if (resolution is { Kind: GameSourceKind.Install, InstallRoot: { } root })
            return new ExploreSourcePlan(fullPath, root, ExploreAssetSourceKind.Folder, root,
                AnalysisFileType.ClassicGameData, [], resolution);
        return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Folder, null,
            AnalysisFileType.Unknown, [], resolution);
    }

    /// <summary>
    ///     A file no detector claims: a program (by its format magic) is placed by the resolver: its game's data folder
    ///     or classic root. A program the data does not confirm opens NOTHING new: it keeps today's archive plan (the
    ///     opening then fails as before) and carries the resolution, whose sentence says what was looked for. This
    ///     replaces the design's D6 (open the program's own folder as plain files), which made Explore walk a whole
    ///     drive or Downloads folder for a stray setup.exe (main session's ruling, 2026-11-16). A disc image, or a
    ///     floppy image (a .ima of a standard floppy length), keeps today's archive plan with what the resolver names;
    ///     anything else stays today's archive plan.
    /// </summary>
    private static ExploreSourcePlan PlanUnknownFile(string fullPath, CancellationToken cancellationToken)
    {
        var format = ExecutableFormats.Detect(fullPath);
        if (format != ExecutableFormat.None)
        {
            var program = GameSourceResolver.ResolveExecutable(fullPath, format, cancellationToken);
            if (program.Kind == GameSourceKind.Install && program.DataDirectory is { } data)
                return new ExploreSourcePlan(fullPath, data, ExploreAssetSourceKind.DataDirectory,
                    program.PrimaryPath, AnalysisFileType.EsmFile, program.RecordCandidates, program);
            if (program.Kind == GameSourceKind.Install && program.InstallRoot is { } root)
                return new ExploreSourcePlan(fullPath, root, ExploreAssetSourceKind.Folder, root,
                    AnalysisFileType.ClassicGameData, [], program);
            return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
                null, AnalysisFileType.Unknown, [], program);
        }

        // A floppy image is named by the same resolver from the same one listing: the archive probe decides whether
        // it is FAT12 and whether it is Disk 1 of the Arena floppy set (SceneDiscImage does not accept a .ima).
        var disc = SceneDiscImage.IsDiscImage(fullPath) || FloppyImage.IsCandidate(fullPath)
            ? GameSourceResolver.ResolveDiscImage(fullPath, cancellationToken)
            : null;
        return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
            null, AnalysisFileType.Unknown, [], disc);
    }
}

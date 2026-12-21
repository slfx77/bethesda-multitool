using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Psp;
using BethesdaMultitool.Core.Formats.SaveGame.Starfield;
using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Vfs;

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
        var comparer = ExploreSourcePlan.PathComparer;
        var sameSource = previous is not null && comparer.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(previous.SourcePath)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidate.SourcePath)));
        if (previous is not null && (previous.MountedCandidates.Count > 0 || candidate.MountedCandidates.Count > 0))
        {
            // A drive letter can outlive its disc. Compare every entry identity, which also treats the selected
            // folder, header and volumes of one cabinet as the same physical source.
            sameSource = previous.MountedCandidates.Select(entry => entry.Identity)
                .SequenceEqual(candidate.MountedCandidates.Select(entry => entry.Identity), comparer);
            if (sameSource && previous.MountedPrimary is { } chosen &&
                candidate.FindMountedCandidate(chosen.Identity) is { } current)
            {
                candidate = candidate.SelectMountedCandidate(current);
            }
        }
        else if (sameSource && previous?.AnalysisPath is { } primary && candidate.RecordCandidates.Contains(primary, comparer))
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

        if (!isDirectory && MorrowindXboxMapBackend.TryProbe(fullPath))
        {
            return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive,
                null, AnalysisFileType.Unknown, []);
        }

        var type = FileTypeDetector.Detect(fullPath);
        if (type == AnalysisFileType.ClassicGameData)
        {
            if (!isDirectory && OblivionSaveFile.Probe(fullPath) is var oblivion &&
                oblivion != OblivionSaveFile.SaveKind.Unknown)
            {
                var saveSource = new GameSourceResolution(GameSourceInput.File, GameSourceKind.Save, fullPath,
                    BethesdaGame.Oblivion, GameSourcePlatform.Unknown, null, null, fullPath, [], [], [])
                {
                    IsOblivionRemastered = oblivion == OblivionSaveFile.SaveKind.Remastered
                };
                return new ExploreSourcePlan(fullPath, Path.GetDirectoryName(fullPath)!, ExploreAssetSourceKind.Folder,
                    fullPath, type, [], saveSource);
            }

            if (!isDirectory && StarfieldSaveFile.Probe(fullPath))
            {
                return new ExploreSourcePlan(fullPath, Path.GetDirectoryName(fullPath)!,
                    ExploreAssetSourceKind.Folder, fullPath, type, [],
                    new GameSourceResolution(GameSourceInput.File, GameSourceKind.Save, fullPath,
                        BethesdaGame.Starfield, GameSourcePlatform.Unknown, null, null, fullPath, [], [], []));
            }

            if (OblivionPspSaveFile.FindPayload(fullPath) is { } pspSave)
            {
                return new ExploreSourcePlan(fullPath, Path.GetDirectoryName(pspSave)!,
                    ExploreAssetSourceKind.Folder, pspSave, type, [],
                    new GameSourceResolution(isDirectory ? GameSourceInput.Folder : GameSourceInput.File,
                        GameSourceKind.Save, fullPath, BethesdaGame.OblivionPsp, GameSourcePlatform.Psp,
                        null, null, pspSave, [], [], []));
            }

            if (!isDirectory && ShadowkeySaveArchive.IsSave(fullPath))
            {
                return new ExploreSourcePlan(fullPath, Path.GetDirectoryName(fullPath)!,
                    ExploreAssetSourceKind.Folder, fullPath, type, [],
                    new GameSourceResolution(GameSourceInput.File, GameSourceKind.Save, fullPath,
                        BethesdaGame.Shadowkey, GameSourcePlatform.NGage, null, null, fullPath, [], [], []));
            }

            if (!isDirectory && (ClassicTravelsSaveFields.TryDescribeFreeJ2meSaveFile(fullPath) ??
                                 ClassicOblivionMobileSaveFields.TryDescribeFreeJ2meSaveFile(fullPath)) is { } save)
            {
                return new ExploreSourcePlan(fullPath, Path.GetDirectoryName(save.PrimaryPath)!,
                    ExploreAssetSourceKind.Folder, fullPath, type, [],
                    new GameSourceResolution(GameSourceInput.File, GameSourceKind.Save, fullPath,
                        BethesdaGame.Unknown, GameSourcePlatform.J2me, null, null, fullPath, [], [], []));
            }

            if (!isDirectory && Path.GetExtension(fullPath).Equals(".jar", StringComparison.OrdinalIgnoreCase) &&
                ClassicGameLocator.DetectFromArchive(fullPath) is
                    { Game: BethesdaGame.Stormhold or BethesdaGame.Dawnstar or BethesdaGame.OblivionMobile } suite)
            {
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Archive, fullPath, type, [],
                    GameSourceResolver.DescribeClassic(fullPath, suite, fullPath));
            }

            if (!isDirectory && ClassicGameLocator.DetectRootForFile(fullPath) is { } install)
            {
                // Keep its game identity and record analysis while Assets lists the selected container.
                var container = OpensByItself(install.Profile.Game, fullPath);
                return new ExploreSourcePlan(fullPath, container ? fullPath : install.Root,
                    container ? ExploreAssetSourceKind.Archive : ExploreAssetSourceKind.Folder, fullPath, type, [],
                    GameSourceResolver.DescribeClassic(fullPath, install.Profile, install.Root));
            }
            if (isDirectory)
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Folder, fullPath, type, [],
                    ClassicGameLocator.DetectFromDirectory(fullPath) is { } profile
                        ? GameSourceResolver.DescribeClassic(fullPath, profile, fullPath)
                        : null);

            // A disc image is named by the resolver; a refused one (a classic game whose readers need a folder) is
            // a plain archive with no record source, so the records pane states the sentence instead of the
            // analyzer's refusal.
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
            if (type == AnalysisFileType.Minidump)
                return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.MemoryDump, fullPath, type, []);
            var directory = Path.GetDirectoryName(fullPath)!;
            var candidates = GameSourceResolver.FindPlugins(directory, cancellationToken);
            return new ExploreSourcePlan(fullPath, directory, ExploreAssetSourceKind.DataDirectory, fullPath, type,
                candidates, type == AnalysisFileType.EsmFile
                    ? GameSourceResolver.DescribePluginFile(fullPath, directory, candidates)
                    : null);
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
        if (resolution.Kind == GameSourceKind.Unknown &&
            PlanInstaller(fullPath, GameSourceInput.Folder, cancellationToken) is { } installer)
            return installer;
        return new ExploreSourcePlan(fullPath, fullPath, ExploreAssetSourceKind.Folder, null,
            AnalysisFileType.Unknown, [], resolution);
    }

    /// <summary>
    ///     Whether a container selected inside a classic install lists its own entries instead of the install's tree:
    ///     a Dawnstar lump, whose names are also present loose in the install, and the sound banks of Daggerfall and
    ///     Battlespire, whose sounds have only numbers (in Daggerfall's tree 179 of the 459 stand behind a mesh of the
    ///     same number).
    /// </summary>
    private static bool OpensByItself(BethesdaGame game, string path)
    {
        return game switch
        {
            BethesdaGame.Dawnstar => Path.GetExtension(path).Equals(".lmp", StringComparison.OrdinalIgnoreCase) &&
                                     DawnstarLumpArchive.TryProbe(path),
            BethesdaGame.Daggerfall or BethesdaGame.Battlespire =>
                Path.GetExtension(path).Equals(".snd", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    /// <summary>
    ///     An identified game header supplies its immediate plugin choices. Other headers and orphan volumes
    ///     return to the ordinary folder or archive plan. Cabinet errors for an identified game propagate.
    /// </summary>
    private static ExploreSourcePlan? PlanInstaller(string fullPath, GameSourceInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = InstallerPluginSource.Discover(fullPath)
            .OrderBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        cancellationToken.ThrowIfCancellationRequested();
        if (candidates.Length == 0)
            return null;

        var names = candidates.ToDictionary(member => member.Name, StringComparer.OrdinalIgnoreCase);
        var game = candidates[0].Game;
        InstallerPluginSource? primary;
        if (game == BethesdaGame.Morrowind)
        {
            names.TryGetValue("Tribunal.esm", out var tribunal);
            names.TryGetValue("Bloodmoon.esm", out var bloodmoon);
            primary = tribunal is not null && bloodmoon is not null ? null : tribunal ?? bloodmoon ?? names["Morrowind.esm"];
        }
        else
        {
            // Shivering Isles' substantive world is in the disc's revised master. Knights and the marker ESP
            // remain explicit choices beside it.
            primary = names["Oblivion.esm"];
        }

        var disc = new GameSourceResolution(input, GameSourceKind.DiscInstall, fullPath, game,
            GameSourcePlatform.Pc, null, null, null, [], [], []);
        var plan = new ExploreSourcePlan(fullPath, candidates[0].HeaderPath, ExploreAssetSourceKind.Archive, null,
            AnalysisFileType.Unknown, [], disc) { MountedCandidates = candidates };
        return primary is null ? plan : plan.SelectMountedCandidate(primary);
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
        var extension = Path.GetExtension(fullPath);
        if ((extension.Equals(".hdr", StringComparison.OrdinalIgnoreCase) ||
             extension.Equals(".cab", StringComparison.OrdinalIgnoreCase)) &&
            PlanInstaller(fullPath, GameSourceInput.File, cancellationToken) is { } installer)
            return installer;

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

using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Games.Sources;

/// <summary>
///     Turns a folder, a program or a disc image into a game install (game, platform, root, master), or says what was
///     looked for. The data decides, never a program's name: a program is accepted by its format magic
///     (<see cref="ExecutableFormats" />), matched to <see cref="GameLayouts" /> rows by name, and the game is then
///     confirmed by <see cref="GameDetector" /> on the master or <see cref="ClassicGameLocator" /> on the classic root.
///     A folder is never searched below the paths the table declares.
/// </summary>
internal static class GameSourceResolver
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>
    ///     A folder, in order: a classic root; plugins at it or at its <c>Data</c> child, with the game's master picked
    ///     when exactly one game's master is among them; the table's declared sub-paths (classic wrappers such as
    ///     <c>DF\DAGGER</c>, programs beside deeper masters); else nothing.
    /// </summary>
    /// <param name="fullPath">The folder's full path.</param>
    /// <param name="cancellationToken">Observed between the probes.</param>
    /// <returns>The resolution, with <see cref="GameSourceInput.Folder" />.</returns>
    internal static GameSourceResolution ResolveFolder(string fullPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        cancellationToken.ThrowIfCancellationRequested();

        // 1. The folder is a classic root.
        if (ClassicGameLocator.DetectFromDirectory(fullPath) is { } classic)
        {
            return DescribeClassic(fullPath, classic, fullPath);
        }

        // 2. Plugins at the folder, else at its Data child (the planner's rule before this resolver).
        var dataDirectory = fullPath;
        var plugins = FindPlugins(fullPath, cancellationToken);
        if (plugins.Count == 0)
        {
            var data = Path.Combine(fullPath, "Data");
            if (Directory.Exists(data))
            {
                var nested = FindPlugins(data, cancellationToken);
                if (nested.Count > 0)
                {
                    dataDirectory = data;
                    plugins = nested;
                }
            }
        }

        if (plugins.Count > 0)
        {
            return ResolvePlugins(fullPath, GameSourceInput.Folder, dataDirectory, plugins);
        }

        // 3. The table's declared sub-paths. Steam's Arena install wraps the data root in one ARENA directory beside
        // DOSBox, Daggerfall's in DF\DAGGER: only these named, marker-confirmed children are eligible, and a
        // program-led layout needs its program (by its magic) and its master (by its data). Arbitrary descendants are
        // never searched, so `other\ARENA` stays unresolved.
        var hits = new List<(GameLayout Layout, string Target)>();
        foreach (var layout in GameLayouts.All)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (layout.IsClassic)
            {
                if (layout.RootPath.Length == 0)
                {
                    continue;
                }

                var root = HostPath.ResolveDirectory(fullPath, layout.RootPath);
                if (ClassicGameLocator.DetectFromDirectory(root)?.Game == layout.Game)
                {
                    hits.Add((layout, root));
                }
            }
            else if (IsProgram(fullPath, layout) && ConfirmMaster(fullPath, layout) is { } master)
            {
                hits.Add((layout, master));
            }
        }

        var distinct = DistinctHits(hits);
        if (distinct.Count == 1)
        {
            var (layout, target) = distinct[0];
            if (layout.IsClassic)
            {
                return DescribeClassic(fullPath, GameProfiles.For(layout.Game), target) with
                {
                    Platform = layout.Platform
                };
            }

            var directory = Path.GetDirectoryName(target)!;
            return PluginResolution(fullPath, GameSourceInput.Folder, layout.Game, layout.Platform, fullPath, target,
                directory, FindPlugins(directory, cancellationToken));
        }

        if (distinct.Count > 1)
        {
            return SeveralGames(fullPath, GameSourceInput.Folder, distinct.Select(hit => hit.Layout.Game), null, []);
        }

        // 4. Nothing placed.
        return Unknown(GameSourceInput.Folder, fullPath, []);
    }

    /// <summary>
    ///     A program: the rows of its name and format whose program path ends the opened path, each confirmed by its
    ///     data; else the program's folder and that folder's parent through <see cref="ResolveFolder" /> (a renamed
    ///     program); else nothing, with what the named rows looked for.
    /// </summary>
    /// <param name="fullPath">The program's full path.</param>
    /// <param name="format">Its format, read by <see cref="ExecutableFormats.Detect" />.</param>
    /// <param name="cancellationToken">Observed between the probes.</param>
    /// <returns>The resolution, with <see cref="GameSourceInput.Executable" />.</returns>
    internal static GameSourceResolution ResolveExecutable(string fullPath, ExecutableFormat format,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        cancellationToken.ThrowIfCancellationRequested();

        // 1. The rows of this name and format, each placed by its program path and confirmed by its data.
        var named = GameLayouts.ForExecutableName(Path.GetFileName(fullPath))
            .Where(row => row.Format == format)
            .ToList();
        var spelled = fullPath.Replace('/', '\\');
        var hits = new List<(GameLayout Layout, string Target)>();
        foreach (var layout in named)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suffix = "\\" + layout.ExecutablePath;
            if (!spelled.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var folder = Path.TrimEndingDirectorySeparator(fullPath[..(fullPath.Length - suffix.Length + 1)]);
            if (layout.IsClassic)
            {
                var root = HostPath.ResolveDirectory(folder, layout.RootPath);
                if (ClassicGameLocator.DetectFromDirectory(root)?.Game == layout.Game)
                {
                    hits.Add((layout, root));
                }
            }
            else if (ConfirmMaster(folder, layout) is { } master)
            {
                hits.Add((layout, master));
            }
        }

        var distinct = DistinctHits(hits);
        if (distinct.Count == 1)
        {
            var (layout, target) = distinct[0];
            if (layout.IsClassic)
            {
                return DescribeClassic(fullPath, GameProfiles.For(layout.Game), target) with
                {
                    Input = GameSourceInput.Executable,
                    Platform = layout.Platform
                };
            }

            var directory = Path.GetDirectoryName(target)!;
            return PluginInstall(fullPath, GameSourceInput.Executable, layout.Game, target, directory,
                FindPlugins(directory, cancellationToken));
        }

        if (distinct.Count > 1)
        {
            return SeveralGames(fullPath, GameSourceInput.Executable, distinct.Select(hit => hit.Layout.Game), null,
                []);
        }

        // 2. A renamed program: the folder rule on its own folder, then on that folder's parent. Neither folder was
        // chosen by the user, so one that cannot be listed means "no install here", never an error.
        if (Path.GetDirectoryName(fullPath) is { Length: > 0 } own)
        {
            if (TryResolveInstallBeside(own, cancellationToken) is { } beside)
            {
                return beside with { Input = GameSourceInput.Executable, SourcePath = fullPath };
            }

            if (Path.GetDirectoryName(own) is { Length: > 0 } parent &&
                TryResolveInstallBeside(parent, cancellationToken) is { } above)
            {
                return above with { Input = GameSourceInput.Executable, SourcePath = fullPath };
            }
        }

        // 3. Nothing placed: what the named rows looked for (a master, or each alternative of a classic game's
        // install markers, so the sentence names files and never the marker syntax).
        var lookedFor = new List<string>();
        foreach (var layout in named)
        {
            var wanted = GameProfiles.For(layout.Game).InstallMarkers;
            if (layout.MasterPath is { } masterPath)
            {
                wanted = [masterPath];
            }

            foreach (var marker in wanted)
            {
                foreach (var name in marker.Split('|'))
                {
                    if (!lookedFor.Contains(name, PathComparer))
                    {
                        lookedFor.Add(name);
                    }
                }
            }
        }

        return Unknown(GameSourceInput.Executable, fullPath, lookedFor);
    }

    /// <summary>
    ///     The folder rule on a folder the user did not choose (a program's own folder or its parent): its Install, or
    ///     null when it holds none or cannot be listed (IOException, UnauthorizedAccessException: for example
    ///     C:\Program Files\WindowsApps, which a normal user cannot list).
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="cancellationToken">Observed by the folder rule; a cancellation is not swallowed.</param>
    /// <returns>The Install, or null.</returns>
    internal static GameSourceResolution? TryResolveInstallBeside(string folder, CancellationToken cancellationToken)
    {
        try
        {
            var resolution = ResolveFolder(folder, cancellationToken);
            return resolution.Kind == GameSourceKind.Install ? resolution : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     A disc image (a file <c>SceneDiscImage.IsDiscImage</c> accepts) or a floppy image (a <c>.ima</c> of a
    ///     standard floppy length, <see cref="FloppyImage.IsCandidate" />), listed ONCE. A floppy candidate that no
    ///     reader opens is no disc image: it gets what an unknown FILE gets (no sentence). Disk 1 of the Arena v1.04
    ///     floppies, opened by the archive probe as the installer its images hold, is Arena, whose records are read
    ///     from an installed folder; a Disk 1 whose set did not open is Arena's, Unknown, and names in
    ///     <see cref="GameSourceResolution.LookedFor" /> what no image beside it holds when that is established (an
    ///     empty LookedFor then means the images could not be read as the installer); a classic game whose install
    ///     markers its entry names carry is the install when its readers open the image itself
    ///     (<see cref="ClassicSourceProbe.OpensDiscImageAsInstall" />, the rule
    ///     <c>AssetBrowseSession.DetectInstallFile</c> applies), else named as a game whose readers need a folder; a
    ///     plugin game is named when its program and master are both among the entry names (no entry is read: a master
    ///     is hundreds of MB); else nothing.
    /// </summary>
    /// <param name="fullPath">The image's full path.</param>
    /// <param name="cancellationToken">Observed before and after the listing (the archive reader takes none).</param>
    /// <returns>The resolution, with <see cref="GameSourceInput.DiscImage" />.</returns>
    internal static GameSourceResolution ResolveDiscImage(string fullPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        cancellationToken.ThrowIfCancellationRequested();
        HashSet<string> names;
        bool arenaRelease;
        IReadOnlyList<string> arenaSetNotFound;
        bool arenaSetUnreadable;
        try
        {
            names = ListEntryNames(fullPath, out arenaRelease, out arenaSetNotFound, out arenaSetUnreadable);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException
                                      or UnauthorizedAccessException or InvalidOperationException)
        {
            // An image no reader opens is no game's; Explore still shows it as an archive, with that reader's error.
            // A .ima no reader opens is not a disc image at all: it gets what an unknown file gets.
            return Unknown(FloppyImage.IsCandidate(fullPath) ? GameSourceInput.File : GameSourceInput.DiscImage,
                fullPath, []);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // 0. A floppy image: Disk 1 of the Arena v1.04 set opened as the installer its images hold. Its entries list
        // under its authored install directory. A complete release with Arena's markers is a virtual install;
        // a container without those markers remains only an archive. A Disk 1 whose set did not open is Arena's but
        // Unknown: with the
        // names no image holds when that is established, else with none (the images could not be read as its
        // installer).
        if (arenaRelease)
        {
            var kind = ClassicGameLocator.DetectFromArchiveNames(names)?.Game == BethesdaGame.Arena
                ? GameSourceKind.DiscInstall
                : GameSourceKind.DiscImage;
            return DiscResolution(kind, fullPath, BethesdaGame.Arena, GameSourcePlatform.Pc);
        }

        if (arenaSetNotFound.Count > 0 || arenaSetUnreadable)
        {
            return Unknown(GameSourceInput.DiscImage, fullPath, arenaSetNotFound) with { Game = BethesdaGame.Arena };
        }

        // 1. A classic game by its install markers: the install, or refused because its readers need a folder.
        if (ClassicGameLocator.DetectFromArchiveNames(names) is { } classic)
        {
            return ClassicSourceProbe.OpensDiscImageAsInstall(classic.Game)
                ? DiscResolution(GameSourceKind.DiscInstall, fullPath, classic.Game,
                    DiscInstallPlatform(classic.Game, names))
                : DiscResolution(GameSourceKind.DiscImage, fullPath, classic.Game, GameSourcePlatform.Unknown);
        }

        // 2. A plugin game by its entry names: its program and its master, both.
        foreach (var layout in GameLayouts.All)
        {
            if (layout.MasterPath is { } master && names.Contains(layout.ExecutablePath) && names.Contains(master))
            {
                return DiscResolution(GameSourceKind.DiscImage, fullPath, layout.Game, layout.Platform);
            }
        }

        // 3. Nothing placed.
        return Unknown(GameSourceInput.DiscImage, fullPath, []);
    }

    /// <summary>
    ///     The platform of a disc image that is a classic install, from its entry names: Brotherhood of Steel by its
    ///     boot file, as <see cref="GameLayouts.ClassicPlatform" /> decides for its extracted folder (default.xbe:
    ///     Xbox; SYSTEM.CNF: PlayStation 2); any other game by the first of its rows whose program is an entry.
    /// </summary>
    /// <param name="game">The classic game.</param>
    /// <param name="names">The image's entry names (normalized, ignoring case).</param>
    /// <returns>The platform, or <see cref="GameSourcePlatform.Unknown" />.</returns>
    internal static GameSourcePlatform DiscInstallPlatform(BethesdaGame game, IReadOnlySet<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (game == BethesdaGame.FalloutBrotherhoodOfSteel)
        {
            if (names.Contains("default.xbe"))
            {
                return GameSourcePlatform.Xbox;
            }

            return names.Contains("SYSTEM.CNF") ? GameSourcePlatform.PlayStation2 : GameSourcePlatform.Unknown;
        }

        foreach (var layout in GameLayouts.All)
        {
            if (layout.Game == game && names.Contains(layout.ExecutablePath))
            {
                return layout.Platform;
            }
        }

        return GameSourcePlatform.Unknown;
    }

    /// <summary>A classic install at <paramref name="root" />, opened through <paramref name="path" />.</summary>
    /// <param name="path">What was opened: the root, a wrapper folder, or a file inside the install.</param>
    /// <param name="profile">The classic game's profile.</param>
    /// <param name="root">The install's data folder or self-contained archive.</param>
    /// <returns>An Install with the root as install root and primary, and the platform its layout states.</returns>
    internal static GameSourceResolution DescribeClassic(string path, GameProfile profile, string root)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var input = Directory.Exists(path) ? GameSourceInput.Folder : GameSourceInput.File;
        return new GameSourceResolution(input, GameSourceKind.Install, path, profile.Game,
            GameLayouts.ClassicPlatform(profile, root), root, null, root, [], [], []);
    }

    /// <summary>Lists supported immediate plugin children; unrelated subdirectories are never scanned.</summary>
    internal static List<string> FindPlugins(string directory, CancellationToken cancellationToken)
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

    /// <summary>Names an explicitly opened plugin and uses a confirmed installation to identify its platform.</summary>
    internal static GameSourceResolution? DescribePluginFile(string path, string dataDirectory,
        IReadOnlyList<string> candidates)
    {
        var game = GameDetector.DetectFromFile(path).Game;
        if (game == BethesdaGame.Unknown)
        {
            return null;
        }

        var master = candidates.FirstOrDefault(candidate =>
            GameLayouts.IsMasterFileName(game, Path.GetFileName(candidate)) &&
            GameDetector.DetectFromFile(candidate).Game == game);
        return PluginInstall(path, GameSourceInput.File, game, master ?? path, dataDirectory, candidates)
            with { PrimaryPath = path };
    }

    /// <summary>
    ///     Plugins found at a folder: the master of exactly one game (by its name AND by
    ///     <see cref="GameDetector" />) is the primary; no master keeps today's choice; masters of several games are
    ///     named, never picked.
    /// </summary>
    private static GameSourceResolution ResolvePlugins(string sourcePath, GameSourceInput input,
        string dataDirectory, List<string> plugins)
    {
        var masters = new List<(string Path, BethesdaGame Game)>();
        foreach (var plugin in plugins)
        {
            var name = Path.GetFileName(plugin);
            if (!IsAnyMasterFileName(name))
            {
                continue;
            }

            var game = GameDetector.DetectFromFile(plugin).Game;
            if (GameLayouts.IsMasterFileName(game, name))
            {
                masters.Add((plugin, game));
            }
        }

        var games = InTableOrder(masters.Select(master => master.Game));
        if (games.Count == 0)
        {
            return new GameSourceResolution(input, GameSourceKind.Plugins, sourcePath, BethesdaGame.Unknown,
                GameSourcePlatform.Unknown, null, dataDirectory, plugins.Count == 1 ? plugins[0] : null, plugins, [],
                []);
        }

        if (games.Count == 1)
        {
            return PluginInstall(sourcePath, input, games[0], masters[0].Path, dataDirectory, plugins);
        }

        return SeveralGames(sourcePath, input, games, dataDirectory, plugins);
    }

    /// <summary>
    ///     A plugin install: the platform and install root of the first row of the game (table order) whose master
    ///     path ends the master's full path and whose program sits at the prefix with its format; none proves it ->
    ///     no platform and no install root (the data folder alone).
    /// </summary>
    private static GameSourceResolution PluginInstall(string sourcePath, GameSourceInput input, BethesdaGame game,
        string master, string dataDirectory, IReadOnlyList<string> candidates)
    {
        var spelled = master.Replace('/', '\\');
        foreach (var layout in GameLayouts.All)
        {
            if (layout.Game != game || layout.MasterPath is not { } masterPath)
            {
                continue;
            }

            var suffix = "\\" + masterPath;
            if (!spelled.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var root = Path.TrimEndingDirectorySeparator(master[..(master.Length - suffix.Length + 1)]);
            if (IsProgram(root, layout))
            {
                return PluginResolution(sourcePath, input, game, layout.Platform, root, master, dataDirectory,
                    candidates);
            }
        }

        return PluginResolution(sourcePath, input, game, GameSourcePlatform.Unknown, null, master, dataDirectory,
            candidates);
    }

    private static GameSourceResolution PluginResolution(string sourcePath, GameSourceInput input, BethesdaGame game,
        GameSourcePlatform platform, string? installRoot, string master, string dataDirectory,
        IReadOnlyList<string> candidates)
    {
        return new GameSourceResolution(input, GameSourceKind.Install, sourcePath, game, platform, installRoot,
            dataDirectory, master, candidates, [], []);
    }

    private static GameSourceResolution SeveralGames(string sourcePath, GameSourceInput input,
        IEnumerable<BethesdaGame> games, string? dataDirectory, IReadOnlyList<string> candidates)
    {
        return new GameSourceResolution(input, GameSourceKind.SeveralGames, sourcePath, BethesdaGame.Unknown,
            GameSourcePlatform.Unknown, null, dataDirectory, null, candidates, InTableOrder(games), []);
    }

    private static GameSourceResolution DiscResolution(GameSourceKind kind, string path, BethesdaGame game,
        GameSourcePlatform platform)
    {
        return new GameSourceResolution(GameSourceInput.DiscImage, kind, path, game, platform, null, null, null, [], [],
            []);
    }

    private static GameSourceResolution Unknown(GameSourceInput input, string path, IReadOnlyList<string> lookedFor)
    {
        return new GameSourceResolution(input, GameSourceKind.Unknown, path, BethesdaGame.Unknown,
            GameSourcePlatform.Unknown, null, null, null, [], [], lookedFor);
    }

    /// <summary>Whether the row's program sits under <paramref name="folder" /> with the row's format.</summary>
    private static bool IsProgram(string folder, GameLayout layout)
    {
        return HostPath.TryResolveExisting(folder, layout.ExecutablePath) is { } program && File.Exists(program) &&
               ExecutableFormats.Detect(program) == layout.Format;
    }

    /// <summary>The row's master under <paramref name="folder" /> when its data names the row's game.</summary>
    private static string? ConfirmMaster(string folder, GameLayout layout)
    {
        return layout.MasterPath is { } masterPath &&
               HostPath.TryResolveExisting(folder, masterPath) is { } master && File.Exists(master) &&
               GameDetector.DetectFromFile(master).Game == layout.Game
            ? master
            : null;
    }

    /// <summary>Whether a file name is any plugin row's master name (read before any plugin's header).</summary>
    private static bool IsAnyMasterFileName(string fileName)
    {
        foreach (var layout in GameLayouts.All)
        {
            if (layout.MasterPath is { } master &&
                string.Equals(GameLayouts.LastSegment(master), fileName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The hits that name a different (game, root or master), the first of each in table order.</summary>
    private static List<(GameLayout Layout, string Target)> DistinctHits(List<(GameLayout Layout, string Target)> hits)
    {
        var distinct = new List<(GameLayout Layout, string Target)>();
        var seen = new HashSet<string>(PathComparer);
        foreach (var hit in hits)
        {
            var key = hit.Layout.Game + "|" + Path.TrimEndingDirectorySeparator(Path.GetFullPath(hit.Target));
            if (seen.Add(key))
            {
                distinct.Add(hit);
            }
        }

        return distinct;
    }

    /// <summary>The distinct games, in the order the table first names them.</summary>
    private static List<BethesdaGame> InTableOrder(IEnumerable<BethesdaGame> games)
    {
        var wanted = games.ToHashSet();
        var ordered = new List<BethesdaGame>();
        foreach (var layout in GameLayouts.All)
        {
            if (wanted.Contains(layout.Game) && !ordered.Contains(layout.Game))
            {
                ordered.Add(layout.Game);
            }
        }

        return ordered;
    }

    /// <summary>
    ///     The image's entry names, normalized (<c>\</c>, no leading separator), ignoring case; and, from the same one
    ///     opening, what the archive probe made of a floppy image: the Arena v1.04 installer opened from Disk 1 (an
    ///     <see cref="ArenaInstallerBackend" />, which an image reaches only through the floppy step), or, for a Disk 1
    ///     whose set did not open, what no image holds (<see cref="FatImageBackend.ArenaSetNotFound" />) or that the
    ///     images could not be read as the installer (<see cref="FatImageBackend.ArenaSetUnreadable" />).
    /// </summary>
    private static HashSet<string> ListEntryNames(string imagePath, out bool arenaRelease,
        out IReadOnlyList<string> arenaSetNotFound, out bool arenaSetUnreadable)
    {
        using var image = ArchiveReader.Open(imagePath);
        arenaRelease = image.Backend is ArenaInstallerBackend;
        arenaSetNotFound = [];
        arenaSetUnreadable = false;
        if (image.Backend is FatImageBackend floppy)
        {
            arenaSetNotFound = floppy.ArenaSetNotFound;
            arenaSetUnreadable = floppy.ArenaSetUnreadable;
        }

        var names = new HashSet<string>(PathComparer);
        var entries = image.ListFiles();
        var installDirectory = ImageDataRoot.InstallDirectory(image);
        foreach (var name in arenaRelease
                     ? ImageDataRoot.FilesIn(entries, installDirectory).Select(static entry => entry.Name)
                     : entries.Select(static entry => entry.FullPath))
        {
            names.Add(VfsPath.Normalize(name));
        }

        return names;
    }
}

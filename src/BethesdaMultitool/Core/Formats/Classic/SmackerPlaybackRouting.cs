using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Chooses the <see cref="SmackerPlayback" /> a Smacker movie takes from where it was found: the one rule the
///     browser's player, the gallery's poster and the CLI's <c>video</c> commands share. It sits in the dispatch tier
///     because it reads a game adapter (<see cref="RedguardSystemIni" />) on behalf of a format.
/// </summary>
/// <remarks>
///     <para>
///         Two games ship Smacker movies and both players are read (<see cref="SmackerPresentation" />). Their movies
///         rarely sit inside the install: Redguard's eleven are on the Play disc, or inside the Steam install's
///         REDGUARD.bin; Battlespire's six on the CD beside the install folder, or inside the Steam Battlespire.bin. So a
///         movie's game and install are looked for in four steps, the first that answers deciding:
///     </para>
///     <list type="number">
///         <item>
///             the game the browse source declares (a classic install opened as one), its root the install;
///         </item>
///         <item>
///             the install that holds the movie: <see cref="ClassicGameLocator.DetectRootForFile" /> from the loose movie,
///             or from the archive or image an entry comes from (that file's folder and four above);
///         </item>
///         <item>
///             the disc the movie is on, by its own contents: an archive or image whose entries carry a game's install
///             markers at their root or in one top-level folder (the Battlespire CD holds <c>batspire\GAMEDATA</c> beside
///             its <c>videos</c>), or Redguard's Play disc, an image root or a loose movie's own folder holding
///             <see cref="PlayDiscProbe" />, the file REDGUARD.EXE looks for to find "the Redguard Play CD"
///             (<c>%c:\Intro.SMK</c>), and the disc's own autorun <see cref="PlayDiscAutorun" /> (its AUTORUN.INF
///             <c>OPEN</c>), so a folder that merely holds a movie named Intro.smk is not taken for the disc;
///         </item>
///         <item>
///             a bounded search beside it: up to <see cref="SearchDepth" /> folder levels below the movie's folder (an
///             entry's: the archive's folder), then below that folder's parent (the build root that holds the discs),
///             breadth first, sibling folders by name ignoring case, hidden, system and linked folders skipped, at most
///             <see cref="SearchLimit" /> folders probed in all. For the Play disc it takes only a Redguard install, for
///             its SYSTEM.INI. For a movie whose own place names no game it runs to its bounds and takes an install only
///             when every install it reached is of one game; installs of both games in reach name neither.
///         </item>
///     </list>
///     <para>
///         A Redguard install's SYSTEM.INI is read at its root (<see cref="RedguardSystemIni.ReadSmkInterlace" />), or
///         inside the archive or image that holds the install. The Play disc with no Redguard install in reach, an install
///         without the file, and a forced Redguard player with no Redguard install found take
///         <see cref="RedguardSystemIni.SmkInterlaceWithoutSystemIni" />, and every place that shows the decision says
///         so. A Battlespire movie takes GAME.EXE's rule. Any other game, and a movie whose game nothing names, take
///         <see cref="SmackerPlayer.Format" />: RAD's library with no override, the header's own meaning. On the corpus
///         the retail build's Disc 2 folder is the Play disc and reads Disc 1's extracted install (smk_interlace=1), the
///         Steam REDGUARD.bin lies in its install (smk_interlace=0), the Battlespire CD's videos folder finds the
///         batspire install beside it, the stored Battlespire CD image holds batspire itself, and the stored Play disc
///         image is the Play disc with no install in reach (the missing-key default).
///     </para>
///     <para>
///         A movie's game is told by where it is, never by its file name: the names the two games play (MENU.INI's
///         movie_name[] list, GAME.EXE's six literals) include intro, win, story, male and female, which would claim
///         another game's movies.
///     </para>
/// </remarks>
internal static class SmackerPlaybackRouting
{
    /// <summary>How many folder levels below the movie's folder, and below its parent, the search reaches.</summary>
    internal const int SearchDepth = 2;

    /// <summary>The most folders the search beside the movie probes, over both of its starting folders.</summary>
    internal const int SearchLimit = 64;

    /// <summary>The most entries of an archive or image whose own contents step 3 reads.</summary>
    internal const int ListingLimit = 65536;

    /// <summary>
    ///     The file REDGUARD.EXE looks for to find its Play CD (<c>%c:\Intro.SMK</c>, beside "Please insert Redguard Play
    ///     CD"): the first of the two files that make a disc root Redguard's Play disc.
    /// </summary>
    internal const string PlayDiscProbe = "Intro.SMK";

    /// <summary>The Play disc's own autorun (AUTORUN.INF <c>OPEN=FindRedguard.EXE</c>): the second of the two files.</summary>
    internal const string PlayDiscAutorun = "FindRedguard.exe";

    private static readonly EnumerationOptions SubfolderOptions = new()
    {
        IgnoreInaccessible = true,
        RecurseSubdirectories = false,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
    };

    /// <summary>The answer for a path that cannot be made full.</summary>
    private static readonly SmackerInstall Unsearchable =
        new(BethesdaGame.Unknown, null, "the movie's path cannot be searched from");

    /// <summary>The playback of a movie of a browse source.</summary>
    /// <param name="sourceProfile">The game the source declares, or null.</param>
    /// <param name="sourcePath">The source's folder or archive file.</param>
    /// <param name="virtualPath">The movie's path in the source.</param>
    /// <param name="sourceFiles">
    ///     The source's files, listed (and a SYSTEM.INI read) only when the source is an archive or image no install
    ///     holds; null lists nothing.
    /// </param>
    /// <returns>The playback its install gives it.</returns>
    internal static SmackerPlayback Select(GameProfile? sourceProfile, string sourcePath, string virtualPath,
        IGameFileSystem? sourceFiles) =>
        ForInstall(FindInstall(sourceProfile, sourcePath, virtualPath, sourceFiles));

    /// <summary>The playback of a loose movie on disk.</summary>
    /// <param name="path">The movie.</param>
    /// <returns>The playback its install gives it.</returns>
    internal static SmackerPlayback SelectForFile(string path) => ForInstall(FindInstallForFile(path));

    /// <summary>The playback of a movie that is an entry of the archive or image at <paramref name="containerPath" />.</summary>
    /// <param name="containerPath">The archive or image that holds the movie.</param>
    /// <returns>The playback its install gives it.</returns>
    internal static SmackerPlayback SelectForContainer(string containerPath) =>
        ForInstall(FindInstallForContainer(containerPath));

    /// <summary>The playback an install's game gives a movie, as its source led there.</summary>
    /// <param name="install">The install found, or none.</param>
    /// <returns>Redguard's player with the install's SYSTEM.INI setting, Battlespire's, or the format's.</returns>
    internal static SmackerPlayback ForInstall(SmackerInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        var origin = "from the movie's source: " + install.How;
        return install.Game switch
        {
            BethesdaGame.Redguard => RedguardPlayback(SettingOf(install), origin),
            BethesdaGame.Battlespire => SmackerPlayback.ForBattlespire(origin),
            _ => SmackerPlayback.ForFormat(origin)
        };
    }

    /// <summary>
    ///     A player forced by name (the CLI's <c>--player</c>): Redguard's reads the SYSTEM.INI of the Redguard install
    ///     the movie's source led to, if any.
    /// </summary>
    /// <param name="player">The player to use.</param>
    /// <param name="install">The install the movie's source led to, or null when none was looked for.</param>
    /// <returns>The forced playback.</returns>
    internal static SmackerPlayback Force(SmackerPlayer player, SmackerInstall? install) => player switch
    {
        SmackerPlayer.Redguard => ForcedRedguard(install is { Game: BethesdaGame.Redguard } ? install : null),
        SmackerPlayer.Battlespire => SmackerPlayback.ForBattlespire("forced (--player battlespire)"),
        _ => SmackerPlayback.ForFormat("forced (--player format)")
    };

    /// <summary>The install a movie of a browse source belongs to (steps 1 to 4 of the rule).</summary>
    /// <param name="sourceProfile">The game the source declares, or null.</param>
    /// <param name="sourcePath">The source's folder or archive file.</param>
    /// <param name="virtualPath">The movie's path in the source.</param>
    /// <param name="sourceFiles">The source's files, read only for an archive or image source; null reads none.</param>
    /// <returns>The install found, or one of game <see cref="BethesdaGame.Unknown" /> saying what was searched.</returns>
    internal static SmackerInstall FindInstall(GameProfile? sourceProfile, string sourcePath, string virtualPath,
        IGameFileSystem? sourceFiles)
    {
        ArgumentNullException.ThrowIfNull(sourcePath);
        ArgumentNullException.ThrowIfNull(virtualPath);
        var onDisk = Path.IsPathFullyQualified(sourcePath);
        var isFolder = onDisk && Directory.Exists(sourcePath);
        if (sourceProfile is not null)
        {
            return isFolder
                ? new SmackerInstall(sourceProfile.Game, sourcePath,
                    "the source is the " + sourceProfile.Game + " install at " + sourcePath)
                : new SmackerInstall(sourceProfile.Game, null,
                    "the source declares " + sourceProfile.Game + " and is no folder to read SYSTEM.INI from");
        }

        if (isFolder)
        {
            return FindInstallForFile(HostPath.Combine(sourcePath, VfsPath.Normalize(virtualPath)));
        }

        return onDisk && File.Exists(sourcePath) && FullPathOf(sourcePath) is { } containerPath
            ? Locate(containerPath, () => sourceFiles)
            : new SmackerInstall(BethesdaGame.Unknown, null, "the source has no folder or file on disk to search from");
    }

    /// <summary>The install a loose movie on disk belongs to (steps 2 to 4 of the rule).</summary>
    /// <param name="path">The movie.</param>
    /// <returns>The install found, or one of game <see cref="BethesdaGame.Unknown" /> saying what was searched.</returns>
    internal static SmackerInstall FindInstallForFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return FullPathOf(path) is { } fullPath ? Locate(fullPath, null) : Unsearchable;
    }

    /// <summary>
    ///     The install a movie that is an entry of the archive or image at <paramref name="containerPath" /> belongs to
    ///     (steps 2 to 4 of the rule); the container is opened only when its own entries are read, and closed again.
    /// </summary>
    /// <param name="containerPath">The archive or image that holds the movie.</param>
    /// <returns>The install found, or one of game <see cref="BethesdaGame.Unknown" /> saying what was searched.</returns>
    internal static SmackerInstall FindInstallForContainer(string containerPath)
    {
        ArgumentNullException.ThrowIfNull(containerPath);
        if (FullPathOf(containerPath) is not { } fullPath)
        {
            return Unsearchable;
        }

        using var opener = new ContainerOpener(fullPath);
        return Locate(fullPath, opener.Open);
    }

    /// <summary>
    ///     Steps 2 to 4 for the movie at <paramref name="fullPath" />: a loose movie when <paramref name="container" /> is
    ///     null, else an entry of the archive or image at that path, whose files <paramref name="container" /> gives.
    /// </summary>
    private static SmackerInstall Locate(string fullPath, Func<IGameFileSystem?>? container)
    {
        if (ClassicGameLocator.DetectRootForFile(fullPath) is { } holder)
        {
            return new SmackerInstall(holder.Profile.Game, holder.Root,
                "the movie lies in the " + holder.Profile.Game + " install at " + holder.Root);
        }

        var disc = container is null ? LooseDisc(fullPath) : ImageDisc(fullPath, container());
        if (disc?.Install is { } inside)
        {
            return inside;
        }

        var folder = Path.GetDirectoryName(fullPath);
        if (folder is null)
        {
            return disc is null
                ? new SmackerInstall(BethesdaGame.Unknown, null, "the movie's path has no folder to search from")
                : new SmackerInstall(disc.Game, null, disc.How);
        }

        var parent = Path.GetDirectoryName(folder);
        var reach = SearchDepth + " folder levels below " + (parent is null ? folder : folder + " or " + parent);
        var budget = new SearchBudget(SearchLimit);
        return disc is null ? Infer(folder, parent, reach, budget) : RedguardBeside(disc, folder, parent, reach, budget);
    }

    /// <summary>
    ///     Step 3 for a loose movie: Redguard's Play disc when the movie's own folder holds <see cref="PlayDiscProbe" />
    ///     and <see cref="PlayDiscAutorun" />, else nothing (a loose movie's other discs are reached by the search).
    /// </summary>
    private static DiscIdentity? LooseDisc(string moviePath)
    {
        var folder = Path.GetDirectoryName(moviePath);
        return folder is not null && HostPath.FileExists(folder, PlayDiscProbe) &&
               HostPath.FileExists(folder, PlayDiscAutorun)
            ? new DiscIdentity(BethesdaGame.Redguard,
                "the movie's folder " + folder + " is Redguard's Play disc (" + PlayDiscProbe + " and " + PlayDiscAutorun +
                " in it)", null)
            : null;
    }

    /// <summary>
    ///     Step 3 for an entry: what the archive or image's own entries say. An install at their root or in one top-level
    ///     folder (by name ignoring case) is the movie's install; else Redguard's Play disc when the root holds
    ///     <see cref="PlayDiscProbe" /> and <see cref="PlayDiscAutorun" />; else nothing, as when the container cannot be
    ///     listed or lists more than <see cref="ListingLimit" /> entries without naming a game first.
    /// </summary>
    private static DiscIdentity? ImageDisc(string imagePath, IGameFileSystem? files)
    {
        if (files is null)
        {
            return null;
        }

        List<string> names;
        try
        {
            names =
            [
                .. files.EnumerateFilesBounded(null, ListingLimit).Entries.Select(entry => VfsPath.Normalize(entry.Path))
            ];
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException
                                            or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }

        if (ClassicGameLocator.DetectFromArchiveNames(names) is { } atRoot)
        {
            return InsideImage(atRoot.Game, imagePath, string.Empty, names, files);
        }

        var inFolder = TopLevelFolders(names)
            .Select(folder => (folder.Name, Profile: ClassicGameLocator.DetectFromArchiveNames(folder.Below)))
            .FirstOrDefault(found => found.Profile is not null);
        if (inFolder.Profile is { } profile)
        {
            return InsideImage(profile.Game, imagePath, inFolder.Name + "\\", names, files);
        }

        return IsPlayDisc(names)
            ? new DiscIdentity(BethesdaGame.Redguard,
                "the archive or image at " + imagePath + " is Redguard's Play disc (" + PlayDiscProbe + " and " +
                PlayDiscAutorun + " at its root)", null)
            : null;
    }

    /// <summary>
    ///     An install the archive or image holds under <paramref name="prefix" /> (empty for its root): the movie's
    ///     install, with a Redguard one's SYSTEM.INI read there, since no folder on disk holds it.
    /// </summary>
    private static DiscIdentity InsideImage(BethesdaGame game, string imagePath, string prefix, List<string> names,
        IGameFileSystem files)
    {
        var how = "the archive or image at " + imagePath + " holds the " + game + " install " +
                  (prefix.Length == 0 ? "at its root" : "in its folder " + prefix[..^1]);
        var install = game == BethesdaGame.Redguard
            ? new SmackerInstall(game, null, how) { SettingInside = SystemIniInside(imagePath, prefix, names, files) }
            : new SmackerInstall(game, null, how);
        return new DiscIdentity(game, how, install);
    }

    /// <summary>
    ///     The SMK_interlace of the SYSTEM.INI an archive or image holds under <paramref name="prefix" />, read as RG.EXE
    ///     reads it and named by the container's path and the entry's; RG.EXE's missing-key default when there is none,
    ///     with the reason when the entry cannot be read.
    /// </summary>
    private static RedguardSmkInterlace SystemIniInside(string imagePath, string prefix, List<string> names,
        IGameFileSystem files)
    {
        var wanted = prefix + RedguardSystemIni.FileName;
        if (names.Find(name => name.Equals(wanted, StringComparison.OrdinalIgnoreCase)) is not { } entry)
        {
            return RedguardSystemIni.ReadSmkInterlace(null);
        }

        var path = Path.Combine(imagePath, entry);
        try
        {
            return files.TryReadAllBytesBounded(entry, int.MaxValue) is { } read
                ? new RedguardSmkInterlace(path, RedguardSystemIni.SmkInterlaceOf(read.Data), null)
                : new RedguardSmkInterlace(path, RedguardSystemIni.SmkInterlaceWithoutSystemIni,
                    "the entry could not be read");
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException
                                            or UnauthorizedAccessException)
        {
            return new RedguardSmkInterlace(path, RedguardSystemIni.SmkInterlaceWithoutSystemIni, failure.Message);
        }
    }

    /// <summary>The top-level folders of a listing, sorted by name ignoring case, each with its entries' paths below it.</summary>
    private static IEnumerable<(string Name, List<string> Below)> TopLevelFolders(List<string> names)
    {
        var folders = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            var slash = name.IndexOf('\\', StringComparison.Ordinal);
            if (slash <= 0)
            {
                continue;
            }

            var folder = name[..slash];
            if (!folders.TryGetValue(folder, out var below))
            {
                below = [];
                folders.Add(folder, below);
            }

            below.Add(name[(slash + 1)..]);
        }

        return folders.Select(folder => (Name: folder.Key, Below: folder.Value));
    }

    /// <summary>Whether a listing's root holds <see cref="PlayDiscProbe" /> and <see cref="PlayDiscAutorun" />, ignoring case.</summary>
    private static bool IsPlayDisc(List<string> names) =>
        names.Exists(name => name.Equals(PlayDiscProbe, StringComparison.OrdinalIgnoreCase)) &&
        names.Exists(name => name.Equals(PlayDiscAutorun, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    ///     Step 4 for Redguard's Play disc: the nearest Redguard install the search reaches, for its SYSTEM.INI, or none,
    ///     which leaves RG.EXE's missing-key default; an install of another game is passed over.
    /// </summary>
    private static SmackerInstall RedguardBeside(DiscIdentity disc, string folder, string? parent, string reach,
        SearchBudget budget)
    {
        if (InstallsBeside(folder, parent, budget).FirstOrDefault(found => found.Game == BethesdaGame.Redguard) is
            { } redguard)
        {
            return new SmackerInstall(BethesdaGame.Redguard, redguard.Root,
                disc.How + ", with the SYSTEM.INI of the Redguard install at " + redguard.Root + ", the nearest one within " +
                reach);
        }

        return new SmackerInstall(BethesdaGame.Redguard, null,
            disc.How + ", and no Redguard install lies within " + reach + Stopped(budget));
    }

    /// <summary>
    ///     Step 4 for a movie whose own place names no game: the search runs to its bounds, and an install is taken only
    ///     when every install it reached is of one game, which it then says; installs of both games name neither.
    /// </summary>
    private static SmackerInstall Infer(string folder, string? parent, string reach, SearchBudget budget)
    {
        Reached? redguard = null;
        Reached? battlespire = null;
        foreach (var found in InstallsBeside(folder, parent, budget))
        {
            if (found.Game == BethesdaGame.Redguard)
            {
                redguard ??= found;
            }
            else
            {
                battlespire ??= found;
            }

            if (redguard is not null && battlespire is not null)
            {
                return new SmackerInstall(BethesdaGame.Unknown, null,
                    "both the Redguard install at " + redguard.Root + " and the Battlespire install at " +
                    battlespire.Root + " lie within " + reach + ", and nothing in the movie's own place names its game");
            }
        }

        if ((redguard ?? battlespire) is { } only)
        {
            return new SmackerInstall(only.Game, only.Root,
                "the " + only.Game + " install at " + only.Root +
                ", the only Redguard or Battlespire install the search reached within " + reach + Stopped(budget));
        }

        return new SmackerInstall(BethesdaGame.Unknown, null,
            "no Redguard or Battlespire install holds the movie or lies within " + reach + Stopped(budget));
    }

    /// <summary>What the answer adds when the probe limit cut the search short.</summary>
    private static string Stopped(SearchBudget budget) => budget.Exhausted
        ? " (the search stopped at its limit of " + SearchLimit + " folders)"
        : string.Empty;

    /// <summary>
    ///     Every Redguard or Battlespire install the search beside a movie reaches, nearest first: below its folder, then
    ///     below that folder's parent, each breadth first to <see cref="SearchDepth" /> levels, while the budget lasts.
    /// </summary>
    private static IEnumerable<Reached> InstallsBeside(string folder, string? parent, SearchBudget budget)
    {
        foreach (var found in InstallsBelow(folder, null, budget))
        {
            yield return found;
        }

        if (parent is null)
        {
            yield break;
        }

        foreach (var found in InstallsBelow(parent, folder, budget))
        {
            yield return found;
        }
    }

    /// <summary>
    ///     The Redguard and Battlespire installs below <paramref name="root" />, breadth first to
    ///     <see cref="SearchDepth" /> levels, skipping the folder <paramref name="skip" /> names (searched already) and
    ///     never looking inside an install found.
    /// </summary>
    private static IEnumerable<Reached> InstallsBelow(string root, string? skip, SearchBudget budget)
    {
        List<string> level = [root];
        for (var depth = 1; depth <= SearchDepth; depth++)
        {
            List<string> next = [];
            foreach (var folder in level)
            {
                foreach (var child in Subfolders(folder))
                {
                    if (skip is not null && string.Equals(child, skip, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!budget.TryTake())
                    {
                        yield break;
                    }

                    if (ClassicGameLocator.DetectFromDirectory(child) is
                        { Game: BethesdaGame.Redguard or BethesdaGame.Battlespire } profile)
                    {
                        yield return new Reached(profile.Game, child);
                    }
                    else
                    {
                        next.Add(child);
                    }
                }
            }

            level = next;
        }
    }

    /// <summary>The folders directly below <paramref name="folder" />, sorted by name ignoring case; none when unreadable.</summary>
    private static List<string> Subfolders(string folder)
    {
        try
        {
            var children = new List<string>(Directory.EnumerateDirectories(folder, "*", SubfolderOptions));
            children.Sort(StringComparer.OrdinalIgnoreCase);
            return children;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException
                                            or System.Security.SecurityException)
        {
            return [];
        }
    }

    /// <summary>Redguard's player with a setting, as the dispatch tier hands it to the format.</summary>
    private static SmackerPlayback RedguardPlayback(RedguardSmkInterlace setting, string origin) =>
        SmackerPlayback.ForRedguard(setting.Value, setting.SystemIniPath, setting.ReadFailure, origin);

    /// <summary>A Redguard install's setting: the one read inside its archive or image, else its SYSTEM.INI on disk.</summary>
    private static RedguardSmkInterlace SettingOf(SmackerInstall install) =>
        install.SettingInside ?? RedguardSystemIni.ReadSmkInterlace(install.Root);

    /// <summary>Redguard's player forced, with the SYSTEM.INI of the Redguard install found, if any.</summary>
    private static SmackerPlayback ForcedRedguard(SmackerInstall? redguard) =>
        RedguardPlayback(redguard is null ? RedguardSystemIni.ReadSmkInterlace(null) : SettingOf(redguard),
            redguard is null
                ? "forced (--player redguard); no Redguard install holds the movie or lies beside it"
                : "forced (--player redguard), with the SYSTEM.INI of the install found: " + redguard.How);

    /// <summary>The full form of a path, or null when it cannot be made full.</summary>
    private static string? FullPathOf(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>What the disc a movie is on says: its game, how that was read, and the install when the disc holds it.</summary>
    /// <param name="Game">The game the disc names.</param>
    /// <param name="How">What was read, as the answer states it.</param>
    /// <param name="Install">The install the disc holds, or null when it names its game without holding the install.</param>
    private sealed record DiscIdentity(BethesdaGame Game, string How, SmackerInstall? Install);

    /// <summary>One install the search beside a movie reached.</summary>
    /// <param name="Game">Redguard or Battlespire.</param>
    /// <param name="Root">The install root.</param>
    private sealed record Reached(BethesdaGame Game, string Root);

    /// <summary>The folders the search may still probe, shared by its two starting folders.</summary>
    private sealed class SearchBudget(int limit)
    {
        private int _remaining = limit;

        /// <summary>Whether a probe was refused because the limit was reached.</summary>
        internal bool Exhausted { get; private set; }

        /// <summary>Takes one probe, or records that the limit is reached and refuses it.</summary>
        internal bool TryTake()
        {
            if (_remaining == 0)
            {
                Exhausted = true;
                return false;
            }

            _remaining--;
            return true;
        }
    }

    /// <summary>The CLI's archive or image, opened on the first read of its entries, once, and closed with this.</summary>
    private sealed class ContainerOpener(string path) : IDisposable
    {
        private IGameFileSystem? _files;
        private bool _tried;

        /// <summary>The container's files, opened on the first call; null when it opens as no archive or image.</summary>
        internal IGameFileSystem? Open()
        {
            if (!_tried)
            {
                _tried = true;
                _files = TryOpenContainer(path);
            }

            return _files;
        }

        /// <summary>Closes the container when it was opened.</summary>
        public void Dispose() => _files?.Dispose();

        /// <summary>The archive or image at <paramref name="containerPath" /> as files, or null when it opens as neither.</summary>
        private static IGameFileSystem? TryOpenContainer(string containerPath)
        {
            try
            {
                return GameFileSystem.OpenArchive(containerPath);
            }
            catch (Exception failure) when (failure is IOException or InvalidDataException or NotSupportedException
                                                or UnauthorizedAccessException or InvalidOperationException)
            {
                return null;
            }
        }
    }
}

/// <summary>The install a Smacker movie was found to belong to, or none, and how the search reached it.</summary>
/// <param name="Game">The install's game; <see cref="BethesdaGame.Unknown" /> when none was found.</param>
/// <param name="Root">
///     The install root on disk, or null when none was found, when the source is no folder, and when the install lies
///     inside an archive or image or the movie's disc named its game without holding the install.
/// </param>
/// <param name="How">What was searched and what it found, as the CLI and the poster identity state it.</param>
internal sealed record SmackerInstall(BethesdaGame Game, string? Root, string How)
{
    /// <summary>
    ///     A Redguard install inside an archive or image: its SYSTEM.INI setting, read there, which <see cref="Root" />
    ///     cannot name on disk; null for every other install.
    /// </summary>
    internal RedguardSmkInterlace? SettingInside { get; init; }
}

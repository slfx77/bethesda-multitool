using System.IO.Enumeration;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     Factory entry points for <see cref="IGameFileSystem" />. Opening parses archive tables and
///     memory-maps files — do it off the UI thread and share the instance; reads are then
///     lock-free and concurrent per the interface contract.
/// </summary>
public static class GameFileSystem
{
    /// <summary>
    ///     Opens a single archive (BSA or BA2, dispatched by file magic) — via a shared
    ///     <paramref name="registry" /> handle when given, else a privately owned open.
    ///     A verified Morrowind or Oblivion InstallShield set exposes its Data assets and named sibling BSAs in place;
    ///     the Arena v1.04 floppy installer, the directory it installs with GLOBAL.BSA's entries under its loose files
    ///     (<see cref="ArenaInstallerFileSystem" />).
    ///     Use ArchiveReader for the unmodified installer listing and extraction paths.
    /// </summary>
    public static IGameFileSystem OpenArchive(string archivePath, ArchiveHandleRegistry? registry = null)
    {
        var archive = registry is null
            ? new ArchiveFileSystem(archivePath)
            : new ArchiveFileSystem(registry.Acquire(archivePath));
        try
        {
            return (IGameFileSystem?)MorrowindInstallerFileSystem.TryOpen(archive) ??
                   (IGameFileSystem?)ArenaInstallerFileSystem.TryOpen(archive) ?? archive;
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Opens a game <c>Data</c> folder with engine-faithful precedence: loose files shadow
    ///     archives, and archives resolve in alphabetical filename order (BSAs before BA2s).
    ///     Archive layers open lazily on first touch, so mounting costs no archive parses and a
    ///     lookup that hits an early layer never opens the later ones; a layer that fails to open
    ///     is treated as empty rather than failing the whole mount. Pass a
    ///     <paramref name="registry" /> to share handles (and their parses) across mounts.
    ///     <para>
    ///         A folder whose top level mounts no archive falls back to the list its build's
    ///         <c>Oblivion.ini</c> names (<see cref="ConsoleArchiveList" />): the Xbox 360 Oblivion disc keeps
    ///         its archives one folder below <c>data</c> and <c>Data2</c>, so it mounts the six the list
    ///         names, in list order, and logs each entry it skips. With loose files it also mounts, after the
    ///         folder's own and before the archives, the loose tree of each folder the ini pairs with it
    ///         (<see cref="ConsoleArchiveList.AlternateDataFolders" />, <c>Data2</c> on the disc, Inferred). A
    ///         folder without that ini mounts as before.
    ///     </para>
    /// </summary>
    /// <param name="dataDirectory">The Data directory (loose root and archive location).</param>
    /// <param name="includeLooseFiles">Mount the loose tree as the highest-priority layer.</param>
    /// <param name="includeBa2">Mount <c>.ba2</c> archives (FO4/FO76) after the BSAs.</param>
    /// <param name="registry">Optional shared archive-handle registry for the archive layers.</param>
    /// <param name="ba2Registry">
    ///     Optional override for top-level .ba2 layers with BA2 magic. A four-byte probe chooses the registry
    ///     without parsing the table; other layers keep <paramref name="registry" />. Omit the general registry
    ///     to retain private BSA readers, including nameless archives whose listing depends on sibling files.
    /// </param>
    public static LayeredGameFileSystem OpenDataFolder(
        string dataDirectory, bool includeLooseFiles = true, bool includeBa2 = true,
        ArchiveHandleRegistry? registry = null, ArchiveHandleRegistry? ba2Registry = null)
    {
        var layers = new List<IGameFileSystem>();
        if (includeLooseFiles)
        {
            layers.Add(new LooseFileSystem(dataDirectory));
        }

        var firstArchiveLayer = layers.Count;
        AddArchives(layers, dataDirectory, "*.bsa", registry);
        if (includeBa2)
        {
            AddArchives(layers, dataDirectory, "*.ba2", registry, ba2Registry: ba2Registry);
        }

        if (layers.Count == firstArchiveLayer)
        {
            AddListedArchives(layers, dataDirectory, includeLooseFiles, registry);
        }

        return new LayeredGameFileSystem(layers);
    }

    /// <summary>
    ///     Opens a narrow slice of a Data folder: the loose tree (optional) plus only those archives
    ///     whose filename matches one of <paramref name="filenamePatterns" />. For a lookup that is known
    ///     to live in a handful of named archives this avoids the whole-folder mount, whose miss path
    ///     touches every layer — on Starfield that means indexing ~1.5 M entries across 89 archives to
    ///     find one file.
    ///     <para>
    ///         Within the subset, <c>*Patch*</c> archives are mounted <b>before</b> their siblings, so a
    ///         patch entry wins. <see cref="OpenDataFolder" />'s plain alphabetical order gets this
    ///         backwards for Bethesda's "<c>Name - ThingPatch.ba2</c>" convention
    ///         (<c>Terrain01</c> &lt; <c>TerrainPatch</c>), which would silently shadow every patched file.
    ///     </para>
    /// </summary>
    /// <param name="dataDirectory">The Data directory (loose root and archive location).</param>
    /// <param name="filenamePatterns">Filename globs, e.g. <c>*Terrain*.ba2</c>. Empty mounts no archives.</param>
    /// <param name="includeLooseFiles">Mount the loose tree as the highest-priority layer.</param>
    /// <param name="registry">Optional shared archive-handle registry for the archive layers.</param>
    public static LayeredGameFileSystem OpenArchiveSubset(
        string dataDirectory, IReadOnlyList<string> filenamePatterns, bool includeLooseFiles = true,
        ArchiveHandleRegistry? registry = null)
    {
        ArgumentNullException.ThrowIfNull(filenamePatterns);
        var layers = new List<IGameFileSystem>();
        if (includeLooseFiles)
        {
            layers.Add(new LooseFileSystem(dataDirectory));
        }

        foreach (var pattern in filenamePatterns)
        {
            AddArchives(layers, dataDirectory, pattern, registry, true);
        }

        return new LayeredGameFileSystem(layers);
    }

    /// <summary>
    ///     Mounts a classic (pre-plugin-era) game from its install root, in the precedence its
    ///     <see cref="GameProfile" /> declares: the loose tree first — at
    ///     <see cref="GameProfile.ClassicLooseRoot" /> under the root when the profile names one,
    ///     otherwise the root itself — then one layer per file matching each entry of
    ///     <see cref="GameProfile.ClassicArchiveGlobs" />, in glob order.
    ///     <para>
    ///         These games need their own factory rather than <see cref="OpenDataFolder" />, which
    ///         only knows <c>*.bsa</c>/<c>*.ba2</c> in one directory. A classic glob may name a
    ///         subdirectory (<c>ARENA2\*.BSA</c>), an exact file (<c>GAMEDATA\3D.BS6</c>), or an
    ///         archive whose extension says otherwise — Daggerfall's <c>DAGGER.SND</c> and
    ///         Battlespire's <c>3D.BS6</c> are both XnGine BSAs. Order is the profile's, not
    ///         alphabetical, because for these games it IS the override rule (Fallout 2 resolves
    ///         <c>f2_res</c> over <c>patch*</c> over <c>critter</c> over <c>master</c>).
    ///     </para>
    ///     <para>
    ///         A file the profile declares packed (<see cref="GameProfile.ClassicPackedFiles" />: the Daggerfall 1.0
    ///         CD's ARCH3D.BSA and DAGGER.SND inside PACKED.DAT) joins the glob it matches when no loose copy exists,
    ///         at the place its loose copy would take, decoded in memory on first touch.
    ///     </para>
    /// </summary>
    /// <param name="profile">The game's profile; supplies the loose root and the archive globs.</param>
    /// <param name="installRoot">The directory <c>ClassicGameLocator</c> identified.</param>
    /// <param name="includeLooseFiles">Mount the loose tree as the highest-priority layer.</param>
    /// <param name="registry">Optional shared archive-handle registry for the archive layers.</param>
    public static LayeredGameFileSystem OpenGameRoot(
        GameProfile profile, string installRoot, bool includeLooseFiles = true,
        ArchiveHandleRegistry? registry = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(installRoot);

        if (profile.Game == BethesdaGame.FalloutTactics && TacticsDiscFileSystem.IsDiscRoot(installRoot))
        {
            return TacticsDiscFileSystem.Open(installRoot, includeLooseFiles, registry);
        }

        var layers = new List<IGameFileSystem>();
        if (includeLooseFiles)
        {
            // Profile paths are engine-spelled (PSP_GAME\USRDIR) over an install the game treats
            // case-insensitively; HostPath re-spells them for the host and, on a case-sensitive
            // one, finds the directory however it is cased. On Windows these are the plain joins.
            var looseRoot = profile.ClassicLooseRoot.Length > 0
                ? HostPath.ResolveDirectory(installRoot, profile.ClassicLooseRoot)
                : installRoot;
            layers.Add(new LooseFileSystem(looseRoot));

            // A demo extracted by cabinet group keeps its hardware art beside Common_Files.
            // Expose the same fxart paths that the installed game and retail disc have.
            if (profile.Game == BethesdaGame.Redguard && RedguardFxArtDirectory.Find(installRoot) is { } fxArt &&
                !Path.GetRelativePath(installRoot, fxArt).Equals(RedguardFxArtDirectory.DirectoryName,
                    StringComparison.OrdinalIgnoreCase))
            {
                layers.Add(new PrefixedFileSystem(new LooseFileSystem(fxArt), RedguardFxArtDirectory.DirectoryName));
            }

            // Supplementary loose directories keep their own virtual paths.
            foreach (var extra in profile.ClassicExtraLooseDirectories)
            {
                if (FindClassicExtraLooseDirectory(profile, installRoot, extra) is { } directory)
                {
                    layers.Add(new PrefixedFileSystem(new LooseFileSystem(directory), extra));
                }
            }
        }

        foreach (var glob in profile.ClassicArchiveGlobs)
        {
            // Split the glob's directory off with the engine-path helper, not Path: on a Unix host
            // Path.GetDirectoryName(@"ARENA2\*.BSA") is empty and the whole glob would reach the
            // enumerator as a pattern.
            var relativeDirectory = EnginePath.DirectoryName(glob);
            var pattern = EnginePath.FileName(glob);
            if (pattern.Length == 0)
            {
                continue;
            }

            var directory = relativeDirectory.Length == 0
                ? installRoot
                : HostPath.ResolveDirectory(installRoot, relativeDirectory);
            AddClassicArchives(layers, profile, directory, relativeDirectory, pattern, registry);
        }

        return new LayeredGameFileSystem(layers);
    }

    private static string? FindClassicExtraLooseDirectory(GameProfile profile, string installRoot, string extra)
    {
        var directory = HostPath.ResolveDirectory(installRoot, extra);
        if (Directory.Exists(directory))
        {
            return directory;
        }

        // The CD puts videos beside batspire. Restrict the parent probe to that executable layout.
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installRoot));
        if (profile.Game != BethesdaGame.Battlespire ||
            !Path.GetFileName(root).Equals("batspire", StringComparison.OrdinalIgnoreCase) ||
            !HostPath.FileExists(root, "GAME.EXE") ||
            Path.GetDirectoryName(root) is not { } discRoot)
        {
            return null;
        }

        directory = HostPath.ResolveDirectory(discRoot, extra);
        return Directory.Exists(directory) ? directory : null;
    }

    /// <summary>
    ///     One classic glob's layers: the files it matches in <paramref name="directory" /> and the packed files of the
    ///     profile it matches whose container lies in the glob's directory and whose loose file is absent
    ///     (<see cref="ClassicPackedArchive" />), ordered TOGETHER by file name, so a packed ARCH3D.BSA takes the place
    ///     a loose one would (the 1.0 CD's tree merges as Steam's does). Each layer opens lazily.
    /// </summary>
    private static void AddClassicArchives(List<IGameFileSystem> layers, GameProfile profile, string directory,
        string relativeDirectory, string pattern, ArchiveHandleRegistry? registry)
    {
        var candidates = new List<(string Name, IGameFileSystem Layer)>();
        if (Directory.Exists(directory))
        {
            foreach (var path in HostPath.EnumerateFiles(directory, pattern))
            {
                candidates.Add((Path.GetFileName(path), ArchiveFileSystem.CreateLazy(path, registry)));
            }
        }

        foreach (var packed in profile.ClassicPackedFiles)
        {
            var name = EnginePath.FileName(packed.EntryPath);
            if (!string.Equals(EnginePath.DirectoryName(packed.Container), relativeDirectory,
                    StringComparison.OrdinalIgnoreCase)
                || !FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true)
                || candidates.Exists(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))
                || ClassicPackedArchive.Find(directory, name) is not { } source)
            {
                continue;
            }

            candidates.Add((name,
                ArchiveFileSystem.CreateLazyFrom(source.Label, () => ClassicPackedArchive.TryOpen(source))));
        }

        foreach (var candidate in candidates.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            layers.Add(candidate.Layer);
        }
    }

    private static void AddArchives(
        List<IGameFileSystem> layers, string directory, string pattern, ArchiveHandleRegistry? registry,
        bool patchesFirst = false, ArchiveHandleRegistry? ba2Registry = null)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        // Case-insensitive on every host: the plain overload ignores case only on Windows, so
        // *.BSA would miss arch3d.bsa on Linux; the semantics are otherwise the plain overload's.
        var ordered = HostPath.EnumerateFiles(directory, pattern);
        ordered = patchesFirst
            ? ordered
                .OrderByDescending(p => Path.GetFileNameWithoutExtension(p)
                    .Contains("Patch", StringComparison.OrdinalIgnoreCase))
                .ThenBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)
            : ordered.OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);

        foreach (var path in ordered)
        {
            var layerRegistry = ba2Registry is not null && Ba2Parser.IsBa2File(path) ? ba2Registry : registry;
            // Lazy: no parse until the layer is first touched. A corrupt/locked archive logs on
            // first touch and behaves as empty, so resolution falls through to later layers
            // (mirrors DataFolderIndex's tolerance, moved from mount time to first access).
            layers.Add(ArchiveFileSystem.CreateLazy(path, layerRegistry));
        }
    }

    /// <summary>
    ///     Mounts, lazily and in list order, the archives the build's <c>Oblivion.ini</c> names for a Data folder
    ///     whose top level mounted none (<see cref="ConsoleArchiveList" />), after the loose trees of the folders the
    ///     ini pairs with it when <paramref name="includeLooseFiles" /> is set. Each skipped entry is logged: as a
    ///     warning for a list that names <c>D:\</c> paths, at Debug for one that names none (a PC ini beside a PC
    ///     folder). Nothing happens when no ini is found beside the folder.
    /// </summary>
    private static void AddListedArchives(
        List<IGameFileSystem> layers, string dataDirectory, bool includeLooseFiles, ArchiveHandleRegistry? registry)
    {
        if (ConsoleArchiveList.TryRead(dataDirectory) is not { } listed)
        {
            return;
        }

        foreach (var diagnostic in listed.Diagnostics)
        {
            if (listed.NamesDiscPaths)
            {
                Logger.Instance.Warn("Vfs: {0}: {1}", listed.IniPath, diagnostic);
            }
            else
            {
                Logger.Instance.Debug("Vfs: {0}: {1}", listed.IniPath, diagnostic);
            }
        }

        if (includeLooseFiles)
        {
            foreach (var folder in listed.AlternateDataFolders)
            {
                layers.Add(new LooseFileSystem(folder));
            }
        }

        foreach (var path in listed.Archives)
        {
            layers.Add(ArchiveFileSystem.CreateLazy(path, registry));
        }
    }
}

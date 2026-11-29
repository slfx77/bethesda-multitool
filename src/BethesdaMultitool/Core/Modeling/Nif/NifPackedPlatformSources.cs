using System.Collections.Concurrent;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The console whose packed vertex-color order the legacy big-endian NIF conversion reads, taken from the install
///     that holds the file and never from the file's bytes (no byte of a big-endian New Vegas NIF says which console
///     wrote it): <see cref="NifPackedPlatform.Ps3" /> when the folder of the physical source (the serving archive, a
///     loose root or a file) resolves through <see cref="GameSourceResolver.TryResolveInstallBeside" /> to the Fallout:
///     New Vegas PlayStation 3 install, whose program (PS3_GAME\USRDIR\EBOOT.BIN) proves the platform; else
///     <see cref="NifPackedPlatform.X360" />, the order every source read before.
/// </summary>
/// <remarks>
///     The rule is per game: only the New Vegas PS3 order is measured (A,G,B,R, 2026-09-24), so a Fallout 3 PS3
///     install would read X360 until its order is read. A PS3 archive copied out of its install reads X360. A loose
///     file is judged by the source its route names: Explore and Model Tools name the loose root (so a loose NIF under
///     the PS3 install's DATA folder reads PS3), while the World viewer, the actor routes and the CLI's render name the
///     file, whose folder is no install unless it is DATA itself (no retail file is loose there: DATA holds archives,
///     MUSIC, VIDEO and SYSUTIL). The ModelDocument route (<c>mesh info</c>, <c>mesh convert</c>) keeps its --platform
///     option and does not consult this rule, archive extraction with conversion (NifFormat's converter) reads X360,
///     and the GUI has no override. Each answer is kept for the life of the process, so an install changed while the
///     app runs is seen after a restart.
/// </remarks>
internal static class NifPackedPlatformSources
{
    private static readonly Logger Log = Logger.Instance;

    private static readonly ConcurrentDictionary<string, NifPackedPlatform> BySource =
        new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, NifPackedPlatform> ByFolder =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The layout rows whose program proves a New Vegas PlayStation 3 install.</summary>
    private static readonly GameLayout[] Ps3Rows = GameLayouts.All
        .Where(static row => row is
        {
            Game: BethesdaGame.FalloutNewVegas, Platform: GameSourcePlatform.PlayStation3, MasterPath: not null
        })
        .ToArray();

    /// <summary>
    ///     The platform for one physical source. Null, blank or a path that is not fully qualified reads X360. Each
    ///     source string is answered once for the life of the process (the World viewer asks on every mesh lookup).
    ///     The folder is the source itself when it is a directory, else its directory; a folder where no New Vegas
    ///     PlayStation 3 program can be reached (<see cref="CouldHoldPs3Program" />: one to three file probes) reads
    ///     X360 without a resolve, and only a folder that can resolves it (a folder listing, a master header and a
    ///     program's magic).
    /// </summary>
    /// <param name="physicalSource">The archive, loose root or file that served the bytes, or null.</param>
    /// <returns>The platform whose packed vertex-color order applies.</returns>
    internal static NifPackedPlatform ForSource(string? physicalSource)
    {
        if (string.IsNullOrWhiteSpace(physicalSource) || !Path.IsPathFullyQualified(physicalSource))
        {
            return NifPackedPlatform.X360;
        }

        return BySource.GetOrAdd(physicalSource, ResolveSource);
    }

    /// <summary>
    ///     Whether <paramref name="folder" /> is one from which <see cref="GameSourceResolver" /> could reach a New
    ///     Vegas PlayStation 3 program: an install root holding the program, or the install's
    ///     <c>PS3_GAME\USRDIR\DATA</c> or <c>PS3_GAME\USRDIR</c> folder with the program at its root. Those are the
    ///     only roots the resolver checks for a folder (the master at the folder or at its <c>Data</c> child, or the
    ///     folder as the root), so a false answer is the resolver's answer too, read with one to three file probes.
    /// </summary>
    /// <param name="folder">A fully qualified folder.</param>
    /// <returns>True when a PlayStation 3 program sits at one of the roots.</returns>
    internal static bool CouldHoldPs3Program(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var normalized = Path.TrimEndingDirectorySeparator(folder).Replace('/', '\\');
        foreach (var row in Ps3Rows)
        {
            // The rows' paths are engine-relative with backslashes on every host, so their folders are cut by string.
            var suffixes = new[] { string.Empty, FolderOf(row.MasterPath!), FolderOf(row.ExecutablePath) };
            foreach (var suffix in suffixes.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                string root;
                if (suffix.Length == 0)
                {
                    root = folder;
                }
                else if (normalized.EndsWith('\\' + suffix, StringComparison.OrdinalIgnoreCase))
                {
                    root = folder[..(normalized.Length - suffix.Length - 1)];
                }
                else
                {
                    continue;
                }

                if (root.Length > 0 && HostPath.FileExists(root, row.ExecutablePath))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The folder part of an engine-relative path (everything before its last backslash), or empty.</summary>
    private static string FolderOf(string engineRelativePath)
    {
        var slash = engineRelativePath.LastIndexOf('\\');
        return slash > 0 ? engineRelativePath[..slash] : string.Empty;
    }

    private static NifPackedPlatform ResolveSource(string physicalSource)
    {
        var folder = Directory.Exists(physicalSource) ? physicalSource : Path.GetDirectoryName(physicalSource);
        if (string.IsNullOrEmpty(folder))
        {
            return NifPackedPlatform.X360;
        }

        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (ByFolder.TryGetValue(folder, out var known))
        {
            return known;
        }

        if (!CouldHoldPs3Program(folder))
        {
            ByFolder.TryAdd(folder, NifPackedPlatform.X360);
            return NifPackedPlatform.X360;
        }

        var install = GameSourceResolver.TryResolveInstallBeside(folder, CancellationToken.None);
        var platform = ForInstall(install);
        if (ByFolder.TryAdd(folder, platform) && platform == NifPackedPlatform.Ps3)
        {
            Log.Info(
                "Packed vertex colors under {0} are read in the PlayStation 3 order {1}: the folder belongs to the " +
                "New Vegas PlayStation 3 install at {2}, whose program proves the platform.",
                folder, NifPackedPlatformOption.Ps3ColorByteOrder, install?.InstallRoot);
        }

        return platform;
    }

    /// <summary>
    ///     The rule on one resolution: <see cref="NifPackedPlatform.Ps3" /> only for an install of Fallout: New Vegas
    ///     whose program proved the PlayStation 3; anything else, null included, reads X360.
    /// </summary>
    /// <param name="install">The resolution of the source's folder, or null when the folder holds no install.</param>
    /// <returns>The platform whose packed vertex-color order applies.</returns>
    internal static NifPackedPlatform ForInstall(GameSourceResolution? install)
    {
        return install is
        {
            Kind: GameSourceKind.Install,
            Game: BethesdaGame.FalloutNewVegas,
            Platform: GameSourcePlatform.PlayStation3
        }
            ? NifPackedPlatform.Ps3
            : NifPackedPlatform.X360;
    }
}

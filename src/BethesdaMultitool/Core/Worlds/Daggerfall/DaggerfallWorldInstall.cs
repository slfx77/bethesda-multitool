using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The files of a Daggerfall install the world adapter reads, located in its data directory (<c>ARENA2</c>): MAPS.BSA
///     (regions, locations, dungeon records), WOODS.WLD (the heightmap), CLIMATE.PAK and POLITIC.PAK (the overlays),
///     FMAP_PAL.COL (the travel map's palette, its location dots' colors), REGFLAT.BIN (the wilderness nature tables, with
///     WOODS.WLD the wilderness terrain's inputs); the scene reader's companions (BLOCKS.BSA,
///     ARCH3D.BSA, TEXTURE.nnn, ART_PAL.COL) resolve from the same directory. Directory and file names match without regard
///     to case, as the DOS game reads them.
/// </summary>
/// <remarks>
///     The install root the classic locator detects is the directory holding <c>ARENA2</c> (<c>DF\DAGGER</c> on Steam:
///     <c>ARENA2\ARCH3D.BSA</c> or PACKED.DAT, and <c>ARENA2\MAPS.BSA</c>, or for the 1995 demos <c>ARENA2\TEXT.RSC</c>
///     with <c>FALL.EXE</c>); a caller may also pass <c>ARENA2</c> itself. The
///     data directory is the root's <c>ARENA2</c> when that holds MAPS.BSA, else the root. The 1995 demos, detected by
///     TEXT.RSC beside FALL.EXE, ship no MAPS.BSA: <see cref="TryLocateData" /> takes their ARENA2, and the world map
///     shows what they ship (the overlays, no places).
/// </remarks>
internal sealed class DaggerfallWorldInstall
{
    /// <summary>The data directory's name under the install root.</summary>
    public const string DataDirectoryName = "ARENA2";

    /// <summary>The world index.</summary>
    public const string MapsArchiveName = "MAPS.BSA";

    /// <summary>The heightmap.</summary>
    public const string WoodsFileName = "WOODS.WLD";

    /// <summary>The climate overlay.</summary>
    public const string ClimateFileName = "CLIMATE.PAK";

    /// <summary>The political overlay.</summary>
    public const string PoliticFileName = "POLITIC.PAK";

    /// <summary>The travel map's palette (<see cref="DaggerfallTravelMapPalette" />).</summary>
    public const string TravelMapPaletteFileName = DaggerfallTravelMapPalette.FileName;

    /// <summary>The wilderness nature tables (<see cref="DaggerfallRegFlatFile" />).</summary>
    public const string RegFlatFileName = DaggerfallRegFlatFile.FileName;

    private DaggerfallWorldInstall(string dataRoot)
    {
        DataRoot = dataRoot;
    }

    /// <summary>
    ///     The data directory (the one holding MAPS.BSA, or the 1995 demos' ARENA2, <see cref="TryLocateData" />).
    /// </summary>
    public string DataRoot { get; }

    /// <summary>Locates the data directory under an existing install root (see the type remarks); reads no file.</summary>
    /// <param name="root">The install root's full path.</param>
    /// <returns>The install.</returns>
    /// <exception cref="FileNotFoundException">Neither the root's <c>ARENA2</c> nor the root holds MAPS.BSA.</exception>
    public static DaggerfallWorldInstall Locate(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (FindDirectory(root, DataDirectoryName) is { } data && FindFile(data, MapsArchiveName) is not null)
        {
            return new DaggerfallWorldInstall(data);
        }

        if (FindFile(root, MapsArchiveName) is not null)
        {
            return new DaggerfallWorldInstall(root);
        }

        throw new FileNotFoundException("The Daggerfall install holds no " + DataDirectoryName + "\\" + MapsArchiveName +
                                        " under " + root + ".", Path.Combine(root, DataDirectoryName,
            MapsArchiveName));
    }

    /// <summary>
    ///     The data directory as <see cref="Locate" /> finds it; or, for a root the classic locator detects as
    ///     Daggerfall whose data directory holds no MAPS.BSA (the 1995 demos: ARENA2 beside FALL.EXE, with TEXT.RSC and
    ///     no MAPS.BSA), its <c>ARENA2</c>; else null. Reads no file. <see cref="Locate" /> keeps refusing such a root
    ///     for callers such as the CLI's top views, which need MAPS.BSA.
    /// </summary>
    /// <param name="root">The install root's full path.</param>
    /// <returns>The install, or null.</returns>
    public static DaggerfallWorldInstall? TryLocateData(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var data = FindDirectory(root, DataDirectoryName);
        if (data is not null && FindFile(data, MapsArchiveName) is not null)
        {
            return new DaggerfallWorldInstall(data);
        }

        if (FindFile(root, MapsArchiveName) is not null)
        {
            return new DaggerfallWorldInstall(root);
        }

        return data is not null && ClassicGameLocator.DetectFromDirectory(root)?.Game == BethesdaGame.Daggerfall
            ? new DaggerfallWorldInstall(data)
            : null;
    }

    /// <summary>Locates the actor archives under an install root or in its ARENA2 folder, including the 1995 demos.</summary>
    /// <param name="root">The install directory or its ARENA2 data directory.</param>
    /// <returns>The install containing the actor archives.</returns>
    /// <exception cref="FileNotFoundException">The supplied path does not identify a Daggerfall install.</exception>
    public static DaggerfallWorldInstall LocateActorData(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        return TryLocateActorData(root) ??
            throw new FileNotFoundException($"No Daggerfall actor data directory was found under {root}.");
    }

    /// <summary>Checks the detected install or its ARENA2 folder for the October and November 1995 demo layout.</summary>
    /// <param name="root">A sprite source directory or install path.</param>
    /// <returns>True for an identified install without MAPS.BSA. An unavailable or unrecognized source yields false.</returns>
    internal static bool Is1995DemoActorSource(string root)
    {
        try
        {
            return TryLocateActorData(root) is { HasMaps: false };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static DaggerfallWorldInstall? TryLocateActorData(string root)
    {
        if (!Directory.Exists(root)) return null;
        if (TryLocateData(root) is { } install) return install;

        // When the caller supplies a demo's ARENA2 itself, the install markers include FALL.EXE in its parent.
        var directory = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)));
        if (directory.Name.Equals(DataDirectoryName, StringComparison.OrdinalIgnoreCase) &&
            directory.Parent is { } parent && TryLocateData(parent.FullName) is { } fromParent &&
            string.Equals(directory.FullName, fromParent.DataRoot,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        {
            return fromParent;
        }

        return null;
    }

    /// <summary>Whether the data directory holds MAPS.BSA (every retail install; not the 1995 demos).</summary>
    public bool HasMaps => FindFile(MapsArchiveName) is not null;

    /// <summary>A file of the data directory, matched without regard to case.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>Its full path, or null.</returns>
    public string? FindFile(string fileName)
    {
        return FindFile(DataRoot, fileName);
    }

    private static string? FindDirectory(string parent, string name)
    {
        var direct = Path.Combine(parent, name);
        if (Directory.Exists(direct))
        {
            return direct;
        }

        foreach (var candidate in Directory.EnumerateDirectories(parent).Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(candidate).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindFile(string directory, string fileName)
    {
        if (fileName.Length == 0 || fileName.IndexOfAny(['/', '\\']) >= 0 || !Directory.Exists(directory))
        {
            return null;
        }

        var direct = Path.Combine(directory, fileName);
        if (File.Exists(direct))
        {
            return direct;
        }

        foreach (var path in Directory.EnumerateFiles(directory).Order(StringComparer.Ordinal))
        {
            if (Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        return null;
    }
}

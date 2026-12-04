using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>One <c>maps\*.RGM</c> file of an install.</summary>
/// <param name="Stem">The upper-case stem, the map's identity.</param>
/// <param name="FileName">The file's name as the install spells it.</param>
/// <param name="FullPath">The file's full path.</param>
internal sealed record RedguardWorldMapFile(string Stem, string FileName, string FullPath);

/// <summary>An install's WORLD.INI: its bytes (the scene reader's companion plan reads them), its worlds, or why not.</summary>
/// <param name="Bytes">The file's bytes, or null when the install holds none (or it is larger than the plan reads).</param>
/// <param name="Registry">The parsed registry, or null when it is absent or does not parse.</param>
/// <param name="Reason">Why there is no registry, or null.</param>
internal sealed record RedguardWorldRegistry(byte[]? Bytes, RedguardWorldIni? Registry, string? Reason)
{
    /// <summary>The worlds, in ascending index order; empty without a registry.</summary>
    public IReadOnlyList<RedguardWorld> Worlds => Registry?.Worlds ?? [];

    /// <summary>The world <c>start_world</c> names, or null.</summary>
    public RedguardWorld? StartWorld => Registry?.StartWorld;

    /// <summary>The MPMK slot <c>start_marker</c> names, or null when it is absent or not a number.</summary>
    public int? StartMarker =>
        Registry is { } registry && registry.Settings.TryGetValue("start_marker", out var raw) &&
        int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot)
            ? slot
            : null;
}

/// <summary>
///     The files of a Redguard install the world adapter reads, located as the game and the scene reader's companions
///     locate them: WORLD.INI at the data root, the maps and terrains in <c>maps</c> (then the root, where an unregistered
///     map's same-stem WLD may sit), the ROB archives, TEXTURE files and palettes in <c>3dart</c> (then the root).
///     Directory and file names match without regard to case, as the DOS game reads them (retail mixes <c>TEXTURE.302</c>
///     and <c>texture.005</c>).
/// </summary>
internal sealed class RedguardWorldInstall
{
    /// <summary>The maps directory's name.</summary>
    public const string MapsDirectoryName = "maps";

    /// <summary>The art directory's name.</summary>
    public const string ArtDirectoryName = "3dart";

    /// <summary>The map database extension.</summary>
    public const string MapExtension = ".RGM";

    /// <summary>A registry path may use backslashes or slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    private RedguardWorldInstall(string root, string? maps, string? art)
    {
        Root = root;
        MapsDirectory = maps;
        ArtDirectory = art;
        FxArtDirectory = RedguardFxArtDirectory.Find(root);
    }

    /// <summary>The data root (the directory holding WORLD.INI).</summary>
    public string Root { get; }

    /// <summary>The <c>maps</c> directory, or null when the install has none.</summary>
    public string? MapsDirectory { get; }

    /// <summary>The <c>3dart</c> directory, or null when the install has none.</summary>
    public string? ArtDirectory { get; }

    /// <summary>The installed or distribution-layout FXART folder that belongs to this data root.</summary>
    private string? FxArtDirectory { get; }

    /// <summary>The hardware bank that contains this map's own ROB, when present.</summary>
    public string? FindFxArchiveDirectory(string archiveName) =>
        FindFile(FxArtDirectory, archiveName) is null ? null : FxArtDirectory;

    /// <summary>Locates the directories under an existing data root; reads no file.</summary>
    /// <param name="root">The data root's full path.</param>
    /// <returns>The install.</returns>
    public static RedguardWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        return new RedguardWorldInstall(root, FindDirectory(root, MapsDirectoryName),
            FindDirectory(root, ArtDirectoryName));
    }

    /// <summary>
    ///     Every <c>.RGM</c> in <c>maps</c>, ordered by stem; on a case-sensitive file system two spellings of one stem keep
    ///     the ordinal-first one, as the identity is the upper-case stem.
    /// </summary>
    /// <returns>The map files.</returns>
    public IReadOnlyList<RedguardWorldMapFile> ListMaps()
    {
        if (MapsDirectory is null)
        {
            return [];
        }

        var maps = new Dictionary<string, RedguardWorldMapFile>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(MapsDirectory).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            if (!Path.GetExtension(name).Equals(MapExtension, StringComparison.OrdinalIgnoreCase) ||
                name.Length == MapExtension.Length)
            {
                continue;
            }

            var stem = RedguardWorldIds.Stem(name);
            maps.TryAdd(stem, new RedguardWorldMapFile(stem, name, path));
        }

        return maps.Values.OrderBy(static map => map.Stem, StringComparer.Ordinal).ToArray();
    }

    /// <summary>A file in <c>maps</c>, then in the root.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>Its full path, or null.</returns>
    public string? FindMapFile(string fileName)
    {
        return FindFile(MapsDirectory, fileName) ?? FindFile(Root, fileName);
    }

    /// <summary>A file in <c>3dart</c>, then in the root.</summary>
    /// <param name="fileName">The file's basename.</param>
    /// <returns>Its full path, or null.</returns>
    public string? FindArtFile(string fileName)
    {
        return FindFile(ArtDirectory, fileName) ?? FindFile(Root, fileName);
    }

    /// <summary>
    ///     A file a registry value names relative to the data root, such as <c>system\sky61.GXA</c> or
    ///     <c>3dart\HAZE.001</c> (or a bare name in the root, such as <c>SYSTEM.INI</c>), each directory and the file
    ///     matched without regard to case as the DOS game opens them (retail ships <c>haze.005</c> beside <c>HAZE.001</c>).
    /// </summary>
    /// <param name="path">The path, with <c>\</c> or <c>/</c> separators.</param>
    /// <returns>The file's full path, or null when a segment is missing, empty, a drive or a parent reference.</returns>
    public string? FindRegistryFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var segments = path.Split(PathSeparators);
        foreach (var segment in segments)
        {
            if (segment.Length == 0 || segment is "." or ".." || segment.Contains(':', StringComparison.Ordinal))
            {
                return null;
            }
        }

        var directory = Root;
        foreach (var segment in segments.AsSpan(0, segments.Length - 1))
        {
            if (FindDirectory(directory, segment) is not { } next)
            {
                return null;
            }

            directory = next;
        }

        return FindFile(directory, segments[^1]);
    }

    /// <summary>
    ///     Reads WORLD.INI: its bytes (bounded as the scene reader's companion plan bounds them) and its worlds; an absent,
    ///     oversized or unparseable registry yields a reason, and every map then takes the unregistered plan, as the scene
    ///     reader does.
    /// </summary>
    /// <returns>The registry.</returns>
    public RedguardWorldRegistry ReadRegistry()
    {
        var path = FindFile(Root, RedguardWorldIni.FileName);
        if (path is null)
        {
            return new RedguardWorldRegistry(null, null, "the install holds no " + RedguardWorldIni.FileName);
        }

        var length = new FileInfo(path).Length;
        if (length > RedguardSceneCompanionPlan.MaximumRegistryBytes)
        {
            return new RedguardWorldRegistry(null, null, string.Create(CultureInfo.InvariantCulture,
                $"{RedguardWorldIni.FileName} is {length} bytes, more than the {RedguardSceneCompanionPlan.MaximumRegistryBytes} the scene reader reads"));
        }

        var bytes = File.ReadAllBytes(path);
        try
        {
            return new RedguardWorldRegistry(bytes, RedguardWorldIni.Parse(Encoding.Latin1.GetString(bytes)), null);
        }
        catch (Exception error) when (error is FormatException or OverflowException)
        {
            return new RedguardWorldRegistry(bytes, null,
                RedguardWorldIni.FileName + " holds a world index that does not parse: " + error.Message);
        }
    }

    /// <summary>The basename of a registry path such as <c>3DART\island.COL</c>, whichever separator it uses.</summary>
    /// <param name="path">The declared path.</param>
    /// <returns>The last segment.</returns>
    public static string Basename(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var normalized = path.Replace('\\', '/');
        return normalized[(normalized.LastIndexOf('/') + 1)..];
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

    private static string? FindFile(string? directory, string fileName)
    {
        if (directory is null || fileName.Length == 0 || fileName.IndexOfAny(['/', '\\']) >= 0 ||
            !Directory.Exists(directory))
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

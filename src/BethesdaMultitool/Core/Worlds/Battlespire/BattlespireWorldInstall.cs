using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The files of a Battlespire install the world adapter reads: <c>GAMEDATA</c> (under the install root the classic
///     locator detects, or the directory itself when it is GAMEDATA), its <c>BS6.BSA</c> level archive, its loose levels and
///     its <c>LEVELS.TXT</c>. Directory and file names match without regard to case, as the DOS game reads them.
/// </summary>
/// <remarks>
///     A loose level is a <c>GAMEDATA\*.BS6</c> that opens with the GNRL chunk tag, the scene reader's own content test
///     (<c>Bs6SceneModelProbe</c>): Battlespire's naming is inverted, so <c>3D.BS6</c> (a BSA of 2,115 meshes) is no level,
///     while the retail deathmatch levels DMKA, DMOG and DMZR are loose GNRL files beside BS6.BSA.
/// </remarks>
internal sealed class BattlespireWorldInstall
{
    /// <summary>The data directory's name.</summary>
    public const string GameDataDirectoryName = "GAMEDATA";

    /// <summary>The level archive's name.</summary>
    public const string LevelArchiveName = "BS6.BSA";

    /// <summary>The level file extension.</summary>
    public const string LevelExtension = ".BS6";

    /// <summary>The first chunk tag of every level.</summary>
    private static readonly byte[] LevelTag = "GNRL"u8.ToArray();

    private BattlespireWorldInstall(string root, string gameData)
    {
        Root = root;
        GameData = gameData;
    }

    /// <summary>The directory the install was opened at (the install root, or GAMEDATA itself).</summary>
    public string Root { get; }

    /// <summary>The GAMEDATA directory: where BS6.BSA, the loose levels, LEVELS.TXT and the mesh and image archives live.</summary>
    public string GameData { get; }

    /// <summary>BS6.BSA's full path, or null when GAMEDATA holds none.</summary>
    public string? LevelArchivePath => FindFile(GameData, LevelArchiveName);

    /// <summary>Locates GAMEDATA under an existing directory; reads no file.</summary>
    /// <param name="root">The directory's full path: the install root, or GAMEDATA.</param>
    /// <returns>The install.</returns>
    public static BattlespireWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        return new BattlespireWorldInstall(root, FindDirectory(root, GameDataDirectoryName) ?? root);
    }

    /// <summary>Whether bytes open with the GNRL chunk tag, as every level does.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>True when the first four bytes are <c>GNRL</c>.</returns>
    public static bool OpensWithLevelTag(ReadOnlySpan<byte> bytes)
    {
        return bytes.Length >= LevelTag.Length && bytes[..LevelTag.Length].SequenceEqual(LevelTag);
    }

    /// <summary>
    ///     Every loose level (see the type remarks), ordered by name; on a case-sensitive file system both spellings of a
    ///     name are listed.
    /// </summary>
    /// <returns>The full paths.</returns>
    public IReadOnlyList<string> ListLooseLevels()
    {
        if (!Directory.Exists(GameData))
        {
            return [];
        }

        var levels = new List<string>();
        foreach (var path in Directory.EnumerateFiles(GameData).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            if (name.Length > LevelExtension.Length &&
                Path.GetExtension(name).Equals(LevelExtension, StringComparison.OrdinalIgnoreCase) &&
                FileOpensWithLevelTag(path))
            {
                levels.Add(path);
            }
        }

        return levels;
    }

    /// <summary>Reads LEVELS.TXT, or says why the install has no level table.</summary>
    /// <returns>The table.</returns>
    public BattlespireLevelTable ReadLevelTable()
    {
        var path = FindFile(GameData, BattlespireLevelTable.FileName);
        if (path is null)
        {
            return BattlespireLevelTable.None("the install holds no " + BattlespireLevelTable.FileName);
        }

        try
        {
            var length = new FileInfo(path).Length;
            if (length > BattlespireLevelTable.MaximumBytes)
            {
                return BattlespireLevelTable.None(string.Create(CultureInfo.InvariantCulture,
                    $"{BattlespireLevelTable.FileName} is {length} bytes, more than the {BattlespireLevelTable.MaximumBytes} read"));
            }

            return BattlespireLevelTable.Parse(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return BattlespireLevelTable.None(BattlespireLevelTable.FileName + " does not read: " + error.Message);
        }
    }

    /// <summary>
    ///     Reads a loose level whole, bounded as the scene reader bounds a level (<see cref="Bs6SceneFormat.MaximumSourceBytes" />).
    /// </summary>
    /// <param name="path">The level's full path.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The file is larger than the bound.</exception>
    public static byte[] ReadLooseLevel(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var length = new FileInfo(path).Length;
        if (length > Bs6SceneFormat.MaximumSourceBytes)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{Path.GetFileName(path)} is {length} bytes, more than the scene reader's {Bs6SceneFormat.MaximumSourceBytes}"));
        }

        return File.ReadAllBytes(path);
    }

    private static bool FileOpensWithLevelTag(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> head = stackalloc byte[4];
            return stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length &&
                   OpensWithLevelTag(head);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? FindDirectory(string parent, string name)
    {
        var direct = Path.Combine(parent, name);
        if (Directory.Exists(direct))
        {
            return direct;
        }

        if (!Directory.Exists(parent))
        {
            return null;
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
        if (!Directory.Exists(directory))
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

using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The stable identities of the Brotherhood of Steel world catalog, each derived from a level's directory path, never
///     from enumeration order: <c>bos/level/data/c1/bar</c> is the level's entry, its document, its frame and its model key.
/// </summary>
/// <remarks>
///     The path is the level directory's tree path (<see cref="BosLevelDirectory.DirectoryPath" />: data root, chapter
///     directory and directory code), lower-cased: the PS2 tree spells it upper case (<c>DATA/C1/CRB_1A</c>) and the Xbox
///     tree lower case with mixed-case level directories (<c>resx/c1/CRB_1a</c>), and both discs are case-insensitive, so
///     one level has one identity however its tree spells it. The data root keeps a tree that holds both consoles' roots
///     unambiguous. The same path is what Explore's tree shows for the level's files, so a browsed level file maps to its
///     entry by name alone (<see cref="ForAsset" />).
/// </remarks>
internal static class BosLevelWorldIds
{
    /// <summary>The prefix of level entries, documents, frames and model keys.</summary>
    public const string LevelPrefix = "bos/level/";

    /// <summary>The prefix of the chapter groups (one per data root and chapter directory).</summary>
    public const string ChapterGroupPrefix = "bos.chapter/";

    /// <summary>The element identity of a level's composed geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    /// <summary>The extensions of the files that belong to one level and open it: the level file and the level clump.</summary>
    private static readonly string[] LevelExtensions = [".ddf", ".clp"];

    /// <summary>Virtual paths use backslashes; a path from elsewhere may use slashes.</summary>
    private static readonly char[] PathSeparators = ['\\', '/'];

    /// <summary>The identity of a level.</summary>
    /// <param name="level">The level directory.</param>
    /// <returns>The identity.</returns>
    public static string Level(BosLevelDirectory level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return LevelPrefix + Key(level.DirectoryPath);
    }

    /// <summary>The identity of a level's chapter group: its data root and chapter directory.</summary>
    /// <param name="level">The level directory.</param>
    /// <returns>The group identity.</returns>
    public static string ChapterGroup(BosLevelDirectory level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return ChapterGroupPrefix +
               Key(level.DataRoot.Length == 0 ? level.Chapter : string.Join('/', level.DataRoot, level.Chapter));
    }

    /// <summary>A tree path as an identity's key: <c>/</c> separators, no leading or trailing one, lower case.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The key.</returns>
    public static string Key(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Replace('\\', '/').Trim('/').ToLowerInvariant();
    }

    /// <summary>
    ///     The level a browsed file opens: a <c>&lt;code&gt;.DDF</c> or <c>&lt;code&gt;.CLP</c> inside a directory named
    ///     <c>&lt;code&gt;</c> under a chapter directory (the layout <c>&lt;root&gt;/&lt;chapter&gt;/&lt;code&gt;/</c> of
    ///     spec 1), without regard to case; null for anything else (ALL.DDF, a <c>_T</c> or <c>_S</c> clump, whose stem
    ///     names no level directory, a global clump).
    /// </summary>
    /// <param name="assetPath">The asset's virtual path, with either separator.</param>
    /// <returns>The identity, which the loaded catalog may or may not hold.</returns>
    public static string? ForAsset(string assetPath)
    {
        ArgumentNullException.ThrowIfNull(assetPath);
        var segments = assetPath.Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 3)
        {
            return null;
        }

        var name = segments[^1];
        var extension = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (stem.Length == 0 || !LevelExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase) ||
            !stem.Equals(segments[^2], StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return LevelPrefix + Key(string.Join('/', segments[..^1]));
    }
}

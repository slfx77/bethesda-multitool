using System.Globalization;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The stable identities of the Battlespire world catalog, each derived from a name or position the install itself keys
///     on, never from the order the host enumerates in: a level's upper-case file stem (the name LEVELS.TXT, BS6.BSA and the
///     loose <c>GAMEDATA\*.BS6</c> files use), a LEVELS.TXT line number, and a BS6.BSA directory position for an entry that
///     opens like a level but does not read.
/// </summary>
/// <remarks>
///     <para>
///         Entries: <c>battlespire/level/L1</c> (a level, a BS6.BSA entry or a loose file; the identity is also the level's
///         document, its frame's world identity and its model key), <c>battlespire/level/L1~1</c> (a second level of the same
///         name, which no retail install has), <c>battlespire/levels-txt/12</c> (one LEVELS.TXT line: a child of its level
///         when LEVELS.TXT names the level on more than one line, or a listing when the install lacks the level),
///         <c>battlespire/bs6-entry/2</c> (a BS6.BSA entry that opens with GNRL but does not read as a level, by its
///         directory position), <c>battlespire/loose-entry/NAME.BS6</c> (the same for a loose file) and
///         <c>battlespire/bs6-archive</c> (BS6.BSA itself when it does not open).
///     </para>
///     <para>
///         Groups: <c>battlespire.levels-txt</c> (the levels LEVELS.TXT names, in its line order) and
///         <c>battlespire.other-levels</c> (every other level and every entry that does not read).
///     </para>
/// </remarks>
internal static class BattlespireWorldIds
{
    /// <summary>The prefix of level entries, documents, frames and model keys.</summary>
    public const string LevelPrefix = "battlespire/level/";

    /// <summary>The prefix of LEVELS.TXT line entries.</summary>
    public const string RowPrefix = "battlespire/levels-txt/";

    /// <summary>The prefix of BS6.BSA entries that do not read as levels.</summary>
    public const string ArchiveEntryPrefix = "battlespire/bs6-entry/";

    /// <summary>The prefix of loose <c>.BS6</c> files that do not read as levels.</summary>
    public const string LooseEntryPrefix = "battlespire/loose-entry/";

    /// <summary>The listing of a BS6.BSA that does not open.</summary>
    public const string Archive = "battlespire/bs6-archive";

    /// <summary>The group of the levels LEVELS.TXT names.</summary>
    public const string TableGroup = "battlespire.levels-txt";

    /// <summary>The group of every other level and every entry that does not read.</summary>
    public const string OtherGroup = "battlespire.other-levels";

    private const char RepeatMark = '~';

    /// <summary>The identity of a level: its entry, document, frame and model key.</summary>
    /// <param name="stem">The level's file stem (any case).</param>
    /// <param name="repeat">0 for the first level of the name, k for the k-th later one.</param>
    /// <returns>The identity.</returns>
    public static string Level(string stem, int repeat = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        ArgumentOutOfRangeException.ThrowIfNegative(repeat);
        var identity = LevelPrefix + stem.ToUpperInvariant();
        return repeat == 0 ? identity : identity + RepeatMark + repeat.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The identity of one LEVELS.TXT line.</summary>
    /// <param name="line">The 1-based line number.</param>
    /// <returns>The identity.</returns>
    public static string Row(int line)
    {
        return RowPrefix + line.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The identity of a BS6.BSA entry that does not read as a level.</summary>
    /// <param name="index">The entry's position in the BS6.BSA directory.</param>
    /// <returns>The identity.</returns>
    public static string ArchiveEntry(int index)
    {
        return ArchiveEntryPrefix + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The identity of a loose <c>.BS6</c> file that does not read as a level.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <returns>The identity.</returns>
    public static string LooseEntry(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return LooseEntryPrefix + fileName.ToUpperInvariant();
    }

    /// <summary>The upper-case stem of a level file name, the level's identity.</summary>
    /// <param name="fileName">A file name without directories.</param>
    /// <returns>The stem.</returns>
    public static string Stem(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant();
    }
}

namespace BethesdaMultitool.Core.Worlds.OblivionMobile;

/// <summary>
///     The stable identities of the Oblivion mobile world catalog, each derived from a level's <c>.jtm</c> file stem, never
///     from enumeration order: <c>oblivion-mobile/level/l01_1</c> is the level's entry, its document and its frame.
/// </summary>
/// <remarks>
///     The stem is lower-cased, as <c>OblivionMobileRecordSource</c>'s name hash ignores case, so two spellings of one
///     file name are one level. Retail spells every <c>.jtm</c> in lower case, so the key equals the stem on all 17 retail
///     levels.
/// </remarks>
internal static class OblivionMobileWorldIds
{
    /// <summary>The prefix of level entries, documents and frames.</summary>
    public const string LevelPrefix = "oblivion-mobile/level/";

    /// <summary>The one root group: every level.</summary>
    public const string LevelsGroup = "oblivion-mobile.levels";

    /// <summary>The identity of a level.</summary>
    /// <param name="stem">The level's <c>.jtm</c> file stem (any case).</param>
    /// <returns>The identity.</returns>
    public static string Level(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return LevelPrefix + Key(stem);
    }

    /// <summary>The lower-case key of a stem, the part of the identity after the prefix.</summary>
    /// <param name="stem">The stem.</param>
    /// <returns>The key.</returns>
    public static string Key(string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stem);
        return stem.ToLowerInvariant();
    }
}

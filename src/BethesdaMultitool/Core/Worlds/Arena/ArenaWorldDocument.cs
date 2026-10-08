namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>Where an Arena world document comes from.</summary>
internal enum ArenaWorldDocumentKind
{
    /// <summary>One level of a <c>.MIF</c> map, loose or in GLOBAL.BSA.</summary>
    MifLevel,

    /// <summary>One <c>.RMD</c> wilderness chunk, loose or in GLOBAL.BSA.</summary>
    RmdChunk,

    /// <summary>A CITYDATA city generated as the game generates it (<c>ArenaWorldGenerator.GenerateCity</c>).</summary>
    City,

    /// <summary>The 2 x 2 chunk wilderness window around a generated city (<c>ArenaWorldGenerator.WildernessLevel</c>).</summary>
    Wilderness
}

/// <summary>One map and scene the Arena world source can build: a map level, a wilderness chunk, a city or a window.</summary>
/// <param name="Id">
///     The document identity (<see cref="ArenaWorldIds" />): the frame's world identity and the scene's model key.
/// </param>
/// <param name="Kind">Where the document comes from.</param>
/// <param name="Label">The display label.</param>
/// <param name="FileName">The map or chunk file name as the library reads it, or null for a generated document.</param>
/// <param name="LevelIndex">The level's index in its map file (0 for every other kind).</param>
/// <param name="Province">The CITYDATA province of a generated document, or -1.</param>
/// <param name="Local">The CITYDATA local slot of a generated document, or -1.</param>
internal sealed record ArenaWorldDocument(
    string Id,
    ArenaWorldDocumentKind Kind,
    string Label,
    string? FileName,
    int LevelIndex,
    int Province,
    int Local)
{
    /// <summary>A map level.</summary>
    /// <param name="fileName">The map's file name.</param>
    /// <param name="level">The level's index.</param>
    /// <param name="label">The display label.</param>
    /// <returns>The document.</returns>
    public static ArenaWorldDocument ForMifLevel(string fileName, int level, string label)
    {
        return new ArenaWorldDocument(ArenaWorldIds.MifLevel(fileName, level), ArenaWorldDocumentKind.MifLevel, label,
            fileName, level, -1, -1);
    }

    /// <summary>A wilderness chunk.</summary>
    /// <param name="fileName">The chunk's file name.</param>
    /// <returns>The document.</returns>
    public static ArenaWorldDocument ForRmd(string fileName)
    {
        return new ArenaWorldDocument(ArenaWorldIds.Rmd(fileName), ArenaWorldDocumentKind.RmdChunk,
            Path.GetFileNameWithoutExtension(fileName).ToUpperInvariant(), fileName, 0, -1, -1);
    }

    /// <summary>A generated city.</summary>
    /// <param name="province">The province.</param>
    /// <param name="local">The local slot.</param>
    /// <param name="label">The city's name.</param>
    /// <returns>The document.</returns>
    public static ArenaWorldDocument ForCity(int province, int local, string label)
    {
        return new ArenaWorldDocument(ArenaWorldIds.City(province, local), ArenaWorldDocumentKind.City, label, null, 0,
            province, local);
    }

    /// <summary>A generated wilderness window at the corner the game opens on leaving a city.</summary>
    /// <param name="province">The city's province.</param>
    /// <param name="local">The city's local slot.</param>
    /// <param name="label">The display label.</param>
    /// <returns>The document.</returns>
    public static ArenaWorldDocument ForWilderness(int province, int local, string label)
    {
        return new ArenaWorldDocument(
            ArenaWorldIds.Wilderness(province, local, ArenaWorldSource.WildernessCorner,
                ArenaWorldSource.WildernessCorner),
            ArenaWorldDocumentKind.Wilderness, label, null, 0, province, local);
    }
}

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Document">The document the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record ArenaWorldTarget(string EntryId, ArenaWorldDocument? Document, string? UnavailableReason);

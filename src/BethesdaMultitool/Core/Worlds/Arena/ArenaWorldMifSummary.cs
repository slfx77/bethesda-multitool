using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>What the catalog knows about one level of a map before any plane is decoded.</summary>
/// <param name="Index">The level's index in its file.</param>
/// <param name="Name">The NAME chunk, or null.</param>
/// <param name="Info">The INFO chunk (the .INF the level names), or null.</param>
internal sealed record ArenaWorldMifLevelSummary(int Index, string? Name, string? Info)
{
    /// <summary>
    ///     True when the level names its own .INF: an interior, by the rule the scene readers apply
    ///     (<see cref="ArenaLevelLibrary.KindOf" />).
    /// </summary>
    public bool IsInterior => !string.IsNullOrWhiteSpace(Info);
}

/// <summary>
///     One map as the catalog lists it, from the scene reader's structure walk (<see cref="ArenaMifSceneSource.Walk" />), which
///     decodes no plane: its size, the level the player enters on, and each level's NAME and INFO.
/// </summary>
/// <param name="FileName">The file name as the library reads it.</param>
/// <param name="Residency">Where the file lives.</param>
/// <param name="Width">The header's width in voxels.</param>
/// <param name="Depth">The header's depth in voxels.</param>
/// <param name="StartingLevel">The header's starting level (MHDR +18), as stored.</param>
/// <param name="Levels">The levels, in file order.</param>
/// <param name="Refusal">Why the map cannot be read, or null when it can.</param>
internal sealed record ArenaWorldMifSummary(
    string FileName,
    ArenaDataFileResidency Residency,
    int Width,
    int Depth,
    int StartingLevel,
    IReadOnlyList<ArenaWorldMifLevelSummary> Levels,
    string? Refusal)
{
    /// <summary>
    ///     The offset of the starting-level byte in the MHDR payload: the byte <see cref="ArenaMifFile.StartingLevelIndex" />
    ///     is parsed from, which the game's loader (0000:E8C9) copies with the rest of the header.
    /// </summary>
    public const int StartingLevelOffset = 18;

    /// <summary>
    ///     The level the map opens on: the starting level clamped into the levels the file carries, the rule
    ///     <see cref="ArenaLevelPreview.PreviewLevelIndex" /> states for the 2D and 3D panes.
    /// </summary>
    public int PreviewLevel => Levels.Count == 0 ? 0 : Math.Clamp(StartingLevel, 0, Levels.Count - 1);

    /// <summary>True when the map can be read.</summary>
    public bool IsReadable => Refusal is null && Levels.Count > 0;

    /// <summary>Summarizes a map's bytes.</summary>
    /// <param name="fileName">The file name.</param>
    /// <param name="residency">Where the file lives.</param>
    /// <param name="bytes">The whole file, or null when it could not be read.</param>
    /// <param name="unreadableReason">Why the bytes are null, when they are.</param>
    /// <returns>The summary; a refused map carries its reason and no level.</returns>
    public static ArenaWorldMifSummary Read(string fileName, ArenaDataFileResidency residency, byte[]? bytes,
        string? unreadableReason = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (bytes is null)
        {
            return Refused(fileName, residency, unreadableReason ?? "the file could not be read");
        }

        var walk = ArenaMifSceneSource.Walk(bytes);
        if (walk is null)
        {
            return Refused(fileName, residency, "it does not open with an MHDR header the Arena map parser accepts");
        }

        if (ArenaMifSceneSource.Refusal(walk) is { } refusal)
        {
            return Refused(fileName, residency, refusal);
        }

        var names = new string?[walk.Levels];
        var infos = new string?[walk.Levels];
        foreach (var chunk in walk.Chunks)
        {
            if (chunk.Level < 0 || chunk.Level >= walk.Levels)
            {
                continue;
            }

            if (string.Equals(chunk.Tag, "NAME", StringComparison.Ordinal))
            {
                names[chunk.Level] = Text(bytes, chunk);
            }
            else if (string.Equals(chunk.Tag, "INFO", StringComparison.Ordinal))
            {
                infos[chunk.Level] = Text(bytes, chunk);
            }
        }

        var levels = new ArenaWorldMifLevelSummary[walk.Levels];
        for (var index = 0; index < levels.Length; index++)
        {
            levels[index] = new ArenaWorldMifLevelSummary(index, names[index], infos[index]);
        }

        return new ArenaWorldMifSummary(fileName, residency, walk.Width, walk.Depth,
            bytes[ArenaMifSceneSource.ChunkHeaderBytes + StartingLevelOffset], levels, null);
    }

    private static ArenaWorldMifSummary Refused(string fileName, ArenaDataFileResidency residency, string reason)
    {
        return new ArenaWorldMifSummary(fileName, residency, 0, 0, 0, [], reason);
    }

    /// <summary>A NAME or INFO payload up to its first NUL, Latin-1, as <c>ArenaMifLevel</c> reads it.</summary>
    private static string Text(byte[] bytes, ArenaSceneChunk chunk)
    {
        var start = chunk.Offset + ArenaMifSceneSource.ChunkHeaderBytes;
        if (start >= bytes.Length)
        {
            return string.Empty;
        }

        var payload = bytes.AsSpan(start, Math.Min(chunk.Length, bytes.Length - start));
        var end = payload.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? payload : payload[..end]);
    }
}

using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     One loaded Battlespire level, the input of both of its views: its catalog summary, BMT's <see cref="Bs6File" /> parse,
///     the scene reader's chunk locations (<see cref="Bs6SceneLevel" />, when the GNRL chunk spans the level), per FLAD the
///     marker test GAME.EXE's loader matches (<see cref="Bs6FlatRules.MarkerRuleOf" />), and the marker its LoadMap starts
///     the player at (<see cref="Bs6StartMarker" />).
/// </summary>
/// <param name="Summary">The catalog summary.</param>
/// <param name="File">The parsed level.</param>
/// <param name="Scene">The located chunks, or null for a level the scene reader declines.</param>
/// <param name="FlatRules">Per FLAD, the marker test it matches, or null for a FLAD GAME.EXE draws.</param>
/// <param name="StartMarker">
///     The FLAD GAME.EXE's loader leaves at [0x3C338C] (the first start marker, or the FLAD a STRU record of kind 0x65
///     names), or null when it leaves none.
/// </param>
internal sealed record BattlespireWorldLevel(
    BattlespireWorldLevelSummary Summary,
    Bs6File File,
    Bs6SceneLevel? Scene,
    IReadOnlyList<Bs6FlatMarkerRule?> FlatRules,
    Bs6StartMarker? StartMarker)
{
    /// <summary>The level's document identity.</summary>
    public string DocumentId => Summary.DocumentId;

    /// <summary>Parses a summarized level again (the catalog keeps only its bytes and counts).</summary>
    /// <param name="summary">The level.</param>
    /// <returns>The loaded level.</returns>
    /// <exception cref="InvalidDataException">The bytes no longer read (they do not change after the catalog reads them).</exception>
    public static BattlespireWorldLevel Load(BattlespireWorldLevelSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var scene = summary.SpansLevel ? Bs6SceneLevel.Parse(summary.Bytes, summary.FileName) : null;
        var file = scene?.File ?? Bs6File.Parse(summary.Bytes, summary.FileName);
        var rules = new Bs6FlatMarkerRule?[file.Flats.Count];
        for (var k = 0; k < rules.Length; k++)
        {
            rules[k] = Bs6FlatRules.MarkerRuleOf(file.Flats[k].FileName);
        }

        return new BattlespireWorldLevel(summary, file, scene, rules, Bs6StartMarker.Find(file));
    }

    /// <summary>The first FLAD, in FLAS order, whose marker test is a kind, or -1.</summary>
    /// <param name="kind">The test's name, such as <c>start</c>.</param>
    /// <returns>The FLAD ordinal, or -1.</returns>
    public int FirstMarker(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        for (var k = 0; k < FlatRules.Count; k++)
        {
            if (FlatRules[k] is { } rule && string.Equals(rule.Name, kind, StringComparison.Ordinal))
            {
                return k;
            }
        }

        return -1;
    }

    /// <summary>
    ///     A row's chunk as the scene's census names it (<c>chunk@6699</c>, the header's byte offset in the level), or null
    ///     when the level's chunks are not located.
    /// </summary>
    /// <param name="group">The tag of the row's chunk: OBJD, LITD or FLAD.</param>
    /// <param name="ordinal">The row's ordinal in its group.</param>
    /// <returns>The chunk identity, or null.</returns>
    public string? ChunkOf(string group, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (Scene is not { } scene)
        {
            return null;
        }

        var chunks = group switch
        {
            "OBJD" => scene.ObjectChunks,
            "LITD" => scene.LightChunks,
            "FLAD" => scene.FlatChunks,
            _ => null
        };
        return chunks is not null && ordinal >= 0 && ordinal < chunks.Count ? scene.Chunks[chunks[ordinal]].Identity : null;
    }
}

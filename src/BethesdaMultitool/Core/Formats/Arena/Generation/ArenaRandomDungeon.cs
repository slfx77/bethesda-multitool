namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     A random dungeon as ACD.EXE generates it: its layout (seed, level count, base seed, stairs), every level's planes
///     and lists, and the chunk file it was built from. Produced by <see cref="ArenaRandomDungeonGenerator.Generate" />; the
///     same seed and chunk file always yield the same dungeon, since every seed is static data (the game regenerates it on
///     each visit).
/// </summary>
internal sealed class ArenaRandomDungeon
{
    /// <summary>Assembles a result; see <see cref="ArenaRandomDungeonGenerator.Generate" />.</summary>
    public ArenaRandomDungeon(ArenaRandomDungeonLayout layout, IReadOnlyList<ArenaRandomDungeonLevel> levels,
        bool isQuestTarget, ArenaRandomDungeonChunks source)
    {
        Layout = layout;
        Levels = levels;
        IsQuestTarget = isQuestTarget;
        Source = source;
    }

    /// <summary>The seed, level count, base seed and stairs.</summary>
    public ArenaRandomDungeonLayout Layout { get; }

    /// <summary>The levels, level 0 first.</summary>
    public IReadOnlyList<ArenaRandomDungeonLevel> Levels { get; }

    /// <summary>Whether the dungeon was generated as the active main-quest target (<see cref="ArenaRandomDungeonQuestTarget" />).</summary>
    public bool IsQuestTarget { get; }

    /// <summary>
    ///     The chunk file: its name, SHA-256 (48d36718... for the retail loose file) and residency (loose, or the GLOBAL.BSA
    ///     fallback the game takes when the install has no loose file).
    /// </summary>
    public ArenaRandomDungeonChunks Source { get; }

    /// <summary>The player's start on level 0 (0000:2978): the center of the voxel south of the up stair.</summary>
    public ArenaMifStartPoint Start => Layout.Arrival(0);
}

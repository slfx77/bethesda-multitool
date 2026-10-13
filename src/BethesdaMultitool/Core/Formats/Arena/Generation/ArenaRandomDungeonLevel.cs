namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     One level of a random dungeon as 0000:299F assembles it, in the form a parsed .MIF level takes
///     (<see cref="ToMifLevel" />), so the 2D map, the scene readers and the walk collision read it unchanged.
/// </summary>
internal sealed class ArenaRandomDungeonLevel
{
    /// <summary>Assembles a result; see <see cref="ArenaRandomDungeonGenerator.BuildLevel" />.</summary>
    public ArenaRandomDungeonLevel(
        int index,
        ArenaRandomDungeonPicks picks,
        ArenaLevelPlanes planes,
        IReadOnlyList<ArenaMifTarget> targets,
        IReadOnlyList<ArenaMifTrigger> triggers,
        IReadOnlyList<ArenaMifLock> locks,
        (int Column, int Row) upStair,
        (int Column, int Row)? downStair,
        ArenaRandomDungeonQuestChest? questChest)
    {
        Index = index;
        Picks = picks;
        Planes = planes;
        Targets = targets;
        Triggers = triggers;
        Locks = locks;
        UpStair = upStair;
        DownStair = downStair;
        QuestChest = questChest;
    }

    /// <summary>The level, 0 being the one the player enters on.</summary>
    public int Index { get; }

    /// <summary>The tileset and chunks the level was built from.</summary>
    public ArenaRandomDungeonPicks Picks { get; }

    /// <summary>
    ///     The planes in file convention (FLOR without the frame addend DGROUP:9030), width x depth, row-major: FLOR and
    ///     MAP1 as the chunks put them with the stairs and the border ring in MAP1, and no MAP2 (an empty array; the level
    ///     loader writes none, so the interior ceiling is drawn).
    /// </summary>
    public ArenaLevelPlanes Planes { get; }

    /// <summary>The TARG list: every accepted chunk's entries plus its chunk offset, at most 64 (0000:2AF5..0000:2B2C).</summary>
    public IReadOnlyList<ArenaMifTarget> Targets { get; }

    /// <summary>
    ///     The TRIG list: every chunk's entries NOT offset by the chunk (0000:2B2F..0000:2B67), as the game keeps them; its
    ///     matcher 0000:D39B compares the player's absolute voxel, so a trigger fires at its chunk-local voxel in the level's
    ///     first chunk (a game quirk, kept).
    /// </summary>
    public IReadOnlyList<ArenaMifTrigger> Triggers { get; }

    /// <summary>The LOCK list, every chunk's entries not offset (0000:2A97..0000:2AD5); RANDOM1.MIF has none.</summary>
    public IReadOnlyList<ArenaMifLock> Locks { get; }

    /// <summary>The up stair's voxel (MAP1 0x1D1D, *LEVELUP).</summary>
    public (int Column, int Row) UpStair { get; }

    /// <summary>The down stair's voxel (MAP1 0x1C1C, *LEVELDOWN), or null on the last level.</summary>
    public (int Column, int Row)? DownStair { get; }

    /// <summary>The quest chest, on the last level of a main-quest target only; null otherwise.</summary>
    public ArenaRandomDungeonQuestChest? QuestChest { get; }

    /// <summary>The level as a parsed .MIF level: its planes, RD1.INF as its INFO, and its LOCK, TRIG and TARG lists.</summary>
    /// <returns>The level.</returns>
    public ArenaMifLevel ToMifLevel()
    {
        return ArenaMifLevel.Create(ArenaRandomDungeonGenerator.InfName, Planes, Locks, Triggers, Targets);
    }
}

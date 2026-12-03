using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     One loaded Daggerfall dungeon, the input of both of its views: its place's name, where its record came from, its
///     record as the dungeon scene reader parses it (a MAPS.BSA record, or a 1995 demo's MAPDITEM record carried by
///     <see cref="DaggerfallDungeonRecord.TryFromDemo1995" />), and its block table resolved exactly as the reader
///     resolves it (<see cref="DaggerfallSceneBlocks.Place" /> through the same classic companions), so the 2D map
///     draws the blocks and objects the 3D scene places.
/// </summary>
/// <param name="Document">The dungeon document.</param>
/// <param name="PlaceName">The name the inspection titles the dungeon with (retail: its location's).</param>
/// <param name="RecordSource">
///     Where the record came from, as the inspection names it (<c>MAPS.BSA Region/Name</c>; a 1995 demo's
///     <c>MAPDITEM.058 dungeon 0</c>).
/// </param>
/// <param name="BlockSource">
///     What the blocks resolve in (<c>BLOCKS.BSA</c>; a 1995 demo's <c>loose RDB files</c>).
/// </param>
/// <param name="Record">The parsed record.</param>
/// <param name="Blocks">The used slots, their resolutions and the placed blocks.</param>
internal sealed record DaggerfallDungeonLevel(
    DaggerfallWorldDocument Document,
    string PlaceName,
    string RecordSource,
    string BlockSource,
    DaggerfallDungeonRecord Record,
    DaggerfallSceneDungeonBlocks Blocks)
{
    /// <summary>The slot whose start flag is set, or null when none is (every retail dungeon has exactly one).</summary>
    public DaggerfallSceneDungeonSlot? StartSlot => Blocks.Slots.FirstOrDefault(static slot => slot.Cell.IsStartingBlock);

    /// <summary>Every used slot's block grid cell.</summary>
    public IEnumerable<(int X, int Z)> Cells => Blocks.Slots.Select(static slot => ((int)slot.Cell.X, (int)slot.Cell.Z));

    /// <summary>The block a slot resolved to, or null.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The parsed block, or null.</returns>
    public static DaggerfallSceneBlock? BlockOf(DaggerfallSceneDungeonSlot slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        return slot.Resolution?.Block;
    }
}

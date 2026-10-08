using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     One loaded Daggerfall dungeon, the input of both of its views: its location, its MAPS.BSA record as the dungeon scene
///     reader parses it, and its block table resolved exactly as the reader resolves it
///     (<see cref="DaggerfallSceneBlocks.Place" /> through the same classic companions), so the 2D map draws the blocks
///     and objects the 3D scene places.
/// </summary>
/// <param name="Document">The dungeon document.</param>
/// <param name="Region">The location's region.</param>
/// <param name="Location">The location.</param>
/// <param name="RecordPath">The record's path in the MAPS.BSA dungeon container (<c>Region/Name</c>).</param>
/// <param name="Record">The parsed record.</param>
/// <param name="Blocks">The used slots, their resolutions and the placed blocks.</param>
internal sealed record DaggerfallDungeonLevel(
    DaggerfallWorldDocument Document,
    DaggerfallRegion Region,
    DaggerfallLocation Location,
    string RecordPath,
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

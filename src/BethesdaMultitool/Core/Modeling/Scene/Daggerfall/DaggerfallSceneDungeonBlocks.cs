namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>A dungeon's block table as the scene resolved it (<see cref="DaggerfallSceneBlocks.Place" />).</summary>
/// <param name="Slots">Every used slot, in table order.</param>
/// <param name="Resolutions">Every distinct block name, in first-use order.</param>
/// <param name="Placed">Every used slot whose block resolved, placed at its grid cell, in table order.</param>
internal sealed record DaggerfallSceneDungeonBlocks(
    IReadOnlyList<DaggerfallSceneDungeonSlot> Slots,
    IReadOnlyList<DaggerfallSceneBlockResolution> Resolutions,
    IReadOnlyList<DaggerfallScenePlacedBlock> Placed);

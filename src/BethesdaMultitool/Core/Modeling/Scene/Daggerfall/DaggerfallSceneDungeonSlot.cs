using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>One used slot of a dungeon's block table as the scene resolved it (<see cref="DaggerfallSceneBlocks.Place" />).</summary>
/// <param name="Slot">The slot's index in the table.</param>
/// <param name="Cell">The slot's grid cell, block number, family index and start flag.</param>
/// <param name="Name">The block name the slot resolves to, or null when its family index names no letter.</param>
/// <param name="Resolution">The block's resolution (shared by every slot naming it), or null when there is no name.</param>
internal sealed record DaggerfallSceneDungeonSlot(
    int Slot,
    DaggerfallDungeonBlock Cell,
    string? Name,
    DaggerfallSceneBlockResolution? Resolution);

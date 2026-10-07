using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>One block name a dungeon's slots use, as the scene resolved it (<see cref="DaggerfallSceneBlocks" />).</summary>
/// <param name="Name">The block's entry name (for example <c>S0000999.RDB</c>).</param>
/// <param name="Item">The companion occurrence that answered, or null.</param>
/// <param name="Block">The parsed block, or null.</param>
/// <param name="Reason">Why the block is unresolved, or null.</param>
internal sealed record DaggerfallSceneBlockResolution(
    string Name,
    ModelSourceItem? Item,
    DaggerfallSceneBlock? Block,
    string? Reason)
{
    /// <summary>Whether the name resolved to a parsed block.</summary>
    public bool IsResolved => Block is not null;
}

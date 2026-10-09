using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The ground an RMB scene draws (<see cref="DaggerfallRmbSceneGround" />): one document holding, per placed block, a
///     node of that block's ground tiles, or why nothing is drawn.
/// </summary>
/// <param name="Document">The ground document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, which the composer places, or null.</param>
/// <param name="DrawnBlocks">The distinct blocks whose tiles the document draws.</param>
/// <param name="DrawnTiles">The tiles drawn, over every placed block.</param>
/// <param name="TerrainTiles">The tiles left to the generated terrain (0xFF, or a record of 56 or more), over every placed block.</param>
/// <param name="Reason">Why the ground is not drawn although tiles name records, or null.</param>
internal sealed record DaggerfallRmbSceneGroundResult(
    ModelDocument? Document,
    ModelDocument? Placement,
    IReadOnlySet<DaggerfallRmbSceneBlock> DrawnBlocks,
    int DrawnTiles,
    int TerrainTiles,
    string? Reason)
{
    /// <summary>Whether a block's ground tiles are drawn.</summary>
    /// <param name="block">A placed block.</param>
    /// <returns>True when the document holds the block's tiles.</returns>
    public bool Draws(DaggerfallRmbSceneBlock block)
    {
        return Placement is not null && DrawnBlocks.Contains(block);
    }
}

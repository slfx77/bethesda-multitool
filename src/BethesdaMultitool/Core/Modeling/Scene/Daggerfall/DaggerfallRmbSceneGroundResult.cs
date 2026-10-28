using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The ground an RMB scene draws (<see cref="DaggerfallRmbSceneGround" />): one document holding, per placed block, a
///     node of that block's ground tiles, or why nothing is drawn.
/// </summary>
/// <param name="Document">The ground document (native rows and diagnostics included), or null.</param>
/// <param name="Placement">The document without native rows and diagnostics, which the composer places, or null.</param>
/// <param name="DrawnBlocks">
///     The distinct blocks whose tiles the document draws, each with whether its ground is stamped one row south
///     (<see cref="DaggerfallRmbSceneGround.ShiftsGround" />): one block placed both ways is drawn by two meshes.
/// </param>
/// <param name="DrawnTiles">The tiles drawn, over every placed block's stamped map window.</param>
/// <param name="TerrainTiles">
///     The tiles of the placed blocks' map windows left to the generated terrain (0xFF, a record of 56 or more, or the
///     first row of a shifted block), over every placed block.
/// </param>
/// <param name="Reason">Why the ground is not drawn although tiles name records, or null.</param>
internal sealed record DaggerfallRmbSceneGroundResult(
    ModelDocument? Document,
    ModelDocument? Placement,
    IReadOnlySet<(DaggerfallRmbSceneBlock Block, bool Shifted)> DrawnBlocks,
    int DrawnTiles,
    int TerrainTiles,
    string? Reason)
{
    /// <summary>
    ///     The ground of an objects-only read (<see cref="DaggerfallRmbSceneInputs.ObjectsOnly" />): no document, no
    ///     placement, no counts and no reason, because the ground is not this scene's to draw (a Daggerfall wilderness draws
    ///     the stamped ground from its terrain).
    /// </summary>
    public static DaggerfallRmbSceneGroundResult None { get; } =
        new(null, null, new HashSet<(DaggerfallRmbSceneBlock Block, bool Shifted)>(), 0, 0, null) { ObjectsOnly = true };

    /// <summary>Whether this is the ground of an objects-only read (<see cref="None" />).</summary>
    public bool ObjectsOnly { get; init; }

    /// <summary>Whether a placed block's ground tiles are drawn.</summary>
    /// <param name="placed">A placed block.</param>
    /// <returns>True when the document holds the block's tiles under the placement's ground shift.</returns>
    public bool Draws(DaggerfallRmbScenePlacedBlock placed)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return Placement is not null && DrawnBlocks.Contains((placed.Block, placed.GroundShifted));
    }
}

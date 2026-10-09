using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>A Daggerfall scene's inputs to the shared read (<see cref="DaggerfallSceneReading" />), beside the read context.</summary>
/// <param name="FormatId">The reader's format id.</param>
/// <param name="Name">The scene's display name.</param>
/// <param name="Sha256">The source's SHA-256.</param>
/// <param name="Placed">Every placed block.</param>
/// <param name="BlocksAreTheSource">True when the one block is the item itself (its bytes are not counted twice).</param>
/// <param name="BlockOccurrences">Each distinct block's occurrence (the companion that served it); absent means the item.</param>
internal sealed record DaggerfallSceneInputs(
    string FormatId,
    string Name,
    string Sha256,
    IReadOnlyList<DaggerfallScenePlacedBlock> Placed,
    bool BlocksAreTheSource,
    IReadOnlyDictionary<DaggerfallSceneBlock, ModelSourceItem> BlockOccurrences)
{
    /// <summary>
    ///     The object serials of a dungeon's placed blocks (<see cref="DaggerfallDungeonSerials" />), or null for a block read
    ///     alone, which has no root serial or counters of its own.
    /// </summary>
    public DaggerfallDungeonSerials? Serials { get; init; }

    /// <summary>
    ///     The texture context the scene's meshes are read in (B5, <see cref="DaggerfallTextureVariants" />): a dungeon's own
    ///     (its climate and table); by default the context of a block read alone
    ///     (<see cref="DaggerfallTextureVariants.DungeonBlockAlone" />).
    /// </summary>
    public DaggerfallTextureVariants TextureVariants { get; init; } = DaggerfallTextureVariants.DungeonBlockAlone;
}

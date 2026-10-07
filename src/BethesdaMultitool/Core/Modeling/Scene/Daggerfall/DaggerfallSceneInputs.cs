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
    IReadOnlyDictionary<DaggerfallSceneBlock, ModelSourceItem> BlockOccurrences);

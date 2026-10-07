namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What the memory pre-pass reads from a Daggerfall scene's blocks alone (<see cref="DaggerfallSceneMemory" />): the
///     counts the item's estimate is computed from, each an upper bound on what the read loads.
/// </summary>
/// <param name="Blocks">Distinct block records the scene reads (1 for a block read alone).</param>
/// <param name="BlockBytes">The summed length of those records.</param>
/// <param name="DistinctMeshes">Distinct numbered ARCH3D ids the model objects name through their reference slots.</param>
/// <param name="DistinctFlatArchives">Distinct TEXTURE.nnn files the flats name.</param>
/// <param name="DistinctFlatRecords">Distinct (archive, record) sprites the flats name.</param>
/// <param name="Placements">Model objects with a numbered id plus flat objects, over every placed slot.</param>
internal sealed record DaggerfallScenePrePass(
    int Blocks,
    long BlockBytes,
    int DistinctMeshes,
    int DistinctFlatArchives,
    int DistinctFlatRecords,
    int Placements);

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     What the memory pre-pass reads from a level's mesh list, placements and flats alone (<see cref="Bs6SceneMemory" />):
///     the counts the item's estimate is computed from, each an upper bound on what the read loads.
/// </summary>
/// <param name="DistinctMeshes">Distinct LFIL names (case-insensitive) that an in-range placement uses.</param>
/// <param name="DistinctSprites">Distinct non-empty FILN names of the flats.</param>
/// <param name="Placements">OBJD placements whose IDFI indexes the mesh list.</param>
/// <param name="Flats">FLAD flats that name a sprite.</param>
internal sealed record Bs6ScenePrePass(int DistinctMeshes, int DistinctSprites, int Placements, int Flats);

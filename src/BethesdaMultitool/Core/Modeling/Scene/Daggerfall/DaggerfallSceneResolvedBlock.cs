namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One placed block with every object's resolution (<see cref="DaggerfallSceneReading" />), indexed by the object's
///     ordinal (<see cref="DaggerfallSceneObject.Ordinal" />).
/// </summary>
/// <param name="Placed">The placed block.</param>
/// <param name="Meshes">Per object: the mesh of a model whose slot names a numbered id, else null.</param>
/// <param name="Flats">Per object: the sprite of a flat, else null.</param>
/// <param name="SlotReasons">Per object: why a model's slot names no numbered id, else null.</param>
internal sealed record DaggerfallSceneResolvedBlock(
    DaggerfallScenePlacedBlock Placed,
    IReadOnlyList<DaggerfallSceneMesh?> Meshes,
    IReadOnlyList<DaggerfallSceneFlat?> Flats,
    IReadOnlyList<string?> SlotReasons)
{
    /// <summary>Whether the object at an ordinal is placed (a resolved mesh or sprite).</summary>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns>True when the object is placed.</returns>
    public bool IsPlaced(int ordinal)
    {
        return Meshes[ordinal] is { IsResolved: true } || Flats[ordinal] is { IsResolved: true };
    }
}

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One placed block with every object's resolution (<see cref="DaggerfallSceneReading" />), indexed by the object's
///     ordinal (<see cref="DaggerfallSceneObject.Ordinal" />).
/// </summary>
/// <param name="Placed">The placed block.</param>
/// <param name="Meshes">Per object: the mesh of a model FALL.EXE keeps whose slot names a numbered id, else null.</param>
/// <param name="Flats">Per object: the sprite of a flat, else null.</param>
/// <param name="SlotReasons">Per object: why a model's slot names no numbered id, else null.</param>
internal sealed record DaggerfallSceneResolvedBlock(
    DaggerfallScenePlacedBlock Placed,
    IReadOnlyList<DaggerfallSceneMesh?> Meshes,
    IReadOnlyList<DaggerfallSceneFlat?> Flats,
    IReadOnlyList<string?> SlotReasons)
{
    /// <summary>
    ///     Per object: the mesh of a model FALL.EXE does not keep (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />:
    ///     in a list it never loads, or deleted off the dungeon's grid origin) whose slot names a numbered id, placed only in
    ///     the default-off <c>scene.editor</c> layer set (owner ruling 2026-10-14), else null; empty when nothing was
    ///     resolved for that set.
    /// </summary>
    public IReadOnlyList<DaggerfallSceneMesh?> EditorMeshes { get; init; } = [];

    /// <summary>Whether the object at an ordinal is placed (a resolved mesh or sprite).</summary>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns>True when the object is placed.</returns>
    public bool IsPlaced(int ordinal)
    {
        return Meshes[ordinal] is { IsResolved: true } || Flats[ordinal] is { IsResolved: true };
    }

    /// <summary>The editor-layer mesh of the object at an ordinal (<see cref="EditorMeshes" />), or null.</summary>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns>The mesh, or null.</returns>
    public DaggerfallSceneMesh? EditorMesh(int ordinal)
    {
        return ordinal >= 0 && ordinal < EditorMeshes.Count ? EditorMeshes[ordinal] : null;
    }

    /// <summary>
    ///     Whether the object at an ordinal is placed in the default-off <c>scene.editor</c> layer set: a model FALL.EXE does
    ///     not keep, whose editor-layer mesh resolved.
    /// </summary>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns>True when the object has an editor-layer placement.</returns>
    public bool IsPlacedInEditorLayer(int ordinal)
    {
        return EditorMesh(ordinal) is { IsResolved: true };
    }

    /// <summary>
    ///     Why a model FALL.EXE does not keep (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />) has no placement in
    ///     the default-off <c>scene.editor</c> layer set (<see cref="IsPlacedInEditorLayer" /> false): its slot names no
    ///     numbered id, or its mesh does not resolve. Null for a model placed there and for every other object.
    /// </summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>The reason, or null.</returns>
    public string? EditorFailure(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Object.Model is not { } model || !Placed.IsEditorModel(entry) || IsPlacedInEditorLayer(entry.Ordinal))
        {
            return null;
        }

        if (EditorMesh(entry.Ordinal) is { } mesh)
        {
            return mesh.Reason ?? "its mesh resolves to no placeable document";
        }

        return Placed.Block.ModelId(model, out var reason) is null
            ? reason
            : "its mesh was not resolved for the editor layer set";
    }

    /// <summary>
    ///     Why FALL.EXE does not keep an object of this placement (<see cref="DaggerfallScenePlacedBlock.NotKeptReason" />),
    ///     with, for a model the editor layer set could not place, why it has no placement there
    ///     (<see cref="EditorFailure" />); null when the game keeps the object.
    /// </summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>The reason, or null.</returns>
    public string? NotKeptReason(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Placed.NotKeptReason(entry) is not { } reason)
        {
            return null;
        }

        return EditorFailure(entry) is { } failure ? reason + "; it has no editor-layer placement: " + failure : reason;
    }
}

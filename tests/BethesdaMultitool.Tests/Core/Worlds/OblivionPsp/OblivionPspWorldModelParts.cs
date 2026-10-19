using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The render world's share of a zone's model document, which also holds the zone's placed objects
///     (<see cref="OblivionPspWorldModelBuilder" />): the world mesh is node 0's, the world materials come first
///     (index-aligned with the world's material list) and so do their images, and the world's diagnostics carry the
///     <c>bmt.oblivionpsp.world.</c> codes.
/// </summary>
internal static class OblivionPspWorldModelParts
{
    /// <summary>The code prefix of the render world's diagnostics.</summary>
    public const string WorldCodePrefix = "bmt.oblivionpsp.world.";

    /// <summary>The render world's mesh, or null when the world draws no triangle.</summary>
    /// <param name="model">The zone's model.</param>
    /// <returns>The mesh, or null.</returns>
    public static SceneMesh? WorldMesh(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Nodes[OblivionPspWorldModelBuilder.WorldNode].MeshIndex is { } index ? model.Meshes[index] : null;
    }

    /// <summary>The images the render world's materials bind (they are the document's first images).</summary>
    /// <param name="model">The zone's model.</param>
    /// <param name="worldMaterials">The render world's material count.</param>
    /// <returns>The distinct image count.</returns>
    public static int WorldImageCount(ModelDocument model, int worldMaterials)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Materials.Take(worldMaterials)
            .Select(static material => material.Texture?.ImageIndex)
            .OfType<int>()
            .Distinct()
            .Count();
    }

    /// <summary>The render world's diagnostics.</summary>
    /// <param name="model">The zone's model.</param>
    /// <returns>The diagnostics.</returns>
    public static SceneDiagnostic[] WorldDiagnostics(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Diagnostics
            .Where(static diagnostic => diagnostic.Code.StartsWith(WorldCodePrefix, StringComparison.Ordinal))
            .ToArray();
    }

    /// <summary>The meshes of the placed objects: every mesh but the world's.</summary>
    /// <param name="model">The zone's model.</param>
    /// <returns>The meshes.</returns>
    public static SceneMesh[] PlacedMeshes(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var world = WorldMesh(model);
        return model.Meshes.Where(mesh => !ReferenceEquals(mesh, world)).ToArray();
    }
}

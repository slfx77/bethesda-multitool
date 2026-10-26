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

    /// <summary>The meshes of the placed objects: every mesh but the world's and those of the sky domes.</summary>
    /// <param name="model">The zone's model.</param>
    /// <returns>The meshes.</returns>
    public static SceneMesh[] PlacedMeshes(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var world = WorldMesh(model);
        var sky = SkyNodes(model).Select(node => model.Nodes[node].MeshIndex).OfType<int>()
            .Select(index => model.Meshes[index]).ToHashSet(ReferenceEqualityComparer.Instance);
        return model.Meshes.Where(mesh => !ReferenceEquals(mesh, world) && !sky.Contains(mesh)).ToArray();
    }

    /// <summary>
    ///     The images the placed objects' materials bind beyond the render world's: before the sky domes, the document's
    ///     images less the world's (every other image is bound by a placed material).
    /// </summary>
    /// <param name="model">The zone's model.</param>
    /// <param name="worldMaterials">The render world's material count.</param>
    /// <returns>The distinct image count.</returns>
    public static int PlacedImageCount(ModelDocument model, int worldMaterials)
    {
        ArgumentNullException.ThrowIfNull(model);
        var world = model.Materials.Take(worldMaterials).Select(static material => material.Texture?.ImageIndex)
            .OfType<int>().ToHashSet();
        return PlacedMeshes(model).SelectMany(static mesh => mesh.Primitives)
            .Select(primitive => primitive.MaterialIndex is { } index ? model.Materials[index].Texture?.ImageIndex : null)
            .OfType<int>()
            .Where(image => !world.Contains(image))
            .Distinct()
            .Count();
    }

    /// <summary>The nodes of the sky domes' subtrees (each root carries Shared's sky presentation).</summary>
    /// <param name="model">The zone's model.</param>
    /// <returns>The node indices.</returns>
    public static HashSet<int> SkyNodes(ModelDocument model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var nodes = new HashSet<int>();
        var pending = new Stack<int>(model.Nodes.Select(static (node, index) => (node, index))
            .Where(static pair => pair.node.Presentation?.IsSky == true).Select(static pair => pair.index));
        while (pending.TryPop(out var node))
        {
            if (nodes.Add(node))
            {
                foreach (var child in model.Nodes[node].Children)
                {
                    pending.Push(child);
                }
            }
        }

        return nodes;
    }
}

using System.Numerics;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Tests.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     Reads a written GLB back the way a viewer draws its default scene, for the Brotherhood of Steel object mesh
///     conversion tests: every node reachable from the default scene's roots, each triangle's corners in world space
///     through the node's world matrix (the writer's coordinate parent included), each normal turned by the same matrix
///     and normalized, and the first UV set. A node the default layers leave out of the scene is not read.
/// </summary>
internal static class BosMeshGlbReadBack
{
    /// <summary>A memory gate that always admits (64 GiB available), so a result never depends on the host.</summary>
    public static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>Parses <paramref name="glb" /> and reads its default scene (see the type summary).</summary>
    /// <param name="glb">The written file.</param>
    /// <returns>The default scene's triangles and the double-sided flag of every material in the file.</returns>
    public static DrawnScene Read(byte[] glb)
    {
        var model = ModelRoot.ParseGLB(glb);
        var triangles = new List<Corner[]>();
        var scene = model.DefaultScene ?? model.LogicalScenes[0];
        var pending = new Stack<SharpGLTF.Schema2.Node>(scene.VisualChildren);
        while (pending.TryPop(out var node))
        {
            foreach (var child in node.VisualChildren)
            {
                pending.Push(child);
            }

            if (node.Mesh is not { } mesh)
            {
                continue;
            }

            var world = node.WorldMatrix;
            foreach (var primitive in mesh.Primitives)
            {
                var positions = primitive.GetVertexAccessor("POSITION").AsVector3Array();
                var normals = primitive.GetVertexAccessor("NORMAL").AsVector3Array();
                var uvs = primitive.GetVertexAccessor("TEXCOORD_0").AsVector2Array();
                foreach (var (a, b, c) in primitive.GetTriangleIndices())
                {
                    triangles.Add([
                        At(positions, normals, uvs, a, world), At(positions, normals, uvs, b, world),
                        At(positions, normals, uvs, c, world)
                    ]);
                }
            }
        }

        return new DrawnScene(triangles, [.. model.LogicalMaterials.Select(static material => material.DoubleSided)]);
    }

    private static Corner At(IList<Vector3> positions, IList<Vector3> normals, IList<Vector2> uvs, int index,
        Matrix4x4 world)
    {
        return new Corner(Vector3.Transform(positions[index], world),
            Vector3.Normalize(Vector3.TransformNormal(normals[index], world)), uvs[index]);
    }

    /// <summary>One drawn corner.</summary>
    /// <param name="Position">The world position.</param>
    /// <param name="Normal">The world unit normal.</param>
    /// <param name="Uv">The first UV set's coordinate.</param>
    internal readonly record struct Corner(Vector3 Position, Vector3 Normal, Vector2 Uv);

    /// <summary>What <see cref="Read" /> returns.</summary>
    /// <param name="Triangles">The default scene's triangles, three corners each, in the file's index order.</param>
    /// <param name="DoubleSided">Whether each material of the file is double-sided, in material order.</param>
    internal sealed record DrawnScene(IReadOnlyList<Corner[]> Triangles, IReadOnlyList<bool> DoubleSided);
}

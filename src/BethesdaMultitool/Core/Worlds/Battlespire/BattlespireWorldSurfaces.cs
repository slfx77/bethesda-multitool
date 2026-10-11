using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The surfaces of a Battlespire level's composed geometry, as its views read them: the <c>ModelDocument</c> the scene
///     reader composes (<c>bmt.battlespire.bs6</c>, read for inspection, which decodes no pixel and builds the geometry the
///     3D view draws), every render primitive at its node's world transform. The floor plan
///     (<see cref="BattlespireWorldPlanRaster" />) and the start drop (<see cref="BattlespireStartDrop" />) both walk it.
/// </summary>
/// <remarks>
///     What a walk leaves out: billboard nodes (the drawn flats' sprite quads, which GAME.EXE never collides with) and hidden
///     nodes. The markers and lights are native rows, not geometry, so only the placed OBJD meshes remain: GAME.EXE's
///     type-6 objects.
/// </remarks>
internal static class BattlespireWorldSurfaces
{
    /// <summary>
    ///     Every render primitive under the default scene (or, without one, under every node no node lists as a child), with
    ///     its node's world transform, skipping billboard nodes' meshes and hidden nodes' meshes; each node is visited once.
    /// </summary>
    /// <param name="document">The composed level.</param>
    /// <returns>The primitives and their world transforms, in traversal order.</returns>
    public static List<(Matrix4x4 World, ScenePrimitive Primitive)> Draws(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var draws = new List<(Matrix4x4 World, ScenePrimitive Primitive)>();
        var visited = new bool[document.Nodes.Count];
        var stack = new Stack<(int Node, Matrix4x4 Parent)>();
        foreach (var root in Roots(document).Reverse())
        {
            stack.Push((root, Matrix4x4.Identity));
        }

        while (stack.Count > 0)
        {
            var (index, parent) = stack.Pop();
            if (index < 0 || index >= visited.Length || visited[index])
            {
                continue;
            }

            visited[index] = true;
            var node = document.Nodes[index];
            var world = node.LocalTransform * parent;
            if (node.Billboard is null && node.Visible && node.MeshIndex is { } mesh && mesh >= 0 &&
                mesh < document.Meshes.Count)
            {
                foreach (var primitive in document.Meshes[mesh].Primitives)
                {
                    if (primitive.Purpose == ScenePrimitivePurpose.Render)
                    {
                        draws.Add((world, primitive));
                    }
                }
            }

            for (var i = node.Children.Count - 1; i >= 0; i--)
            {
                stack.Push((node.Children[i], world));
            }
        }

        return draws;
    }

    /// <summary>A primitive's vertex positions at its node's world transform, in the document frame.</summary>
    /// <param name="world">The node's world transform.</param>
    /// <param name="primitive">The primitive.</param>
    /// <returns>One position per vertex.</returns>
    public static Vector3[] WorldPositions(Matrix4x4 world, ScenePrimitive primitive)
    {
        ArgumentNullException.ThrowIfNull(primitive);
        var points = new Vector3[primitive.Vertices.Count];
        for (var i = 0; i < points.Length; i++)
        {
            points[i] = Vector3.Transform(primitive.Vertices[i].Position, world);
        }

        return points;
    }

    private static IReadOnlyList<int> Roots(ModelDocument document)
    {
        if (document.DefaultSceneIndex >= 0 && document.DefaultSceneIndex < document.Scenes.Count)
        {
            return document.Scenes[document.DefaultSceneIndex].RootNodeIndices;
        }

        var children = new HashSet<int>(document.Nodes.SelectMany(static node => node.Children));
        return Enumerable.Range(0, document.Nodes.Count).Where(index => !children.Contains(index)).ToList();
    }
}

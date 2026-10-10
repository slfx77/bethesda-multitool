using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Reads an <see cref="ArenaSceneAssembly" />'s quads back in the document frame (<see cref="ArenaSceneUnits.FromAssembly" />:
///     native units, +X east, +Y up, +Z south), where column c of a W-wide level spans X 128 (W - c - 1) to 128 (W - c) and
///     row r spans Z 128 r to 128 (r + 1); every face the assembly emits is one quad of four vertices.
/// </summary>
internal static class ArenaAssemblyQuads
{
    /// <summary>The quads of one record: corners in the document frame, texel coordinates, the document-frame normal.</summary>
    public static List<(Vector3[] Corners, Vector2[] Texels, Vector3 Normal)> Of(ArenaSceneAssembly assembly, int record)
    {
        var quads = new List<(Vector3[] Corners, Vector2[] Texels, Vector3 Normal)>();
        foreach (var subMesh in assembly.Mesh.SubMeshes.Where(subMesh => subMesh.TextureRecord == record))
        {
            for (var start = 0; start < subMesh.Vertices.Count; start += 4)
            {
                var corners = Enumerable.Range(start, 4).Select(k => subMesh.Vertices[k]).ToArray();
                var normal = corners[0].Normal;
                quads.Add((corners.Select(static v => ArenaSceneUnits.FromAssembly(v.Position)).ToArray(),
                    corners.Select(static v => v.TexelUv).ToArray(), new Vector3(normal.X, -normal.Y, normal.Z)));
            }
        }

        return quads;
    }

    /// <summary>The texel coordinates a quad carries at the corner nearest a document-frame point.</summary>
    public static Vector2 TexelAt((Vector3[] Corners, Vector2[] Texels, Vector3 Normal) quad, float x, float y, float z)
    {
        var target = new Vector3(x, y, z);
        var best = 0;
        for (var k = 1; k < 4; k++)
        {
            if (Vector3.DistanceSquared(quad.Corners[k], target) < Vector3.DistanceSquared(quad.Corners[best], target))
            {
                best = k;
            }
        }

        return quad.Texels[best];
    }

    /// <summary>One level's planes with every word given by (column, row, word) and the rest 0.</summary>
    public static ArenaLevelPlanes Planes(int width, int depth, (int Column, int Row, ushort Word)[]? floor = null,
        (int Column, int Row, ushort Word)[]? map1 = null, (int Column, int Row, ushort Word)[]? map2 = null)
    {
        return new ArenaLevelPlanes(width, depth, Fill(width, depth, floor), Fill(width, depth, map1),
            Fill(width, depth, map2));
    }

    private static ushort[] Fill(int width, int depth, (int Column, int Row, ushort Word)[]? words)
    {
        var plane = new ushort[width * depth];
        foreach (var (column, row, word) in words ?? [])
        {
            plane[column + row * width] = word;
        }

        return plane;
    }
}

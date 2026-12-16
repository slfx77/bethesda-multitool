using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>
///     Gives the vertices of a Skyrim eye the direction from the middle of the eyeball. It takes the place of the third
///     axis of the tangent frame, which the shader builds from the other two, so it follows every pose.
/// </summary>
internal static class BethesdaViewerSkyrimEyes12
{
    /// <summary>Copies the vertices and turns the third axis of each outward from the eyeball it belongs to.</summary>
    /// <param name="vertices">The stored vertices, before any pose.</param>
    /// <param name="eyes">The middles of the eyeballs in the same space.</param>
    /// <returns>
    ///     The new vertices. Red of the vertex color says which way the third axis ran, 1 for normal x tangent and 0 against
    ///     it, because the texture of one eye is the mirror of the other. Eyes have no colors of their own.
    /// </returns>
    internal static GpuMeshUploader.GpuVertex[] Aim(ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices, SkyrimEyes eyes)
    {
        ArgumentNullException.ThrowIfNull(eyes);
        var aimed = vertices.ToArray();
        foreach (ref var vertex in aimed.AsSpan())
        {
            // Every stock eye mesh stores the eye a vertex belongs to, and it is always the nearer one.
            var isLeft = Vector3.DistanceSquared(vertex.Position, eyes.Left) <=
                         Vector3.DistanceSquared(vertex.Position, eyes.Right);
            var outward = vertex.Position - (isLeft ? eyes.Left : eyes.Right);
            var isMirrored = Vector3.Dot(Vector3.Cross(vertex.Normal, vertex.Tangent), vertex.Bitangent) < 0f;
            vertex.Bitangent = outward.LengthSquared() > 1e-8f ? Vector3.Normalize(outward) : vertex.Normal;
            vertex.VertexColor = new Vector4(isMirrored ? 0f : 1f, 1f, 1f, vertex.VertexColor.W);
        }

        return aimed;
    }
}

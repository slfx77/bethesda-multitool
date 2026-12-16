// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Particles;

/// <summary>
///     Draws ribbons as NiDX9Renderer::PackParticleStrips does (TESV.exe E94FE0): two bands across each other along the whole
///     ribbon, with the texture running from the oldest point to the particle. Which band shows is left to the fading by the
///     view angle that nearly every such surface stores.
/// </summary>
internal static class ParticleRibbonMesh
{
    /// <summary>The quads that 16-bit indices reach.</summary>
    internal const int MostQuads = (ushort.MaxValue + 1) / 4;

    /// <summary>Makes the quads of all ribbons.</summary>
    /// <param name="particles">The particles; one without a ribbon is left out.</param>
    /// <param name="systemWorld">The place of the system in the model.</param>
    /// <returns>The quads, or null without any.</returns>
    internal static ParticleGeometry? Build(IReadOnlyList<BakedParticle> particles, Matrix4x4 systemWorld)
    {
        ArgumentNullException.ThrowIfNull(particles);
        var quads = 0;
        var ribbons = new List<ParticleRibbon>(particles.Count);
        foreach (var particle in particles)
        {
            if (particle.Ribbon is not { } ribbon)
            {
                continue;
            }

            var more = 2 * (ribbon.Points.Count - 1);
            if (quads + more > MostQuads)
            {
                break;
            }

            quads += more;
            ribbons.Add(ribbon);
        }

        if (quads == 0)
        {
            return null;
        }

        var geometry = new ParticleGeometry(new float[quads * 12], new float[quads * 12], new float[quads * 8],
            new float[quads * 12], new float[quads * 12], new byte[quads * 16], new ushort[quads * ParticleDepthSort.IndicesPerQuad]);
        var quad = 0;
        foreach (var ribbon in ribbons)
        {
            for (var i = 1; i < ribbon.Points.Count; i++)
            {
                var older = ribbon.Points[i - 1];
                var newer = ribbon.Points[i];
                var from = (i - 1) * ribbon.TextureStep;
                AddQuad(new Edge(older.Place, older.Second, older.First, older.Color, from),
                    new Edge(newer.Place, newer.Second, newer.First, newer.Color, from + ribbon.TextureStep));
                AddQuad(new Edge(older.Place, older.First, older.Second, older.Color, from),
                    new Edge(newer.Place, newer.First, newer.Second, newer.Color, from + ribbon.TextureStep));
            }
        }

        return geometry;

        void AddQuad(Edge older, Edge newer)
        {
            var along = Vector3.TransformNormal(newer.Place - older.Place, systemWorld);
            AddCorner(0, older, 1f, 0f, along);
            AddCorner(1, older, -1f, 1f, along);
            AddCorner(2, newer, -1f, 1f, along);
            AddCorner(3, newer, 1f, 0f, along);
            var index = quad * ParticleDepthSort.IndicesPerQuad;
            var corner = quad * 4;
            geometry.Triangles[index] = (ushort)corner;
            geometry.Triangles[index + 1] = (ushort)(corner + 1);
            geometry.Triangles[index + 2] = (ushort)(corner + 2);
            geometry.Triangles[index + 3] = (ushort)corner;
            geometry.Triangles[index + 4] = (ushort)(corner + 2);
            geometry.Triangles[index + 5] = (ushort)(corner + 3);
            quad++;
        }

        void AddCorner(int corner, Edge edge, float side, float across, Vector3 along)
        {
            var vertex = quad * 4 + corner;
            Put(geometry.Positions, vertex, Vector3.Transform(edge.Place + edge.Side * side, systemWorld));
            Put(geometry.Normals, vertex, Unit(Vector3.TransformNormal(edge.Front, systemWorld), Vector3.UnitZ));
            Put(geometry.Tangents, vertex, Unit(along, Vector3.UnitX));
            Put(geometry.Bitangents, vertex, Unit(Vector3.TransformNormal(edge.Side, systemWorld), Vector3.UnitY));
            geometry.TextureCoordinates[vertex * 2] = edge.Texture;
            geometry.TextureCoordinates[vertex * 2 + 1] = across;
            geometry.Colors[vertex * 4] = Channel(edge.Color.X);
            geometry.Colors[vertex * 4 + 1] = Channel(edge.Color.Y);
            geometry.Colors[vertex * 4 + 2] = Channel(edge.Color.Z);
            geometry.Colors[vertex * 4 + 3] = Channel(edge.Color.W);
        }
    }

    private static void Put(float[] stream, int vertex, Vector3 value)
    {
        stream[vertex * 3] = value.X;
        stream[vertex * 3 + 1] = value.Y;
        stream[vertex * 3 + 2] = value.Z;
    }

    private static Vector3 Unit(Vector3 value, Vector3 otherwise)
    {
        var length = value.Length();
        return length > 1e-6f ? value / length : otherwise;
    }

    private static byte Channel(float value) => (byte)Math.Clamp(value * 255f, 0f, 255f);

    private readonly record struct Edge(Vector3 Place, Vector3 Side, Vector3 Front, Vector4 Color, float Texture);
}

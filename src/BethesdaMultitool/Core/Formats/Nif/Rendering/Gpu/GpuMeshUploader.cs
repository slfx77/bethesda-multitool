using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     API-agnostic conversion from <see cref="RenderableSubmesh" /> to the shared
///     <see cref="GpuVertex" /> layout consumed by the D3D12 renderers. GPU buffer creation
///     lives in <c>GpuMeshBufferFactory12</c>.
/// </summary>
internal static class GpuMeshUploader
{
    /// <summary>
    ///     Interleaved <see cref="GpuVertex" /> stride in bytes. Derive this from the sequential
    ///     struct instead of repeating its layout: every transient animation/particle VBV consumes
    ///     this value, and a stale stride makes the input assembler walk between packed vertices.
    /// </summary>
    public static readonly int GpuVertexSize = Marshal.SizeOf<GpuVertex>();

    /// <summary>
    ///     Converts a <see cref="RenderableSubmesh" /> to a GPU vertex array.
    /// </summary>
    /// <param name="sub">The submesh to convert.</param>
    /// <param name="preserveAuthoredVertexAlpha">Keeps the raw vertex alpha as shader data (TallGrass, TREE_ANIM).</param>
    /// <param name="rawColorOverride">
    ///     SF-LAYERS Part B (B13): 4 bytes a vertex (R, G, B, A) that every vertex takes as its color, byte / 255 with
    ///     the alpha preserved and no <see cref="NifVertexColorPolicy" /> read. A Starfield CE2 layer-stack candidate
    ///     passes its raw .mesh COLOR stream (or white, never null). A vertex past the end of a shorter array takes
    ///     white; extraction admits only complete streams (B1 g), so that is a guard, not a route. Null keeps the
    ///     policy upload of every other caller.
    /// </param>
    public static GpuVertex[] BuildVertices(
        RenderableSubmesh sub,
        bool preserveAuthoredVertexAlpha = false,
        byte[]? rawColorOverride = null)
    {
        var vertices = new GpuVertex[sub.VertexCount];
        FillVertices(sub, vertices, preserveAuthoredVertexAlpha, rawColorOverride);
        return vertices;
    }

    /// <summary>
    ///     Does the work of <see cref="BuildVertices" /> in memory the caller provides. Every field of every vertex is
    ///     written, zero where the submesh has no such stream, so the memory can hold another model's vertices before.
    /// </summary>
    /// <param name="sub">The submesh to convert.</param>
    /// <param name="vertices">Exactly one vertex for each vertex of <paramref name="sub" />.</param>
    /// <param name="preserveAuthoredVertexAlpha">As for <see cref="BuildVertices" />.</param>
    /// <param name="rawColorOverride">As for <see cref="BuildVertices" />.</param>
    /// <exception cref="ArgumentException"><paramref name="vertices" /> has another length than the submesh.</exception>
    public static void FillVertices(
        RenderableSubmesh sub,
        Span<GpuVertex> vertices,
        bool preserveAuthoredVertexAlpha = false,
        byte[]? rawColorOverride = null)
    {
        var vertexCount = sub.VertexCount;
        if (vertices.Length != vertexCount)
        {
            throw new ArgumentException("The destination must hold exactly the submesh's vertices.", nameof(vertices));
        }

        // These consumers treat alpha as shader data rather than coverage: classic TallGrass and
        // TREE_ANIM read it as wind weight, while CE2 vertex Lerp reads it as
        // mix(albedo, vertex.rgb, vertex.a). TREE_ANIM is supplied through the explicit argument
        // because its graph-ancestry identity lives above this format-only uploader.
        var preserveShaderVertexAlpha =
            preserveAuthoredVertexAlpha || sub.StarfieldMaterialColor.IsVertexLerp;

        for (var i = 0; i < vertexCount; i++)
        {
            var pi = i * 3;
            var uvi = i * 2;
            var ci = i * 4;

            var vertex = new GpuVertex();
            vertex.Position = new Vector3(sub.Positions[pi], sub.Positions[pi + 1], sub.Positions[pi + 2]);

            if (sub.Normals != null && pi + 2 < sub.Normals.Length)
                vertex.Normal = new Vector3(sub.Normals[pi], sub.Normals[pi + 1], sub.Normals[pi + 2]);

            if (sub.UVs != null && uvi + 1 < sub.UVs.Length)
                vertex.TexCoord = new Vector2(sub.UVs[uvi], sub.UVs[uvi + 1]);

            if (rawColorOverride is not null)
            {
                vertex.VertexColor = ci + 3 < rawColorOverride.Length
                    ? new Vector4(
                        rawColorOverride[ci] / 255f,
                        rawColorOverride[ci + 1] / 255f,
                        rawColorOverride[ci + 2] / 255f,
                        rawColorOverride[ci + 3] / 255f)
                    : Vector4.One;
            }
            else if ((NifVertexColorPolicy.HasVertexColorData(sub) || preserveShaderVertexAlpha) &&
                sub.VertexColors != null &&
                ci + 3 < sub.VertexColors.Length)
            {
                var color = sub.StarfieldMaterialColor.IsVertexLerp
                    ? (R: sub.VertexColors[ci], G: sub.VertexColors[ci + 1],
                        B: sub.VertexColors[ci + 2], A: sub.VertexColors[ci + 3])
                    : NifVertexColorPolicy.Read(sub, i);
                vertex.VertexColor = new Vector4(
                    color.R / 255f,
                    color.G / 255f,
                    color.B / 255f,
                    // The ordinary upload path keeps policy-normalized coverage alpha. Identified
                    // shader-data routes retain the raw channel; dedicated shader flags keep that
                    // alpha out of generic opacity and coverage calculations.
                    preserveShaderVertexAlpha ? sub.VertexColors[ci + 3] / 255f : color.A / 255f);
            }
            else
            {
                vertex.VertexColor = Vector4.One;
            }

            if (sub.Tangents != null && pi + 2 < sub.Tangents.Length)
                vertex.Tangent = new Vector3(sub.Tangents[pi], sub.Tangents[pi + 1], sub.Tangents[pi + 2]);

            if (sub.Bitangents != null && pi + 2 < sub.Bitangents.Length)
                vertex.Bitangent = new Vector3(sub.Bitangents[pi], sub.Bitangents[pi + 1], sub.Bitangents[pi + 2]);

            vertices[i] = vertex;
        }
    }

    /// <summary>
    ///     Packs a [0,1] RGBA colour into <c>R8G8B8A8_UNORM</c> byte order (R in the low byte, so the
    ///     little-endian memory bytes read R,G,B,A exactly as the format specifies).
    /// </summary>
    public static uint PackColor(Vector4 color)
    {
        static uint Channel(float v)
        {
            // Round-to-nearest, not truncate: the sources are b/255, and truncation would bias every
            // channel down by one whenever the float lands a hair below the integer.
            return (uint)MathF.Round(Math.Clamp(v, 0f, 1f) * 255f);
        }

        return Channel(color.X)
               | (Channel(color.Y) << 8)
               | (Channel(color.Z) << 16)
               | (Channel(color.W) << 24);
    }

    /// <summary>Inverse of <see cref="PackColor" />.</summary>
    public static Vector4 UnpackColor(uint packed)
    {
        return new Vector4(
            (packed & 0xFF) / 255f,
            ((packed >> 8) & 0xFF) / 255f,
            ((packed >> 16) & 0xFF) / 255f,
            ((packed >> 24) & 0xFF) / 255f);
    }

    /// <summary>
    ///     GPU vertex layout: position(12) + normal(12) + texcoord(8) + color(4) + tangent(12) + bitangent(12)
    ///     = 60 bytes.
    ///     <para>
    ///         Colour is <c>R8G8B8A8_UNORM</c> rather than a float4, which is <b>bit-exact</b>: every
    ///         source is a NIF <c>byte</c> divided by 255, so packing it back recovers the same byte.
    ///         The input assembler expands it to <c>float4</c> before any shader sees it, so no HLSL
    ///         changed. This lands in the geometry arena, which is an UPLOAD heap — i.e. it is a
    ///         <b>system RAM</b> saving, not a VRAM one, despite looking like the latter.
    ///     </para>
    ///     <para>
    ///         Normal/tangent/bitangent deliberately stay <c>float3</c>: SpeedTree smuggles data in
    ///         their magnitudes (<c>|N|-1</c> = leaf wind weight, <c>|T|</c> = matrix index,
    ///         <c>aBitangent.z</c> = integer + <c>frac()</c> payload), so normalising them would
    ///         destroy information the renderer reads.
    ///     </para>
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct GpuVertex
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 TexCoord;

        /// <summary>Packed RGBA, one byte per channel in memory order R,G,B,A — see <see cref="PackColor" />.</summary>
        public uint VertexColorRgba;

        public Vector3 Tangent;
        public Vector3 Bitangent;

        /// <summary>Convenience view of <see cref="VertexColorRgba" /> as the float4 shaders receive.</summary>
        public Vector4 VertexColor
        {
            get => UnpackColor(VertexColorRgba);
            set => VertexColorRgba = PackColor(value);
        }
    }
}

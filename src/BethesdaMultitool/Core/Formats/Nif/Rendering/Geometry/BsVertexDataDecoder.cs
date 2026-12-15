using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     The decoded attribute streams of a run of BSVertexData (nif.xml BSVertexData / BSVertexDataSSE), one array per
///     attribute the vertex descriptor names, each in vertex order.
/// </summary>
/// <param name="Positions">Three floats a vertex.</param>
/// <param name="Normals">Three floats a vertex when the Normals attribute is set, else null.</param>
/// <param name="Tangents">Three floats a vertex when the Tangents attribute is set, else null.</param>
/// <param name="Bitangents">
///     Three floats a vertex when both Tangents and Normals are set (the bitangent is stored split: X after the
///     position, Y in the normal's fourth byte, Z in the tangent's fourth byte), else null.
/// </param>
/// <param name="Uvs">Two floats a vertex when the UVs attribute is set, else null.</param>
/// <param name="Colors">Four RGBA bytes a vertex when the Vertex_Colors attribute is set, else null.</param>
internal sealed record BsVertexBuffers(
    float[] Positions,
    float[]? Normals,
    float[]? Tangents,
    float[]? Bitangents,
    float[]? Uvs,
    byte[]? Colors);

/// <summary>
///     The one BSVertexData reader of the Rendering path (FO4-PRECOMBINE 3.10, PR-11): the vertex loop that
///     <see cref="NifSubmeshExtractor.ExtractBsTriShape" /> ran inline at f68ef0d42 (NifSubmeshExtractor.cs:1082-1138),
///     moved unchanged. The inline BSTriShape path and the precombined shape builder both call it, so a vertex decodes
///     the same way whichever path reads it. Its attribute bits are <see cref="BsVertexAttributes" /> and its value
///     rules (the half widening and the normbyte mapping) <see cref="BsVertexColumns" />, which the model reader's
///     vertex decoders use too; the reads, their order and their offsets are the loop's own.
/// </summary>
/// <remarks>
///     <para>
///         The descriptor gives the vertex size in 4-byte units (bits 0-3), each attribute's byte offset in 4-byte units
///         (UV bits 8-11, normal 16-19, tangent 20-23, color 24-27) and the attribute flags in its high 12 bits (bit 44
///         up: UVs 0x2, Normals 0x8, Tangents 0x10, Vertex_Colors 0x20, Full_Precision 0x400).
///     </para>
///     <para>
///         Positions are three float32 when <c>fullPrecisionByVersion</c> is set (every stream below BS 130: Skyrim SE)
///         or the descriptor carries Full_Precision, else three half floats. Normal, tangent and the bitangent's Y and Z
///         are bytes mapped b / 127.5 - 1 in float32; UVs are half floats; colors are RGBA bytes copied as stored.
///     </para>
///     <para>
///         The caller bounds the reads: the loop reads <c>vertexCount</c> vertices of the descriptor's size from
///         <c>offset</c>, and an attribute offset the descriptor names past the vertex reads into the next one, exactly
///         as the inline loop did. A read past the array throws <see cref="IndexOutOfRangeException" />.
///     </para>
/// </remarks>
internal static class BsVertexDataDecoder
{
    /// <summary>Decodes <paramref name="vertexCount" /> vertices starting at <paramref name="offset" />.</summary>
    /// <param name="data">The bytes holding the vertex run.</param>
    /// <param name="offset">The first vertex's byte offset in <paramref name="data" />.</param>
    /// <param name="vertexCount">The vertex count.</param>
    /// <param name="vertexDesc">The BSVertexDesc of the run.</param>
    /// <param name="fullPrecisionByVersion">
    ///     True when the stream stores float32 positions whatever the descriptor says (BS below 130).
    /// </param>
    /// <param name="bigEndian">The byte order of the multi-byte fields.</param>
    /// <param name="hasStoredPositions">True for the established inline layouts. False only when the caller supplies
    /// dynamic positions and bitangent X separately; no position bytes are then read from the packed stream.</param>
    /// <returns>The decoded attribute arrays.</returns>
    internal static BsVertexBuffers Decode(byte[] data, int offset, int vertexCount, ulong vertexDesc,
        bool fullPrecisionByVersion, bool bigEndian, bool hasStoredPositions = true)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(vertexCount);

        // Vertex Attributes occupy the high 12 bits of the descriptor (see nif.xml BSVertexDesc).
        var attributes = BsVertexAttributes.Of(vertexDesc);
        var hasNormal = (attributes & BsVertexAttributes.Normals) != 0;
        var hasTangent = (attributes & BsVertexAttributes.Tangents) != 0;
        var hasUv = (attributes & BsVertexAttributes.Uvs) != 0;
        var hasColor = (attributes & BsVertexAttributes.VertexColors) != 0;

        // The bitangent is stored split: X rides after the position (half/float), Y in the normal's
        // 4th byte, Z in the tangent's 4th byte, so reconstructing it needs both attributes present.
        var buffers = new BsVertexBuffers(
            new float[vertexCount * 3],
            hasNormal ? new float[vertexCount * 3] : null,
            hasTangent ? new float[vertexCount * 3] : null,
            hasTangent && hasNormal ? new float[vertexCount * 3] : null,
            hasUv ? new float[vertexCount * 2] : null,
            hasColor ? new byte[vertexCount * 4] : null);
        DecodeInto(buffers, data, offset, vertexCount, vertexDesc, fullPrecisionByVersion, bigEndian,
            hasStoredPositions);
        return buffers;
    }

    /// <summary>
    ///     The vertex loop of <see cref="Decode" />, writing into <paramref name="target" />: arrays at least as long as
    ///     the run needs, present for exactly the attributes the descriptor names. Values past the run are left alone.
    /// </summary>
    internal static void DecodeInto(BsVertexBuffers target, byte[] data, int offset, int vertexCount, ulong vertexDesc,
        bool fullPrecisionByVersion, bool bigEndian, bool hasStoredPositions = true)
    {
        var (positions, normals, tangents, bitangents, uvs, colors) = target;
        var vertexSize = (int)(vertexDesc & 0xF) * 4;
        var attributes = BsVertexAttributes.Of(vertexDesc);

        // Skyrim SE stores full-precision float3 positions; Fallout 4 uses half3 unless the
        // Full_Precision attribute (0x400) is set.
        var fullPrecisionPos = fullPrecisionByVersion || (attributes & BsVertexAttributes.FullPrecision) != 0;

        // Per-attribute byte offsets within the vertex (descriptor nibbles, in 4-byte units).
        var uvOffset = (int)((vertexDesc >> 8) & 0xF) * 4;
        var normalOffset = (int)((vertexDesc >> 16) & 0xF) * 4;
        var tangentOffset = (int)((vertexDesc >> 20) & 0xF) * 4;
        var colorOffset = (int)((vertexDesc >> 24) & 0xF) * 4;

        for (var v = 0; v < vertexCount; v++)
        {
            var vbase = offset + v * vertexSize;

            if (hasStoredPositions)
            {
                if (fullPrecisionPos)
                {
                    positions[v * 3] = BinaryUtils.ReadFloat(data, vbase, bigEndian);
                    positions[v * 3 + 1] = BinaryUtils.ReadFloat(data, vbase + 4, bigEndian);
                    positions[v * 3 + 2] = BinaryUtils.ReadFloat(data, vbase + 8, bigEndian);
                }
                else
                {
                    positions[v * 3] = BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, vbase, bigEndian));
                    positions[v * 3 + 1] = BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, vbase + 2, bigEndian));
                    positions[v * 3 + 2] = BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, vbase + 4, bigEndian));
                }
            }

            if (normals != null)
            {
                // ByteVector3, [0,255] mapped to [-1,1].
                var n = vbase + normalOffset;
                normals[v * 3] = BsVertexColumns.Unit(data[n]);
                normals[v * 3 + 1] = BsVertexColumns.Unit(data[n + 1]);
                normals[v * 3 + 2] = BsVertexColumns.Unit(data[n + 2]);
            }

            if (tangents != null)
            {
                var t = vbase + tangentOffset;
                tangents[v * 3] = BsVertexColumns.Unit(data[t]);
                tangents[v * 3 + 1] = BsVertexColumns.Unit(data[t + 1]);
                tangents[v * 3 + 2] = BsVertexColumns.Unit(data[t + 2]);
                if (bitangents != null)
                {
                    if (hasStoredPositions)
                    {
                        bitangents[v * 3] = fullPrecisionPos
                            ? BinaryUtils.ReadFloat(data, vbase + 12, bigEndian)
                            : BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, vbase + 6, bigEndian));
                    }
                    bitangents[v * 3 + 1] = BsVertexColumns.Unit(data[vbase + normalOffset + 3]);
                    bitangents[v * 3 + 2] = BsVertexColumns.Unit(data[t + 3]);
                }
            }

            if (uvs != null)
            {
                var u = vbase + uvOffset;
                uvs[v * 2] = BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, u, bigEndian));
                uvs[v * 2 + 1] = BsVertexColumns.Half(BinaryUtils.ReadUInt16(data, u + 2, bigEndian));
            }

            if (colors != null)
            {
                // ByteColor4: already RGBA bytes, matching RenderableSubmesh.VertexColors.
                var c = vbase + colorOffset;
                colors[v * 4] = data[c];
                colors[v * 4 + 1] = data[c + 1];
                colors[v * 4 + 2] = data[c + 2];
                colors[v * 4 + 3] = data[c + 3];
            }
        }
    }
}

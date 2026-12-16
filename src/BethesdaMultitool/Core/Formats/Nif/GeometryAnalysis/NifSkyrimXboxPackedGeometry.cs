// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

/// <summary>Decodes measured original Skyrim Xbox 360 vertex layouts and records omitted attributes.</summary>
internal sealed class NifSkyrimXboxPackedGeometry
{
    private enum Lane { Position, Weights, Indices, ByteNormal, Color, UV, UnusedUV, ByteTangent, Normal, Bitangent, Tangent }

    // Consecutive channel offsets are part of each signature. Similar strides can describe different data.
    private static readonly NifSkyrimXboxPackedGeometry[] Layouts =
    [
        new(0x276, Lane.Position, Lane.ByteNormal, Lane.Color, Lane.UV, Lane.ByteTangent),
        new(0x274, Lane.Position, Lane.ByteNormal, Lane.UV, Lane.ByteTangent),
        new(0x1ee, Lane.Position, Lane.Normal, Lane.Color, Lane.UV, Lane.Bitangent, Lane.Tangent),
        new(0x1ec, Lane.Position, Lane.Normal, Lane.UV, Lane.Bitangent, Lane.Tangent),
        new(0x066, Lane.Position, Lane.Color, Lane.UV),
        new(0x064, Lane.Position, Lane.UV),
        new(0x06e, Lane.Position, Lane.Normal, Lane.Color, Lane.UnusedUV),
        new(0x06c, Lane.Position, Lane.Normal, Lane.UnusedUV),
        new(0x677, Lane.Position, Lane.Weights, Lane.Indices, Lane.ByteNormal, Lane.Color, Lane.UV, Lane.ByteTangent),
        new(0x675, Lane.Position, Lane.Weights, Lane.Indices, Lane.ByteNormal, Lane.UV, Lane.ByteTangent),
        new(0x467, Lane.Position, Lane.Weights, Lane.Indices, Lane.Color, Lane.UV),
        new(0x465, Lane.Position, Lane.Weights, Lane.Indices, Lane.UV),
        new(0x5ed, Lane.Position, Lane.Weights, Lane.Indices, Lane.Normal, Lane.UV, Lane.Bitangent, Lane.Tangent),
        new(0x5ef, Lane.Position, Lane.Weights, Lane.Indices, Lane.Normal, Lane.Color, Lane.UV, Lane.Bitangent, Lane.Tangent),
        new(0x46d, Lane.Position, Lane.Weights, Lane.Indices, Lane.Normal, Lane.UnusedUV),
        new(0x46f, Lane.Position, Lane.Weights, Lane.Indices, Lane.Normal, Lane.Color, Lane.UnusedUV)
    ];

    private readonly (Lane Lane, int Type, int Size, int Offset)[] _channels;
    private readonly int _stride;
    private readonly uint _shader;
    private bool Skinned { get; }
    private bool HasNormals { get; }
    private bool HasFrame { get; }
    private bool HasColor { get; }
    private bool HasUV { get; }

    private NifSkyrimXboxPackedGeometry(uint shader, params Lane[] lanes)
    {
        _shader = shader;
        _channels = new (Lane, int, int, int)[lanes.Length];
        for (var i = 0; i < lanes.Length; i++)
        {
            var lane = lanes[i];
            var type = lane switch
            {
                Lane.Position or Lane.Weights or Lane.Normal or Lane.Bitangent or Lane.Tangent => 16,
                Lane.UV or Lane.UnusedUV => 14,
                _ => 28
            };
            var size = type == 16 ? 8 : 4;
            _channels[i] = (lane, type, size, _stride);
            _stride += size;
        }

        Skinned = lanes.Contains(Lane.Weights);
        HasNormals = lanes.Contains(Lane.Normal) || lanes.Contains(Lane.ByteNormal);
        HasFrame = lanes.Contains(Lane.Tangent) || lanes.Contains(Lane.ByteTangent);
        HasColor = lanes.Contains(Lane.Color);
        HasUV = lanes.Contains(Lane.UV);
    }

    /// <summary>Recognizes only an exact ordered channel table belonging to the expected kind of owner.</summary>
    internal static NifSkyrimXboxPackedGeometry? Match(ReadOnlySpan<byte> block, bool skinned)
    {
        if (block.Length < 14)
        {
            return null;
        }
        foreach (var layout in Layouts)
        {
            if (layout.Skinned != skinned || Word(block, block.Length - 8) != layout._shader || Word(block, 2) != layout._channels.Length ||
                block.Length < 6 + 25 * layout._channels.Length)
            {
                continue;
            }
            var matches = true;
            for (var i = 0; i < layout._channels.Length; i++)
            {
                var p = 6 + i * 25;
                var (_, type, size, offset) = layout._channels[i];
                if (Word(block, p) != type || Word(block, p + 4) != size ||
                    Word(block, p + 12) != layout._stride || Word(block, p + 20) != offset)
                {
                    matches = false;
                    break;
                }
            }
            if (matches)
            {
                return layout;
            }
        }
        return null;
    }

    /// <summary>Reads the vertex rows of a packed data block in this layout.</summary>
    /// <param name="block">The whole packed data block.</param>
    /// <param name="strips">Whether the shape that owns it is a strip.</param>
    /// <param name="globalVertexBuffer">Whether it holds a row for each vertex of the shape.</param>
    /// <param name="usedRows">How many rows from the first on hold a vertex, where that is not all of them.</param>
    internal PackedGeometryData Read(ReadOnlySpan<byte> block, bool strips = false, bool globalVertexBuffer = false,
        int? usedRows = null)
    {
        var count = BinaryPrimitives.ReadUInt16BigEndian(block);
        var header = 6 + 25 * _channels.Length;
        for (var i = 0; i < _channels.Length; i++)
        {
            var p = 6 + i * 25;
            if (Word(block, p + 8) != count * _channels[i].Size || Word(block, p + 16) != 0 || block[p + 24] != 2)
            {
                throw new InvalidDataException("Invalid Skyrim Xbox packed channel bounds.");
            }
        }

        var bytes = count * _stride;
        if (count == 0 || block.Length < header + 29 || Word(block, header) != 1 || block[header + 4] != 1 ||
            Word(block, header + 5) != bytes || Word(block, header + 9) != 1 || Word(block, header + 13) != 0 ||
            Word(block, block.Length - 4) != _stride)
        {
            throw new InvalidDataException("Invalid Skyrim Xbox packed data framing.");
        }
        var start = header + 21L + 4L * Word(block, header + 17);
        if (start + bytes + 8 != block.Length)
        {
            throw new InvalidDataException("Invalid Skyrim Xbox packed vertex bounds.");
        }

        var payload = block.Slice((int)start, bytes);
        if (usedRows is { } used)
        {
            count = checked((ushort)used);
            payload = payload[..(count * _stride)];
        }

        // The wide static effect template also holds meshes without a tangent frame. All verified active
        // frames have +1 in both fourth halves. Across both wide profiles all 19 original strips
        // keep authored UVs without this frame. In triangle lists even finite template UVs can be stale.
        var wideWithoutFrame = _shader is 0x1ec or 0x1ee && !HasWideFrame(payload);
        var unresolvedUV = wideWithoutFrame && !strips;
        // Global VB normals/tangents follow shape order, but the split bitangent components in these
        // two declarations can follow a different order. PC geometry requires both frame arrays together.
        var omitGlobalFrame = globalVertexBuffer && _shader is 0x675 or 0x677;
        var hasFrame = HasFrame && !wideWithoutFrame && !omitGlobalFrame;
        var result = new PackedGeometryData
        {
            IsSkyrimXboxPacked = true,
            IsSkyrimXboxPackedSkin = Skinned,
            NumVertices = count,
            Positions = new float[count * 3],
            UVs = HasUV && !unresolvedUV ? new float[count * 2] : null,
            Normals = HasNormals ? new float[count * 3] : null,
            Tangents = hasFrame ? new float[count * 3] : null,
            Bitangents = hasFrame ? new float[count * 3] : null,
            BoneWeights = Skinned ? new float[count * 4] : null,
            BoneIndices = Skinned ? new byte[count * 4] : null,
            VertexColors = HasColor ? new byte[count * 4] : null,
            OmittedAttributes = unresolvedUV
                ? "UV slot unused or indeterminate in the wide static triangle list"
                : null
        };
        var replacedUvComponents = 0;
        for (var v = 0; v < count; v++)
        {
            var row = payload.Slice(v * _stride, _stride);
            foreach (var (lane, _, size, offset) in _channels)
            {
                var value = row.Slice(offset, size);
                switch (lane)
                {
                    case Lane.Position:
                        Half3(value, result.Positions!, v);
                        break;
                    case Lane.Normal:
                        Half3(value, result.Normals!, v);
                        break;
                    case Lane.Tangent when result.Tangents is { } tangents:
                        Half3(value, tangents, v);
                        break;
                    case Lane.Bitangent when result.Bitangents is { } bitangents:
                        Half3(value, bitangents, v);
                        break;
                    case Lane.ByteNormal:
                        Signed3(value[1..], result.Normals!, v);
                        if (result.Bitangents is { } splitBitangents)
                        {
                            splitBitangents[v * 3] = 2f * HalfAt(row, 6) - 1f;
                            splitBitangents[v * 3 + 1] = Signed(value[0]);
                        }
                        break;
                    case Lane.ByteTangent when hasFrame:
                        Signed3(value[1..], result.Tangents!, v);
                        result.Bitangents![v * 3 + 2] = Signed(value[0]);
                        break;
                    case Lane.UV when result.UVs is { } uvs:
                        for (var axis = 0; axis < 2; axis++)
                        {
                            var coordinate = RawHalf(value, axis * 2);
                            if (!float.IsFinite(coordinate))
                            {
                                coordinate = 0;
                                replacedUvComponents++;
                            }
                            uvs[v * 2 + axis] = coordinate;
                        }
                        break;
                    case Lane.Weights:
                        for (var slot = 0; slot < 4; slot++)
                        {
                            var weight = HalfAt(value, slot * 2);
                            if (weight is < 0 or > 1)
                            {
                                throw new InvalidDataException("Invalid Skyrim Xbox packed bone weight.");
                            }
                            result.BoneWeights![v * 4 + slot] = weight;
                        }
                        break;
                    case Lane.Indices:
                        for (var slot = 0; slot < 4; slot++)
                        {
                            result.BoneIndices![v * 4 + slot] = value[3 - slot];
                        }
                        break;
                    case Lane.Color:
                        value[1..].CopyTo(result.VertexColors.AsSpan(v * 4, 3));
                        result.VertexColors![v * 4 + 3] = value[0];
                        break;
                }
            }
        }
        if (omitGlobalFrame)
        {
            const string note = "tangent frame omitted because global vertex-buffer bitangent row order is unresolved";
            result.OmittedAttributes = result.OmittedAttributes is { } previous ? $"{previous}; {note}" : note;
        }
        if (replacedUvComponents > 0)
        {
            var note = $"{replacedUvComponents} nonfinite UV component(s) replaced with zero";
            result.OmittedAttributes = result.OmittedAttributes is null ? note : $"{result.OmittedAttributes}; {note}";
        }
        result.BsDataFlags = (ushort)((hasFrame ? 0x1000 : 0) | (result.UVs is not null ? 1 : 0));
        return result;
    }

    private bool HasWideFrame(ReadOnlySpan<byte> payload)
    {
        for (var end = _stride; end <= payload.Length; end += _stride)
        {
            if (BinaryPrimitives.ReadUInt16BigEndian(payload[(end - 10)..]) != 0x3c00 ||
                BinaryPrimitives.ReadUInt16BigEndian(payload[(end - 2)..]) != 0x3c00)
            {
                return false;
            }
        }
        return true;
    }

    private static uint Word(ReadOnlySpan<byte> block, int offset) =>
        BinaryPrimitives.ReadUInt32BigEndian(block[offset..]);

    private static float HalfAt(ReadOnlySpan<byte> bytes, int offset)
    {
        var value = RawHalf(bytes, offset);
        return float.IsFinite(value) ? value : throw new InvalidDataException("Nonfinite Skyrim Xbox packed value.");
    }

    private static float RawHalf(ReadOnlySpan<byte> bytes, int offset) =>
        (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]));

    private void Half3(ReadOnlySpan<byte> value, float[] target, int v)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            // Static effects carry authored NaNs in both the Xbox stream and the PC float arrays.
            target[v * 3 + axis] = Skinned ? HalfAt(value, axis * 2) : RawHalf(value, axis * 2);
        }
    }

    private static void Signed3(ReadOnlySpan<byte> value, float[] target, int v)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            target[v * 3 + axis] = Signed(value[axis]);
        }
    }

    private static float Signed(byte component) => component / 127.5f - 1f;
}

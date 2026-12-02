// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

/// <summary>Original Skyrim Xbox 360's 32-byte, four-influence BSPackedAdditionalGeometryData.</summary>
internal static class NifSkyrimXboxPackedSkin
{
    internal static bool IsOriginalConsole(NifInfo info) =>
        info is { IsBigEndian: true, BinaryVersion: NifVersions.Gamebryo202007, UserVersion: 12, BsVersion: 83 };

    private const int HeaderSize = 6 + 6 * 25;
    private const int Stride = 32;
    private static readonly (uint Type, uint Size, uint Offset)[] Channels =
        [(16, 8, 0), (16, 8, 8), (28, 4, 16), (28, 4, 20), (14, 4, 24), (28, 4, 28)];

    internal static bool MatchesChannels(ReadOnlySpan<byte> block)
    {
        if (block.Length < HeaderSize || Word(block, 2) != Channels.Length)
            return false;
        for (var i = 0; i < Channels.Length; i++)
        {
            var p = 6 + i * 25;
            var channel = Channels[i];
            if (Word(block, p) != channel.Type || Word(block, p + 4) != channel.Size ||
                Word(block, p + 12) != Stride || Word(block, p + 20) != channel.Offset)
                return false;
        }
        return true;
    }

    internal static PackedGeometryData Read(ReadOnlySpan<byte> block)
    {
        if (block.Length < HeaderSize + 29 || !MatchesChannels(block))
            throw new InvalidDataException("Unsupported Skyrim Xbox packed channel table.");
        var vertices = BinaryPrimitives.ReadUInt16BigEndian(block);
        for (var i = 0; i < Channels.Length; i++)
        {
            var p = 6 + i * 25;
            if (Word(block, p + 8) != vertices * Channels[i].Size || Word(block, p + 16) != 0 || block[p + 24] != 2)
                throw new InvalidDataException("Invalid Skyrim Xbox packed channel bounds.");
        }

        var payloadSize = vertices * Stride;
        if (vertices == 0 || Word(block, HeaderSize) != 1 || block[HeaderSize + 4] != 1 ||
            Word(block, HeaderSize + 5) != payloadSize || Word(block, HeaderSize + 9) != 1 ||
            Word(block, HeaderSize + 13) != 0 || Word(block, block.Length - 4) != Stride)
            throw new InvalidDataException("Invalid Skyrim Xbox packed data framing.");
        var dataSizes = Word(block, HeaderSize + 17);
        var start = HeaderSize + 21L + 4L * dataSizes;
        if (start + payloadSize + 8 != block.Length)
            throw new InvalidDataException("Invalid Skyrim Xbox packed vertex bounds.");

        var positions = new float[vertices * 3];
        var normals = new float[vertices * 3];
        var tangents = new float[vertices * 3];
        var bitangents = new float[vertices * 3];
        var weights = new float[vertices * 4];
        var indices = new byte[vertices * 4];
        var uvs = new float[vertices * 2];
        for (var v = 0; v < vertices; v++)
        {
            var row = block.Slice((int)start + v * Stride, Stride);
            for (var axis = 0; axis < 3; axis++)
            {
                positions[v * 3 + axis] = HalfAt(row, axis * 2);
                normals[v * 3 + axis] = Signed(row[21 + axis]);
                tangents[v * 3 + axis] = Signed(row[29 + axis]);
            }
            bitangents[v * 3] = 2f * HalfAt(row, 6) - 1f;
            bitangents[v * 3 + 1] = Signed(row[20]);
            bitangents[v * 3 + 2] = Signed(row[28]);
            uvs[v * 2] = HalfAt(row, 24);
            uvs[v * 2 + 1] = HalfAt(row, 26);
            for (var slot = 0; slot < 4; slot++)
            {
                var weight = HalfAt(row, 8 + slot * 2);
                if (weight is < 0 or > 1)
                    throw new InvalidDataException("Invalid Skyrim Xbox packed bone weight.");
                weights[v * 4 + slot] = weight;
                indices[v * 4 + slot] = row[19 - slot];
            }
        }
        return new PackedGeometryData
        {
            IsSkyrimXboxPackedSkin = true,
            NumVertices = vertices,
            Positions = positions,
            Normals = normals,
            Tangents = tangents,
            Bitangents = bitangents,
            UVs = uvs,
            BoneWeights = weights,
            BoneIndices = indices,
            BsDataFlags = 0x1001
        };
    }

    private static uint Word(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);

    private static float HalfAt(ReadOnlySpan<byte> bytes, int offset)
    {
        var value = (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16BigEndian(bytes[offset..]));
        return float.IsFinite(value) ? value : throw new InvalidDataException("Nonfinite Skyrim Xbox packed value.");
    }

    private static float Signed(byte component) => component / 127.5f - 1f;
}

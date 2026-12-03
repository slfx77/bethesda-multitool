using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Utils;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     The render route's BSVertexData reader takes its attribute bits from <c>BsVertexAttributes</c> and its value rules
///     from <c>BsVertexColumns</c>; its output must not change. This file holds a private copy of the loop at 8e4e0e9a4
///     (<see cref="HeadLoop" />) and compares it with <see cref="BsVertexDataDecoder.Decode" /> on synthetic runs, bit for
///     bit: all 256 settings of the eight attribute bits, the precision chosen by version or not, stored positions or
///     not, both byte orders, and random descriptors whose stride and offset nibbles put fields anywhere in the vertex,
///     past it included. A run cut short throws the copy's exception type at every length. Control: the precision flag
///     flipped decodes other positions.
/// </summary>
public sealed class BsVertexDataDecoderSyntheticTests
{
    private const int Vertices = 4;

    /// <summary>
    ///     The settable attribute bits: Vertex, UVs, Normals, Tangents, Vertex_Colors, Skinned, Eye_Data, Full_Precision.
    /// </summary>
    private static readonly int[] AttributeBits = [0x001, 0x002, 0x008, 0x010, 0x020, 0x040, 0x100, 0x400];

    /// <summary>Positions read from the run, and supplied by the caller (none read).</summary>
    private static readonly bool[] StoredPositionChoices = [true, false];

    /// <summary>Every attribute setting, with random descriptors and payloads, decodes as the copied loop does.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Decode_EqualsTheHeadLoop_ForEveryAttributeSet(bool fullPrecisionByVersion, bool bigEndian)
    {
        var random = new Random(41 + (fullPrecisionByVersion ? 2 : 0) + (bigEndian ? 1 : 0));
        var flipDiffers = false;
        for (var setting = 0; setting < 256; setting++)
        {
            var attributes = Attributes(setting);
            foreach (var storedPositions in StoredPositionChoices)
            {
                var descriptor = RandomDescriptor(random, attributes);
                var vertexSize = (int)(descriptor & 0xF) * 4;
                var offset = random.Next(0, 9);
                var data = new byte[offset + (Vertices - 1) * vertexSize + 64 + random.Next(0, 8)];
                random.NextBytes(data);

                var expected = HeadLoop.Decode(data, offset, Vertices, descriptor, fullPrecisionByVersion, bigEndian,
                    storedPositions);
                var actual = BsVertexDataDecoder.Decode(data, offset, Vertices, descriptor, fullPrecisionByVersion,
                    bigEndian, storedPositions);
                AssertSame(expected, actual);

                var flipped = BsVertexDataDecoder.Decode(data, offset, Vertices, descriptor, !fullPrecisionByVersion,
                    bigEndian, storedPositions);
                flipDiffers |= !Bits(flipped.Positions).SequenceEqual(Bits(actual.Positions));
            }
        }

        Assert.True(flipDiffers);
    }

    /// <summary>
    ///     At every run length from none to complete, the decoder throws when the copied loop throws, with the same
    ///     exception type, and otherwise decodes the same streams.
    /// </summary>
    [Theory]
    [InlineData(0x01B, false)]
    [InlineData(0x43B, false)]
    [InlineData(0x03B, true)]
    [InlineData(0x07F, false)]
    public void Decode_ShortRun_ThrowsAsTheHeadLoop(int attributes, bool fullPrecisionByVersion)
    {
        var random = new Random(attributes);
        var descriptor = RandomDescriptor(random, attributes);
        var vertexSize = (int)(descriptor & 0xF) * 4;
        var complete = new byte[(Vertices - 1) * vertexSize + 64];
        random.NextBytes(complete);
        for (var length = 0; length <= complete.Length; length++)
        {
            var data = complete[..length];
            var expected = Thrown(() => HeadLoop.Decode(data, 0, Vertices, descriptor, fullPrecisionByVersion, false,
                true));
            var actual = Thrown(() => BsVertexDataDecoder.Decode(data, 0, Vertices, descriptor, fullPrecisionByVersion,
                false));
            Assert.Equal(expected, actual);
            if (expected is null)
            {
                AssertSame(HeadLoop.Decode(data, 0, Vertices, descriptor, fullPrecisionByVersion, false, true),
                    BsVertexDataDecoder.Decode(data, 0, Vertices, descriptor, fullPrecisionByVersion, false));
            }
        }

        Assert.NotNull(Thrown(() => BsVertexDataDecoder.Decode([], 0, Vertices, descriptor, fullPrecisionByVersion,
            false)));
    }

    private static int Attributes(int setting)
    {
        var attributes = 0;
        for (var bit = 0; bit < AttributeBits.Length; bit++)
        {
            if ((setting & (1 << bit)) != 0)
            {
                attributes |= AttributeBits[bit];
            }
        }

        return attributes;
    }

    /// <summary>
    ///     A descriptor with the attributes, a stride of 1 to 15 units and random UV, normal, tangent and color offsets.
    /// </summary>
    private static ulong RandomDescriptor(Random random, int attributes)
    {
        var descriptor = (ulong)(uint)attributes << 44;
        descriptor |= (ulong)(uint)random.Next(1, 16);
        descriptor |= (ulong)random.Next(0, 16) << 8;
        descriptor |= (ulong)random.Next(0, 16) << 16;
        descriptor |= (ulong)random.Next(0, 16) << 20;
        descriptor |= (ulong)random.Next(0, 16) << 24;
        return descriptor;
    }

    private static Type? Thrown(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception) when (exception is IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return exception.GetType();
        }
    }

    private static void AssertSame(HeadBuffers expected, BsVertexBuffers actual)
    {
        AssertSameBits(expected.Positions, actual.Positions);
        AssertSameBits(expected.Normals, actual.Normals);
        AssertSameBits(expected.Tangents, actual.Tangents);
        AssertSameBits(expected.Bitangents, actual.Bitangents);
        AssertSameBits(expected.Uvs, actual.Uvs);
        Assert.Equal(expected.Colors, actual.Colors);
    }

    private static void AssertSameBits(float[]? expected, float[]? actual)
    {
        if (expected is null)
        {
            Assert.Null(actual);
            return;
        }

        Assert.NotNull(actual);
        Assert.Equal(expected.Length, actual.Length);
        Assert.True(Bits(expected).SequenceEqual(Bits(actual)));
    }

    private static ReadOnlySpan<int> Bits(float[] values)
    {
        return MemoryMarshal.Cast<float, int>(values.AsSpan());
    }

    /// <summary>BsVertexDataDecoder.Decode at 8e4e0e9a4, transcribed once (its comments dropped).</summary>
    private static class HeadLoop
    {
        internal static HeadBuffers Decode(byte[] data, int offset, int vertexCount, ulong vertexDesc,
            bool fullPrecisionByVersion, bool bigEndian, bool hasStoredPositions)
        {
            var vertexSize = (int)(vertexDesc & 0xF) * 4;
            var attributes = (vertexDesc >> 44) & 0xFFF;
            var hasNormal = (attributes & 0x8) != 0;
            var hasTangent = (attributes & 0x10) != 0;
            var hasUv = (attributes & 0x2) != 0;
            var hasColor = (attributes & 0x20) != 0;
            var fullPrecisionPos = fullPrecisionByVersion || (attributes & 0x400) != 0;
            var uvOffset = (int)((vertexDesc >> 8) & 0xF) * 4;
            var normalOffset = (int)((vertexDesc >> 16) & 0xF) * 4;
            var tangentOffset = (int)((vertexDesc >> 20) & 0xF) * 4;
            var colorOffset = (int)((vertexDesc >> 24) & 0xF) * 4;

            var positions = new float[vertexCount * 3];
            var normals = hasNormal ? new float[vertexCount * 3] : null;
            var tangents = hasTangent ? new float[vertexCount * 3] : null;
            var bitangents = hasTangent && hasNormal ? new float[vertexCount * 3] : null;
            var uvs = hasUv ? new float[vertexCount * 2] : null;
            var colors = hasColor ? new byte[vertexCount * 4] : null;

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
                        positions[v * 3] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase, bigEndian));
                        positions[v * 3 + 1] =
                            BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 2, bigEndian));
                        positions[v * 3 + 2] =
                            BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 4, bigEndian));
                    }
                }

                if (normals != null)
                {
                    var n = vbase + normalOffset;
                    normals[v * 3] = data[n] / 127.5f - 1f;
                    normals[v * 3 + 1] = data[n + 1] / 127.5f - 1f;
                    normals[v * 3 + 2] = data[n + 2] / 127.5f - 1f;
                }

                if (tangents != null)
                {
                    var t = vbase + tangentOffset;
                    tangents[v * 3] = data[t] / 127.5f - 1f;
                    tangents[v * 3 + 1] = data[t + 1] / 127.5f - 1f;
                    tangents[v * 3 + 2] = data[t + 2] / 127.5f - 1f;
                    if (bitangents != null)
                    {
                        if (hasStoredPositions)
                        {
                            bitangents[v * 3] = fullPrecisionPos
                                ? BinaryUtils.ReadFloat(data, vbase + 12, bigEndian)
                                : BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, vbase + 6, bigEndian));
                        }

                        bitangents[v * 3 + 1] = data[vbase + normalOffset + 3] / 127.5f - 1f;
                        bitangents[v * 3 + 2] = data[t + 3] / 127.5f - 1f;
                    }
                }

                if (uvs != null)
                {
                    var u = vbase + uvOffset;
                    uvs[v * 2] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, u, bigEndian));
                    uvs[v * 2 + 1] = BinaryUtils.HalfToFloat(BinaryUtils.ReadUInt16(data, u + 2, bigEndian));
                }

                if (colors != null)
                {
                    var c = vbase + colorOffset;
                    colors[v * 4] = data[c];
                    colors[v * 4 + 1] = data[c + 1];
                    colors[v * 4 + 2] = data[c + 2];
                    colors[v * 4 + 3] = data[c + 3];
                }
            }

            return new HeadBuffers(positions, normals, tangents, bitangents, uvs, colors);
        }
    }

    private sealed record HeadBuffers(
        float[] Positions,
        float[]? Normals,
        float[]? Tangents,
        float[]? Bitangents,
        float[]? Uvs,
        byte[]? Colors);
}

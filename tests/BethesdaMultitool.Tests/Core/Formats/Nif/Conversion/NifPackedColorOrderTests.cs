using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>
///     The legacy converter's packed vertex-color order on hand-laid blocks: a big-endian D3DCOLOR is stored A, R, G, B
///     on the Xbox 360 and A, G, B, R on the PlayStation 3 (measured 2026-09-24 on L1 and L4,
///     docs/design/cut1a-nif-reader-plan-20260924.md), and the extractor writes R, G, B, A for either console. The
///     platform touches the colors only: the L4 bone indices read byte[3 - k] on both consoles. A color is four bytes
///     in memory order, so a little-endian block (the Oblivion Xbox 360 final's, OB-X360-PACKED-NIF; measured A, R, G,
///     B by OB-X360-MEASURE and its verifier) reads the same way.
/// </summary>
/// <remarks>
///     The blocks are laid out here from the measured layouts (L1: stride 40, the color at +16; L4: stride 52, the bone
///     indices at +16 and the color at +28), never from the production layout table. The three vertices are stored as
///     80 10 50 C0, FF 7F 7F 7F and 40 FF 00 20; the expected outputs are pinned literals worked by hand. Control: the
///     X360 reading fails the PS3 literals on vertices 0 and 2 (the grey vertex 1 reads the same under both orders), so
///     the PS3 assertion fails on the extractor before the platform was threaded through, which read every big-endian
///     color as X360.
/// </remarks>
public sealed class NifPackedColorOrderTests
{
    private const uint Half4 = 16;
    private const uint Half2 = 14;
    private const uint Byte4 = 28;

    /// <summary>Each vertex's four stored color bytes, in memory order.</summary>
    private static readonly byte[][] StoredColors =
    [
        [0x80, 0x10, 0x50, 0xC0],
        [0xFF, 0x7F, 0x7F, 0x7F],
        [0x40, 0xFF, 0x00, 0x20]
    ];

    /// <summary>The X360 reading, R, G, B, A per vertex: stored (A, R, G, B).</summary>
    private static readonly byte[] X360Rgba =
    [
        0x10, 0x50, 0xC0, 0x80,
        0x7F, 0x7F, 0x7F, 0xFF,
        0xFF, 0x00, 0x20, 0x40
    ];

    /// <summary>The PS3 reading, R, G, B, A per vertex: stored (A, G, B, R).</summary>
    private static readonly byte[] Ps3Rgba =
    [
        0xC0, 0x10, 0x50, 0x80,
        0x7F, 0x7F, 0x7F, 0xFF,
        0x20, 0xFF, 0x00, 0x40
    ];

    /// <summary>
    ///     The stored bytes taken as R, G, B, A: what a little-endian block read before OB-X360-PACKED-NIF, never
    ///     measured (no little-endian packed file had been read).
    /// </summary>
    private static readonly byte[] StoredOrderRgba =
    [
        0x80, 0x10, 0x50, 0xC0,
        0xFF, 0x7F, 0x7F, 0x7F,
        0x40, 0xFF, 0x00, 0x20
    ];

    /// <summary>Each vertex's four stored bone-index bytes (L4 +16), in memory order.</summary>
    private static readonly byte[][] StoredIndices =
    [
        [0x01, 0x02, 0x03, 0x04],
        [0x05, 0x06, 0x07, 0x08],
        [0x09, 0x0A, 0x0B, 0x0C]
    ];

    /// <summary>The bone indices on both consoles: byte[3 - k].</summary>
    private static readonly byte[] BigEndianIndices =
    [
        0x04, 0x03, 0x02, 0x01,
        0x08, 0x07, 0x06, 0x05,
        0x0C, 0x0B, 0x0A, 0x09
    ];

    [Theory]
    [InlineData("L1")]
    [InlineData("L4")]
    public void Extract_X360_ReadsTheStoredColorAsARGB(string layout)
    {
        var block = PackedBlock(Layout(layout), true);

        Assert.Equal(X360Rgba, Extract(block, true, NifPackedPlatform.X360).VertexColors);

        // The four-argument overload (every caller with no install context) is the X360 reading: checked against the
        // literals, not against the call it delegates to.
        var packed = NifPackedDataExtractor.Extract(block, 0, block.Length, true);
        Assert.NotNull(packed);
        Assert.Equal(X360Rgba, packed.VertexColors);
    }

    [Theory]
    [InlineData("L1")]
    [InlineData("L4")]
    public void Extract_Ps3_ReadsTheStoredColorAsAGBR(string layout)
    {
        var block = PackedBlock(Layout(layout), true);

        Assert.Equal(Ps3Rgba, Extract(block, true, NifPackedPlatform.Ps3).VertexColors);

        // Control: the X360 reading of the same block fails the PS3 literals on vertices 0 and 2 and agrees on the
        // grey vertex 1, so the assertion above can tell the two orders apart.
        var x360 = Assert.IsType<byte[]>(Extract(block, true, NifPackedPlatform.X360).VertexColors);
        Assert.NotEqual(Ps3Rgba[..4], x360[..4]);
        Assert.Equal(Ps3Rgba[4..8], x360[4..8]);
        Assert.NotEqual(Ps3Rgba[8..], x360[8..]);
    }

    [Fact]
    public void Extract_L4BoneIndices_AreTheSameOnBothConsoles()
    {
        var block = PackedBlock(Layout("L4"), true);

        Assert.Equal(BigEndianIndices, Extract(block, true, NifPackedPlatform.X360).BoneIndices);
        Assert.Equal(BigEndianIndices, Extract(block, true, NifPackedPlatform.Ps3).BoneIndices);

        // Control: the four stored index bytes of every vertex differ, so any other order, the PS3 color order
        // (04 02 03 01 for vertex 0) included, fails the PS3 assertion above.
        Assert.All(StoredIndices, stored => Assert.Equal(4, stored.Distinct().Count()));
    }

    /// <summary>
    ///     A little-endian block reads its colors in the platform's memory order, as a big-endian one does: A, R, G, B
    ///     under the X360 (the Oblivion Xbox 360 final's measured order), A, G, B, R under the PS3. Control: the stored
    ///     order taken as R, G, B, A (the reading before) differs from the X360 reading on every vertex, the grey one
    ///     included (its alpha leads), so it fails the first assertion.
    /// </summary>
    [Theory]
    [InlineData("L1")]
    [InlineData("L4")]
    public void Extract_LittleEndian_ReadsTheStoredColorInThePlatformOrder(string layout)
    {
        var block = PackedBlock(Layout(layout), false);

        Assert.Equal(X360Rgba, Extract(block, false, NifPackedPlatform.X360).VertexColors);
        Assert.Equal(Ps3Rgba, Extract(block, false, NifPackedPlatform.Ps3).VertexColors);

        for (var v = 0; v < StoredColors.Length; v++)
        {
            Assert.NotEqual(StoredOrderRgba[(v * 4)..(v * 4 + 4)], X360Rgba[(v * 4)..(v * 4 + 4)]);
        }
    }

    private static PackedLayout Layout(string id)
    {
        return id switch
        {
            "L1" => new PackedLayout(40,
                [(Half4, 0), (Half4, 8), (Byte4, 16), (Half2, 20), (Half4, 24), (Half4, 32)], 16, null),
            "L4" => new PackedLayout(52,
                [(Half4, 0), (Half4, 8), (Byte4, 16), (Half4, 20), (Byte4, 28), (Half2, 32), (Half4, 36), (Half4, 44)],
                28, 16),
            _ => throw new ArgumentOutOfRangeException(nameof(id), id, "not a color layout")
        };
    }

    private static PackedGeometryData Extract(byte[] block, bool bigEndian, NifPackedPlatform platform)
    {
        var packed = NifPackedDataExtractor.Extract(block, 0, block.Length, bigEndian, platform);
        Assert.NotNull(packed);
        Assert.Equal(StoredColors.Length, packed.NumVertices);
        return packed;
    }

    /// <summary>
    ///     A BSPackedAdditionalGeometryData body in the given byte order: the vertex count, the stream table (type,
    ///     unit size, total size, stride, block index 0, offset, flags 0), then one data block holding every vertex at
    ///     the layout's stride. Positions are small halves; +8 holds a unit normal (L1) or the weights (1, 0, 0, 0)
    ///     (L4); the color and index bytes are the stored bytes; everything else is zero.
    /// </summary>
    private static byte[] PackedBlock(PackedLayout layout, bool bigEndian)
    {
        var count = StoredColors.Length;
        var vertices = new byte[count * layout.Stride];
        for (var v = 0; v < count; v++)
        {
            var at = v * layout.Stride;
            WriteHalf4(vertices, at, bigEndian, 0.5f * v, 0.25f, -1f, 1f);
            if (layout.Indices is { } indices)
            {
                WriteHalf4(vertices, at + 8, bigEndian, 1f, 0f, 0f, 0f);
                StoredIndices[v].CopyTo(vertices, at + indices);
            }
            else
            {
                WriteHalf4(vertices, at + 8, bigEndian, 0f, 0f, 1f, 1f);
            }

            StoredColors[v].CopyTo(vertices, at + layout.Color);
        }

        var block = new List<byte>();
        AddU16(block, count, bigEndian);
        AddU32(block, (uint)layout.Streams.Length, bigEndian);
        foreach (var (type, offset) in layout.Streams)
        {
            var unit = type == Half4 ? 8u : 4u;
            AddU32(block, type, bigEndian);
            AddU32(block, unit, bigEndian);
            AddU32(block, unit * (uint)count, bigEndian);
            AddU32(block, (uint)layout.Stride, bigEndian);
            AddU32(block, 0, bigEndian);
            AddU32(block, (uint)offset, bigEndian);
            block.Add(0);
        }

        AddU32(block, 1, bigEndian); // data blocks
        block.Add(1); // has data
        AddU32(block, (uint)vertices.Length, bigEndian); // block size
        AddU32(block, 1, bigEndian); // inner blocks
        AddU32(block, 0, bigEndian); // inner block offset
        AddU32(block, 1, bigEndian); // data sizes
        AddU32(block, (uint)vertices.Length, bigEndian);
        block.AddRange(vertices);
        AddU32(block, 0, bigEndian); // shader index
        AddU32(block, (uint)vertices.Length, bigEndian); // total size
        return block.ToArray();
    }

    private static void WriteHalf4(byte[] buffer, int at, bool bigEndian, float x, float y, float z, float w)
    {
        WriteU16(buffer.AsSpan(at), BitConverter.HalfToUInt16Bits((Half)x), bigEndian);
        WriteU16(buffer.AsSpan(at + 2), BitConverter.HalfToUInt16Bits((Half)y), bigEndian);
        WriteU16(buffer.AsSpan(at + 4), BitConverter.HalfToUInt16Bits((Half)z), bigEndian);
        WriteU16(buffer.AsSpan(at + 6), BitConverter.HalfToUInt16Bits((Half)w), bigEndian);
    }

    private static void WriteU16(Span<byte> target, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(target, value);
        }
    }

    private static void AddU16(List<byte> block, int value, bool bigEndian)
    {
        var bytes = new byte[2];
        WriteU16(bytes, (ushort)value, bigEndian);
        block.AddRange(bytes);
    }

    private static void AddU32(List<byte> block, uint value, bool bigEndian)
    {
        var bytes = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        block.AddRange(bytes);
    }

    /// <summary>A hand-laid packed layout: stride, streams (type, offset), the color and the index offsets.</summary>
    private sealed record PackedLayout(int Stride, (uint Type, int Offset)[] Streams, int Color, int? Indices);
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for <see cref="BosWorldTexturePack" /> (implementation plan S3; docs/formats/bos-level-worlds.md
///     9.2 to 9.4): a hand-built chunk per console reads into descriptors at the console's stride with the data offset in
///     the console's field, block groups and descriptor-relative offsets; reading it at the other console's stride
///     misreads it; framing outside the pack refuses the pack; a malformed data area costs only its own descriptor; and
///     elements resolve by cell and descriptor offset.
/// </summary>
public sealed class BosWorldTexturePackTests
{
    private const string Name = "SYNTH";

    /// <summary>
    ///     Two descriptors sharing one palette: 20 x 10 texels (a 2 x 1 grid, both blocks in one group) and 16 x 16 (one
    ///     block), the data areas laid out last so the second one's terminator is the chunk's final byte.
    /// </summary>
    private static (byte[] Chunk, Layout Layout) TwoTextures(BosPlatform platform)
    {
        var b = new ChunkBuilder(platform, 2);
        b.SetDescriptor(0, 20, 10);
        b.SetDescriptor(1, 16, 16);
        var palette = b.Append(PaletteBlock(DistinctColours(_ => 0x80),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode));
        var x = b.Append(RawBlock(i => i));
        var y = b.Append(RawBlock(i => 255 - i));
        var z = b.Append(RawBlock(_ => 5));
        var data0 = b.AppendDataArea(0, palette, new Group(0, 0, 1, 0, x, y));
        var data1 = b.AppendDataArea(1, palette, new Group(0, 0, 0, 0, z));
        return (b.Build(), new Layout(palette, x, y, z, data0, data1));
    }

    private static BosWorldTexturePack Read(byte[] chunk, BosPlatform platform)
    {
        var (pack, cells) = Pack(chunk);
        Assert.True(BosWorldTexturePack.TryRead(pack, cells, platform, Name, out var read, out var error), error);
        return read;
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void TryRead_ReadsDescriptorsAtTheConsolesStrideAndTheirBlockGroups(BosPlatform platform)
    {
        var (bytes, l) = TwoTextures(platform);
        var stride = platform == BosPlatform.Ps2 ? 0x40 : 0x38;

        var pack = Read(bytes, platform);

        Assert.True(pack.LeadingBytesZero);
        var chunk = Assert.Single(pack.Chunks);
        Assert.Equal((FirstCell, Sector, bytes.Length), (chunk.CellNumber, chunk.PackOffset, chunk.Length));
        Assert.True(chunk.HeaderReservedZero);
        Assert.Equal(2, chunk.Descriptors.Count);

        var d0 = chunk.Descriptors[0];
        var d1 = chunk.Descriptors[1];
        Assert.Equal((0x40, 0x40 + stride), (d0.Offset, d1.Offset));
        Assert.Equal((20, 10, 16, 16), (d0.Width, d0.Height, d1.Width, d1.Height));
        Assert.All(chunk.Descriptors, d => Assert.Equal(DescriptorFlags, d.Flags));
        Assert.All(chunk.Descriptors, d => Assert.True(d.ReservedBytesZero));
        Assert.All(chunk.Descriptors, d => Assert.Equal(stride, d.Raw.Length));
        Assert.Equal((uint)(l.Data0 - d0.Offset), d0.DataOffset);
        Assert.Equal((uint)(l.Data1 - d1.Offset), d1.DataOffset);
        Assert.Equal(platform == BosPlatform.Ps2 ? (ushort)0x38 : (ushort)0, d0.Ps2Word04);
        Assert.Equal(platform == BosPlatform.Ps2 ? Ps2Tex0 : 0u, d0.Ps2Tex0);

        // ⚑ Every offset in the data area is relative to the descriptor; the reader resolves blocks to the chunk.
        Assert.Equal((uint)(l.Palette - d0.Offset), d0.PaletteOffset);
        Assert.Equal((uint)(l.Palette - d1.Offset), d1.PaletteOffset);
        Assert.Equal(l.Palette, d0.PaletteBlockOffset);
        Assert.Equal(l.Palette, d1.PaletteBlockOffset);
        var group = Assert.Single(d0.Groups);
        Assert.Equal((0, 0, 1, 0), (group.X0, group.Y0, group.X1, group.Y1));
        Assert.Equal([(uint)(l.X - d0.Offset), (uint)(l.Y - d0.Offset)], group.BlockOffsets);
        Assert.Equal([new BosWorldTextureBlock(0, 0, l.X), new BosWorldTextureBlock(1, 0, l.Y)], d0.Blocks);
        Assert.Equal(l.Data0 + 4 + 4 + 8 + 1, d0.DataEnd);
        Assert.Equal(bytes.Length, d1.DataEnd);
        Assert.All(chunk.Descriptors, d => Assert.Null(d.Problem));
        Assert.Equal((2, 1, 0), (d0.BlockColumns, d0.BlockRows, d0.MissingBlocks));

        // Both decode: block (1, 0) of the first holds 255 - i, cropped to 4 x 10; the second is all 5.
        Assert.True(BosWorldTextureCodec.TryDecode(chunk, d0, out var first, out var error), error);
        Assert.Equal(3 * 16 + 5, first.Indices[3 * 20 + 5]);
        Assert.Equal(255 - (2 * 16 + 1), first.Indices[2 * 20 + 17]);
        Assert.True(BosWorldTextureCodec.TryDecode(chunk, d1, out var second, out error), error);
        Assert.All(second.Indices, v => Assert.Equal(5, v));
    }

    [Fact]
    public void Descriptors_ReadAtTheOtherConsolesStride_AreMisread()
    {
        // Control for the stride and the data-offset field: a PS2 chunk read as Xbox finds the PS2 flags where the
        // Xbox keeps its data offset, and its second descriptor inside the first's zero tail.
        var asXbox = Assert.Single(Read(TwoTextures(BosPlatform.Ps2).Chunk, BosPlatform.Xbox).Chunks);
        Assert.Equal(0x38u, asXbox.Descriptors[0].Flags);
        Assert.Equal(DescriptorFlags, asXbox.Descriptors[0].DataOffset);
        Assert.Contains("is 0 x 0 texels", asXbox.Descriptors[1].Problem, StringComparison.Ordinal);

        // An Xbox chunk read as PS2 finds a zero data offset, so its "palette offset" is the descriptor's own size
        // words (20 | 10 << 16), far outside the chunk.
        var asPs2 = Assert.Single(Read(TwoTextures(BosPlatform.Xbox).Chunk, BosPlatform.Ps2).Chunks);
        Assert.Equal(0u, asPs2.Descriptors[0].DataOffset);
        Assert.Contains($"names its palette block at {0x40 + (20 | (10 << 16))}", asPs2.Descriptors[0].Problem,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TryRead_RefusesFramingOutsideThePack()
    {
        var (bytes, _) = TwoTextures(BosPlatform.Ps2);
        var (pack, cells) = Pack(bytes);
        Assert.True(BosWorldTexturePack.TryRead(pack, cells, BosPlatform.Ps2, Name, out _, out _));

        var cases = new (BosWorldTextureCell[] Cells, byte[] Pack, string Message)[]
        {
            ([new BosWorldTextureCell(FirstCell, pack.Length - 16, 64)], pack, "outside the"),
            ([new BosWorldTextureCell(FirstCell, Sector, 32)], pack, "shorter than its 64-byte header"),
            ([cells[0], cells[0]], pack, "is listed twice"),
            (cells, WithDescriptorCount(pack, 1000), "declares 1000 descriptors, which do not fit")
        };
        foreach (var (badCells, badPack, message) in cases)
        {
            Assert.False(BosWorldTexturePack.TryRead(badPack, badCells, BosPlatform.Ps2, Name, out _, out var error));
            Assert.Contains(message, error, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("grid", "has a block group (0, 0)..(2, 0) outside its 2 x 1 block grid")]
    [InlineData("inverted", "has a block group (1, 0)..(0, 0) outside its 2 x 1 block grid")]
    [InlineData("block", "names block (0, 0) at")]
    [InlineData("palette", "names its palette block at")]
    [InlineData("data", "has its data area at")]
    [InlineData("zero", "is 0 x 10 texels")]
    [InlineData("oversize", "is 1025 x 10 texels")]
    public void Descriptor_WithAMalformedDataArea_CarriesItsProblemAndTheOtherDescriptorStillDecodes(string mutation,
        string message)
    {
        var (bytes, l) = TwoTextures(BosPlatform.Ps2);
        switch (mutation)
        {
            case "grid":
                bytes[l.Data0 + 6] = 2;
                break;
            case "inverted":
                bytes[l.Data0 + 4] = 1;
                bytes[l.Data0 + 6] = 0;
                break;
            case "block":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(l.Data0 + 8), 0x7FFFFF00);
                break;
            case "palette":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(l.Data0), 0xFFFFFF00);
                break;
            case "data":
                BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(0x40 + BosWorldTexturePack.Ps2DataOffsetField),
                    0x7FFFFF00);
                break;
            case "zero":
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x40), 0);
                break;
            default:
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x40), BosWorldTexturePack.MaxDimension + 1);
                break;
        }

        var chunk = Assert.Single(Read(bytes, BosPlatform.Ps2).Chunks);

        Assert.Contains(message, chunk.Descriptors[0].Problem, StringComparison.Ordinal);
        Assert.Equal(0, chunk.Descriptors[0].MissingBlocks);
        Assert.False(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[0], out _, out var error));
        Assert.Contains(message, error, StringComparison.Ordinal);
        Assert.Null(chunk.Descriptors[1].Problem);
        Assert.True(BosWorldTextureCodec.TryDecode(chunk, chunk.Descriptors[1], out _, out error), error);
    }

    [Fact]
    public void Descriptor_ListingABlockTwice_CarriesAProblem()
    {
        var b = new ChunkBuilder(BosPlatform.Xbox, 1);
        b.SetDescriptor(0, 16, 16);
        var palette = b.Append(PaletteBlock(DistinctColours(_ => 0x80),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode));
        var block = b.Append(RawBlock(i => i));
        b.AppendDataArea(0, palette, new Group(0, 0, 0, 0, block), new Group(0, 0, 0, 0, block));

        var chunk = Assert.Single(Read(b.Build(), BosPlatform.Xbox).Chunks);

        Assert.Contains("lists block (0, 0) twice", chunk.Descriptors[0].Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BosPlatform.Ps2)]
    [InlineData(BosPlatform.Xbox)]
    internal void TryFind_ResolvesAnElementByItsOwnCellAndDescriptorOffset(BosPlatform platform)
    {
        var pack = Read(TwoTextures(platform).Chunk, platform);
        var stride = (uint)BosWorldTexturePack.DescriptorStride(platform);
        var cell = (short)FirstCell;

        Assert.True(pack.TryFind(Element(cell, 0x40), out var chunk, out var first));
        Assert.Equal((FirstCell, 0), (chunk.CellNumber, first.Index));
        Assert.True(pack.TryFind(Element(cell, 0x40 + stride), out _, out var second));
        Assert.Equal(1, second.Index);

        // Not a descriptor start, past the K descriptors, untextured (cell 0), a cell with no chunk, an unknown cell.
        Assert.False(pack.TryFind(Element(cell, 0x41), out _, out _));
        Assert.False(pack.TryFind(Element(cell, 0x40 + 2 * stride), out _, out _));
        Assert.False(pack.TryFind(Element(0, 0x40), out _, out _));
        Assert.False(pack.TryFind(Element((short)(FirstCell + 1), 0x40), out _, out _));
        Assert.False(pack.TryFind(Element((short)(FirstCell + 7), 0x40), out _, out _));
    }

    [Fact]
    public void LeadingBytes_ThatAreNotZero_AreReportedNotRefused()
    {
        var (pack, cells) = Pack(TwoTextures(BosPlatform.Ps2).Chunk);
        pack[100] = 1;

        Assert.True(BosWorldTexturePack.TryRead(pack, cells, BosPlatform.Ps2, Name, out var read, out var error), error);
        Assert.False(read.LeadingBytesZero);
    }

    private static byte[] WithDescriptorCount(byte[] pack, uint count)
    {
        var copy = (byte[])pack.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(copy.AsSpan(Sector), count);
        return copy;
    }

    /// <summary>Where <see cref="TwoTextures" /> put each part, as chunk offsets.</summary>
    private sealed record Layout(int Palette, int X, int Y, int Z, int Data0, int Data1);
}

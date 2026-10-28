using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

public sealed class NifRenderPropertyTests
{
    [Fact]
    public void RenderProperties_ReadStencilAlphaAndModernMaterialValues()
    {
        var data = new byte[128];

        WriteNiObjectNetHeader(data, 0, true);
        WriteUInt16(data, 12, 3 << 10, true);

        WriteNiObjectNetHeader(data, 16, true);
        WriteUInt16(data, 28, 4844, true);
        data[30] = 96;

        WriteNiObjectNetHeader(data, 32, true);
        WriteFloat(data, 68, 12f, true);
        WriteFloat(data, 72, 0.35f, true);

        var nif = CreateNifInfo(
            [
                ("NiStencilProperty", 0, 14),
                ("NiAlphaProperty", 16, 15),
                ("NiMaterialProperty", 32, 48)
            ],
            0x14020007,
            34,
            true);

        var propertyRefs = new List<int> { 0, 1, 2 };
        var isDoubleSided = NifBlockParsers.ReadIsDoubleSided(data, nif, propertyRefs);
        NifBlockParsers.ReadAlphaProperty(
            data,
            nif,
            propertyRefs,
            out var hasAlphaBlend,
            out var hasAlphaTest,
            out var alphaTestThreshold,
            out var alphaTestFunction,
            out var srcBlendMode,
            out var dstBlendMode);
        var materialAlpha = NifBlockParsers.ReadMaterialAlpha(data, nif, propertyRefs);
        var materialGlossiness = NifBlockParsers.ReadMaterialGlossiness(data, nif, propertyRefs);

        Assert.True(isDoubleSided);
        Assert.False(hasAlphaBlend);
        Assert.True(hasAlphaTest);
        Assert.Equal((byte)96, alphaTestThreshold);
        Assert.Equal((byte)4, alphaTestFunction);
        Assert.Equal((byte)6, srcBlendMode);
        Assert.Equal((byte)7, dstBlendMode);
        Assert.Equal(12f, materialGlossiness, 3);
        Assert.Equal(0.35f, materialAlpha, 3);
    }

    [Fact]
    public void MaterialAlpha_ReadsLegacyLayout()
    {
        var data = new byte[128];

        WriteNiObjectNetHeader(data, 0, false);
        WriteUInt16(data, 12, 0, false);
        WriteFloat(data, 62, 24f, false);
        WriteFloat(data, 66, 0.6f, false);

        var nif = CreateNifInfo(
            [("NiMaterialProperty", 0, 70)],
            0x0A000100,
            20,
            false);

        var materialAlpha = NifBlockParsers.ReadMaterialAlpha(data, nif, [0]);
        var materialGlossiness = NifBlockParsers.ReadMaterialGlossiness(data, nif, [0]);

        Assert.Equal(24f, materialGlossiness, 3);
        Assert.Equal(0.6f, materialAlpha, 3);
    }

    // FIRE-1 part B (design D-8, verified): through 20.0.0.5 Draw Mode is the block's last u32. Stencil Function 4
    // makes the first u16 after NiObjectNET 0x0400, retail's pattern, which the old u16 read took as Draw Mode 1.
    [Theory]
    [InlineData(0x14000004u)]
    [InlineData(0x14000005u)]
    [InlineData(0x0A020000u)]
    [InlineData(0x0A01006Au)]
    public void StencilDrawMode_Tes4Layout_ReadsTheLastUInt32(uint binaryVersion)
    {
        var drawBoth = LegacyStencil(binaryVersion, false, 3);
        var drawCounterClockwise = LegacyStencil(binaryVersion, false, 1);

        Assert.Equal(12 + 29, drawBoth.Nif.Blocks[0].Size);
        Assert.True(NifBlockParsers.ReadIsDoubleSided(drawBoth.Data, drawBoth.Nif, [0]));
        // Near miss: the same body with Draw Mode 1. The old reader returned false for both; only the u32 splits them.
        Assert.False(NifBlockParsers.ReadIsDoubleSided(drawCounterClockwise.Data, drawCounterClockwise.Nif, [0]));
    }

    // Through 10.0.1.2 a Flags u16 precedes the legacy fields (body 31 bytes, Draw Mode at +27).
    [Theory]
    [InlineData(0x0A000100u)]
    [InlineData(0x0A000102u)]
    public void StencilDrawMode_Through10012_SkipsTheFlagsWord(uint binaryVersion)
    {
        var drawBoth = LegacyStencil(binaryVersion, true, 3);
        Assert.Equal(12 + 31, drawBoth.Nif.Blocks[0].Size);
        Assert.True(NifBlockParsers.ReadIsDoubleSided(drawBoth.Data, drawBoth.Nif, [0]));

        // Near miss: Draw Mode 0 at +27 while a reader that forgets the Flags word would read 3 at +25.
        var misplaced = LegacyStencil(binaryVersion, true, 0);
        WriteUInt16(misplaced.Data, 12 + 25, 3, false);
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(misplaced.Data.AsSpan(12 + 25, 4)));
        Assert.False(NifBlockParsers.ReadIsDoubleSided(misplaced.Data, misplaced.Nif, [0]));
    }

    // 20.1.0.3+ keeps the StencilFlags bitfield read (Fallout 3 onward, unchanged by FIRE-1).
    [Fact]
    public void StencilDrawMode_Fallout3Layout_ReadsFlagsBitsTenAndEleven()
    {
        var drawBoth = ModernStencil(3 << 10);
        var drawCounterClockwise = ModernStencil(1 << 10);

        Assert.True(NifBlockParsers.ReadIsDoubleSided(drawBoth.Data, drawBoth.Nif, [0]));
        Assert.False(NifBlockParsers.ReadIsDoubleSided(drawCounterClockwise.Data, drawCounterClockwise.Nif, [0]));
    }

    [Fact]
    public void StencilDrawMode_TruncatedLegacyBlock_ReturnsFalse()
    {
        var whole = LegacyStencil(0x14000004, false, 3);
        var data = whole.Data;
        var cut = CreateNifInfo([("NiStencilProperty", 0, 12 + 25)], 0x14000004, 11, false);

        Assert.True(NifBlockParsers.ReadIsDoubleSided(data, whole.Nif, [0]));
        Assert.False(NifBlockParsers.ReadIsDoubleSided(data, cut, [0]));
    }

    // FIRE-1 part A (design D-1, verified): through 20.0.0.5 Vertex Mode and Lighting Mode are u32 fields after Flags.
    [Fact]
    public void VertexColorProperty_LegacyLayout_ReadsTheUInt32Fields()
    {
        var plain = LegacyVertexColor(0x0000, 1, 0);
        // Near miss: Flags 0x0028 spells vertex mode 2 / lighting mode 1 in the 20.1.0.3+ bits; the u32 fields win.
        var misleadingFlags = LegacyVertexColor(0x0028, 1, 0);

        var read = NifBlockParsers.ReadVertexColorProperty(plain.Data, plain.Nif, [0]);
        var readDespiteFlags = NifBlockParsers.ReadVertexColorProperty(misleadingFlags.Data, misleadingFlags.Nif, [0]);

        Assert.True(read.HasValue);
        Assert.Equal(0, read.Value.BlockIndex);
        Assert.Equal((ushort)0, read.Value.Flags);
        Assert.Equal(1u, read.Value.SourceVertexMode);
        Assert.Equal(0u, read.Value.LightingMode);
        Assert.True(readDespiteFlags.HasValue);
        Assert.Equal((ushort)0x0028, readDespiteFlags.Value.Flags);
        Assert.Equal(1u, readDespiteFlags.Value.SourceVertexMode);
        Assert.Equal(0u, readDespiteFlags.Value.LightingMode);
    }

    [Fact]
    public void VertexColorProperty_ModernLayout_ReadsFlagBits()
    {
        // Exactly NiObjectNET + Flags: a reader that wanted the legacy u32 fields would run off the block.
        var data = new byte[14];
        WriteNiObjectNetHeader(data, 0, false);
        WriteUInt16(data, 12, 0x0028, false);
        var nif = CreateNifInfo([("NiVertexColorProperty", 0, 14)], 0x14020007, 34, false);

        var read = NifBlockParsers.ReadVertexColorProperty(data, nif, [0]);

        Assert.True(read.HasValue);
        Assert.Equal(2u, read.Value.SourceVertexMode);
        Assert.Equal(1u, read.Value.LightingMode);
    }

    [Fact]
    public void VertexColorProperty_AbsentOrTruncated_ReturnsNull()
    {
        var legacy = LegacyVertexColor(0x0000, 1, 0);
        var truncated = CreateNifInfo([("NiVertexColorProperty", 0, 12 + 9)], 0x14000004, 11, false);
        var material = CreateNifInfo([("NiMaterialProperty", 0, 12 + 10)], 0x14000004, 11, false);

        Assert.True(NifBlockParsers.ReadVertexColorProperty(legacy.Data, legacy.Nif, [0]).HasValue);
        Assert.False(NifBlockParsers.ReadVertexColorProperty(legacy.Data, truncated, [0]).HasValue);
        Assert.False(NifBlockParsers.ReadVertexColorProperty(legacy.Data, material, [0]).HasValue);
        Assert.False(NifBlockParsers.ReadVertexColorProperty(legacy.Data, legacy.Nif, []).HasValue);
    }

    private static (byte[] Data, NifInfo Nif) LegacyStencil(uint binaryVersion, bool withFlags, uint drawMode)
    {
        var bodyLength = (withFlags ? 2 : 0) + 1 + 7 * 4;
        var data = new byte[12 + bodyLength];
        WriteNiObjectNetHeader(data, 0, false);
        var pos = 12;
        if (withFlags)
        {
            WriteUInt16(data, pos, 0, false);
            pos += 2;
        }

        data[pos++] = 0; // Stencil Enabled
        WriteUInt32(data, pos, 4, false); // Stencil Function (TEST_GREATER)
        WriteUInt32(data, pos + 4, 0, false); // Stencil Ref
        WriteUInt32(data, pos + 8, uint.MaxValue, false); // Stencil Mask
        WriteUInt32(data, pos + 12, 0, false); // Fail Action
        WriteUInt32(data, pos + 16, 0, false); // Z Fail Action
        WriteUInt32(data, pos + 20, 0, false); // Pass Action
        WriteUInt32(data, pos + 24, drawMode, false); // Draw Mode
        return (data, CreateNifInfo([("NiStencilProperty", 0, data.Length)], binaryVersion, 11, false));
    }

    private static (byte[] Data, NifInfo Nif) ModernStencil(ushort flags)
    {
        var data = new byte[12 + 2 + 8];
        WriteNiObjectNetHeader(data, 0, false);
        WriteUInt16(data, 12, flags, false);
        WriteUInt32(data, 14, 0, false);
        WriteUInt32(data, 18, uint.MaxValue, false);
        return (data, CreateNifInfo([("NiStencilProperty", 0, data.Length)], 0x14020007, 34, false));
    }

    private static (byte[] Data, NifInfo Nif) LegacyVertexColor(ushort flags, uint vertexMode, uint lightingMode)
    {
        var data = new byte[12 + 10];
        WriteNiObjectNetHeader(data, 0, false);
        WriteUInt16(data, 12, flags, false);
        WriteUInt32(data, 14, vertexMode, false);
        WriteUInt32(data, 18, lightingMode, false);
        return (data, CreateNifInfo([("NiVertexColorProperty", 0, data.Length)], 0x14000004, 11, false));
    }

    private static NifInfo CreateNifInfo(
        (string TypeName, int DataOffset, int Size)[] blocks,
        uint binaryVersion,
        uint bsVersion,
        bool isBigEndian)
    {
        var nif = new NifInfo
        {
            BinaryVersion = binaryVersion,
            IsBigEndian = isBigEndian,
            BsVersion = bsVersion
        };

        for (var i = 0; i < blocks.Length; i++)
        {
            nif.Blocks.Add(new BlockInfo
            {
                Index = i,
                TypeName = blocks[i].TypeName,
                DataOffset = blocks[i].DataOffset,
                Size = blocks[i].Size
            });
        }

        return nif;
    }

    private static void WriteNiObjectNetHeader(byte[] data, int offset, bool be)
    {
        WriteInt32(data, offset, -1, be);
        WriteUInt32(data, offset + 4, 0, be);
        WriteInt32(data, offset + 8, -1, be);
    }

    private static void WriteUInt16(byte[] data, int offset, ushort value, bool be)
    {
        if (be)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset, 2), value);
            return;
        }

        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset, 2), value);
    }

    private static void WriteUInt32(byte[] data, int offset, uint value, bool be)
    {
        if (be)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset, 4), value);
            return;
        }

        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset, 4), value);
    }

    private static void WriteInt32(byte[] data, int offset, int value, bool be)
    {
        if (be)
        {
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(offset, 4), value);
            return;
        }

        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(offset, 4), value);
    }

    private static void WriteFloat(byte[] data, int offset, float value, bool be)
    {
        WriteInt32(data, offset, BitConverter.SingleToInt32Bits(value), be);
    }
}
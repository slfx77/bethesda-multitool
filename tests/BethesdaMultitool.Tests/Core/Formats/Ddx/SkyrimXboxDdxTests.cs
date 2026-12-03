// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using DDXConv;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>Original version-five framing and both consumer routes through the same declared mip chain.</summary>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimXboxDdxTests
{
    /// <summary>Other versions and 3XDR retain the existing parser.</summary>
    [Theory]
    [InlineData("3358444F04000005", true)]
    [InlineData("3358444F04000004", false)]
    [InlineData("3358445204000005", false)]
    [InlineData("3358444F0400", false)]
    public void RecognizesOnlyVersionFiveThreeXdo(string hex, bool expected)
    {
        ArgumentNullException.ThrowIfNull(hex);
        Assert.Equal(expected, SkyrimXboxDdx.IsVersionFive(Convert.FromHexString(hex)));
    }

    [Fact]
    public void OneStreamSharesTheTileAndKeepsAllThreeSmallBlocks()
    {
        var allocation = new byte[8192];
        // Xenos 4x4, 2x2, 1x1: logical origins (4,0), (2,0), (1,0) in blocks.
        allocation[256] = 0x11;
        allocation[32] = 0x22;
        allocation[8] = 0x33;
        var stream = StoreXMem(allocation);
        var header = Header(4, 3, 0x52, 0, allocation.Length, stream.Length, 0, 0);
        byte[] source = [.. header, .. stream];
        Assert.True(SkyrimXboxDdx.TryReadLayout(source, out var layout));
        Assert.Equal((4, 4, 3, 1), (layout.Width, layout.Height, layout.Levels, layout.StreamCount));
        var dds = SkyrimXboxDdx.Rebuild(source, null);
        Assert.Equal(128 + 24, dds.Length);
        Assert.Equal((byte)0x11, dds[129]);
        Assert.Equal((byte)0x22, dds[137]);
        Assert.Equal((byte)0x33, dds[145]);
    }

    [Fact]
    public void ExtraBasePrecedesTheOriginalChainAndOnlyTheCarverAcceptsFollowingBytes()
    {
        var source = ThreeStreams();
        byte[] carved = [.. source, 0xAB];
        Assert.True(SkyrimXboxDdx.TryReadLayout(carved, out var layout));
        Assert.Equal(new SkyrimXboxDdxLayout(64, 64, 7, 0x54, source.Length, 3, 49152, 16410), layout);
        Assert.Throws<InvalidDataException>(() => SkyrimXboxDdx.Rebuild(carved, null));
        var dds = SkyrimXboxDdx.Rebuild(source, null);
        Assert.Equal(7, BinaryPrimitives.ReadInt32LittleEndian(dds.AsSpan(28)));
        Assert.Equal("DXT5"u8.ToArray(), dds[84..88]);
        Assert.Equal((byte)0xC3, dds[128]); // Larger 64x64 base.
        Assert.Equal((byte)0xB2, dds[128 + 4096]); // Original 32x32 base.
        Assert.Equal((byte)0xA1, dds[128 + 4096 + 1024]); // Original chain starts at 16x16.
        Assert.Equal(128 + 4096 + 1024 + 256 + 64 + 16 + 16 + 16, dds.Length);
    }

    [Theory]
    [InlineData(0)] // Second surface prefix.
    [InlineData(35)] // A different valid block format.
    [InlineData(39)] // Width differs from twice the primary.
    [InlineData(47)] // Nonzero lower LOD.
    [InlineData(50)] // Nonzero mip address in the extra surface.
    [InlineData(52)] // Final XMem envelope.
    public void AnInconsistentEmbeddedSurfaceIsRefused(int relativeOffset)
    {
        var bytes = ThreeStreams();
        int embedded = 0x4C + 2 * 16410;
        bytes[embedded + relativeOffset] ^= relativeOffset switch
        {
            35 => 6, // 0x54 -> 0x52
            47 => 0x40,
            50 => 0x10,
            _ => (byte)1
        };
        Assert.False(SkyrimXboxDdx.TryReadLayout(bytes, out _));
        Assert.Throws<InvalidDataException>(() => SkyrimXboxDdx.Rebuild(bytes, null));
        Assert.False(SkyrimXboxDdx.TryReadLayout(bytes.AsSpan(0, embedded + 10), out _));
    }

    [Theory]
    [InlineData(0x24, 1)] // Wrong GPU pitch for the declared width.
    [InlineData(0x33, 1)] // Fetch uses a different component swizzle.
    [InlineData(0x3F, 1)] // Declared allocation differs by one byte.
    [InlineData(0x43, 1)] // First stream overlaps the next stream.
    [InlineData(0x47, 1)] // Extra descriptor at the wrong boundary.
    [InlineData(0x4E, 1)] // XMem terminal output disagrees with the GPU mip allocation.
    public void ACorruptPrimaryDescriptorOrFrameCannotBeCarved(int position, int mask)
    {
        var bytes = ThreeStreams();
        bytes[position] ^= (byte)mask;
        Assert.False(SkyrimXboxDdx.TryReadLayout(bytes, out _));
    }

    private static byte[] ThreeStreams()
    {
        var allocation = new byte[16384];
        Array.Fill(allocation, (byte)0xA1);
        var mips = StoreXMem(allocation);
        Array.Fill(allocation, (byte)0xB2);
        var original = StoreXMem(allocation);
        Array.Fill(allocation, (byte)0xC3);
        var larger = StoreXMem(allocation);
        var header = Header(32, 6, 0x54, 4, 49152, mips.Length, original.Length, larger.Length);
        var extra = Header(64, 1, 0x54, 0, 16384, 0, 0, 0);
        return [.. header, .. mips, .. original, .. extra[8..0x3C], .. larger];
    }

    private static byte[] Header(int edge, int levels, int format, int mipPages, int total, int first,
        int second, int third)
    {
        var b = new byte[0x4C];
        "3XDO"u8.CopyTo(b);
        b[7] = 5;
        void Word(int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(at), value);
        Word(8, 3);
        Word(12, 1);
        Word(28, 0xFFFF0000);
        Word(32, 0xFFFF0000);
        Word(0x24, 0x81000002);
        Word(0x28, (uint)format);
        Word(0x2C, (uint)((edge - 1) | ((edge - 1) << 13)));
        Word(0x30, 0xD10);
        Word(0x34, (uint)((levels - 1) << 6));
        Word(0x38, (uint)(0xA00 | (mipPages << 12)));
        Word(0x3C, (uint)total);
        Word(0x40, (uint)first);
        Word(0x44, (uint)second);
        Word(0x48, (uint)third);
        return b;
    }

    // One terminal XMem frame with a raw (type 3) LZX block, little-endian bitstream words and R0/R1/R2 = 1.
    private static byte[] StoreXMem(byte[] gpu)
    {
        var data = new byte[gpu.Length + 26];
        data[0] = 0xFF;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(1), (ushort)gpu.Length);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(3), (ushort)(gpu.Length + 16));
        uint bits = (3U << 28) | ((uint)gpu.Length << 4);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(5), (ushort)(bits >> 16));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(7), (ushort)bits);
        data[9] = data[13] = data[17] = 1;
        gpu.CopyTo(data, 21);
        return data;
    }

    /// <summary>Guards both exact compressed lengths, the reserved word, and the final XMem stream boundary.</summary>
    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData(0x43)]
    [InlineData(0x47)]
    [InlineData(0x4B)]
    [InlineData(0x4C)]
    public void CorruptFramingCannotReturnAPartialTexture(int changed)
    {
        var bytes = Read("actors/bear/bear.ddx");
        bytes[changed] ^= 1;
        Assert.Throws<InvalidDataException>(() => SkyrimXboxDdx.Rebuild(bytes, null));
    }

    /// <summary>The native GPU loader, model/gallery codec and Assets export produce the full original Xbox surface.</summary>
    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData("bear.ddx", "a52852421e1b6173a47440f69e98a3a1c5c5ce2ada2d2e995466c8c0cbcb5c55",
        "445b648155b291a804efd1bc0052890a1886b3f6267a8400b2eb1fefd93281d7", 1024, 11)]
    [InlineData("bear_n.ddx", "19777e8f8ae517176a801a729efb42dc2e7157209acb973753176656b65de5ec",
        "efd4161fdcc574cd7525ddbab737e6d1b317ee76733f3b379507f5762c9d59d7", 512, 10)]
    public void OriginalBearTexturesReachNativeAndModelReaders(string name, string inputSha, string outputSha,
        int edge, int levels)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bytes = Read("actors/bear/" + name);
        Assert.Equal(inputSha, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var native = NifTextureLoader.ConvertDdxIfNeeded(bytes);
        Assert.Equal(outputSha, Convert.ToHexStringLower(SHA256.HashData(native)));
        Assert.Equal(edge, BinaryPrimitives.ReadInt32LittleEndian(native.AsSpan(16)));
        Assert.Equal(levels, BinaryPrimitives.ReadInt32LittleEndian(native.AsSpan(28)));
        var diagnostics = new DecodeDiagnostics();
        Assert.Equal(native, NifTextureCodec.Instance.RelayoutDdx(bytes, diagnostics));
        Assert.True(diagnostics.IsLossless);
        Assert.True(diagnostics.SurfaceBlockTotal > 0);
        Assert.Equal(native, new DdxConverter().ConvertFromMemoryWithResult(bytes).OutputData);
    }

    /// <summary>Original Xbox streams measured with an independent LZX decoder and tile-address walker.</summary>
    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [InlineData("clothes/fineclothes01/outfitm.ddx", 512, 512, 10, "DXT5", 2,
        "eb253d9f3dafc660a2a4783e6ceedff882185d0ac5df7f872e18fa6ec8b9d27f",
        "ec4a6ed54265d0276dddbc1a2ef78ad831f51d26f3c8031ff4ba8446e7ce1ae6")]
    [InlineData("clutter/bones/deerskull.ddx", 512, 512, 10, "DXT1", 3,
        "ca0af162dfbb529784145ac0d5a424ea1dbe1a71c18e31b753b78562ffc18003",
        "f026612a5f89a68e0d63f6ab45764d24826a215bc76b9832b38241b73e828344")]
    [InlineData("weapons/iron/quiver.ddx", 512, 512, 10, "DXT3", 3,
        "1e0e7f3c938cece0a2749fa30e111cfcdc7460b70002472994beb0e10459dbb0",
        "65c24f43fbc03c27489a02c613213cb6c1f960d6f391be56629e71fe4accff72")]
    [InlineData("weapons/elven/scabbard/scabbard.ddx", 512, 512, 10, "DXT5", 3,
        "b40d9ff0dc3a7687683d70c13cbb194842f605f407b8d985f877a65705e734d1",
        "544c9e1400aedc778e42b8bc842ea058756679b8d5cd6358906069903a32d5e4")]
    [InlineData("clutter/blacksmith/blacksmithnovicetongs01_n.ddx", 64, 32, 7, "DXT1", 1,
        "71778ea06de8924f2566008858a8923abc91d236fc3b0754b1b5aea9adbdcec2",
        "58dd56cad207b07911826c0a8db7d48db6de6229a932d06fc9f048bfd2d7ac96")]
    [InlineData("trap/tripwiretrap01_n.ddx", 32, 64, 7, "DXT1", 1,
        "f8e92bdbbf47d1bb668d7755fe0806eebcd89f38b7de8700001f2a937b6cebd1",
        "f69e28dbad5b9af5216370b0fa2c34ac7428a97d26677bc3a9a98b52e1cdde14")]
    [InlineData("terrain/tamriel/tamriel.32.64.0.ddx", 4, 4, 3, "DXT1", 1,
        "fb324ea6270722d5f1faddc1a952a14f5a0cb3a0716cafaf112c62643aaa9291",
        "c6c94cd836b7ae66d652533b6d2663c1b148aab332b351581e102cdce6a7889c")]
    [InlineData("sky/masser_new.ddx", 8, 8, 4, "DXT1", 1,
        "26174a48560fd8af59657c6076255285352970873321432e14ffaafd9b8e9bb7",
        "6ddf658ccec46359a3fb07ef035120dc8c9e1f893c00ce3b4a9905770d9cc68c")]
    [InlineData("clutter/dragonmap/blank_n.ddx", 16, 16, 5, "DXT1", 1,
        "c5722b254e65a2641c4a057d1de67cb91403ed1ec2d31d1760bfeeee38ab520f",
        "4bd95b07da04ff281165d7690c9a47e44fa6042822c4497cce94eaa06ead2bf2")]
    public void OriginalSurfacesUseTheDeclaredLargestLevelAndKeepEveryMip(string path, int width, int height,
        int levels, string format, int streamCount, string inputHash, string ddsHash)
    {
        var bytes = Read(path);
        Assert.Equal(inputHash, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.True(SkyrimXboxDdx.TryReadLayout(bytes, out var layout));
        Assert.Equal((width, height, levels, streamCount, bytes.Length),
            (layout.Width, layout.Height, layout.Levels, layout.StreamCount, layout.StoredLength));
        var diagnostics = new DecodeDiagnostics();
        var dds = NifTextureCodec.Instance.RelayoutDdx(bytes, diagnostics);
        Assert.Equal(ddsHash, Convert.ToHexStringLower(SHA256.HashData(dds)));
        Assert.Equal(format, System.Text.Encoding.ASCII.GetString(dds, 84, 4));
        Assert.True(diagnostics.IsLossless);
        Assert.Equal((dds.Length - 128) / (format == "DXT1" ? 8 : 16), diagnostics.SurfaceBlockTotal);
    }

    /// <summary>The original quiver has a 256-square primary chain and a separate 512-square top level.</summary>
    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void OriginalSkyrimQuiverReportsFullDimensionsAndRequiresTheEntireMember()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string folder = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var root = RealAssetPaths.SampleDirectory(folder);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
        using var files = GameFileSystem.OpenDataFolder(root!);
        var bytes = Assert.IsType<byte[]>(files.TryReadAllBytes("textures/weapons/iron/quiver.ddx"));
        Assert.True(NifDdxHeader.TryRead(bytes, out var header, out var failure), failure);
        Assert.Equal((512, 512, 10), (header.Width, header.Height, header.DeclaredMipCount));
        Assert.Equal(8, header.MipMax);
        Assert.False(NifDdxHeader.TryRead(bytes.AsSpan(0, bytes.Length - 1), out _, out _));
        Assert.False(NifDdxHeader.TryRead([.. bytes, 0], out _, out _));
    }

    private static byte[] Read(string name)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string source = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var root = RealAssetPaths.SampleDirectory(source);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(source));
        using var files = GameFileSystem.OpenDataFolder(root!);
        return Assert.IsType<byte[]>(files.TryReadAllBytes("textures/" + name));
    }
}

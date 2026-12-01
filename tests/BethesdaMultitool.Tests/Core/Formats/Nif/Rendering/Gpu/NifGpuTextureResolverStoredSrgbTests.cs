using System.Buffers.Binary;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     The GPU texture resolver sets <see cref="GpuTexturePayload.StoredSrgb" /> from the DX10 header of the file it
///     decodes, never from the name (SF-LAYERS Part B, test 46).
/// </summary>
public sealed class NifGpuTextureResolverStoredSrgbTests
{
    private static readonly byte[] Bc1Block = [0x00, 0xF8, 0x1F, 0x00, 0x1B, 0x6C, 0xB1, 0xE4];

    /// <summary>
    ///     Two loose 4 x 4 DX10 files with identical BC1 blocks: dxgiFormat 72 (BC1_UNORM_SRGB) named
    ///     <c>plain.dds</c> and 71 (BC1_UNORM) named <c>x_color.dds</c>. The first is sRGB, the second not, both BC1
    ///     with the same block. Near misses: a flag keyed on the name (<c>_color</c> means sRGB) fails both rows; the
    ///     payload parser alone cannot tell the two files apart (asserted: it gives both the same format, the same
    ///     block and no flag).
    /// </summary>
    [Fact]
    public void DecodeRawTexture_SetsStoredSrgbFromTheDx10Header()
    {
        var root = Directory.CreateTempSubdirectory("bmt-texture-stored-srgb-").FullName;
        try
        {
            var srgbFile = Dx10Bc1Dds(72);
            var unormFile = Dx10Bc1Dds(71);
            Directory.CreateDirectory(Path.Combine(root, "textures"));
            File.WriteAllBytes(Path.Combine(root, "textures", "plain.dds"), srgbFile);
            File.WriteAllBytes(Path.Combine(root, "textures", "x_color.dds"), unormFile);

            using var resolver = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([root]));
            var srgb = resolver.GetTexture(@"textures\plain.dds");
            var unorm = resolver.GetTexture(@"textures\x_color.dds");

            Assert.NotNull(srgb);
            Assert.NotNull(unorm);
            Assert.True(srgb.StoredSrgb);
            Assert.False(unorm.StoredSrgb);
            Assert.Equal(GpuTexturePayloadFormat.BC1, srgb.Format);
            Assert.Equal(GpuTexturePayloadFormat.BC1, unorm.Format);
            Assert.Equal(Bc1Block, Assert.Single(srgb.MipLevels).Bytes.ToArray());
            Assert.Equal(Bc1Block, Assert.Single(unorm.MipLevels).Bytes.ToArray());
            Assert.Equal(srgbFile.Length, srgb.RetainedByteSize);
            Assert.Equal(unormFile.Length, unorm.RetainedByteSize);

            // The parser alone: the same format and block for both files, and no flag on either.
            var parsedSrgb = DdsGpuTexturePayloadParser.Parse(srgbFile);
            var parsedUnorm = DdsGpuTexturePayloadParser.Parse(unormFile);
            Assert.NotNull(parsedSrgb);
            Assert.NotNull(parsedUnorm);
            Assert.Equal(parsedUnorm.Format, parsedSrgb.Format);
            Assert.Equal(Assert.Single(parsedUnorm.MipLevels).Bytes.ToArray(), Assert.Single(parsedSrgb.MipLevels).Bytes.ToArray());
            Assert.False(parsedSrgb.StoredSrgb);
            Assert.False(parsedUnorm.StoredSrgb);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A 4 x 4 single-level DX10 DDS holding <see cref="Bc1Block" />, with the given dxgiFormat.</summary>
    private static byte[] Dx10Bc1Dds(uint dxgiFormat)
    {
        var bytes = new byte[148 + 8];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); // DDS_HEADER size
        Word(8, 0x81007); // caps, height, width, pixel format, linear size
        Word(12, 4); // height
        Word(16, 4); // width
        Word(20, 8); // linear size: one BC1 block
        Word(28, 1); // mip count
        Word(76, 32); // DDS_PIXELFORMAT size
        Word(80, 0x4); // DDPF_FOURCC
        "DX10"u8.CopyTo(bytes.AsSpan(84));
        Word(108, 0x1000); // DDSCAPS_TEXTURE
        Word(128, dxgiFormat);
        Word(132, 3); // TEXTURE2D
        Word(140, 1); // array size
        Bc1Block.CopyTo(bytes, 148);
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}

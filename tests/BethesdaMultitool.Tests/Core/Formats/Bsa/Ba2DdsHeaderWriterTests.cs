using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Dds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     The DDS headers <see cref="Ba2DdsHeaderWriter" /> synthesizes for DX10 BA2 entries (cut-2 TEXTURES-BC slice T1):
///     the four formats it refused before T1 (R11G11B10_FLOAT, R32_FLOAT, BC4_SNORM, BC6H_SF16) get a DX10 header naming
///     their DXGI value, read back field by field by this file's own reader; and every format whose header the
///     <see cref="DdsFormatFacts" /> table describes round-trips to its own DXGI name and numeric domain, legacy codes
///     included (BC5S, the numeric FourCC 0x71, the DDPF_BUMPDUDV masks), so a writer that changed a legacy code would fail
///     here. Control: a DXGI value the writer still has no mapping for keeps throwing.
/// </summary>
public sealed class Ba2DdsHeaderWriterTests
{
    private const uint Dx10FourCc = 0x30315844;
    private const uint HeaderFlagsLinear = 0x000A1007;
    private const uint HeaderFlagsPitch = 0x0002100F;

    /// <summary>
    ///     The four formats new in T1 write the 148-byte DX10 form: FourCC DX10, the DXGI value at 128, a 2D resource of
    ///     one array layer, and the pitch (4 bytes per texel for the 32-bit float formats) or the block linear size (8 bytes
    ///     per 4x4 block for BC4_SNORM, 16 for BC6H_SF16). Before T1 the four values had no member and fell to the writer's
    ///     default branch, which throws <see cref="Ba2UnsupportedDdsFormatException" />; that branch stays pinned by
    ///     <see cref="UnmappedFormat_StillThrows" />.
    /// </summary>
    [Theory]
    [InlineData(Ba2DxgiFormat.R11G11B10_FLOAT, HeaderFlagsPitch, 64u * 4)]
    [InlineData(Ba2DxgiFormat.R32_FLOAT, HeaderFlagsPitch, 64u * 4)]
    [InlineData(Ba2DxgiFormat.BC4_SNORM, HeaderFlagsLinear, 16u * 8 * 8)]
    [InlineData(Ba2DxgiFormat.BC6H_SF16, HeaderFlagsLinear, 16u * 8 * 16)]
    public void FormatsNewInT1_WriteTheDx10Header(Ba2DxgiFormat format, uint flags, uint pitchOrLinearSize)
    {
        var header = Ba2DdsHeaderWriter.BuildHeader(Texture(format, 64, 32), 1);

        Assert.Equal(148, header.Length);
        Assert.Equal("DDS "u8.ToArray(), header[..4]);
        Assert.Equal(124u, Read(header, 4));
        Assert.Equal(flags, Read(header, 8));
        Assert.Equal(32u, Read(header, 12));
        Assert.Equal(64u, Read(header, 16));
        Assert.Equal(pitchOrLinearSize, Read(header, 20));
        Assert.Equal(32u, Read(header, 76));
        Assert.Equal(0x4u, Read(header, 80));
        Assert.Equal(Dx10FourCc, Read(header, 84));
        Assert.Equal((uint)format, Read(header, 128));
        Assert.Equal(3u, Read(header, 132));
        Assert.Equal(0u, Read(header, 136));
        Assert.Equal(1u, Read(header, 140));
    }

    /// <summary>
    ///     Every format the writer emits whose header the facts table describes reads back as the same DXGI name, with its
    ///     domain: the DX10 forms, the legacy FourCCs (DXT1, DXT3, DXT5, BC4U, BC5U, BC5S, 0x24, 0x71) and the
    ///     R8G8B8A8_SNORM DDPF_BUMPDUDV masks. A writer that emitted BC5U for BC5_SNORM, or 0x71 for R16G16B16A16_UNORM,
    ///     would read back as the other format and fail.
    /// </summary>
    [Theory]
    [InlineData(Ba2DxgiFormat.BC1_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC1_UNORM_SRGB, "unorm")]
    [InlineData(Ba2DxgiFormat.BC2_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC3_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC3_UNORM_SRGB, "unorm")]
    [InlineData(Ba2DxgiFormat.BC4_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC4_SNORM, "snorm")]
    [InlineData(Ba2DxgiFormat.BC5_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC5_SNORM, "snorm")]
    [InlineData(Ba2DxgiFormat.BC6H_UF16, "ufloat")]
    [InlineData(Ba2DxgiFormat.BC6H_SF16, "float")]
    [InlineData(Ba2DxgiFormat.BC7_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.BC7_UNORM_SRGB, "unorm")]
    [InlineData(Ba2DxgiFormat.R8G8B8A8_SNORM, "snorm")]
    [InlineData(Ba2DxgiFormat.R16G16B16A16_UNORM, "unorm")]
    [InlineData(Ba2DxgiFormat.R16G16B16A16_FLOAT, "float")]
    [InlineData(Ba2DxgiFormat.R32G32B32A32_FLOAT, "float")]
    [InlineData(Ba2DxgiFormat.R11G11B10_FLOAT, "ufloat")]
    [InlineData(Ba2DxgiFormat.R32_FLOAT, "float")]
    public void DescribedFormats_RoundTripToTheirNameAndDomain(Ba2DxgiFormat format, string domain)
    {
        var dds = Ba2DdsHeaderWriter.BuildHeader(Texture(format, 8, 8), 1);

        Assert.True(DdsFormatFacts.TryRead([.. dds, .. new byte[1024]], out var facts),
            $"{format}: the header {Encoding.ASCII.GetString(dds, 84, 4)} is not described");
        Assert.Equal(format.ToString(), facts.Name);
        Assert.Equal(domain, facts.DomainName);
    }

    /// <summary>
    ///     B8G8R8X8_UNORM is written in the legacy X8R8G8B8 form (DirectXTex's DDSPF_X8R8G8B8: DDPF_RGB, 32 bits, the
    ///     red, green and blue masks and no alpha mask, with the pitch), so the decoder draws the padding byte opaque. Near
    ///     miss: the A8R8G8B8 header the writer wrote until 2026-10-21 (DDPF_RGB | DDPF_ALPHAPIXELS, alpha mask FF000000),
    ///     which draws a zero padding byte as a transparent pixel.
    /// </summary>
    [Fact]
    public void X8Format_WritesTheOpaqueLegacyForm()
    {
        var header = Ba2DdsHeaderWriter.BuildHeader(Texture(Ba2DxgiFormat.B8G8R8X8_UNORM, 2, 1), 1);

        Assert.Equal(128, header.Length);
        Assert.Equal(HeaderFlagsPitch, Read(header, 8));
        Assert.Equal(2u * 4, Read(header, 20));
        Assert.Equal(0x40u, Read(header, 80));
        Assert.Equal(32u, Read(header, 88));
        Assert.Equal((0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0u),
            (Read(header, 92), Read(header, 96), Read(header, 100), Read(header, 104)));
        var texture = DdsTextureDecoder.Decode([.. header, 0x30, 0x20, 0x10, 0x00, 0x60, 0x50, 0x40, 0x00]);
        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 0x10, 0x20, 0x30, 255, 0x40, 0x50, 0x60, 255 }, texture.Pixels);
    }

    /// <summary>
    ///     Control: the writer still refuses a DXGI value it has no mapping for (3, R32G32B32A32_UINT) instead of
    ///     writing a header that would misname the surface.
    /// </summary>
    [Fact]
    public void UnmappedFormat_StillThrows()
    {
        Assert.Throws<Ba2UnsupportedDdsFormatException>(() =>
            Ba2DdsHeaderWriter.BuildHeader(Texture((Ba2DxgiFormat)3, 8, 8), 1));
    }

    private static Ba2TextureInfo Texture(Ba2DxgiFormat format, ushort width, ushort height)
    {
        return new Ba2TextureInfo
        {
            Unknown = 0,
            ChunkCount = 1,
            ChunkHeaderLength = 24,
            Height = height,
            Width = width,
            MipCount = 1,
            Format = (byte)format,
            IsCubemap = 0,
            TileMode = 8,
            Chunks =
            [
                new Ba2TextureChunk { Offset = 0, PackedSize = 0, FullSize = 1024, StartMip = 0, EndMip = 0, Align = 0 }
            ]
        };
    }

    private static uint Read(byte[] buffer, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(offset));
    }
}

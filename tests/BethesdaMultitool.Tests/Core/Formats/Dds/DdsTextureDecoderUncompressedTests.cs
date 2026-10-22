using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dds;

/// <summary>
///     The decoder arms the 2026-10-21 thumbnail investigation found missing (10,290 refused DDS in the counted builds):
///     32-bit RGB with a zero alpha mask (Skyrim SE's 9,326 terrain LOD textures), 16-bit RGB by bit mask (Oblivion's
///     menus, the Fallout fonts), luminance and R8 (Oblivion's glow maps, Starfield and Fallout 4 R8), signed RGBA8 and
///     the 64-bit RGBA formats (Starfield), and a volume's first slice (Skyrim's noisevolume.dds). Each vector is
///     authored here byte by byte, and each test names the near miss it rules out.
/// </summary>
public sealed class DdsTextureDecoderUncompressedTests
{
    private const uint Rgb = 0x40;
    private const uint RgbAlpha = 0x41;
    private const uint FourCc = 0x4;
    private const uint Luminance = 0x20000;
    private const uint LuminanceAlpha = 0x20001;
    private const uint BumpDuDv = 0x80000;

    /// <summary>
    ///     X8R8G8B8, the pixel format of Skyrim SE's terrain LOD textures (masks FF0000/FF00/FF, alpha mask 0), decodes
    ///     opaque whatever its padding byte holds. Near miss: reading byte 3 as alpha draws the zero padding as a fully
    ///     transparent tile. Control: the same bytes declared A8R8G8B8 keep their stored alpha.
    /// </summary>
    [Fact]
    public void X8R8G8B8_WithZeroPadding_DecodesOpaque()
    {
        byte[] pixels = [0x10, 0x20, 0x30, 0x00, 0x40, 0x50, 0x60, 0x00];

        var opaque = DdsTextureDecoder.Decode(Dds(2, 1, Rgb, 32, 0xFF0000, 0xFF00, 0xFF, 0, pixels));
        var declared = DdsTextureDecoder.Decode(Dds(2, 1, RgbAlpha, 32, 0xFF0000, 0xFF00, 0xFF, 0xFF000000, pixels));

        Assert.NotNull(opaque);
        Assert.Equal(new byte[] { 0x30, 0x20, 0x10, 255, 0x60, 0x50, 0x40, 255 }, opaque.Pixels);
        Assert.NotNull(declared);
        Assert.Equal(new byte[] { 0x30, 0x20, 0x10, 0, 0x60, 0x50, 0x40, 0 }, declared.Pixels);
    }

    /// <summary>
    ///     A4R4G4B4 (Oblivion's map log borders and spell icons, the Fallout fonts' *_lod_a.dds) by its masks, each
    ///     nibble times 17. Near miss: red and blue swapped (blue read from bits 8 to 11) gives 204, 68, 136.
    /// </summary>
    [Fact]
    public void A4R4G4B4_DecodesByItsMasks()
    {
        // 0xF84C: alpha 0xF, red 0x8, green 0x4, blue 0xC; 0x0F00: alpha 0, red 0xF.
        byte[] pixels = [0x4C, 0xF8, 0x00, 0x0F];

        var texture = DdsTextureDecoder.Decode(Dds(2, 1, RgbAlpha, 16, 0x0F00, 0x00F0, 0x000F, 0xF000, pixels));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 136, 68, 204, 255, 255, 0, 0, 0 }, texture.Pixels);
    }

    /// <summary>
    ///     R5G6B5 (Oblivion's healthbar3dbw.dds) by its masks, each channel the eight-bit value nearest value / max, D3D's
    ///     UNORM conversion: 0x8410 (red 16, green 32, blue 16) draws 132, 130, 132 and 0x1C10 (red 3) draws 25, 130, 132.
    ///     Near misses: truncation (131, 129, 131 and 24, 129, 131), and bit replication, which agrees on 0x8410 but draws
    ///     red 3 as 24.
    /// </summary>
    [Fact]
    public void R5G6B5_ExpandsToTheNearestValue()
    {
        // 0x8410: red 16, green 32, blue 16; 0x1C10: red 3, green 32, blue 16; 0xF81F: red 31, green 0, blue 31.
        byte[] pixels = [0x10, 0x84, 0x10, 0x1C, 0x1F, 0xF8];

        var texture = DdsTextureDecoder.Decode(Dds(3, 1, Rgb, 16, 0xF800, 0x07E0, 0x001F, 0, pixels));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 132, 130, 132, 255, 25, 130, 132, 255, 255, 0, 255, 255 }, texture.Pixels);
    }

    /// <summary>A1R5G5B5 takes its one alpha bit from bit 15. Near miss: an opaque read of 0x7FFF.</summary>
    [Fact]
    public void A1R5G5B5_TakesAlphaFromBit15()
    {
        byte[] pixels = [0xFF, 0x7F, 0x00, 0x80];

        var texture = DdsTextureDecoder.Decode(Dds(2, 1, RgbAlpha, 16, 0x7C00, 0x03E0, 0x001F, 0x8000, pixels));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 255, 255, 255, 0, 0, 0, 0, 255 }, texture.Pixels);
    }

    /// <summary>
    ///     L8 (Oblivion's 478 *_g.dds glow maps, and how Ba2DdsHeaderWriter writes a DX10 R8 entry) draws gray, opaque.
    ///     Near miss: the refusal these took until now (null).
    /// </summary>
    [Fact]
    public void L8_DrawsGray()
    {
        var texture = DdsTextureDecoder.Decode(Dds(3, 1, Luminance, 8, 0xFF, 0, 0, 0, [0x00, 0x80, 0xFF]));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 0, 0, 0, 255, 128, 128, 128, 255, 255, 255, 255, 255 }, texture.Pixels);
    }

    /// <summary>A8L8 takes alpha from its mask. Near miss: an opaque gray of the low byte.</summary>
    [Fact]
    public void A8L8_TakesAlphaFromItsMask()
    {
        var texture = DdsTextureDecoder.Decode(Dds(1, 1, LuminanceAlpha, 16, 0xFF, 0, 0, 0xFF00, [0x40, 0x80]));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 64, 64, 64, 128 }, texture.Pixels);
    }

    /// <summary>
    ///     RGBA8 SNORM (Starfield's chargen normal maps, written with DDPF_BUMPDUDV): v / 2 + 0.5, so -128 draws 0, 0
    ///     draws 128 and 127 draws 255. Near miss: read as UNORM, 0x80 draws 128 and 0x00 draws 0.
    /// </summary>
    [Fact]
    public void Rgba8Snorm_DrawsHalfOffset()
    {
        var texture = DdsTextureDecoder.Decode(Dds(1, 1, BumpDuDv, 32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000,
            [0x80, 0x00, 0x7F, 0x7F]));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 0, 128, 255, 255 }, texture.Pixels);
    }

    /// <summary>
    ///     RGBA16 float (D3DFMT 113, Starfield's cubemaps): 1.0 draws 255, 0.5 draws 128, -1.0 clamps to 0 and 2.0 to 255.
    ///     Near miss: the halves read as UNORM16 draw 1.0 (0x3C00) as 59.
    /// </summary>
    [Fact]
    public void Rgba16Float_ClampsAndScales()
    {
        var texture = DdsTextureDecoder.Decode(Dds(1, 1, FourCc, 0, 0, 0, 0, 0,
            [0x00, 0x3C, 0x00, 0x38, 0x00, 0xBC, 0x00, 0x40], fourCc: 113));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 255, 128, 0, 255 }, texture.Pixels);
    }

    /// <summary>
    ///     RGBA16 UNORM (D3DFMT 36, Starfield's two gradients): the eight-bit value nearest value / 65535, D3D's UNORM
    ///     conversion, so 0x8000 draws 128 and 0x00FF draws 1. Near misses: truncation (127 and 0) and the high byte
    ///     alone (128 and 0); 0x00FF tells both from the rounded value.
    /// </summary>
    [Fact]
    public void Rgba16Unorm_ScalesToTheNearestValue()
    {
        var texture = DdsTextureDecoder.Decode(Dds(1, 1, FourCc, 0, 0, 0, 0, 0,
            [0xFF, 0xFF, 0x00, 0x80, 0xFF, 0x00, 0xFF, 0xFF], fourCc: 36));

        Assert.NotNull(texture);
        Assert.Equal(new byte[] { 255, 128, 1, 255 }, texture.Pixels);
    }

    /// <summary>
    ///     The DXGI forms decode exactly as the legacy forms do: R8 (61) gray, RGBA8 SNORM (31), RGBA16 float (10) and
    ///     UNORM (11), B5G6R5 (85), B5G5R5A1 (86) and B4G4R4A4 (115), and B8G8R8X8 (88, 93) opaque whatever its padding
    ///     byte holds. Near misses: the DX10 switch's null for each, and for 88 and 93 the padding byte read as alpha (a
    ///     transparent pixel).
    /// </summary>
    [Theory]
    [InlineData(61u, "80", "808080FF")]
    [InlineData(31u, "80007F7F", "0080FFFF")]
    [InlineData(10u, "003C003800BC0040", "FF8000FF")]
    [InlineData(11u, "FFFF0080FF00FFFF", "FF8001FF")]
    [InlineData(85u, "101C", "198284FF")]
    [InlineData(86u, "FF7F", "FFFFFF00")]
    [InlineData(115u, "4CF8", "8844CCFF")]
    [InlineData(88u, "30201000", "102030FF")]
    [InlineData(93u, "30201000", "102030FF")]
    public void Dx10Forms_DecodeAsTheLegacyForms(uint dxgiFormat, string pixelHex, string expectedHex)
    {
        var texture = DdsTextureDecoder.Decode(Dx10Dds(1, 1, dxgiFormat, Convert.FromHexString(pixelHex)));

        Assert.NotNull(texture);
        Assert.Equal(Convert.FromHexString(expectedHex), texture.Pixels);
    }

    /// <summary>
    ///     A volume decodes its first depth slice as its one level (Skyrim's noisevolume.dds is an L8 128 x 128 x 128
    ///     volume with eight levels). Near miss: walking the declared chain reads slice 1 as level 1.
    /// </summary>
    [Fact]
    public void Volume_DecodesItsFirstSliceOnly()
    {
        // 4 x 4 x 2 L8, three declared levels: slice 0 (16 bytes of 0x10), slice 1 (16 of 0x20), then 2 x 2 and 1 x 1.
        var pixels = new byte[16 + 16 + 4 + 1];
        pixels.AsSpan(0, 16).Fill(0x10);
        pixels.AsSpan(16, 16).Fill(0x20);
        var volume = Dds(4, 4, Luminance, 8, 0xFF, 0, 0, 0, pixels, mipCount: 3, caps2: 0x200000,
            headerFlags: 0x1007 | 0x20000 | 0x800000, depth: 2);

        var texture = DdsTextureDecoder.Decode(volume);

        Assert.NotNull(texture);
        Assert.Equal(1, texture.MipCount);
        Assert.Equal((4, 4), (texture.Width, texture.Height));
        var gray = texture.Pixels;
        Assert.All(Enumerable.Range(0, 16), i => Assert.Equal((byte)0x10, gray[i * 4]));
    }

    /// <summary>The edge limit is unchanged (mip selection is a later wave): an 8192-wide L8 still refuses.</summary>
    [Fact]
    public void Over4096_StillRefuses()
    {
        Assert.Null(DdsTextureDecoder.Decode(Dds(8192, 1, Luminance, 8, 0xFF, 0, 0, 0, new byte[8192])));
    }

    /// <summary>A mask that is not one contiguous run inside the pixel refuses (0xF0F0 for red), as an unknown layout.</summary>
    [Fact]
    public void NonContiguousMask_Refuses()
    {
        Assert.Null(DdsTextureDecoder.Decode(Dds(1, 1, Rgb, 16, 0xF0F0, 0x0F00, 0x000F, 0, [0x00, 0x00])));
    }

    /// <summary>A legacy 128-byte DDS: header, pixel format with its masks, then the pixels.</summary>
    private static byte[] Dds(int width, int height, uint pixelFlags, uint bitCount, uint red, uint green, uint blue,
        uint alpha, byte[] pixels, uint fourCc = 0, int mipCount = 1, uint caps2 = 0, uint headerFlags = 0x1007,
        uint depth = 0)
    {
        var dds = new byte[128 + pixels.Length];
        "DDS "u8.CopyTo(dds);
        Write(dds, 4, 124);
        Write(dds, 8, headerFlags);
        Write(dds, 12, (uint)height);
        Write(dds, 16, (uint)width);
        Write(dds, 24, depth);
        Write(dds, 28, (uint)mipCount);
        Write(dds, 76, 32);
        Write(dds, 80, pixelFlags);
        Write(dds, 84, fourCc);
        Write(dds, 88, bitCount);
        Write(dds, 92, red);
        Write(dds, 96, green);
        Write(dds, 100, blue);
        Write(dds, 104, alpha);
        Write(dds, 108, 0x1000);
        Write(dds, 112, caps2);
        pixels.CopyTo(dds, 128);
        return dds;
    }

    /// <summary>A DX10 DDS: the legacy header with the DX10 FourCC, the 20-byte DX10 header, then the pixels.</summary>
    private static byte[] Dx10Dds(int width, int height, uint dxgiFormat, byte[] pixels)
    {
        var dds = new byte[148 + pixels.Length];
        "DDS "u8.CopyTo(dds);
        Write(dds, 4, 124);
        Write(dds, 8, 0x1007);
        Write(dds, 12, (uint)height);
        Write(dds, 16, (uint)width);
        Write(dds, 28, 1);
        Write(dds, 76, 32);
        Write(dds, 80, FourCc);
        "DX10"u8.CopyTo(dds.AsSpan(84));
        Write(dds, 108, 0x1000);
        Write(dds, 128, dxgiFormat);
        Write(dds, 132, 3);
        Write(dds, 140, 1);
        pixels.CopyTo(dds, 148);
        return dds;
    }

    private static void Write(byte[] buffer, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset), value);
}

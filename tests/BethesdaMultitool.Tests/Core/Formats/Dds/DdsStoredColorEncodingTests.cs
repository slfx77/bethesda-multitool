using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Dds;

/// <summary>
///     <see cref="DdsStoredColorEncoding.IsStoredSrgb" /> (SF-LAYERS Part B, test 41): only the DX10 extension's seven
///     sRGB DXGI formats say sRGB; their UNORM twins, every legacy FourCC, a short buffer and a non-DDS buffer do not.
///     No case uses a file name: the flag is read from the header alone.
/// </summary>
public sealed class DdsStoredColorEncodingTests
{
    /// <summary>
    ///     Each sRGB code against its UNORM twin in the same header. Near miss: a reader that takes every DX10 header
    ///     as sRGB, or one that tests a range (72..99) instead of the seven codes, fails a twin row.
    /// </summary>
    [Theory]
    [InlineData(29u, 28u)] // R8G8B8A8_UNORM_SRGB / R8G8B8A8_UNORM
    [InlineData(72u, 71u)] // BC1
    [InlineData(75u, 74u)] // BC2
    [InlineData(78u, 77u)] // BC3
    [InlineData(91u, 87u)] // B8G8R8A8
    [InlineData(93u, 88u)] // B8G8R8X8
    [InlineData(99u, 98u)] // BC7
    public void StoredSrgb_FollowsTheDx10Header(uint srgbFormat, uint unormFormat)
    {
        Assert.True(DdsStoredColorEncoding.IsStoredSrgb(Dx10Header(srgbFormat)));
        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(Dx10Header(unormFormat)));
    }

    /// <summary>The design's named rows: 72, 99 and 29 are sRGB; 71, 98 and 80 (BC4_UNORM) are not.</summary>
    [Theory]
    [InlineData(72u, true)]
    [InlineData(99u, true)]
    [InlineData(29u, true)]
    [InlineData(71u, false)]
    [InlineData(98u, false)]
    [InlineData(80u, false)]
    public void StoredSrgb_NamedDx10Rows(uint dxgiFormat, bool expected)
    {
        Assert.Equal(expected, DdsStoredColorEncoding.IsStoredSrgb(Dx10Header(dxgiFormat)));
    }

    /// <summary>
    ///     A legacy FourCC is never sRGB, even when the bytes where a DX10 block would sit read 72. Near miss: a
    ///     reader that reads offset 128 without testing the FourCC returns true here.
    /// </summary>
    [Theory]
    [InlineData("DXT1")]
    [InlineData("BC4U")]
    public void StoredSrgb_LegacyFourCcIsFalse(string fourCc)
    {
        var header = Dx10Header(72);
        Encoding.ASCII.GetBytes(fourCc).CopyTo(header, 84);

        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(header));
    }

    /// <summary>
    ///     A buffer too short to hold the DX10 block, an empty buffer and a buffer without the "DDS " magic are false,
    ///     and none throws. Near misses: a reader that skips the length check throws on the short buffers; one that
    ///     skips the magic returns true for the "DDX " buffer.
    /// </summary>
    [Fact]
    public void StoredSrgb_ShortOrNonDdsBufferIsFalse()
    {
        var full = Dx10Header(72);
        Assert.True(DdsStoredColorEncoding.IsStoredSrgb(full)); // Control: the same bytes, whole, are sRGB.

        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(full.AsSpan(0, 147)));
        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(full.AsSpan(0, 128)));
        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(ReadOnlySpan<byte>.Empty));

        var notDds = (byte[])full.Clone();
        "DDX "u8.CopyTo(notDds);
        Assert.False(DdsStoredColorEncoding.IsStoredSrgb(notDds));
    }

    /// <summary>A 4 x 4 DX10 header (148 bytes) with the given DDS_HEADER_DXT10 dxgiFormat.</summary>
    private static byte[] Dx10Header(uint dxgiFormat)
    {
        var bytes = new byte[148];
        "DDS "u8.CopyTo(bytes);
        Word(4, 124); // DDS_HEADER size
        Word(8, 0x1007); // caps, height, width, pixel format
        Word(12, 4); // height
        Word(16, 4); // width
        Word(28, 1); // mip count
        Word(76, 32); // DDS_PIXELFORMAT size
        Word(80, 0x4); // DDPF_FOURCC
        "DX10"u8.CopyTo(bytes.AsSpan(84));
        Word(108, 0x1000); // DDSCAPS_TEXTURE
        Word(128, dxgiFormat);
        Word(132, 3); // TEXTURE2D
        Word(140, 1); // array size
        return bytes;

        void Word(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    }
}

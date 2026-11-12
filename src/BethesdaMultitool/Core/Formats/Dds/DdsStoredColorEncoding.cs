using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Dds;

/// <summary>
///     Whether a DDS file stores its texels sRGB-encoded, read from the header alone (SF-LAYERS Part B, B23). A drawn
///     Starfield layer stack decodes such a color sample to linear light before it mixes (the game samples its color
///     textures through their own stored format; the loaded view is Inferred). Nothing here changes how a texture is
///     uploaded or viewed.
/// </summary>
/// <remarks>
///     Only the DX10 extension can say sRGB: a DDS_HEADER_DXT10 dxgiFormat of 29 (R8G8B8A8_UNORM_SRGB), 72
///     (BC1_UNORM_SRGB), 75 (BC2_UNORM_SRGB), 78 (BC3_UNORM_SRGB), 91 (B8G8R8A8_UNORM_SRGB), 93
///     (B8G8R8X8_UNORM_SRGB) or 99 (BC7_UNORM_SRGB). A legacy FourCC (DXT1 to DXT5, ATI1, ATI2, BC4U, BC5U and the
///     rest) has no sRGB form, so it is false, as is every other DXGI value. The file name is never consulted.
/// </remarks>
internal static class DdsStoredColorEncoding
{
    // "DDS " magic (4 bytes) + DDS_HEADER (124 bytes); the DDS_HEADER_DXT10 block (20 bytes) follows.
    private const int DdsHeaderEnd = 128;
    private const int Dx10HeaderEnd = DdsHeaderEnd + 20;
    private const int FourCcOffset = 84;
    private const uint Dx10FourCc = 0x30315844; // "DX10" read little-endian

    /// <summary>
    ///     True only when <paramref name="dds" /> starts with the "DDS " magic, names the FourCC "DX10" and its
    ///     DDS_HEADER_DXT10 block holds dxgiFormat 29, 72, 75, 78, 91, 93 or 99. A legacy FourCC, any other format,
    ///     and a buffer too short to hold the DX10 block are false. Allocates nothing.
    /// </summary>
    /// <param name="dds">The DDS file's bytes (at least the 148-byte header with its DX10 block).</param>
    /// <returns>Whether the file stores sRGB texels.</returns>
    internal static bool IsStoredSrgb(ReadOnlySpan<byte> dds)
    {
        if (dds.Length < Dx10HeaderEnd || !dds[..4].SequenceEqual("DDS "u8) ||
            BinaryPrimitives.ReadUInt32LittleEndian(dds[FourCcOffset..]) != Dx10FourCc)
        {
            return false;
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(dds[DdsHeaderEnd..]) is 29 or 72 or 75 or 78 or 91 or 93 or 99;
    }
}

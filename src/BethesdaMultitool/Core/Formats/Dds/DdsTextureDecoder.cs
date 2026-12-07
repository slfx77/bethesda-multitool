using System.Numerics;
using System.Text;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;

namespace BethesdaMultitool.Core.Formats.Dds;

/// <summary>
///     Decodes DDS textures to RGBA mip chains: the block formats (BC1 to BC7) by FourCC or DXGI format, uncompressed
///     RGB(A) by byte masks (24 and 32 bits) or bit masks (16 bits), luminance by bit mask, signed RGBA8, and the two
///     64-bit RGBA formats.
///     <para>
///         The display mappings that are choices, not the file's own values: a luminance or R8 surface draws gray
///         (R = G = B), a signed byte v draws as (v / 2 + 0.5) x 255 (-128 and -127 both -1, as the BC4/BC5 signed
///         blocks do), a half float is clamped to 0..1 before scaling (no tone mapping), and an n-bit UNORM channel
///         (a bit-masked 16-bit channel, a 16-bit luminance or RGBA16 value) expands to the eight-bit value nearest
///         value / max, as D3D converts UNORM: value / max is the sampled value and an eight-bit target rounds it to
///         nearest, so R5G6B5 0x8410 draws 132, 130, 132 and RGBA16 0x8000 draws 128. The BC1 endpoints
///         (<see cref="DecodeRgb565" />) still truncate, value x 255 / max: every BC1 decode in BMT reads them, so moving
///         them is a change of its own, with its own retail checks; the difference is at most one level per channel.
///     </para>
/// </summary>
internal static class DdsTextureDecoder
{
    // DDS_HEADER.dwFlags DDSD_DEPTH and DDS_HEADER.dwCaps2 DDSCAPS2_VOLUME (Microsoft's DDS programming guide).
    private const uint HeaderFlagDepth = 0x00800000;
    private const uint Caps2Volume = 0x00200000;

    // DDS_PIXELFORMAT.dwFlags DDPF_LUMINANCE and DDPF_BUMPDUDV (beside FOURCC 0x4 and RGB 0x40).
    private const uint PixelFormatLuminance = 0x00020000;
    private const uint PixelFormatBumpDuDv = 0x00080000;

    // The legacy D3DFMT codes a FourCC field carries for the 64-bit RGBA formats: D3DFMT_A16B16G16R16 (36) and
    // D3DFMT_A16B16G16R16F (113), as Ba2DdsHeaderWriter writes them for DXGI 11 and DXGI 10.
    private const uint D3DFormatRgba16Unorm = 36;
    private const uint D3DFormatRgba16Float = 113;

    // BC5 normal-map Z reconstruction depends only on the two input bytes (nx, ny), so there are just
    // 256*256 distinct results. Precompute them once instead of running 2 divides + 1 sqrt per pixel
    // (~16M float ops on a 4K texture). The table is built with the identical float expression, so the
    // per-pixel output is byte-for-byte the same as the previous inline math.
    private static readonly byte[] Bc5NormalZLut = BuildBc5NormalZLut();

    // A signed byte's display value, (v / 2 + 0.5) x 255 rounded, the mapping the BC4/BC5 signed blocks use below.
    private static readonly byte[] SnormToUnorm = BuildSnormToUnorm();

    /// <summary>
    ///     Decode a DDS file to RGBA8888 mip levels.
    ///     Returns null if the format is unsupported or data is invalid.
    /// </summary>
    public static DecodedTexture? Decode(byte[] ddsData) => Decode(ddsData, null);

    /// <summary>Allows the gallery to consume a large first surface in strips using the format's existing codec.</summary>
    internal delegate DecodedTexture? LargeSurfaceReader(byte[] data, int offset, int width, int height,
        Func<byte[], int, int, int, byte[]?> decodeLevel, Func<int, int, int> encodedSize);

    private readonly record struct MipSelection(int Count, LargeSurfaceReader? LargeSurface);

    internal static DecodedTexture? Decode(byte[] ddsData, LargeSurfaceReader? largeSurface, bool baseLevelOnly = false)
    {
        if (ddsData.Length < 128 || ddsData[0] != 'D' || ddsData[1] != 'D' ||
            ddsData[2] != 'S' || ddsData[3] != ' ')
        {
            return null;
        }

        // DDS header is always little-endian for PC BSA files
        var width = (int)BitConverter.ToUInt32(ddsData, 12 + 4); // dwWidth at offset 16
        var height = (int)BitConverter.ToUInt32(ddsData, 8 + 4); // dwHeight at offset 12

        var oversized = width > 4096 || height > 4096;
        if (width <= 0 || height <= 0 || (oversized && largeSurface is null))
        {
            return null;
        }

        var mipCount = baseLevelOnly ? 1 : Math.Max(1, (int)BitConverter.ToUInt32(ddsData, 28));
        if (IsVolume(ddsData))
        {
            // A volume's level 0 holds every depth slice before level 1 begins, so the first slice is the one picture
            // at the data offset and the bytes after it are further slices, not mips (Skyrim's noisevolume.dds, an
            // L8 128 x 128 x 128 volume).
            mipCount = 1;
        }

        var mips = new MipSelection(mipCount, oversized ? largeSurface : null);
        var pfFlags = BitConverter.ToUInt32(ddsData, 80);
        var fourcc = Encoding.ASCII.GetString(ddsData, 84, 4).TrimEnd('\0');
        var noFourCc = (pfFlags & 0x4) == 0 || string.IsNullOrEmpty(fourcc);

        // DDPF_LUMINANCE: one gray channel by bit mask, with an alpha mask when DDPF_ALPHAPIXELS is set. Oblivion's
        // *_g.dds glow maps (478) are L8, and Ba2DdsHeaderWriter writes a DX10 R8_UNORM entry (Starfield 321,
        // Fallout 4 2) the same way.
        if (noFourCc && (pfFlags & PixelFormatLuminance) != 0)
        {
            return DecodeLuminance(ddsData, width, height, mips);
        }

        // DDPF_BUMPDUDV with four byte masks: signed bytes, as Ba2DdsHeaderWriter writes a DX10 R8G8B8A8_SNORM entry
        // (Starfield's 63 chargen normal maps).
        if (noFourCc && (pfFlags & PixelFormatBumpDuDv) != 0)
        {
            return DecodeSignedRgba8(ddsData, width, height, mips);
        }

        // DDPF_FOURCC = 0x04 — pixel data is in a FourCC-named format (compressed or D3D
        // pixel format). DDPF_RGB = 0x40 — pixel data is uncompressed RGB(A) and the
        // R/G/B/A bit masks at offsets 92..107 say how the channels are packed in each
        // pixel. Some Bethesda assets (notably water noise tiles like FNV's
        // genaratednoise01.dds) ship as uncompressed BGRA8 with FourCC==0 — they take the
        // FOURCC switch's default arm without RGB support and silently fail to load.
        if (noFourCc && (pfFlags & 0x40) != 0)
        {
            return DecodeUncompressedRgb(ddsData, width, height, mips);
        }

        // DX10 extended header: the real format is a DXGI enum at offset 128 and the surface data
        // starts after the 20-byte DX10 header (offset 148). Fallout 4 / Fallout 76 BA2 textures use
        // this for sRGB and BC6H/BC7 formats (classic FourCC otherwise).
        if (fourcc == "DX10")
        {
            return DecodeDx10(ddsData, width, height, mips);
        }

        // A numeric D3DFMT code in the FourCC field: the 64-bit RGBA formats (Starfield's 13 half-float cubemaps and
        // lookup tables, its 2 RGBA16 gradients), red first in memory.
        var fourccCode = BitConverter.ToUInt32(ddsData, 84);
        if ((pfFlags & 0x4) != 0 && fourccCode == D3DFormatRgba16Float)
        {
            return DecodeMipChain(ddsData, 128, width, height, mips, DecodeRgba16FloatLevel,
                static (mipWidth, mipHeight) => mipWidth * mipHeight * 8);
        }

        if ((pfFlags & 0x4) != 0 && fourccCode == D3DFormatRgba16Unorm)
        {
            return DecodeMipChain(ddsData, 128, width, height, mips, DecodeRgba16UnormLevel,
                static (mipWidth, mipHeight) => mipWidth * mipHeight * 8);
        }

        return fourcc switch
        {
            "DXT1" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                DecodeDxt1Level,
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 8)),
            "DXT3" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                DecodeDxt3Level,
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 16)),
            "DXT5" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                DecodeDxt5Level,
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 16)),
            // BC4 single-channel: "ATI1"/"BC4U" unsigned; "BC4S" signed (Fallout 4/76 spec maps).
            "ATI1" or "BC4U" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                static (s, o, w, h) => DecodeBc4Level(s, o, w, h),
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 8)),
            "BC4S" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                static (s, o, w, h) => DecodeBc4Level(s, o, w, h, true),
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 8)),
            // BC5 two-channel: "ATI2"/"BC5U" unsigned; "BC5S" signed (Fallout 4/76 normal maps).
            "ATI2" or "BC5U" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                static (s, o, w, h) => DecodeBc5Level(s, o, w, h),
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 16)),
            "BC5S" => DecodeMipChain(
                ddsData,
                128,
                width,
                height,
                mips,
                static (s, o, w, h) => DecodeBc5Level(s, o, w, h, true),
                static (mipWidth, mipHeight) => GetCompressedLevelSize(mipWidth, mipHeight, 16)),
            _ => null
        };
    }

    /// <summary>
    ///     Decodes a DX10-header DDS by its DXGI format. Block-compressed surfaces route to the
    ///     existing BC1–BC5 decoders (sRGB variants share the same block layout); plain 32-bit formats
    ///     route to the uncompressed path. The surface data starts at offset 148 (128-byte header +
    ///     20-byte DX10 header). The DXGI forms of the legacy arms decode exactly as those do: 10 and 11 (RGBA16 float
    ///     and UNORM), 31 (RGBA8 SNORM), 61 (R8, gray), 85, 86 and 115 (B5G6R5, B5G5R5A1, B4G4R4A4), and 88 and 93
    ///     (B8G8R8X8, opaque whatever the padding byte holds). Returns null for any other format.
    /// </summary>
    private static DecodedTexture? DecodeDx10(byte[] data, int width, int height, MipSelection mips)
    {
        const int dataOffset = 148; // 128-byte DDS header + 20-byte DX10 header
        if (data.Length < dataOffset)
        {
            return null;
        }

        var dxgiFormat = BitConverter.ToUInt32(data, 128);
        return dxgiFormat switch
        {
            // BC1 (DXT1): TYPELESS / UNORM / UNORM_SRGB
            70 or 71 or 72 => DecodeMipChain(data, dataOffset, width, height, mips,
                DecodeDxt1Level, static (w, h) => GetCompressedLevelSize(w, h, 8)),
            // BC2 (DXT3)
            73 or 74 or 75 => DecodeMipChain(data, dataOffset, width, height, mips,
                DecodeDxt3Level, static (w, h) => GetCompressedLevelSize(w, h, 16)),
            // BC3 (DXT5)
            76 or 77 or 78 => DecodeMipChain(data, dataOffset, width, height, mips,
                DecodeDxt5Level, static (w, h) => GetCompressedLevelSize(w, h, 16)),
            // BC4 (single channel): 79 = UNORM, 81 = SNORM
            79 or 80 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeBc4Level(s, o, w, h), static (w, h) => GetCompressedLevelSize(w, h, 8)),
            81 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeBc4Level(s, o, w, h, true),
                static (w, h) => GetCompressedLevelSize(w, h, 8)),
            // BC5 (two channel): 82 = UNORM, 84 = SNORM
            82 or 83 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeBc5Level(s, o, w, h), static (w, h) => GetCompressedLevelSize(w, h, 16)),
            84 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeBc5Level(s, o, w, h, true),
                static (w, h) => GetCompressedLevelSize(w, h, 16)),
            // R8G8B8A8 UNORM / UNORM_SRGB
            28 or 29 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeRgbLevel(s, o, w, h, 4, 0, 1, 2, 3), static (w, h) => w * h * 4),
            // B8G8R8A8 UNORM / UNORM_SRGB
            87 or 91 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeRgbLevel(s, o, w, h, 4, 2, 1, 0, 3), static (w, h) => w * h * 4),
            // B8G8R8X8 UNORM / UNORM_SRGB: the fourth byte is padding, drawn opaque as the legacy X8R8G8B8 form is
            88 or 93 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeRgbLevel(s, o, w, h, 4, 2, 1, 0, null), static (w, h) => w * h * 4),
            // BC6H HDR (96 = signed, 95 = unsigned) — decoded to LDR RGBA by the library.
            95 or 96 => DecodeMipChain(data, dataOffset, width, height, mips,
                (s, o, w, h) => DecodeBcnLevel(s, o, w, h,
                    dxgiFormat == 96 ? CompressionFormat.Bc6S : CompressionFormat.Bc6U, 16),
                static (w, h) => GetCompressedLevelSize(w, h, 16)),
            // BC7 (97 TYPELESS / 98 UNORM / 99 UNORM_SRGB)
            97 or 98 or 99 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeBcnLevel(s, o, w, h, CompressionFormat.Bc7, 16),
                static (w, h) => GetCompressedLevelSize(w, h, 16)),
            // R16G16B16A16 FLOAT / UNORM
            10 => DecodeMipChain(data, dataOffset, width, height, mips, DecodeRgba16FloatLevel,
                static (w, h) => w * h * 8),
            11 => DecodeMipChain(data, dataOffset, width, height, mips, DecodeRgba16UnormLevel,
                static (w, h) => w * h * 8),
            // R8G8B8A8 SNORM
            31 => DecodeMipChain(data, dataOffset, width, height, mips,
                static (s, o, w, h) => DecodeSignedRgba8Level(s, o, w, h, 0, 1, 2, 3), static (w, h) => w * h * 4),
            // R8 UNORM, drawn gray
            61 => DecodeMaskedPixels(data, dataOffset, width, height, mips, 1, 0xFF, 0xFF, 0xFF, 0),
            // B5G6R5 / B5G5R5A1 / B4G4R4A4 UNORM: blue in the lowest bits
            85 => DecodeMaskedPixels(data, dataOffset, width, height, mips, 2, 0xF800, 0x07E0, 0x001F, 0),
            86 => DecodeMaskedPixels(data, dataOffset, width, height, mips, 2, 0x7C00, 0x03E0, 0x001F, 0x8000),
            115 => DecodeMaskedPixels(data, dataOffset, width, height, mips, 2, 0x0F00, 0x00F0, 0x000F, 0xF000),
            _ => null
        };
    }

    /// <summary>
    ///     Decodes one BC6H/BC7 mip level to RGBA8 via the BCnEncoder.Net managed decoder (Microsoft's
    ///     DirectXTex is native-only; ImageMagick can't decode these formats). Returns null on any
    ///     failure so the caller falls back gracefully rather than throwing.
    /// </summary>
    private static byte[]? DecodeBcnLevel(
        byte[] data, int offset, int width, int height, CompressionFormat format, int bytesPerBlock)
    {
        var size = GetCompressedLevelSize(width, height, bytesPerBlock);
        if (offset + size > data.Length)
        {
            return null;
        }

        try
        {
            var input = new byte[size];
            Array.Copy(data, offset, input, 0, size);
            var pixels = new BcDecoder().DecodeRaw(input, width, height, format);
            var rgba = new byte[width * height * 4];
            var count = Math.Min(pixels.Length, width * height);
            for (var i = 0; i < count; i++)
            {
                rgba[i * 4 + 0] = pixels[i].r;
                rgba[i * 4 + 1] = pixels[i].g;
                rgba[i * 4 + 2] = pixels[i].b;
                rgba[i * 4 + 3] = pixels[i].a;
            }

            return rgba;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Walks the mip chain of an uncompressed RGB/RGBA DDS and emits an RGBA8 byte array
    ///     per mip. Supports 32-bit BGRA / RGBA / ABGR / ARGB layouts and 24-bit BGR / RGB
    ///     (opaque), and 16-bit layouts by bit mask (A4R4G4B4, R5G6B5, A1R5G5B5 and their X forms). The
    ///     channel routing comes from the bit masks at DDS offsets 92..107, so format detection is
    ///     data-driven rather than fourCC-tag-driven. A zero alpha mask means no alpha channel, so a
    ///     32-bit surface with one (X8R8G8B8) is opaque whatever its padding byte holds.
    ///     Returns null for any layout the mask check doesn't recognize.
    /// </summary>
    private static DecodedTexture? DecodeUncompressedRgb(byte[] data, int width, int height, MipSelection mips)
    {
        var bitCount = (int)BitConverter.ToUInt32(data, 88);
        var rMask = BitConverter.ToUInt32(data, 92);
        var gMask = BitConverter.ToUInt32(data, 96);
        var bMask = BitConverter.ToUInt32(data, 100);
        var aMask = BitConverter.ToUInt32(data, 104);

        // 16-bit RGB(A) by bit mask: Oblivion's 48 A4R4G4B4 menus and its R5G6B5 healthbar3dbw.dds, and the eight
        // A4R4G4B4 textures\fonts\*_lod_a.dds in each of Fallout 3 and New Vegas, PC and Xbox 360.
        if (bitCount == 16)
        {
            return DecodeMaskedPixels(data, 128, width, height, mips, 2, rMask, gMask, bMask, aMask);
        }

        if (bitCount is not (24 or 32))
        {
            return null;
        }

        // Resolve the byte offset within each pixel for each channel from the mask. With
        // standard 8-bit-per-channel masks the mask sits in exactly one byte; locate which.
        // A zero alpha mask on a 32-bit surface leaves aOff null: its fourth byte is padding, drawn
        // opaque. Skyrim SE's 9,326 terrain LOD textures (Textures5/6/7.bsa) store X8R8G8B8 with that byte 0.
        var rOff = MaskToByteOffset(rMask);
        var gOff = MaskToByteOffset(gMask);
        var bOff = MaskToByteOffset(bMask);
        var aOff = bitCount == 32 && aMask != 0 ? MaskToByteOffset(aMask) : null;
        if (rOff is null || gOff is null || bOff is null)
        {
            return null;
        }

        if (bitCount == 32 && aMask != 0 && aOff is null)
        {
            return null;
        }

        var bytesPerPixel = bitCount / 8;
        return DecodeMipChain(
            data,
            128,
            width,
            height,
            mips,
            (src, off, w, h) => DecodeRgbLevel(src, off, w, h, bytesPerPixel,
                rOff.Value, gOff.Value, bOff.Value, aOff),
            (w, h) => w * h * bytesPerPixel);
    }

    private static int? MaskToByteOffset(uint mask)
    {
        return mask switch
        {
            0x000000FFu => 0,
            0x0000FF00u => 1,
            0x00FF0000u => 2,
            0xFF000000u => 3,
            _ => null
        };
    }

    private static byte[]? DecodeRgbLevel(
        byte[] data, int offset, int width, int height,
        int bytesPerPixel, int rOff, int gOff, int bOff, int? aOff)
    {
        var sourceSize = width * height * bytesPerPixel;
        if (offset + sourceSize > data.Length) return null;

        var pixels = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            var src = offset + i * bytesPerPixel;
            var dst = i * 4;
            pixels[dst] = data[src + rOff];
            pixels[dst + 1] = data[src + gOff];
            pixels[dst + 2] = data[src + bOff];
            pixels[dst + 3] = aOff is int a ? data[src + a] : (byte)255;
        }

        return pixels;
    }

    /// <summary>
    ///     Whether the header declares a volume texture: DDSCAPS2_VOLUME, or DDSD_DEPTH with a depth above one.
    /// </summary>
    private static bool IsVolume(byte[] data)
    {
        var flags = BitConverter.ToUInt32(data, 8);
        var depth = BitConverter.ToUInt32(data, 24);
        var caps2 = BitConverter.ToUInt32(data, 112);
        return (caps2 & Caps2Volume) != 0 || ((flags & HeaderFlagDepth) != 0 && depth > 1);
    }

    /// <summary>
    ///     A DDPF_LUMINANCE surface of 8- or 16-bit pixels: the luminance mask at offset 92 draws gray (R = G = B), the
    ///     alpha mask at offset 104 gives alpha when it is not zero.
    /// </summary>
    private static DecodedTexture? DecodeLuminance(byte[] data, int width, int height, MipSelection mips)
    {
        var bitCount = (int)BitConverter.ToUInt32(data, 88);
        if (bitCount is not (8 or 16))
        {
            return null;
        }

        var luminanceMask = BitConverter.ToUInt32(data, 92);
        var alphaMask = BitConverter.ToUInt32(data, 104);
        return DecodeMaskedPixels(data, 128, width, height, mips, bitCount / 8, luminanceMask, luminanceMask,
            luminanceMask, alphaMask);
    }

    /// <summary>
    ///     A DDPF_BUMPDUDV surface of 32-bit pixels whose four channels sit in single bytes: signed bytes, each drawn as
    ///     (v / 2 + 0.5) x 255. A zero alpha mask is opaque.
    /// </summary>
    private static DecodedTexture? DecodeSignedRgba8(byte[] data, int width, int height, MipSelection mips)
    {
        if (BitConverter.ToUInt32(data, 88) != 32)
        {
            return null;
        }

        var rOff = MaskToByteOffset(BitConverter.ToUInt32(data, 92));
        var gOff = MaskToByteOffset(BitConverter.ToUInt32(data, 96));
        var bOff = MaskToByteOffset(BitConverter.ToUInt32(data, 100));
        var aMask = BitConverter.ToUInt32(data, 104);
        var aOff = aMask != 0 ? MaskToByteOffset(aMask) : null;
        if (rOff is not { } red || gOff is not { } green || bOff is not { } blue || (aMask != 0 && aOff is null))
        {
            return null;
        }

        return DecodeMipChain(data, 128, width, height, mips,
            (src, off, w, h) => DecodeSignedRgba8Level(src, off, w, h, red, green, blue, aOff),
            static (w, h) => w * h * 4);
    }

    /// <summary>One level of signed RGBA8 bytes, each channel drawn through <see cref="SnormToUnorm" />.</summary>
    private static byte[]? DecodeSignedRgba8Level(
        byte[] data, int offset, int width, int height, int rOff, int gOff, int bOff, int? aOff)
    {
        var count = width * height;
        if (offset + (long)count * 4 > data.Length)
        {
            return null;
        }

        var pixels = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            var src = offset + i * 4;
            var dst = i * 4;
            pixels[dst] = SnormToUnorm[data[src + rOff]];
            pixels[dst + 1] = SnormToUnorm[data[src + gOff]];
            pixels[dst + 2] = SnormToUnorm[data[src + bOff]];
            pixels[dst + 3] = aOff is int a ? SnormToUnorm[data[src + a]] : (byte)255;
        }

        return pixels;
    }

    private static byte[] BuildSnormToUnorm()
    {
        var table = new byte[256];
        for (var value = 0; value < table.Length; value++)
        {
            var signed = Math.Max((int)(sbyte)(byte)value, -127) / 127f;
            table[value] = (byte)Math.Clamp((int)MathF.Round((signed * 0.5f + 0.5f) * 255f), 0, 255);
        }

        return table;
    }

    /// <summary>
    ///     A surface of 8- or 16-bit little-endian pixels whose channels are bit masks, each a single contiguous run
    ///     inside the pixel; red, green and blue must be present, a zero alpha mask is opaque. Returns null for any
    ///     other mask.
    /// </summary>
    private static DecodedTexture? DecodeMaskedPixels(byte[] data, int offset, int width, int height, MipSelection mips,
        int bytesPerPixel, uint redMask, uint greenMask, uint blueMask, uint alphaMask)
    {
        var pixelMask = bytesPerPixel == 1 ? 0xFFu : 0xFFFFu;
        if (!TryMaskChannel(redMask, pixelMask, out var red) || !TryMaskChannel(greenMask, pixelMask, out var green) ||
            !TryMaskChannel(blueMask, pixelMask, out var blue))
        {
            return null;
        }

        MaskChannel? alpha = null;
        if (alphaMask != 0)
        {
            if (!TryMaskChannel(alphaMask, pixelMask, out var alphaChannel))
            {
                return null;
            }

            alpha = alphaChannel;
        }

        return DecodeMipChain(data, offset, width, height, mips,
            (src, off, w, h) => DecodeMaskedLevel(src, off, w, h, bytesPerPixel, red, green, blue, alpha),
            (w, h) => w * h * bytesPerPixel);
    }

    /// <summary>One level of bit-masked pixels expanded to RGBA8.</summary>
    private static byte[]? DecodeMaskedLevel(byte[] data, int offset, int width, int height, int bytesPerPixel,
        MaskChannel red, MaskChannel green, MaskChannel blue, MaskChannel? alpha)
    {
        var count = width * height;
        if (offset + (long)count * bytesPerPixel > data.Length)
        {
            return null;
        }

        var pixels = new byte[count * 4];
        for (var i = 0; i < count; i++)
        {
            var src = offset + i * bytesPerPixel;
            var value = bytesPerPixel == 1 ? data[src] : (uint)(data[src] | (data[src + 1] << 8));
            var dst = i * 4;
            pixels[dst] = red.Read(value);
            pixels[dst + 1] = green.Read(value);
            pixels[dst + 2] = blue.Read(value);
            pixels[dst + 3] = alpha is { } alphaChannel ? alphaChannel.Read(value) : (byte)255;
        }

        return pixels;
    }

    /// <summary>A channel mask as its lowest bit and largest value, when it is one contiguous run inside the pixel.</summary>
    private static bool TryMaskChannel(uint mask, uint pixelMask, out MaskChannel channel)
    {
        channel = default;
        if (mask == 0 || (mask & ~pixelMask) != 0)
        {
            return false;
        }

        var shift = BitOperations.TrailingZeroCount(mask);
        var maximum = mask >> shift;
        if ((maximum & (maximum + 1)) != 0)
        {
            return false;
        }

        channel = new MaskChannel(shift, maximum);
        return true;
    }

    /// <summary>One level of R16G16B16A16 half floats, red first, each clamped to 0..1 and scaled to eight bits.</summary>
    private static byte[]? DecodeRgba16FloatLevel(byte[] data, int offset, int width, int height)
    {
        var values = width * height * 4;
        if (offset + (long)values * 2 > data.Length)
        {
            return null;
        }

        var pixels = new byte[values];
        for (var i = 0; i < values; i++)
        {
            var value = (float)BitConverter.ToHalf(data, offset + i * 2);
            pixels[i] = float.IsNaN(value) ? (byte)0 : (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * 255f);
        }

        return pixels;
    }

    /// <summary>
    ///     One level of R16G16B16A16 UNORM, red first, each channel the eight-bit value nearest value / 65535 (D3D's UNORM
    ///     conversion): (value x 255 + 32767) / 65535.
    /// </summary>
    private static byte[]? DecodeRgba16UnormLevel(byte[] data, int offset, int width, int height)
    {
        var values = width * height * 4;
        if (offset + (long)values * 2 > data.Length)
        {
            return null;
        }

        var pixels = new byte[values];
        for (var i = 0; i < values; i++)
        {
            var value = data[offset + i * 2] | (data[offset + i * 2 + 1] << 8);
            pixels[i] = (byte)((value * 255 + 32767) / 65535);
        }

        return pixels;
    }

    private static DecodedTexture? DecodeMipChain(
        byte[] data,
        int offset,
        int width,
        int height,
        MipSelection mips,
        Func<byte[], int, int, int, byte[]?> levelDecoder,
        Func<int, int, int> levelSizeCalculator)
    {
        if (mips.LargeSurface is { } readSurface)
        {
            return readSurface(data, offset, width, height, levelDecoder, levelSizeCalculator);
        }

        var levels = new List<DecodedTextureMipLevel>();
        var pos = offset;
        var mipWidth = width;
        var mipHeight = height;

        for (var mipLevel = 0; mipLevel < mips.Count; mipLevel++)
        {
            var levelSize = levelSizeCalculator(mipWidth, mipHeight);
            if (pos + levelSize > data.Length)
            {
                break;
            }

            var pixels = levelDecoder(data, pos, mipWidth, mipHeight);
            if (pixels == null)
            {
                break;
            }

            levels.Add(new DecodedTextureMipLevel
            {
                Pixels = pixels,
                Width = mipWidth,
                Height = mipHeight
            });

            pos += levelSize;
            if (mipWidth == 1 && mipHeight == 1)
            {
                break;
            }

            mipWidth = Math.Max(1, mipWidth >> 1);
            mipHeight = Math.Max(1, mipHeight >> 1);
        }

        return levels.Count == 0
            ? null
            : new DecodedTexture { MipLevels = levels };
    }

    private static int GetCompressedLevelSize(int width, int height, int bytesPerBlock)
    {
        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        return blocksWide * blocksHigh * bytesPerBlock;
    }

    private static byte[]? DecodeDxt1Level(byte[] data, int offset, int width, int height)
    {
        var requiredSize = offset + GetCompressedLevelSize(width, height, 8);
        if (data.Length < requiredSize)
        {
            return null;
        }

        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        var pixels = new byte[width * height * 4];
        var pos = offset;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                DecodeDxt1Block(data, pos, pixels, bx * 4, by * 4, width, height);
                pos += 8;
            }
        }

        return pixels;
    }

    private static byte[]? DecodeDxt3Level(byte[] data, int offset, int width, int height)
    {
        var requiredSize = offset + GetCompressedLevelSize(width, height, 16);
        if (data.Length < requiredSize)
        {
            return null;
        }

        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        var pixels = new byte[width * height * 4];
        var pos = offset;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                // Explicit alpha block (8 bytes): 4 bits per texel, 16 texels
                DecodeDxt3AlphaBlock(data, pos, pixels, bx * 4, by * 4, width, height);
                // Color block (8 bytes) — always 4-color mode for DXT3
                DecodeDxt1Block(data, pos + 8, pixels, bx * 4, by * 4, width, height, true);
                pos += 16;
            }
        }

        return pixels;
    }

    private static byte[]? DecodeDxt5Level(byte[] data, int offset, int width, int height)
    {
        var requiredSize = offset + GetCompressedLevelSize(width, height, 16);
        if (data.Length < requiredSize)
        {
            return null;
        }

        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        var pixels = new byte[width * height * 4];
        var pos = offset;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                // Alpha block (8 bytes)
                DecodeAlphaBlock(data, pos, pixels, bx * 4, by * 4, width, height);
                // Color block (8 bytes) — always 4-color mode for DXT5
                DecodeDxt1Block(data, pos + 8, pixels, bx * 4, by * 4, width, height, true);
                pos += 16;
            }
        }

        return pixels;
    }

    private static void DecodeDxt1Block(byte[] data, int pos, byte[] pixels,
        int blockX, int blockY, int width, int height, bool forceFourColor = false)
    {
        var c0 = (ushort)(data[pos] | (data[pos + 1] << 8));
        var c1 = (ushort)(data[pos + 2] | (data[pos + 3] << 8));

        DecodeRgb565(c0, out var r0, out var g0, out var b0);
        DecodeRgb565(c1, out var r1, out var g1, out var b1);

        Span<byte> r = stackalloc byte[4];
        Span<byte> g = stackalloc byte[4];
        Span<byte> b = stackalloc byte[4];
        Span<byte> a = stackalloc byte[4];

        r[0] = r0;
        g[0] = g0;
        b[0] = b0;
        a[0] = 255;
        r[1] = r1;
        g[1] = g1;
        b[1] = b1;
        a[1] = 255;

        if (c0 > c1 || forceFourColor)
        {
            // 4-color mode
            r[2] = (byte)((2 * r0 + r1 + 1) / 3);
            g[2] = (byte)((2 * g0 + g1 + 1) / 3);
            b[2] = (byte)((2 * b0 + b1 + 1) / 3);
            a[2] = 255;

            r[3] = (byte)((r0 + 2 * r1 + 1) / 3);
            g[3] = (byte)((g0 + 2 * g1 + 1) / 3);
            b[3] = (byte)((b0 + 2 * b1 + 1) / 3);
            a[3] = 255;
        }
        else
        {
            // 3-color + transparent mode (DXT1 only)
            r[2] = (byte)((r0 + r1) / 2);
            g[2] = (byte)((g0 + g1) / 2);
            b[2] = (byte)((b0 + b1) / 2);
            a[2] = 255;

            r[3] = 0;
            g[3] = 0;
            b[3] = 0;
            a[3] = 0; // Transparent
        }

        // 4x4 lookup table: 2 bits per texel, packed into 4 bytes (LE)
        var lookup = (uint)(data[pos + 4] | (data[pos + 5] << 8) |
                            (data[pos + 6] << 16) | (data[pos + 7] << 24));

        for (var py = 0; py < 4; py++)
        {
            var pixelY = blockY + py;
            if (pixelY >= height) break;

            for (var px = 0; px < 4; px++)
            {
                var pixelX = blockX + px;
                if (pixelX >= width) break;

                var idx = (int)(lookup & 0x3);
                lookup >>= 2;

                var pIdx = (pixelY * width + pixelX) * 4;
                pixels[pIdx + 0] = r[idx];
                pixels[pIdx + 1] = g[idx];
                pixels[pIdx + 2] = b[idx];
                // Only write alpha for DXT1 (non-forceFourColor); DXT5 alpha handled separately
                if (!forceFourColor)
                {
                    pixels[pIdx + 3] = a[idx];
                }
            }
        }
    }

    private static void DecodeDxt3AlphaBlock(byte[] data, int pos, byte[] pixels,
        int blockX, int blockY, int width, int height)
    {
        // DXT3: 4 bits per texel explicit alpha, 8 bytes = 16 texels (4x4)
        // Stored as 16 4-bit values packed LE: each byte holds 2 texels (low nibble first)
        for (var py = 0; py < 4; py++)
        {
            var pixelY = blockY + py;
            if (pixelY >= height) break;

            // Each row is 2 bytes (4 texels × 4 bits = 16 bits)
            var rowWord = (ushort)(data[pos + py * 2] | (data[pos + py * 2 + 1] << 8));

            for (var px = 0; px < 4; px++)
            {
                var pixelX = blockX + px;
                if (pixelX >= width) break;

                var alpha4 = (rowWord >> (px * 4)) & 0xF;
                var alpha8 = (byte)(alpha4 | (alpha4 << 4)); // Expand 4-bit to 8-bit

                var pIdx = (pixelY * width + pixelX) * 4;
                pixels[pIdx + 3] = alpha8;
            }
        }
    }

    private static void DecodeAlphaBlock(byte[] data, int pos, byte[] pixels,
        int blockX, int blockY, int width, int height)
    {
        var alpha0 = data[pos];
        var alpha1 = data[pos + 1];

        // Build alpha palette
        Span<byte> alphaPalette = stackalloc byte[8];
        alphaPalette[0] = alpha0;
        alphaPalette[1] = alpha1;

        if (alpha0 > alpha1)
        {
            for (var i = 2; i < 8; i++)
            {
                alphaPalette[i] = (byte)(((8 - i) * alpha0 + (i - 1) * alpha1 + 3) / 7);
            }
        }
        else
        {
            for (var i = 2; i < 6; i++)
            {
                alphaPalette[i] = (byte)(((6 - i) * alpha0 + (i - 1) * alpha1 + 2) / 5);
            }

            alphaPalette[6] = 0;
            alphaPalette[7] = 255;
        }

        // 48-bit lookup (3 bits per texel, packed LE across 6 bytes)
        ulong bits = 0;
        for (var i = 0; i < 6; i++)
        {
            bits |= (ulong)data[pos + 2 + i] << (i * 8);
        }

        for (var py = 0; py < 4; py++)
        {
            var pixelY = blockY + py;
            if (pixelY >= height) break;

            for (var px = 0; px < 4; px++)
            {
                var pixelX = blockX + px;
                if (pixelX >= width) break;

                var idx = (int)(bits & 0x7);
                bits >>= 3;

                var pIdx = (pixelY * width + pixelX) * 4;
                pixels[pIdx + 3] = alphaPalette[idx];
            }
        }
    }

    private static byte[]? DecodeBc4Level(byte[] data, int offset, int width, int height, bool signedFmt = false)
    {
        var requiredSize = offset + GetCompressedLevelSize(width, height, 8);
        if (data.Length < requiredSize)
        {
            return null;
        }

        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        var pixels = new byte[width * height * 4];
        var pos = offset;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                DecodeAlphaBlockToChannel(data, pos, pixels, bx * 4, by * 4, width, height, 0, signedFmt);
                pos += 8;
            }
        }

        for (var i = 0; i < width * height; i++)
        {
            var pixelOffset = i * 4;
            var value = pixels[pixelOffset];
            pixels[pixelOffset + 1] = value;
            pixels[pixelOffset + 2] = value;
            pixels[pixelOffset + 3] = 255;
        }

        return pixels;
    }

    private static byte[] BuildBc5NormalZLut()
    {
        var lut = new byte[256 * 256];
        for (var x = 0; x < 256; x++)
        {
            var nx = x / 127.5f - 1f;
            for (var y = 0; y < 256; y++)
            {
                var ny = y / 127.5f - 1f;
                var nz2 = 1f - nx * nx - ny * ny;
                var nz = nz2 > 0f ? MathF.Sqrt(nz2) : 0f;
                lut[(x << 8) | y] = (byte)((nz + 1f) * 127.5f);
            }
        }

        return lut;
    }

    internal static byte[]? DecodeBc5Level(byte[] data, int offset, int width, int height, bool signedFmt = false)
    {
        var requiredSize = offset + GetCompressedLevelSize(width, height, 16);
        if (data.Length < requiredSize)
        {
            return null;
        }

        var blocksWide = (width + 3) / 4;
        var blocksHigh = (height + 3) / 4;
        var pixels = new byte[width * height * 4];
        var pos = offset;

        for (var by = 0; by < blocksHigh; by++)
        {
            for (var bx = 0; bx < blocksWide; bx++)
            {
                // Red channel block (8 bytes) → channel 0
                DecodeAlphaBlockToChannel(data, pos, pixels, bx * 4, by * 4, width, height, 0, signedFmt);
                // Green channel block (8 bytes) → channel 1
                DecodeAlphaBlockToChannel(data, pos + 8, pixels, bx * 4, by * 4, width, height, 1, signedFmt);
                pos += 16;
            }
        }

        // Reconstruct Blue (Z) from Red (X) and Green (Y): z = sqrt(1 - x² - y²), via the precomputed LUT.
        for (var i = 0; i < width * height; i++)
        {
            var pIdx = i * 4;
            pixels[pIdx + 2] = Bc5NormalZLut[(pixels[pIdx + 0] << 8) | pixels[pIdx + 1]];
            pixels[pIdx + 3] = 255;
        }

        return pixels;
    }

    private static void DecodeAlphaBlockToChannel(byte[] data, int pos, byte[] pixels,
        int blockX, int blockY, int width, int height, int channelOffset, bool signedFmt = false)
    {
        if (signedFmt)
        {
            DecodeSignedChannelBlock(data, pos, pixels, blockX, blockY, width, height, channelOffset);
            return;
        }

        var alpha0 = data[pos];
        var alpha1 = data[pos + 1];

        Span<byte> palette = stackalloc byte[8];
        palette[0] = alpha0;
        palette[1] = alpha1;

        if (alpha0 > alpha1)
        {
            for (var i = 2; i < 8; i++)
            {
                palette[i] = (byte)(((8 - i) * alpha0 + (i - 1) * alpha1 + 3) / 7);
            }
        }
        else
        {
            for (var i = 2; i < 6; i++)
            {
                palette[i] = (byte)(((6 - i) * alpha0 + (i - 1) * alpha1 + 2) / 5);
            }

            palette[6] = 0;
            palette[7] = 255;
        }

        ulong bits = 0;
        for (var i = 0; i < 6; i++)
        {
            bits |= (ulong)data[pos + 2 + i] << (i * 8);
        }

        for (var py = 0; py < 4; py++)
        {
            var pixelY = blockY + py;
            if (pixelY >= height) break;

            for (var px = 0; px < 4; px++)
            {
                var pixelX = blockX + px;
                if (pixelX >= width) break;

                var idx = (int)(bits & 0x7);
                bits >>= 3;

                var pIdx = (pixelY * width + pixelX) * 4;
                pixels[pIdx + channelOffset] = palette[idx];
            }
        }
    }

    /// <summary>
    ///     Decodes one BC4/BC5 SNORM channel block to an 8-bit UNORM channel. Endpoints are signed bytes
    ///     in [-1, 1] (both -128 and -127 map to -1); the decoded signed value is mapped to UNORM so the
    ///     zero point lands at 128, matching a standard normal map (and the BC5 Z-reconstruction). The
    ///     interpolation is done in float to avoid the integer round-bias that the unsigned path uses.
    /// </summary>
    private static void DecodeSignedChannelBlock(byte[] data, int pos, byte[] pixels,
        int blockX, int blockY, int width, int height, int channelOffset)
    {
        var e0 = Math.Max((int)(sbyte)data[pos], -127) / 127f;
        var e1 = Math.Max((int)(sbyte)data[pos + 1], -127) / 127f;

        Span<float> palette = stackalloc float[8];
        palette[0] = e0;
        palette[1] = e1;
        if (e0 > e1)
        {
            for (var i = 2; i < 8; i++)
            {
                palette[i] = ((8 - i) * e0 + (i - 1) * e1) / 7f;
            }
        }
        else
        {
            for (var i = 2; i < 6; i++)
            {
                palette[i] = ((6 - i) * e0 + (i - 1) * e1) / 5f;
            }

            palette[6] = -1f;
            palette[7] = 1f;
        }

        ulong bits = 0;
        for (var i = 0; i < 6; i++)
        {
            bits |= (ulong)data[pos + 2 + i] << (i * 8);
        }

        for (var py = 0; py < 4; py++)
        {
            var pixelY = blockY + py;
            if (pixelY >= height) break;

            for (var px = 0; px < 4; px++)
            {
                var pixelX = blockX + px;
                if (pixelX >= width) break;

                var idx = (int)(bits & 0x7);
                bits >>= 3;

                var unorm = (int)MathF.Round((palette[idx] * 0.5f + 0.5f) * 255f);
                pixels[(pixelY * width + pixelX) * 4 + channelOffset] = (byte)Math.Clamp(unorm, 0, 255);
            }
        }
    }

    private static void DecodeRgb565(ushort color, out byte r, out byte g, out byte b)
    {
        r = (byte)((color >> 11) * 255 / 31);
        g = (byte)(((color >> 5) & 0x3F) * 255 / 63);
        b = (byte)((color & 0x1F) * 255 / 31);
    }

    /// <summary>One channel of a bit-masked pixel: the position of its lowest bit and its largest value.</summary>
    /// <param name="Shift">The channel's lowest bit.</param>
    /// <param name="Maximum">The channel's largest value, the mask shifted down to bit 0.</param>
    private readonly record struct MaskChannel(int Shift, uint Maximum)
    {
        /// <summary>
        ///     The channel's value in <paramref name="pixel" />, expanded to the eight-bit value nearest value / max (D3D's
        ///     UNORM conversion): (value x 255 + max / 2) / max, exact for one, four and eight bits.
        /// </summary>
        public byte Read(uint pixel) => (byte)((((pixel >> Shift) & Maximum) * 255 + Maximum / 2) / Maximum);
    }
}

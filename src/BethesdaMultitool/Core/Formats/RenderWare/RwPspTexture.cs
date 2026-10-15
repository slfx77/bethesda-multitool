using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Formats.RenderWare;

/// <summary>PSP GE pixel formats, as stored at <see cref="RwPspTexture.FormatOffset" />.</summary>
internal enum RwPspPixelFormat
{
    /// <summary>16-bit 5:6:5.</summary>
    Rgb565 = 0,

    /// <summary>16-bit 5:5:5 with one alpha bit.</summary>
    Rgba5551 = 1,

    /// <summary>16-bit 4:4:4:4.</summary>
    Rgba4444 = 2,

    /// <summary>32-bit 8:8:8:8.</summary>
    Rgba8888 = 3,

    /// <summary>4-bit indexed into a 16-entry CLUT.</summary>
    Indexed4 = 4,

    /// <summary>8-bit indexed into a 256-entry CLUT.</summary>
    Indexed8 = 5
}

/// <summary>
///     The PSP raster inside a RenderWare <c>TEXTURENATIVE</c> chunk.
///     <para>
///         ⚑
///         <b>
///             Layout settled by measurement 2026-09-06 and it predicts the exact body length of
///             5,067 of 5,067 textures.
///         </b>
///         This is the "genuinely new decode" the porting plan
///         identified: the sibling tool's <c>TEXTURENATIVE</c> path is PS2 from the first byte of
///         the raster header (PSMT4/8, CSM1 CLUT swizzle, GS block unswizzle) and none of it
///         applies here. Only the chunk envelope was reusable.
///     </para>
///     <code>
///     +0x00  u32 raster format word  bit 0x8000 = mipmapped (RasterFormatWord, IsMipmapped)
///     +0x04  u16 width, u16 height   width in the LOW half, height in the HIGH half
///     +0x5C  u32 pixel format        the PSP GE enum (RwPspPixelFormat)
///     +0x60  u32 swizzle word        bit 0 set: every level is stored in GE swizzle order
///     +0x68  u32 filter/addressing   low byte filter, bits 8..11 U addressing, bits 12..15 V
///     +0x6C  char[32] name           NUL padded
///     +0x8C  char[32] mask name      NUL padded
///     +0xAC  CLUT                    32-bit RGBA; 16 entries for Indexed4, 256 for Indexed8
///            pixels                  rows padded to max(16, align16(width * bpp / 8))
///     </code>
///     <para>
///         ⚑ <b>Every level is stored SWIZZLED when bit 0 of +0x60 is set, and it is set on all
///         19,801 retail rasters</b> (read and measured 2026-10-13). The GE stores a level in blocks
///         16 bytes wide and 8 rows tall, left to right across the row pitch P, then the next band of
///         8 rows, so row y, byte column x is at
///         <c>((y &gt;&gt; 3) * (P &gt;&gt; 4) + (x &gt;&gt; 4)) * 128 + (y &amp; 7) * 16 + (x &amp; 15)</c>
///         (<see cref="SwizzledOffset" />). The texture loader of all six PSP executables copies the
///         word into the runtime texture's GE swizzle bit (2007-1-31 EBOOT: 0x00223268), and the
///         engine's own swizzle routine, which runs only on a texture the loader did not mark, uses
///         the same 16-byte columns and 8-row bands. Each level unswizzles with its own pitch; at
///         P = 16 the layout is the identity whatever the height (every retail level shorter than 8
///         rows has P = 16). A swizzled level with P &gt; 16 and a height that is not a multiple of 8
///         has no defined layout here and refuses the texture; retail has none.
///     </para>
///     <para>
///         ⛔ <b>Rows were read LINEARLY until 2026-10-13</b>, and the retail pixel pins held the
///         scrambled images: palette, alpha and pixel-count checks cannot see an arrangement fault.
///         Legible text is the control that settles it: the 2007-1-31 <c>LegalScreen</c> raster reads
///         as the copyright notice only unswizzled. Effect-stream (RWS) image dictionaries (chunk
///         0x0023, images 0x0018) are linear and are not read by this type.
///     </para>
///     <para>
///         <b>The format word at +0x00</b> is the flags argument the game's native texture read hands to its
///         raster create (2007-1-31 EBOOT 0x00222FBC..0x00222FC4, ORed with the byte at +0x0A). The world path
///         gives a raster with the 0x8000 bit a GE level count from its width (0x001EB524..0x001EB548; materials
///         verifier REPORT.md row 19). That the create keeps the bit where the world path reads it is Assumed (not
///         traced); on retail the bit is set exactly when the stored chain has more than one level (2007-1-31: 15
///         of 15 mipmapped rasters, 5,052 of 5,052 single-level ones).
///     </para>
///     <para>
///         ⚠ <b>The dimensions are LINEAR u16, not log2.</b> An earlier search of this header for a
///         log2 pair found nothing and the rasters were briefly recorded as unsolvable; the answer
///         was inside the searched bytes the whole time, in an encoding that search never tried.
///     </para>
///     <para>
///         ⚠ <b>The row pitch has a 16-byte FLOOR.</b> Below 32 pixels at 4bpp every width shares
///         pitch 16, so the byte total alone cannot recover a width, which is why the dimension
///         field matters rather than being a convenience.
///     </para>
/// </summary>
internal sealed class RwPspTexture
{
    /// <summary>Offset of the raster format word; see <see cref="MipmapFlag" />.</summary>
    public const int RasterFormatOffset = 0x00;

    /// <summary>The bit of the raster format word that marks a mipmapped raster.</summary>
    public const uint MipmapFlag = 0x8000;

    /// <summary>Offset of the packed width/height word.</summary>
    public const int DimensionsOffset = 0x04;

    /// <summary>Offset of the pixel-format word.</summary>
    public const int FormatOffset = 0x5C;

    /// <summary>Offset of the swizzle word; see <see cref="SwizzleFlag" />.</summary>
    public const int SwizzleOffset = 0x60;

    /// <summary>The bit of the swizzle word that marks every level as stored in GE swizzle order.</summary>
    public const uint SwizzleFlag = 1;

    /// <summary>Offset of the filter/addressing word.</summary>
    public const int FilterAddressingOffset = 0x68;

    /// <summary>Offset of the fixed-length name field.</summary>
    public const int NameOffset = 0x6C;

    /// <summary>Bytes in the name field; the mask name follows it.</summary>
    public const int NameLength = 0x20;

    /// <summary>Offset of the fixed-length mask-name field: <see cref="NameOffset" /> plus <see cref="NameLength" />.</summary>
    public const int MaskNameOffset = NameOffset + NameLength;

    /// <summary>Bytes in the mask-name field.</summary>
    public const int MaskNameLength = 0x20;

    /// <summary>Offset of the CLUT: <see cref="MaskNameOffset" /> plus <see cref="MaskNameLength" />.</summary>
    public const int ClutOffset = MaskNameOffset + MaskNameLength;

    /// <summary>Row pitch alignment, and also its minimum.</summary>
    public const int PitchAlignment = 16;

    /// <summary>Bytes across one swizzle block; a level whose pitch is this wide is stored in row order.</summary>
    public const int SwizzleBlockWidth = 16;

    /// <summary>Rows in one swizzle block.</summary>
    public const int SwizzleBlockHeight = 8;

    /// <summary>Why <c>TryParse</c> declines a body that does not fit the layout.</summary>
    public const string LayoutMismatch =
        "The raster does not match the supported PSP dimensions, format and complete authored-mip layout.";

    private RwPspTexture(
        string name, int width, int height, RwPspPixelFormat format,
        IReadOnlyList<DecodedTextureMipLevel> mipLevels)
    {
        Name = name;
        Width = width;
        Height = height;
        Format = format;
        MipLevels = mipLevels;
    }

    /// <summary>The texture's name, e.g. <c>SFX_Skydome_1_lava</c>.</summary>
    public string Name { get; }

    /// <summary>The mask name from its own 32-byte field; empty when none is stored (all 32 bytes are zero on every retail raster).</summary>
    public string MaskName { get; private init; } = string.Empty;

    /// <summary>Width in pixels.</summary>
    public int Width { get; }

    /// <summary>Height in pixels.</summary>
    public int Height { get; }

    /// <summary>The stored pixel format.</summary>
    public RwPspPixelFormat Format { get; }

    /// <summary>The raw word at <see cref="RasterFormatOffset" />, the flags the game's raster create receives.</summary>
    public uint RasterFormatWord { get; private init; }

    /// <summary>Whether the raster is mipmapped: <see cref="MipmapFlag" /> of <see cref="RasterFormatWord" />.</summary>
    public bool IsMipmapped => (RasterFormatWord & MipmapFlag) != 0;

    /// <summary>The raw word at <see cref="SwizzleOffset" />; 1 on every retail raster.</summary>
    public uint SwizzleWord { get; private init; }

    /// <summary>Whether the levels were stored in GE swizzle order: bit 0 of <see cref="SwizzleWord" />.</summary>
    public bool IsSwizzled => (SwizzleWord & SwizzleFlag) != 0;

    /// <summary>
    ///     The raw word at <see cref="FilterAddressingOffset" />, which the game's texture loader splits into
    ///     the filter (low byte) and the U and V addressing modes (bits 8..11 and 12..15). The values are
    ///     retained, not interpreted.
    /// </summary>
    public uint FilterAddressingWord { get; private init; }

    /// <summary>Levels in the mip chain; 1 for all but fifteen retail textures.</summary>
    public int MipCount => MipLevels.Count;

    /// <summary>Authored mip levels decoded in source order, unswizzled; no levels are generated.</summary>
    public IReadOnlyList<DecodedTextureMipLevel> MipLevels { get; }

    /// <summary>The base level decoded to RGBA, row-major, four bytes per pixel.</summary>
    public byte[] Rgba => MipLevels[0].Pixels;

    /// <summary>Bits per pixel for a format.</summary>
    public static int BitsPerPixel(RwPspPixelFormat format)
    {
        return format switch
        {
            RwPspPixelFormat.Indexed4 => 4,
            RwPspPixelFormat.Indexed8 => 8,
            RwPspPixelFormat.Rgba8888 => 32,
            _ => 16
        };
    }

    /// <summary>CLUT entries a format uses, or 0 when it is not indexed.</summary>
    public static int ClutEntries(RwPspPixelFormat format)
    {
        return format switch
        {
            RwPspPixelFormat.Indexed4 => 16,
            RwPspPixelFormat.Indexed8 => 256,
            _ => 0
        };
    }

    /// <summary>
    ///     Bytes per row: the width's bit length rounded up to <see cref="PitchAlignment" />, with
    ///     that same value as a floor.
    /// </summary>
    public static int Pitch(int width, RwPspPixelFormat format)
    {
        var bytes = (width * BitsPerPixel(format) + 7) / 8;
        var aligned = (bytes + PitchAlignment - 1) / PitchAlignment * PitchAlignment;
        return Math.Max(PitchAlignment, aligned);
    }

    /// <summary>Bytes a mip chain of <paramref name="mipCount" /> levels occupies.</summary>
    public static long PixelBytes(int width, int height, RwPspPixelFormat format, int mipCount)
    {
        long total = 0;
        for (var level = 0; level < Math.Max(1, mipCount); level++)
        {
            total += (long)Pitch(Math.Max(1, width >> level), format) * Math.Max(1, height >> level);
        }

        return total;
    }

    /// <summary>
    ///     Where byte column <paramref name="x" /> of row <paramref name="y" /> is stored in a swizzled
    ///     level of row pitch <paramref name="pitch" />: blocks of <see cref="SwizzleBlockWidth" /> bytes by
    ///     <see cref="SwizzleBlockHeight" /> rows (128 bytes each), left to right across the pitch, then the
    ///     next band of rows.
    /// </summary>
    public static int SwizzledOffset(int x, int y, int pitch)
    {
        return ((y >> 3) * (pitch >> 4) + (x >> 4)) * 128 + (y & 7) * 16 + (x & 15);
    }

    /// <summary>Parses a TEXTURENATIVE Struct body; the overload with an <c>error</c> says why it returns null.</summary>
    public static RwPspTexture? TryParse(ReadOnlySpan<byte> body)
    {
        return TryParse(body, out _);
    }

    /// <summary>
    ///     Parses a TEXTURENATIVE Struct body, decoding every authored mip to RGBA. Returns null when
    ///     the bytes do not fit the layout (<see cref="LayoutMismatch" />), including when no mip count
    ///     reproduces the body length exactly, which is the check that keeps a mis-located chunk from
    ///     decoding as noise; and when a swizzled level has no defined block layout, with
    ///     <paramref name="error" /> naming the level.
    /// </summary>
    public static RwPspTexture? TryParse(ReadOnlySpan<byte> body, out string? error)
    {
        error = LayoutMismatch;
        if (body.Length <= ClutOffset)
        {
            return null;
        }

        var packed = BinaryPrimitives.ReadUInt32LittleEndian(body[DimensionsOffset..]);
        var width = (int)(packed & 0xFFFF);
        var height = (int)((packed >> 16) & 0xFFFF);
        var format = (RwPspPixelFormat)BinaryPrimitives.ReadUInt32LittleEndian(body[FormatOffset..]);

        if (width <= 0 || height <= 0 || width > 4096 || height > 4096 || !Enum.IsDefined(format))
        {
            return null;
        }

        var clutBytes = ClutEntries(format) * 4;
        var pixelStart = ClutOffset + clutBytes;
        if (pixelStart >= body.Length)
        {
            return null;
        }

        var available = body.Length - pixelStart;
        var mipCount = 0;
        for (var levels = 1; levels <= 12; levels++)
        {
            if (PixelBytes(width, height, format, levels) == available)
            {
                mipCount = levels;
                break;
            }
        }

        if (mipCount == 0)
        {
            return null;
        }

        var swizzleWord = BinaryPrimitives.ReadUInt32LittleEndian(body[SwizzleOffset..]);
        var swizzled = (swizzleWord & SwizzleFlag) != 0;
        if (swizzled)
        {
            error = SwizzleRefusal(width, height, format, mipCount);
            if (error is not null)
            {
                return null;
            }
        }

        var name = RwChunk.ReadString(body, NameOffset, NameLength);
        var maskName = RwChunk.ReadString(body, MaskNameOffset, MaskNameLength);
        var clut = clutBytes > 0 ? body.Slice(ClutOffset, clutBytes) : default;
        var mipLevels = new DecodedTextureMipLevel[mipCount];
        var offset = pixelStart;
        for (var level = 0; level < mipCount; level++)
        {
            var mipWidth = Math.Max(1, width >> level);
            var mipHeight = Math.Max(1, height >> level);
            var pitch = Pitch(mipWidth, format);
            var byteCount = pitch * mipHeight;

            // One block per row (pitch 16) is already row order, whatever the height.
            var rows = body.Slice(offset, byteCount);
            if (swizzled && pitch > SwizzleBlockWidth)
            {
                rows = Unswizzle(rows, pitch, mipHeight);
            }

            mipLevels[level] = new DecodedTextureMipLevel
            {
                Width = mipWidth,
                Height = mipHeight,
                Pixels = Decode(rows, mipWidth, mipHeight, pitch, format, clut)
            };
            offset += byteCount;
        }

        error = null;
        return new RwPspTexture(name, width, height, format, Array.AsReadOnly(mipLevels))
        {
            MaskName = maskName,
            RasterFormatWord = BinaryPrimitives.ReadUInt32LittleEndian(body[RasterFormatOffset..]),
            SwizzleWord = swizzleWord,
            FilterAddressingWord = BinaryPrimitives.ReadUInt32LittleEndian(body[FilterAddressingOffset..])
        };
    }

    /// <summary>
    ///     Why a swizzled chain cannot be rearranged, or null when it can: a level wider than one block
    ///     must hold whole <see cref="SwizzleBlockHeight" />-row bands, or its block layout is undefined.
    /// </summary>
    private static string? SwizzleRefusal(int width, int height, RwPspPixelFormat format, int mipCount)
    {
        for (var level = 0; level < mipCount; level++)
        {
            var pitch = Pitch(Math.Max(1, width >> level), format);
            var rows = Math.Max(1, height >> level);
            if (pitch > SwizzleBlockWidth && rows % SwizzleBlockHeight != 0)
            {
                return $"Mip level {level} is swizzled at a {pitch}-byte row pitch but has {rows} rows, not a whole " +
                       $"number of {SwizzleBlockHeight}-row blocks; its swizzle layout is undefined.";
            }
        }

        return null;
    }

    /// <summary>Rearranges one swizzled level into rows of <paramref name="pitch" /> bytes, one 16-byte block row at a time.</summary>
    private static byte[] Unswizzle(ReadOnlySpan<byte> stored, int pitch, int height)
    {
        var rows = new byte[pitch * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < pitch; x += SwizzleBlockWidth)
            {
                stored.Slice(SwizzledOffset(x, y, pitch), SwizzleBlockWidth).CopyTo(rows.AsSpan(y * pitch + x));
            }
        }

        return rows;
    }

    /// <summary>Decodes one mip level, already in row order, into RGBA.</summary>
    private static byte[] Decode(
        ReadOnlySpan<byte> pixels, int width, int height, int pitch, RwPspPixelFormat format,
        ReadOnlySpan<byte> clut)
    {
        var rgba = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            var row = pixels[(y * pitch)..];
            for (var x = 0; x < width; x++)
            {
                var target = (y * width + x) * 4;
                switch (format)
                {
                    case RwPspPixelFormat.Indexed4:
                        // Two texels per byte, LOW nibble first.
                        var pair = row[x / 2];
                        WriteClut(rgba, target, clut, (x & 1) == 0 ? pair & 0x0F : pair >> 4);
                        break;

                    case RwPspPixelFormat.Indexed8:
                        WriteClut(rgba, target, clut, row[x]);
                        break;

                    case RwPspPixelFormat.Rgba8888:
                        row.Slice(x * 4, 4).CopyTo(rgba.AsSpan(target));
                        break;

                    default:
                        WriteSixteenBit(
                            rgba, target, BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]), format);
                        break;
                }
            }
        }

        return rgba;
    }

    private static void WriteClut(byte[] rgba, int target, ReadOnlySpan<byte> clut, int index)
    {
        var at = index * 4;
        if (at + 4 > clut.Length)
        {
            return;
        }

        clut.Slice(at, 4).CopyTo(rgba.AsSpan(target));
    }

    private static void WriteSixteenBit(byte[] rgba, int target, ushort texel, RwPspPixelFormat format)
    {
        switch (format)
        {
            case RwPspPixelFormat.Rgb565:
                rgba[target] = Expand((texel & 0x1F) << 3, 5);
                rgba[target + 1] = Expand(((texel >> 5) & 0x3F) << 2, 6);
                rgba[target + 2] = Expand(((texel >> 11) & 0x1F) << 3, 5);
                rgba[target + 3] = 255;
                break;

            case RwPspPixelFormat.Rgba5551:
                rgba[target] = Expand((texel & 0x1F) << 3, 5);
                rgba[target + 1] = Expand(((texel >> 5) & 0x1F) << 3, 5);
                rgba[target + 2] = Expand(((texel >> 10) & 0x1F) << 3, 5);
                rgba[target + 3] = (texel & 0x8000) != 0 ? (byte)255 : (byte)0;
                break;

            default:
                rgba[target] = (byte)((texel & 0x0F) * 17);
                rgba[target + 1] = (byte)(((texel >> 4) & 0x0F) * 17);
                rgba[target + 2] = (byte)(((texel >> 8) & 0x0F) * 17);
                rgba[target + 3] = (byte)(((texel >> 12) & 0x0F) * 17);
                break;
        }
    }

    /// <summary>Replicates the high bits into the low ones so full-scale values reach 255.</summary>
    private static byte Expand(int value, int bits)
    {
        return (byte)(value | (value >> bits));
    }

    /// <summary>All authored levels as a <see cref="DecodedTexture" /> for the viewer and browser.</summary>
    public DecodedTexture ToDecodedTexture()
    {
        return new DecodedTexture { MipLevels = MipLevels };
    }
}

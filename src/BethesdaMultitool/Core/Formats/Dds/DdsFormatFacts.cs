using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Formats.Dds;

/// <summary>
///     What a DDS header's declared pixel format establishes beyond its code (cut-2 plan TEXTURES-BC, slice T1): the
///     DXGI_FORMAT name it stands for, the block compression, the stored channels, the bits per pixel, the numeric domain
///     its samples decode to, and whether the format itself says sRGB. No pixel is read.
/// </summary>
/// <remarks>
///     <para>
///         Three declarations are read, as Microsoft's DDS programming guide and DXGI_FORMAT reference define them (the
///         legacy forms are the ones DirectXTex reads): the DX10 extension's DXGI value; a legacy FourCC (the DXT, ATI and
///         BC4/BC5 unsigned and signed codes, and the D3DFMT float and wide codes written as a numeric FourCC, such as 0x71
///         for A16B16G16R16F, which BMT's BA2 extraction writes for R16G16B16A16_FLOAT); and the DDPF_BUMPDUDV signed
///         masks (32-bit 8:8:8:8 is D3DFMT_Q8W8V8U8, which BMT's BA2 extraction writes for R8G8B8A8_SNORM).
///     </para>
///     <para>
///         The table covers the BC families, every signed and floating-point DXGI format (the corpus ships BC5_SNORM,
///         R8G8B8A8_SNORM, R16G16B16A16_FLOAT and BC6H_UF16 in Fallout 76 and Starfield; TEXTURES-BC section 3) and the
///         legacy codes that stand for them. Any other declaration is not described (null), so a caller keeps what it knew
///         without the table.
///     </para>
/// </remarks>
/// <param name="Name">The DXGI_FORMAT name the declaration stands for, such as <c>BC5_SNORM</c>.</param>
/// <param name="DeclaredBy">How the header declares it, such as <c>DXGI 84</c> or <c>FourCC BC5S</c>.</param>
/// <param name="Compression">The block compression, <c>BC1</c> to <c>BC7</c>, or <c>none</c> for an uncompressed format.</param>
/// <param name="Channels">The stored channels; Unknown for BC1, whose alpha only a selector scan establishes.</param>
/// <param name="BitsPerPixel">The stored bits per pixel (a 4x4 block's bytes over 2 for a block format).</param>
/// <param name="Domain">The numeric domain the samples decode to.</param>
/// <param name="Srgb">True when the format name itself says sRGB.</param>
internal sealed record DdsFormatFacts(
    string Name,
    string DeclaredBy,
    string Compression,
    SceneTextureChannels Channels,
    double BitsPerPixel,
    DdsNumericDomain Domain,
    bool Srgb)
{
    /// <summary>
    ///     The format identity of the DDPF_BUMPDUDV mask family, in the style of Shared's mask identities
    ///     (<c>dds.rgb-masks</c>), for a header that names neither a FourCC nor a DXGI value.
    /// </summary>
    public const string BumpDuDvFormatId = "dds.bumpdudv-masks";

    private const uint FourCcFlag = 0x4;
    private const uint BumpDuDvFlag = 0x80000;
    private const uint Dx10FourCc = 0x30315844;

    /// <summary>
    ///     The format identity a descriptor names when the header carries neither a FourCC nor a DXGI value
    ///     (<see cref="BumpDuDvFormatId" /> for the signed masks), else null.
    /// </summary>
    public string? MaskFormatId { get; init; }

    /// <summary>The domain as one lowercase word for native state: unorm, snorm, float, ufloat or unknown.</summary>
    public string DomainName => Domain switch
    {
        DdsNumericDomain.Unorm => "unorm",
        DdsNumericDomain.Snorm => "snorm",
        DdsNumericDomain.Float => "float",
        DdsNumericDomain.UnsignedFloat => "ufloat",
        _ => "unknown"
    };

    /// <summary>The domain and its range in words, for messages and native state.</summary>
    public string DomainDescription => Domain switch
    {
        DdsNumericDomain.Unorm => "unsigned normalized, [0, 1] per channel",
        DdsNumericDomain.Snorm => "signed normalized, [-1, 1] per channel",
        DdsNumericDomain.Float => "signed floating point, unbounded",
        DdsNumericDomain.UnsignedFloat => "unsigned floating point, zero and above, unbounded",
        _ => "typeless, so the reading view chooses the numeric domain"
    };

    /// <summary>
    ///     Reads the declared format of a DDS file's header: false when the bytes are not a DDS header (magic, a 124-byte
    ///     header and a 32-byte pixel format, as <c>NifDdsHeader</c> requires) or the declaration is not in the table.
    /// </summary>
    /// <param name="dds">The DDS bytes, at least the 128-byte header (148 with a DX10 extension).</param>
    /// <param name="facts">The declared format's facts, when described.</param>
    /// <returns>True when the declaration is described.</returns>
    public static bool TryRead(ReadOnlySpan<byte> dds, [NotNullWhen(true)] out DdsFormatFacts? facts)
    {
        facts = null;
        if (dds.Length < 128 || !dds[..4].SequenceEqual("DDS "u8) || Read(dds, 4) != 124 || Read(dds, 76) != 32)
        {
            return false;
        }

        var flags = Read(dds, 80);
        if ((flags & FourCcFlag) != 0)
        {
            var code = Read(dds, 84);
            if (code == Dx10FourCc)
            {
                facts = dds.Length < 148 ? null : FromDxgi(Read(dds, 128));
            }
            else
            {
                facts = FromFourCc(code);
            }
        }
        else if ((flags & BumpDuDvFlag) != 0)
        {
            facts = FromBumpDuDv(Read(dds, 88), Read(dds, 92), Read(dds, 96), Read(dds, 100), Read(dds, 104));
        }

        return facts is not null;
    }

    /// <summary>The facts of a DXGI_FORMAT value, or null when the table does not describe it.</summary>
    /// <param name="dxgi">The DX10 extension's DXGI_FORMAT value.</param>
    /// <returns>The facts, or null.</returns>
    public static DdsFormatFacts? FromDxgi(uint dxgi)
    {
        var by = string.Create(CultureInfo.InvariantCulture, $"DXGI {dxgi}");
        return dxgi switch
        {
            2 => Packed("R32G32B32A32_FLOAT", by, SceneTextureChannels.Rgba, 128, DdsNumericDomain.Float),
            6 => Packed("R32G32B32_FLOAT", by, SceneTextureChannels.Rgb, 96, DdsNumericDomain.Float),
            10 => Packed("R16G16B16A16_FLOAT", by, SceneTextureChannels.Rgba, 64, DdsNumericDomain.Float),
            11 => Packed("R16G16B16A16_UNORM", by, SceneTextureChannels.Rgba, 64, DdsNumericDomain.Unorm),
            13 => Packed("R16G16B16A16_SNORM", by, SceneTextureChannels.Rgba, 64, DdsNumericDomain.Snorm),
            16 => Packed("R32G32_FLOAT", by, SceneTextureChannels.Rg, 64, DdsNumericDomain.Float),
            26 => Packed("R11G11B10_FLOAT", by, SceneTextureChannels.Rgb, 32, DdsNumericDomain.UnsignedFloat),
            31 => Packed("R8G8B8A8_SNORM", by, SceneTextureChannels.Rgba, 32, DdsNumericDomain.Snorm),
            34 => Packed("R16G16_FLOAT", by, SceneTextureChannels.Rg, 32, DdsNumericDomain.Float),
            37 => Packed("R16G16_SNORM", by, SceneTextureChannels.Rg, 32, DdsNumericDomain.Snorm),
            41 => Packed("R32_FLOAT", by, SceneTextureChannels.R, 32, DdsNumericDomain.Float),
            51 => Packed("R8G8_SNORM", by, SceneTextureChannels.Rg, 16, DdsNumericDomain.Snorm),
            54 => Packed("R16_FLOAT", by, SceneTextureChannels.R, 16, DdsNumericDomain.Float),
            58 => Packed("R16_SNORM", by, SceneTextureChannels.R, 16, DdsNumericDomain.Snorm),
            63 => Packed("R8_SNORM", by, SceneTextureChannels.R, 8, DdsNumericDomain.Snorm),
            67 => Packed("R9G9B9E5_SHAREDEXP", by, SceneTextureChannels.Rgb, 32, DdsNumericDomain.UnsignedFloat),
            70 => Block("BC1_TYPELESS", by, "BC1", SceneTextureChannels.Unknown, DdsNumericDomain.Unknown),
            71 => Block("BC1_UNORM", by, "BC1", SceneTextureChannels.Unknown, DdsNumericDomain.Unorm),
            72 => Block("BC1_UNORM_SRGB", by, "BC1", SceneTextureChannels.Unknown, DdsNumericDomain.Unorm, true),
            73 => Block("BC2_TYPELESS", by, "BC2", SceneTextureChannels.Rgba, DdsNumericDomain.Unknown),
            74 => Block("BC2_UNORM", by, "BC2", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm),
            75 => Block("BC2_UNORM_SRGB", by, "BC2", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm, true),
            76 => Block("BC3_TYPELESS", by, "BC3", SceneTextureChannels.Rgba, DdsNumericDomain.Unknown),
            77 => Block("BC3_UNORM", by, "BC3", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm),
            78 => Block("BC3_UNORM_SRGB", by, "BC3", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm, true),
            79 => Block("BC4_TYPELESS", by, "BC4", SceneTextureChannels.R, DdsNumericDomain.Unknown),
            80 => Block("BC4_UNORM", by, "BC4", SceneTextureChannels.R, DdsNumericDomain.Unorm),
            81 => Block("BC4_SNORM", by, "BC4", SceneTextureChannels.R, DdsNumericDomain.Snorm),
            82 => Block("BC5_TYPELESS", by, "BC5", SceneTextureChannels.Rg, DdsNumericDomain.Unknown),
            83 => Block("BC5_UNORM", by, "BC5", SceneTextureChannels.Rg, DdsNumericDomain.Unorm),
            84 => Block("BC5_SNORM", by, "BC5", SceneTextureChannels.Rg, DdsNumericDomain.Snorm),
            94 => Block("BC6H_TYPELESS", by, "BC6H", SceneTextureChannels.Rgb, DdsNumericDomain.Unknown),
            95 => Block("BC6H_UF16", by, "BC6H", SceneTextureChannels.Rgb, DdsNumericDomain.UnsignedFloat),
            96 => Block("BC6H_SF16", by, "BC6H", SceneTextureChannels.Rgb, DdsNumericDomain.Float),
            97 => Block("BC7_TYPELESS", by, "BC7", SceneTextureChannels.Rgba, DdsNumericDomain.Unknown),
            98 => Block("BC7_UNORM", by, "BC7", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm),
            99 => Block("BC7_UNORM_SRGB", by, "BC7", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm, true),
            _ => null
        };
    }

    /// <summary>
    ///     The facts of a legacy FourCC: a printable code (DXT1 to DXT5, ATI1, ATI2, BC4U, BC4S, BC5U, BC5S) or a D3DFMT
    ///     value written as a numeric code (36, 110 to 116); null when the table does not describe it.
    /// </summary>
    private static DdsFormatFacts? FromFourCc(uint code)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, code);
        if (bytes.IndexOfAnyExceptInRange((byte)0x20, (byte)0x7E) < 0)
        {
            var text = Encoding.ASCII.GetString(bytes);
            var by = "FourCC " + text;
            return text switch
            {
                "DXT1" => Block("BC1_UNORM", by, "BC1", SceneTextureChannels.Unknown, DdsNumericDomain.Unorm),
                "DXT2" or "DXT3" => Block("BC2_UNORM", by, "BC2", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm),
                "DXT4" or "DXT5" => Block("BC3_UNORM", by, "BC3", SceneTextureChannels.Rgba, DdsNumericDomain.Unorm),
                "ATI1" or "BC4U" => Block("BC4_UNORM", by, "BC4", SceneTextureChannels.R, DdsNumericDomain.Unorm),
                "BC4S" => Block("BC4_SNORM", by, "BC4", SceneTextureChannels.R, DdsNumericDomain.Snorm),
                "ATI2" or "BC5U" => Block("BC5_UNORM", by, "BC5", SceneTextureChannels.Rg, DdsNumericDomain.Unorm),
                "BC5S" => Block("BC5_SNORM", by, "BC5", SceneTextureChannels.Rg, DdsNumericDomain.Snorm),
                _ => null
            };
        }

        return code switch
        {
            36 => Packed("R16G16B16A16_UNORM", Legacy(code, "A16B16G16R16"), SceneTextureChannels.Rgba, 64,
                DdsNumericDomain.Unorm),
            110 => Packed("R16G16B16A16_SNORM", Legacy(code, "Q16W16V16U16"), SceneTextureChannels.Rgba, 64,
                DdsNumericDomain.Snorm),
            111 => Packed("R16_FLOAT", Legacy(code, "R16F"), SceneTextureChannels.R, 16, DdsNumericDomain.Float),
            112 => Packed("R16G16_FLOAT", Legacy(code, "G16R16F"), SceneTextureChannels.Rg, 32, DdsNumericDomain.Float),
            113 => Packed("R16G16B16A16_FLOAT", Legacy(code, "A16B16G16R16F"), SceneTextureChannels.Rgba, 64,
                DdsNumericDomain.Float),
            114 => Packed("R32_FLOAT", Legacy(code, "R32F"), SceneTextureChannels.R, 32, DdsNumericDomain.Float),
            115 => Packed("R32G32_FLOAT", Legacy(code, "G32R32F"), SceneTextureChannels.Rg, 64, DdsNumericDomain.Float),
            116 => Packed("R32G32B32A32_FLOAT", Legacy(code, "A32B32G32R32F"), SceneTextureChannels.Rgba, 128,
                DdsNumericDomain.Float),
            _ => null
        };
    }

    /// <summary>
    ///     The facts of the DDPF_BUMPDUDV signed masks DirectXTex reads: 16-bit 8:8 (D3DFMT_V8U8), 32-bit 8:8:8:8
    ///     (D3DFMT_Q8W8V8U8) and 32-bit 16:16 (D3DFMT_V16U16); null for any other mask set.
    /// </summary>
    private static DdsFormatFacts? FromBumpDuDv(uint bits, uint red, uint green, uint blue, uint alpha)
    {
        var by = string.Create(CultureInfo.InvariantCulture,
            $"DDPF_BUMPDUDV, {bits}-bit masks {red:X8} {green:X8} {blue:X8} {alpha:X8}");
        var facts = (bits, red, green, blue, alpha) switch
        {
            (16, 0xFF, 0xFF00, 0, 0) => Packed("R8G8_SNORM", by + " (D3DFMT_V8U8)", SceneTextureChannels.Rg, 16,
                DdsNumericDomain.Snorm),
            (32, 0xFF, 0xFF00, 0xFF0000, 0xFF000000) => Packed("R8G8B8A8_SNORM", by + " (D3DFMT_Q8W8V8U8)",
                SceneTextureChannels.Rgba, 32, DdsNumericDomain.Snorm),
            (32, 0xFFFF, 0xFFFF0000, 0, 0) => Packed("R16G16_SNORM", by + " (D3DFMT_V16U16)",
                SceneTextureChannels.Rg, 32, DdsNumericDomain.Snorm),
            _ => null
        };
        return facts is null ? null : facts with { MaskFormatId = BumpDuDvFormatId };
    }

    /// <summary>The declaration text of a numeric legacy FourCC: its hex value and the D3DFMT name it stands for.</summary>
    private static string Legacy(uint code, string d3dFormat)
    {
        return string.Create(CultureInfo.InvariantCulture, $"FourCC 0x{code:X8} (D3DFMT_{d3dFormat})");
    }

    private static DdsFormatFacts Packed(string name, string declaredBy, SceneTextureChannels channels, double bits,
        DdsNumericDomain domain)
    {
        return new DdsFormatFacts(name, declaredBy, "none", channels, bits, domain, false);
    }

    private static DdsFormatFacts Block(string name, string declaredBy, string compression,
        SceneTextureChannels channels, DdsNumericDomain domain, bool srgb = false)
    {
        return new DdsFormatFacts(name, declaredBy, compression, channels, compression is "BC1" or "BC4" ? 4 : 8,
            domain, srgb);
    }

    private static uint Read(ReadOnlySpan<byte> content, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(content[offset..]);
    }
}

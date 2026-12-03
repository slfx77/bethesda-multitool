using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Ddx;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reads the Xbox 360 texture metadata used by NIF descriptors and the preview gate. Skyrim's
///     version-five layout can store level zero after the primary chain, with its own fetch constant.
/// </summary>
/// <remarks>
///     Magic <c>3XDO</c> or <c>3XDR</c> at 0x00; version, big-endian u16 at 0x06, as the engine reads it
///     (<c>NiXenonSourceTextureData::CreateFromDDXFile</c> reads every header field with a component size of 1 on its
///     big-endian CPU; DDXConv's little-endian read at 0x07 agrees while bytes 6 and 8 are zero, which the 2026-09-29
///     header census found on 5,092 of 5,092 retail files); the Xenos fetch constant as six
///     big-endian dwords d0..d5 from 0x24. The format byte is the byte at 0x2B (DDXConv's ActualFormat) unless it is zero,
///     then the byte at 0x24 (its DataFormat). Width and height are d2 bits 0-12 and 13-25, plus one. The declared mip
///     count is d4's mip-max field (bits 6-9) plus one, as the measurement's oracle counts it; mip-min (bits 2-5), the
///     dimension (d5 bits 9-10) and packed-mips (d5 bit 11) are kept for native state. In version five the
///     shared container reader supplies the full dimensions and level count from the validated stream directory.
/// </remarks>
internal sealed class NifDdxHeader
{
    /// <summary>The minimum header length shared by the Xbox DDX versions.</summary>
    public const int Size = 0x44;

    private NifDdxHeader()
    {
    }

    /// <summary>The magic, <c>3XDO</c> or <c>3XDR</c>.</summary>
    public string Magic { get; private init; } = "";

    /// <summary>
    ///     True for a 3XDR (engine-tiled) file: DDXConv rebuilds its declared chain when the engine's guards hold, else
    ///     mip 0 only.
    /// </summary>
    public bool IsThreeXdr => Magic == "3XDR";

    /// <summary>
    ///     The stored version, big-endian at 0x06 (DDXConv requires at least 3; its engine chain rebuild at least 4).
    /// </summary>
    public ushort Version { get; private init; }

    /// <summary>The byte at 0x24 (DDXConv's DataFormat).</summary>
    public byte DataFormatByte { get; private init; }

    /// <summary>The byte at 0x2B (DDXConv's ActualFormat when non-zero).</summary>
    public byte ActualFormatByte { get; private init; }

    /// <summary>The format byte the gate checks: <see cref="ActualFormatByte" />, else <see cref="DataFormatByte" />.</summary>
    public byte FormatByte => ActualFormatByte != 0 ? ActualFormatByte : DataFormatByte;

    /// <summary>The level-zero width.</summary>
    public int Width { get; private init; }

    /// <summary>The level-zero height.</summary>
    public int Height { get; private init; }

    /// <summary>The fetch constant's mip-min field.</summary>
    public int MipMin { get; private init; }

    /// <summary>The primary fetch constant's stored mip-max field.</summary>
    public int MipMax { get; private init; }

    /// <summary>The fetch constant's dimension field (d5 bits 9-10).</summary>
    public int Dimension { get; private init; }

    /// <summary>The fetch constant's packed-mips bit (d5 bit 11).</summary>
    public bool PackedMips { get; private init; }

    /// <summary>The complete chain's level count, including a separate top level when present.</summary>
    public int DeclaredMipCount { get; private init; }

    /// <summary>Reads the header.</summary>
    /// <param name="content">The whole DDX file (at least <see cref="Size" /> bytes).</param>
    /// <param name="header">The header on success.</param>
    /// <param name="failure">Why the bytes are not a DDX header, on failure.</param>
    public static bool TryRead(ReadOnlySpan<byte> content, [NotNullWhen(true)] out NifDdxHeader? header,
        [NotNullWhen(false)] out string? failure)
    {
        header = null;
        if (content.Length < Size)
        {
            failure = string.Create(CultureInfo.InvariantCulture,
                $"{content.Length} bytes is shorter than the 0x44-byte DDX header");
            return false;
        }

        var magic = content[..4];
        string name;
        if (magic.SequenceEqual("3XDO"u8))
        {
            name = "3XDO";
        }
        else if (magic.SequenceEqual("3XDR"u8))
        {
            name = "3XDR";
        }
        else
        {
            failure = "the magic is neither 3XDO nor 3XDR";
            return false;
        }

        var d2 = BinaryPrimitives.ReadUInt32BigEndian(content[0x2C..]);
        var d4 = BinaryPrimitives.ReadUInt32BigEndian(content[0x34..]);
        var d5 = BinaryPrimitives.ReadUInt32BigEndian(content[0x38..]);
        var width = (int)(d2 & 0x1FFF) + 1;
        var height = (int)((d2 >> 13) & 0x1FFF) + 1;
        var mipMax = (int)((d4 >> 6) & 0xF);
        var levels = mipMax + 1;
        if (DdxConverter.IsXboxVersionFive(content))
        {
            if (!DdxConverter.TryReadVersionFiveLayout(content, out var layout) || layout.StoredLength != content.Length)
            {
                failure = "invalid version-five Xbox DDX texture layout or stream length";
                return false;
            }

            width = layout.Width;
            height = layout.Height;
            levels = layout.Levels;
        }

        header = new NifDdxHeader
        {
            Magic = name,
            Version = BinaryPrimitives.ReadUInt16BigEndian(content[0x06..]),
            DataFormatByte = content[0x24],
            ActualFormatByte = content[0x2B],
            Width = width,
            Height = height,
            MipMin = (int)((d4 >> 2) & 0xF),
            MipMax = mipMax,
            DeclaredMipCount = levels,
            Dimension = (int)((d5 >> 9) & 0x3),
            PackedMips = ((d5 >> 11) & 1) != 0
        };
        failure = null;
        return true;
    }

    /// <summary>The header facts for native state.</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["magic"] = Magic,
            ["version"] = Version,
            ["formatByte"] = Hex(FormatByte),
            ["dataFormatByte"] = Hex(DataFormatByte),
            ["actualFormatByte"] = Hex(ActualFormatByte),
            ["width"] = Width,
            ["height"] = Height,
            ["mipMin"] = MipMin,
            ["mipMax"] = MipMax,
            ["declaredMips"] = DeclaredMipCount,
            ["dimension"] = Dimension,
            ["packedMips"] = PackedMips,
            ["reader"] = Version == 5 ? "BMT Skyrim Xbox version-five stream directory and fetch constants" :
                "BMT NifDdxHeader (DDXConv's header parser is internal; version big-endian at 0x06, as the engine reads it)"
        };
    }

    /// <summary>A byte as <c>0xNN</c>.</summary>
    public static string Hex(byte value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X2}");
    }
}

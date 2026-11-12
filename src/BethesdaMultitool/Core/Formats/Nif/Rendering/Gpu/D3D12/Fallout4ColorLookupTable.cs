using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     One of Fallout 4's color lookup tables (FO4-IMGSPACE2, rules L2 to L5 and L9): an immutable 16 x 16 x 16
///     R8G8B8A8 volume of 16,384 bytes, stored w-major, then v, then u (<c>index = ((w x 16 + v) x 16 + u) x 4</c>),
///     u indexed by red, v by green and w by blue. <see cref="TryFromDds" /> is the game's own acceptance test and
///     byte mapping (BSGraphics::Renderer::Create3DTextureFrom2D 0x141D35BF0); <see cref="EncodeGamma" />,
///     <see cref="Sample" /> and <see cref="Grade" /> are the CPU reference of the LUT pass (GammaCorrectLUT, fxp
///     group 18).
/// </summary>
internal sealed class Fallout4ColorLookupTable
{
    /// <summary>The volume's edge in texels.</summary>
    internal const int Size = 16;

    /// <summary>The volume's byte length: 16 x 16 x 16 texels of 4 bytes.</summary>
    internal const int ByteLength = Size * Size * Size * 4;

    /// <summary>The strip's width in texels the loader requires (+0x10).</summary>
    internal const int StripWidth = 256;

    /// <summary>The strip's height in texels the loader requires (+0xC).</summary>
    internal const int StripHeight = 16;

    /// <summary>The top level's offset in a file without a DX10 header.</summary>
    internal const int PixelOffset = 0x80;

    /// <summary>The top level's offset in a file with a DX10 header (0x80 plus its 20 bytes).</summary>
    internal const int Dx10PixelOffset = 0x94;

    private const int StripByteLength = StripWidth * StripHeight * 3;
    private const int PixelFormatFlagsOffset = 0x50;
    private const int FourCcOffset = 0x54;
    private const int BitCountOffset = 0x58;
    private const int WidthOffset = 0x10;
    private const int HeightOffset = 0x0C;
    private const uint FourCcFlag = 0x4;
    private const uint RgbFlag = 0x40;
    private const uint Dx10FourCc = 0x30315844;

    private readonly byte[] _texels;

    private Fallout4ColorLookupTable(byte[] texels)
    {
        _texels = texels;
    }

    /// <summary>
    ///     The display gamma exponent of g18, g140 and g142 (L2, L9): the float 0x3EE8BA2F (float32 of 1 / 2.2;
    ///     <c>1f / 2.2f</c> in C# is 0x3EE8BA2E, one bit lower). No setting and no INI key changes it.
    /// </summary>
    internal static float GammaExponent { get; } = BitConverter.UInt32BitsToSingle(0x3EE8BA2Fu);

    /// <summary>
    ///     The identity volume of InitImagespaceLUT (L5): texel (u, v, w) = (17u, 17v, 17w, 255). An empty table name
    ///     binds it.
    /// </summary>
    internal static Fallout4ColorLookupTable Identity { get; } = CreateIdentity();

    /// <summary>The volume's bytes, R, G, B, A per texel, w-major, then v, then u (the layout the GPU copy uploads).</summary>
    internal ReadOnlySpan<byte> Texels => _texels;

    /// <summary>A table over a ready 16 x 16 x 16 RGBA8 volume in this class's layout; the bytes are copied.</summary>
    internal static Fallout4ColorLookupTable FromVolume(ReadOnlySpan<byte> rgbaVolume)
    {
        if (rgbaVolume.Length != ByteLength)
        {
            throw new ArgumentException(
                $"A color lookup volume holds {ByteLength} bytes, not {rgbaVolume.Length}.", nameof(rgbaVolume));
        }

        return new Fallout4ColorLookupTable(rgbaVolume.ToArray());
    }

    /// <summary>
    ///     The game's loader (L4), on the raw file bytes and by position, not by the DDS masks: a DX10 header counts
    ///     only when the pixel-format flags (+0x50) have bit 0x4 AND the FourCC (+0x54) is "DX10"; the file is accepted
    ///     only with flags bit 0x40 (DDPF_RGB), a bit count (+0x58) of 24, width (+0x10) 256 and height (+0xC) 16; the
    ///     top level starts at 0x80, or at 0x94 with a DX10 header. Strip texel (x, y) becomes volume texel
    ///     (u = x mod 16, v = y, w = x div 16), its stored bytes B, G, R becoming R, G, B with A = 0. A file too short
    ///     for its header or its 12,288 strip bytes is refused (BMT: the game reads past such a file's end).
    /// </summary>
    internal static Fallout4LutLoadResult TryFromDds(ReadOnlySpan<byte> file)
    {
        if (file.Length < BitCountOffset + 4)
        {
            return Fallout4LutLoadResult.Refuse(string.Create(
                CultureInfo.InvariantCulture, $"a file of {file.Length} bytes holds no DDS header"));
        }

        var flags = ReadUInt32(file, PixelFormatFlagsOffset);
        var fourCc = ReadUInt32(file, FourCcOffset);
        var hasDx10Header = (flags & FourCcFlag) != 0 && fourCc == Dx10FourCc;
        if ((flags & RgbFlag) == 0)
        {
            return Fallout4LutLoadResult.Refuse(string.Create(
                CultureInfo.InvariantCulture, $"pixel format flags 0x{flags:X8} lack DDPF_RGB (0x40)"));
        }

        var bitCount = ReadUInt32(file, BitCountOffset);
        if (bitCount != 24)
        {
            return Fallout4LutLoadResult.Refuse(string.Create(
                CultureInfo.InvariantCulture, $"{bitCount} bits per pixel, not 24"));
        }

        var width = ReadUInt32(file, WidthOffset);
        var height = ReadUInt32(file, HeightOffset);
        if (width != StripWidth || height != StripHeight)
        {
            return Fallout4LutLoadResult.Refuse(string.Create(
                CultureInfo.InvariantCulture, $"{width} x {height} texels, not 256 x 16"));
        }

        var offset = hasDx10Header ? Dx10PixelOffset : PixelOffset;
        if (file.Length < offset + StripByteLength)
        {
            return Fallout4LutLoadResult.Refuse(string.Create(
                CultureInfo.InvariantCulture,
                $"a file of {file.Length} bytes ends before the 12288 strip bytes at 0x{offset:X2}"));
        }

        var strip = file.Slice(offset, StripByteLength);
        var texels = new byte[ByteLength];
        for (var y = 0; y < StripHeight; y++)
        {
            for (var x = 0; x < StripWidth; x++)
            {
                var source = (y * StripWidth + x) * 3;
                var target = TexelIndex(x % Size, y, x / Size);
                texels[target] = strip[source + 2];
                texels[target + 1] = strip[source + 1];
                texels[target + 2] = strip[source];
                texels[target + 3] = 0;
            }
        }

        return Fallout4LutLoadResult.Load(new Fallout4ColorLookupTable(texels));
    }

    /// <summary>
    ///     The pass's display encode before the lookup (g18, L2): <c>exp2(log2(c) x 0x3EE8BA2F)</c> per channel, with
    ///     no saturate. A negative component gives NaN and 0 gives 0, as the program does.
    /// </summary>
    internal static Vector3 EncodeGamma(Vector3 linear)
    {
        return new Vector3(EncodeComponent(linear.X), EncodeComponent(linear.Y), EncodeComponent(linear.Z));
    }

    /// <summary>
    ///     The LUT pass on one linear composite value <paramref name="linear" /> (g18, L2): <c>g = EncodeGamma(c)</c>,
    ///     then the weighted sum of the four slots in the shader's order, slot 1 first
    ///     (<c>r = t1 w1; r = t0 w0 + r; r = t2 w2 + r; r = t3 w3 + r</c>), with the weights exactly as bound: NO
    ///     renormalization. A slot binds its table when Loaded and the identity otherwise. Nothing follows (no
    ///     further gamma, no saturate).
    /// </summary>
    internal static Vector3 Grade(Vector3 linear, Fallout4LutBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        var encoded = EncodeGamma(linear);
        var slot1 = binding[1].BoundTable.Sample(encoded) * binding[1].Weight;
        var slot0 = binding[0].BoundTable.Sample(encoded) * binding[0].Weight;
        var sum = new Vector3(slot0.X + slot1.X, slot0.Y + slot1.Y, slot0.Z + slot1.Z);
        var slot2 = binding[2].BoundTable.Sample(encoded) * binding[2].Weight;
        sum = new Vector3(slot2.X + sum.X, slot2.Y + sum.Y, slot2.Z + sum.Z);
        var slot3 = binding[3].BoundTable.Sample(encoded) * binding[3].Weight;
        return new Vector3(slot3.X + sum.X, slot3.Y + sum.Y, slot3.Z + sum.Z);
    }

    /// <summary>
    ///     A trilinear lookup of the ENCODED value <paramref name="encoded" /> (L2, L3): per axis the texture coordinate
    ///     <c>g x 0.9375 + 0.03125</c>, the texel coordinate <c>coordinate x 16 - 0.5</c> clamped to [0, 15] (clamp
    ///     addressing), then the eight corners blended linearly, divided by 255 at the end. A NaN coordinate returns
    ///     NaN in every channel (BMT: what the sampler returns for a NaN coordinate is the GPU's own, SA-5).
    /// </summary>
    internal Vector3 Sample(Vector3 encoded)
    {
        var tu = TexelCoordinate(encoded.X);
        var tv = TexelCoordinate(encoded.Y);
        var tw = TexelCoordinate(encoded.Z);
        if (float.IsNaN(tu) || float.IsNaN(tv) || float.IsNaN(tw))
        {
            return new Vector3(float.NaN);
        }

        var u0 = (int)tu;
        var v0 = (int)tv;
        var w0 = (int)tw;
        var fu = tu - u0;
        var fv = tv - v0;
        var fw = tw - w0;
        var u1 = Math.Min(u0 + 1, Size - 1);
        var v1 = Math.Min(v0 + 1, Size - 1);
        var w1 = Math.Min(w0 + 1, Size - 1);
        return new Vector3(
            Trilinear(0, u0, u1, v0, v1, w0, w1, fu, fv, fw),
            Trilinear(1, u0, u1, v0, v1, w0, w1, fu, fv, fw),
            Trilinear(2, u0, u1, v0, v1, w0, w1, fu, fv, fw));
    }

    private static Fallout4ColorLookupTable CreateIdentity()
    {
        var texels = new byte[ByteLength];
        for (var w = 0; w < Size; w++)
        {
            for (var v = 0; v < Size; v++)
            {
                for (var u = 0; u < Size; u++)
                {
                    var index = TexelIndex(u, v, w);
                    texels[index] = (byte)(17 * u);
                    texels[index + 1] = (byte)(17 * v);
                    texels[index + 2] = (byte)(17 * w);
                    texels[index + 3] = 255;
                }
            }
        }

        return new Fallout4ColorLookupTable(texels);
    }

    private static int TexelIndex(int u, int v, int w) => ((w * Size + v) * Size + u) * 4;

    private static uint ReadUInt32(ReadOnlySpan<byte> file, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(offset, 4));

    private static float EncodeComponent(float linear)
    {
        var logarithm = MathF.Log2(linear);
        var scaled = logarithm * GammaExponent;
        return float.Exp2(scaled);
    }

    private static float TexelCoordinate(float encoded)
    {
        var scaled = encoded * 0.9375f;
        var coordinate = scaled + 0.03125f;
        var texelScaled = coordinate * 16f;
        var texel = texelScaled - 0.5f;
        if (float.IsNaN(texel))
        {
            return texel;
        }

        return Math.Clamp(texel, 0f, Size - 1f);
    }

    private float Trilinear(
        int channel,
        int u0,
        int u1,
        int v0,
        int v1,
        int w0,
        int w1,
        float fu,
        float fv,
        float fw)
    {
        var near = Bilinear(channel, w0, u0, u1, v0, v1, fu, fv);
        var far = Bilinear(channel, w1, u0, u1, v0, v1, fu, fv);
        var blended = Lerp(near, far, fw);
        return blended / 255f;
    }

    private float Bilinear(int channel, int w, int u0, int u1, int v0, int v1, float fu, float fv)
    {
        var bottom = Lerp(_texels[TexelIndex(u0, v0, w) + channel], _texels[TexelIndex(u1, v0, w) + channel], fu);
        var top = Lerp(_texels[TexelIndex(u0, v1, w) + channel], _texels[TexelIndex(u1, v1, w) + channel], fu);
        return Lerp(bottom, top, fv);
    }

    private static float Lerp(float a, float b, float fraction)
    {
        var difference = b - a;
        var step = difference * fraction;
        return a + step;
    }
}

/// <summary>
///     The outcome of <see cref="Fallout4ColorLookupTable.TryFromDds" />: the decoded table, or the reason the game's
///     acceptance test refuses the file.
/// </summary>
internal readonly record struct Fallout4LutLoadResult(Fallout4ColorLookupTable? Table, string? Refusal)
{
    /// <summary>True when the file passed the test and <see cref="Table" /> holds its volume.</summary>
    internal bool IsLoaded => Table is not null;

    internal static Fallout4LutLoadResult Load(Fallout4ColorLookupTable table) => new(table, null);

    internal static Fallout4LutLoadResult Refuse(string reason) => new(null, reason);
}

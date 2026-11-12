using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins <see cref="Fallout4ColorLookupTable" /> to FO4-IMGSPACE2's read rules (design rows L2 to L5 and L9: the
///     loader Create3DTextureFrom2D 0x141D35BF0 and fxp group 18). Every DDS here is synthetic, built byte by byte in
///     this class; every expected value is a hand-derived literal (texel arithmetic in the comments), and each rule
///     carries the near miss the design names. <c>Sample</c> takes the ENCODED value g; <c>Grade</c> takes the linear
///     composite value c.
/// </summary>
public sealed class Fallout4ColorLookupTableTests
{
    private const byte StripRed = 0xA5;
    private const byte Dx10Filler = 0xEE;

    /// <summary>
    ///     L4: strip texel (x, y) is volume texel (u = x mod 16, v = y, w = x div 16) and stored B, G, R become R, G, B
    ///     with A = 0. The strip stores B = x, G = y, R = 0xA5, so volume (u, v, w) must read (0xA5, v, 16w + u, 0).
    ///     Near misses: u = x div 16 (corner (15, 0, 0) would read B = 240) and the stored byte order kept (R = x).
    /// </summary>
    [Fact]
    public void Strip_MapsXModSixteenToRedYToGreenXDivSixteenToBlue()
    {
        var result = Fallout4ColorLookupTable.TryFromDds(BuildStrip(0x40, 0, 24, 256, 16, 0x80));

        Assert.True(result.IsLoaded, result.Refusal);
        var table = result.Table!;
        Assert.Equal(16384, table.Texels.Length);
        Assert.Equal(new byte[] { StripRed, 0, 15, 0 }, TexelOf(table, 15, 0, 0));
        Assert.Equal(new byte[] { StripRed, 15, 0, 0 }, TexelOf(table, 0, 15, 0));
        Assert.Equal(new byte[] { StripRed, 0, 240, 0 }, TexelOf(table, 0, 0, 15));
        Assert.Equal(new byte[] { StripRed, 15, 255, 0 }, TexelOf(table, 15, 15, 15));
        for (var w = 0; w < 16; w++)
        {
            for (var v = 0; v < 16; v++)
            {
                for (var u = 0; u < 16; u++)
                {
                    Assert.Equal(new byte[] { StripRed, (byte)v, (byte)(16 * w + u), 0 }, TexelOf(table, u, v, w));
                }
            }
        }
    }

    /// <summary>
    ///     L4: a DX10 header counts only with pixel-format flags 0x44 (DDPF_RGB and DDPF_FOURCC) and FourCC "DX10"; the
    ///     data then starts at 0x94 and gives the same volume. Near miss (re/dis_create3d.txt:68-74): the same file with
    ///     flags 0x40 only is still accepted but read from 0x80, so texel (0, 0, 0) reads the 0xEE filler of the DX10
    ///     header bytes, 20 bytes early. The other condition (re/dis_create3d.txt 141d35c99..141d35ca5): flags 0x44 with
    ///     the FourCC "DXT1" has no DX10 header and reads from 0x80, the plain volume. Near miss: a loader that tests the
    ///     flag alone reads that file from 0x94, so texel (0, 0, 0) is (0, 7, 0xA5, 0) (strip bytes 20 to 22: texel 6's R,
    ///     texel 7's B and G), not (0xA5, 0, 0, 0).
    /// </summary>
    [Fact]
    public void Dx10Header_CountsOnlyWithTheFourCcFlag()
    {
        var expected = Fallout4ColorLookupTable.TryFromDds(BuildStrip(0x40, 0, 24, 256, 16, 0x80)).Table!;
        var dx10 = Fallout4ColorLookupTable.TryFromDds(BuildStrip(0x44, 0x30315844, 24, 256, 16, 0x94));

        Assert.True(dx10.IsLoaded, dx10.Refusal);
        Assert.True(expected.Texels.SequenceEqual(dx10.Table!.Texels));
        Assert.Equal(new byte[] { StripRed, 0, 0, 0 }, TexelOf(dx10.Table!, 0, 0, 0));

        var flagMissing = Fallout4ColorLookupTable.TryFromDds(BuildStrip(0x40, 0x30315844, 24, 256, 16, 0x94));
        Assert.True(flagMissing.IsLoaded, flagMissing.Refusal);
        Assert.Equal(new byte[] { Dx10Filler, Dx10Filler, Dx10Filler, 0 }, TexelOf(flagMissing.Table!, 0, 0, 0));
        Assert.False(expected.Texels.SequenceEqual(flagMissing.Table!.Texels));

        var otherFourCc = Fallout4ColorLookupTable.TryFromDds(BuildStrip(0x44, 0x31545844, 24, 256, 16, 0x80));
        Assert.True(otherFourCc.IsLoaded, otherFourCc.Refusal);
        Assert.True(expected.Texels.SequenceEqual(otherFourCc.Table!.Texels));
        Assert.Equal(new byte[] { StripRed, 0, 0, 0 }, TexelOf(otherFourCc.Table!, 0, 0, 0));
        Assert.NotEqual(new byte[] { 0, 7, StripRed, 0 }, TexelOf(otherFourCc.Table!, 0, 0, 0));
    }

    /// <summary>
    ///     L4 refuses: 32 bits per pixel (with full RGBA masks, which a mask-routed DDS decoder would accept: the near
    ///     miss), 256 x 8, 128 x 16, flags without 0x40 (DDPF_FOURCC + "DX10" alone), and a file that ends inside its
    ///     strip (BMT: the game reads past it).
    /// </summary>
    [Fact]
    public void Loader_RefusesWhatTheGameRefuses()
    {
        AssertRefused(BuildStrip(0x41, 0, 32, 256, 16, 0x80));
        AssertRefused(BuildStrip(0x40, 0, 24, 256, 8, 0x80));
        AssertRefused(BuildStrip(0x40, 0, 24, 128, 16, 0x80));
        AssertRefused(BuildStrip(0x04, 0x30315844, 24, 256, 16, 0x94));
        AssertRefused(BuildStrip(0x40, 0, 24, 256, 16, 0x80).AsSpan(0, 0x80 + 12287).ToArray());
        AssertRefused(new byte[0x50]);
    }

    /// <summary>
    ///     L5: the identity volume is (17u, 17v, 17w, 255), and <c>Sample(g)</c> returns g (texel coordinate 15g:
    ///     17 x 15g / 255 = g). Near miss: an identity built as 16u returns 16/17 g, 0.9412 at g = 1.
    /// </summary>
    [Fact]
    public void Identity_IsSeventeenStepsAndSamplesToItsInput()
    {
        var identity = Fallout4ColorLookupTable.Identity;
        for (var w = 0; w < 16; w++)
        {
            for (var v = 0; v < 16; v++)
            {
                for (var u = 0; u < 16; u++)
                {
                    Assert.Equal(new byte[] { (byte)(17 * u), (byte)(17 * v), (byte)(17 * w), 255 },
                        TexelOf(identity, u, v, w));
                }
            }
        }

        foreach (var g in new[] { 0f, 0.25f, 0.5f, 1f })
        {
            var sampled = identity.Sample(new Vector3(g));
            Assert.Equal(g, sampled.X, 1e-6f);
            Assert.Equal(g, sampled.Y, 1e-6f);
            Assert.Equal(g, sampled.Z, 1e-6f);
        }

        var mixed = identity.Sample(new Vector3(0f, 0.5f, 1f));
        Assert.Equal(0f, mixed.X, 1e-6f);
        Assert.Equal(0.5f, mixed.Y, 1e-6f);
        Assert.Equal(1f, mixed.Z, 1e-6f);

        var sixteenSteps = 16f * 15f / 255f;
        Assert.Equal(0.9412f, sixteenSteps, 1e-4f);
        Assert.True(MathF.Abs(identity.Sample(Vector3.One).X - sixteenSteps) > 0.05f);
    }

    /// <summary>
    ///     L2, L3 (review F8): a table whose red is 255 - 17u. <c>Sample(g = 0.5)</c> red is 0.5 exactly (coordinate
    ///     0.5, texel coordinate 7.5, (136 + 119) / 2 / 255); g = 0 gives 1.0 and g = 1 gives 0.0 (clamp at the texel
    ///     centers 0 and 15). <c>Grade(c = 0.5^2.2 = 0.2176376)</c> red is 0.5 within 1e-6. Near miss "LUT in linear
    ///     light" (indexed by c, not g): red 0.7824 (texel coordinate 3.26).
    /// </summary>
    [Fact]
    public void Mapping_IndexesByTheEncodedValue()
    {
        var table = Fallout4ColorLookupTable.FromVolume(BuildVolume((u, v, w) => [(byte)(255 - 17 * u), 0, 0, 0]));

        Assert.Equal(0.5f, table.Sample(new Vector3(0.5f)).X);
        Assert.Equal(1f, table.Sample(Vector3.Zero).X);
        Assert.Equal(0f, table.Sample(Vector3.One).X);

        var graded = Fallout4ColorLookupTable.Grade(new Vector3(0.2176376f), SingleLoaded(table));
        Assert.Equal(0.5f, graded.X, 1e-6f);

        var linearLight = table.Sample(new Vector3(0.2176376f)).X;
        Assert.Equal(0.7824f, linearLight, 1e-4f);
        Assert.True(MathF.Abs(linearLight - graded.X) > 0.25f);
    }

    /// <summary>
    ///     L3: the volume is sampled trilinearly. A table whose red is 10w: at g = 0.5 the blue texel coordinate is 7.5,
    ///     so red is (70 + 80) / 2 / 255. Near miss: a 2D strip read with the nearest blue slice gives 70 or 80 / 255.
    /// </summary>
    [Fact]
    public void Sample_InterpolatesBetweenBlueSlices()
    {
        var table = Fallout4ColorLookupTable.FromVolume(BuildVolume((u, v, w) => [(byte)(10 * w), 0, 0, 0]));

        var red = table.Sample(new Vector3(0.5f)).X;

        Assert.Equal(75f / 255f, red, 1e-6f);
        Assert.True(MathF.Abs(red - 70f / 255f) > 0.01f);
        Assert.True(MathF.Abs(red - 80f / 255f) > 0.01f);
    }

    /// <summary>
    ///     L2, L6: <c>Grade</c> is the weighted sum of the slots with the weights as bound. Constant tables A (51, 102,
    ///     153), B (204, 0, 255) and C (0, 255, 51), i.e. (0.2, 0.4, 0.6), (0.8, 0, 1) and (0, 1, 0.2): weights (0.25,
    ///     0.5, 0.25, 0) give (0.45, 0.35, 0.7) by hand. Weights (0.125, 0.25, 0.125, 0), a 0.5 total, give half of it.
    ///     Near misses: renormalized weights (the 0.5 total doubled back to (0.45, 0.35, 0.7)) and dominant-only (B
    ///     alone, (0.8, 0, 1)).
    /// </summary>
    [Fact]
    public void Grade_IsTheWeightedSumWithoutRenormalization()
    {
        var a = ConstantTable(51, 102, 153);
        var b = ConstantTable(204, 0, 255);
        var c = ConstantTable(0, 255, 51);

        var full = Fallout4ColorLookupTable.Grade(new Vector3(0.3f), Binding((a, 0.25f), (b, 0.5f), (c, 0.25f)));
        AssertClose(new Vector3(0.45f, 0.35f, 0.7f), full);
        Assert.True(Vector3.Distance(full, new Vector3(0.8f, 0f, 1f)) > 0.3f);

        var half = Fallout4ColorLookupTable.Grade(new Vector3(0.3f), Binding((a, 0.125f), (b, 0.25f), (c, 0.125f)));
        AssertClose(new Vector3(0.225f, 0.175f, 0.35f), half);
        Assert.True(Vector3.Distance(half, new Vector3(0.45f, 0.35f, 0.7f)) > 0.2f);
    }

    /// <summary>
    ///     L2, L6: slot 3 (the outgoing weather's band B, filled in every weather transition) adds its own table with its
    ///     own weight. A, B and C of the test above at (0.25, 0.5, 0.25) and A again in slot 3 at 0.5: (0.45, 0.35, 0.7)
    ///     + 0.5 x (0.2, 0.4, 0.6) = (0.55, 0.55, 1.0) by hand (fix_vectors.out.txt "A in slot 3 at .5"). Near misses:
    ///     slot 3 dropped gives (0.45, 0.35, 0.7); slot 3 weighted by slot 2's weight 0.25 gives (0.5, 0.45, 0.85).
    /// </summary>
    [Fact]
    public void Grade_AddsTheFourthSlotWithItsOwnWeight()
    {
        var a = ConstantTable(51, 102, 153);
        var b = ConstantTable(204, 0, 255);
        var c = ConstantTable(0, 255, 51);
        var binding = new Fallout4LutBinding(
            new Fallout4LutSlot(@"Textures\A.dds", 0.25f, a, Fallout4LutStatus.Loaded, null),
            new Fallout4LutSlot(@"Textures\B.dds", 0.5f, b, Fallout4LutStatus.Loaded, null),
            new Fallout4LutSlot(@"Textures\C.dds", 0.25f, c, Fallout4LutStatus.Loaded, null),
            new Fallout4LutSlot(@"Textures\A.dds", 0.5f, a, Fallout4LutStatus.Loaded, null));

        var graded = Fallout4ColorLookupTable.Grade(new Vector3(0.3f), binding);

        AssertClose(new Vector3(0.55f, 0.55f, 1f), graded);
        Assert.True(Vector3.Distance(graded, new Vector3(0.45f, 0.35f, 0.7f)) > 0.3f);
        Assert.True(Vector3.Distance(graded, new Vector3(0.5f, 0.45f, 0.85f)) > 0.15f);
    }

    /// <summary>
    ///     Section 4: a Missing or Refused slot binds the identity table WITH its weight. Slot 0 Missing at 0.5 and slot
    ///     1 Loaded B (0.8, 0, 1) at 0.5, graded at c = 0.2176376 (g = 0.5): (0.65, 0.25, 0.75). Near miss: a missing
    ///     slot that contributes nothing gives (0.4, 0, 0.5).
    /// </summary>
    [Fact]
    public void Grade_BindsTheIdentityForAMissingSlotWithItsWeight()
    {
        var b = ConstantTable(204, 0, 255);
        var binding = new Fallout4LutBinding(
            new Fallout4LutSlot(@"Textures\Missing.dds", 0.5f, null, Fallout4LutStatus.Missing, "no file"),
            new Fallout4LutSlot(@"Textures\B.dds", 0.5f, b, Fallout4LutStatus.Loaded, null),
            Fallout4LutSlot.Empty(0f),
            Fallout4LutSlot.Empty(0f));

        var graded = Fallout4ColorLookupTable.Grade(new Vector3(0.2176376f), binding);

        AssertClose(new Vector3(0.65f, 0.25f, 0.75f), graded);
        Assert.True(Vector3.Distance(graded, new Vector3(0.4f, 0f, 0.5f)) > 0.2f);
    }

    /// <summary>
    ///     L2, L9: the encode is exp2(log2(c) x 0x3EE8BA2F) with no saturate. Near miss: <c>1f / 2.2f</c> is 0x3EE8BA2E,
    ///     one bit lower (s1_vectors.out.txt). The exponent property alone does not pin the encode: at c = 0.2176376
    ///     and c = 2 both exponents give the same float32 result. At c = 2^-100 and 2^100, where log2 is exact, they
    ///     do not (fix_vectors.out.txt): the literal gives 0x28BAD02A and 0x562F67BD, the near miss <c>1f / 2.2f</c>
    ///     in the same exp2(log2) form 0x28BAD04A and 0x562F679E, 32 and 31 ulps away; the test allows 2 ulps for the
    ///     library's exp2. A correctly rounded <c>MathF.Pow</c> also fails (indep_gamma.py): about 0x28BAD04C and
    ///     0x562F679C with <c>1f / 2.2f</c>, and 9 ulps off even with the literal (0x28BAD033, 0x562F67B4).
    ///     A negative c gives NaN as the program does; 0 gives 0; 2 gives 2^(1/2.2) = 1.37035,
    ///     above 1 (a saturate would give 1).
    /// </summary>
    [Fact]
    public void EncodeGamma_UsesTheLiteralAndNoSaturate()
    {
        Assert.Equal(0x3EE8BA2Fu, BitConverter.SingleToUInt32Bits(Fallout4ColorLookupTable.GammaExponent));
        var two = 2.2f;
        Assert.Equal(0x3EE8BA2Eu, BitConverter.SingleToUInt32Bits(1f / two));

        var extremes = Fallout4ColorLookupTable.EncodeGamma(new Vector3(MathF.ScaleB(1f, -100), MathF.ScaleB(1f, 100), 1f));
        AssertWithinUlps(0x28BAD02Au, extremes.X, 2);
        Assert.True(UlpDistance(0x28BAD04Au, extremes.X) > 20, "the encode used 1f / 2.2f");
        AssertWithinUlps(0x562F67BDu, extremes.Y, 2);
        Assert.True(UlpDistance(0x562F679Eu, extremes.Y) > 20, "the encode used 1f / 2.2f");

        var encoded = Fallout4ColorLookupTable.EncodeGamma(new Vector3(0.2176376f, 0f, 2f));
        Assert.Equal(0.5f, encoded.X, 1e-6f);
        Assert.Equal(0f, encoded.Y);
        Assert.Equal(1.37035f, encoded.Z, 1e-5f);

        Assert.True(float.IsNaN(Fallout4ColorLookupTable.EncodeGamma(new Vector3(-0.25f)).X));
        Assert.True(float.IsNaN(Fallout4ColorLookupTable.Grade(new Vector3(-0.25f), Fallout4LutBinding.Identity).X));
    }

    /// <summary>
    ///     A synthetic DDS: the 0x80-byte header with the given pixel-format flags (+0x50), FourCC (+0x54), bit count
    ///     (+0x58), width (+0x10) and height (+0xC), then a 256 x 16 strip of 3-byte texels B = x, G = y, R = 0xA5 at
    ///     <paramref name="pixelOffset" />. Bytes 0x80 to 0x93 hold 0xEE (the DX10 header's place). 32-bit files carry
    ///     full RGBA masks. Shared with the library and upload planner tests.
    /// </summary>
    internal static byte[] BuildStrip(uint flags, uint fourCc, uint bitCount, uint width, uint height, int pixelOffset)
    {
        var file = new byte[0x94 + 256 * 16 * 4];
        "DDS "u8.CopyTo(file);
        WriteUInt32(file, 0x04, 124);
        WriteUInt32(file, 0x08, 0x100F);
        WriteUInt32(file, 0x0C, height);
        WriteUInt32(file, 0x10, width);
        WriteUInt32(file, 0x4C, 32);
        WriteUInt32(file, 0x50, flags);
        WriteUInt32(file, 0x54, fourCc);
        WriteUInt32(file, 0x58, bitCount);
        WriteUInt32(file, 0x5C, 0x00FF0000);
        WriteUInt32(file, 0x60, 0x0000FF00);
        WriteUInt32(file, 0x64, 0x000000FF);
        WriteUInt32(file, 0x68, bitCount == 32 ? 0xFF000000 : 0);
        WriteUInt32(file, 0x6C, 0x1000);
        file.AsSpan(0x80, 0x14).Fill(Dx10Filler);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 256; x++)
            {
                var offset = pixelOffset + (y * 256 + x) * 3;
                file[offset] = (byte)x;
                file[offset + 1] = (byte)y;
                file[offset + 2] = StripRed;
            }
        }

        return file;
    }

    /// <summary>A loaded table whose every texel is (r, g, b, 0), built through the loader from a synthetic strip.</summary>
    internal static Fallout4ColorLookupTable ConstantTable(byte r, byte g, byte b)
    {
        var file = BuildStrip(0x40, 0, 24, 256, 16, 0x80);
        for (var i = 0; i < 256 * 16; i++)
        {
            file[0x80 + i * 3] = b;
            file[0x80 + i * 3 + 1] = g;
            file[0x80 + i * 3 + 2] = r;
        }

        return Fallout4ColorLookupTable.TryFromDds(file).Table!;
    }

    private static byte[] TexelOf(Fallout4ColorLookupTable table, int u, int v, int w) =>
        table.Texels.Slice(((w * 16 + v) * 16 + u) * 4, 4).ToArray();

    private static byte[] BuildVolume(Func<int, int, int, byte[]> texel)
    {
        var volume = new byte[16384];
        for (var w = 0; w < 16; w++)
        {
            for (var v = 0; v < 16; v++)
            {
                for (var u = 0; u < 16; u++)
                {
                    texel(u, v, w).CopyTo(volume, ((w * 16 + v) * 16 + u) * 4);
                }
            }
        }

        return volume;
    }

    private static Fallout4LutBinding SingleLoaded(Fallout4ColorLookupTable table) => new(
        new Fallout4LutSlot(@"Textures\Synthetic.dds", 1f, table, Fallout4LutStatus.Loaded, null),
        Fallout4LutSlot.Empty(0f),
        Fallout4LutSlot.Empty(0f),
        Fallout4LutSlot.Empty(0f));

    private static Fallout4LutBinding Binding(
        (Fallout4ColorLookupTable Table, float Weight) slot0,
        (Fallout4ColorLookupTable Table, float Weight) slot1,
        (Fallout4ColorLookupTable Table, float Weight) slot2) => new(
        new Fallout4LutSlot(@"Textures\A.dds", slot0.Weight, slot0.Table, Fallout4LutStatus.Loaded, null),
        new Fallout4LutSlot(@"Textures\B.dds", slot1.Weight, slot1.Table, Fallout4LutStatus.Loaded, null),
        new Fallout4LutSlot(@"Textures\C.dds", slot2.Weight, slot2.Table, Fallout4LutStatus.Loaded, null),
        Fallout4LutSlot.Empty(0f));

    private static void AssertRefused(byte[] file)
    {
        var result = Fallout4ColorLookupTable.TryFromDds(file);
        Assert.False(result.IsLoaded);
        Assert.Null(result.Table);
        Assert.False(string.IsNullOrWhiteSpace(result.Refusal));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 1e-6f);
        Assert.Equal(expected.Y, actual.Y, 1e-6f);
        Assert.Equal(expected.Z, actual.Z, 1e-6f);
    }

    private static long UlpDistance(uint expectedBits, float actual) =>
        Math.Abs((long)BitConverter.SingleToInt32Bits(actual) - unchecked((int)expectedBits));

    private static void AssertWithinUlps(uint expectedBits, float actual, int ulps) =>
        Assert.True(UlpDistance(expectedBits, actual) <= ulps,
            $"expected 0x{expectedBits:X8} within {ulps} ulps, got 0x{BitConverter.SingleToUInt32Bits(actual):X8}");

    private static void WriteUInt32(byte[] file, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(offset, 4), value);
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Vectors for <see cref="BosXboxTexture" />: the Xbox release's <c>D3DFMT_P8</c> texture
///     section — a 0x38 header, a 1,024-byte RGBA palette and LINEAR 8-bit indices at the actual
///     width.
///     <para>
///         The expected pixels are computed here from the fixture's own palette and index bytes as
///         written, never from the reader; a decoder that swizzled, that read the palette as BGRA,
///         or that padded rows to the next power of two would produce different bytes for the
///         non-power-of-two case below.
///     </para>
/// </summary>
public sealed class BosXboxTextureTests
{
    private const uint PalettizedFlags = 0x4014;

    /// <summary>
    ///     The executable's output for each vector: default.xbe's two boost loops run unmodified over every 24-bit color
    ///     (TestOutput/bos-xbox-boost-re-20261014-verify, out/v_emu_A_mx1F80_65536.u32, read again for this table by the
    ///     package's receipts/vectors.py). Never computed by the code under test.
    /// </summary>
    private static readonly Dictionary<(int R, int G, int B), (int R, int G, int B)> Executable = new()
    {
        [(10, 20, 30)] = (7, 20, 33),
        [(120, 130, 140)] = (117, 130, 143),
        [(3, 200, 7)] = (0, 239, 0),
        [(255, 0, 0)] = (255, 0, 0),
        [(90, 90, 90)] = (90, 90, 90),
        [(0, 1, 13)] = (0, 0, 15),
        [(0, 1, 3)] = (0, 1, 4),
        [(0, 0, 3)] = (0, 0, 4),
        [(0, 0, 1)] = (0, 0, 1),
        [(200, 100, 50)] = (225, 95, 30),
        [(128, 64, 64)] = (141, 58, 58),
        [(0, 1, 7)] = (0, 1, 8),
        [(0, 1, 43)] = (0, 0, 52),
        [(0, 13, 34)] = (0, 12, 39),
        [(1, 18, 172)] = (0, 4, 205)
    };

    private static byte[] Section(int width, int height, uint flags, byte[] palette, byte[] indices,
        int dataOffset = BosXboxTexture.StandardDataOffset)
    {
        var b = new byte[dataOffset + palette.Length + indices.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), (uint)dataOffset);
        palette.CopyTo(b.AsSpan(dataOffset));
        indices.CopyTo(b.AsSpan(dataOffset + palette.Length));
        return b;
    }

    /// <summary>A palette whose entry i is (i, 255 - i, i * 2 mod 256, i mod 255) in R, G, B, A order.</summary>
    private static byte[] RampPalette()
    {
        var palette = new byte[BosXboxTexture.PaletteLength];
        for (var i = 0; i < 256; i++)
        {
            palette[i * 4 + 0] = (byte)i;
            palette[i * 4 + 1] = (byte)(255 - i);
            palette[i * 4 + 2] = (byte)(i * 2);
            palette[i * 4 + 3] = (byte)(i % 255);
        }

        return palette;
    }

    [Fact]
    public void DecodesEveryTexelThroughTheStoredRgbaPalette()
    {
        const int width = 5;
        const int height = 3;
        var palette = RampPalette();
        var indices = new byte[width * height];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = (byte)(i * 17);
        }

        var texture = BosXboxTexture.Parse(Section(width, height, PalettizedFlags, palette, indices), "ramp");

        Assert.Equal(width, texture.Width);
        Assert.Equal(height, texture.Height);
        Assert.Equal(BosXboxTexture.StandardDataOffset, texture.DataOffset);
        Assert.Equal(indices, texture.Indices);
        Assert.False(texture.IsPowerOfTwo);

        for (var texel = 0; texel < indices.Length; texel++)
        {
            var index = indices[texel];
            // Independently derived from the palette bytes as written, in R,G,B,A order.
            Assert.Equal(index, texture.Rgba[texel * 4 + 0]);
            Assert.Equal((byte)(255 - index), texture.Rgba[texel * 4 + 1]);
            Assert.Equal((byte)(index * 2), texture.Rgba[texel * 4 + 2]);
            Assert.Equal((byte)(index % 255), texture.Rgba[texel * 4 + 3]);
        }
    }

    [Fact]
    public void RowsArePackedAtTheActualWidthNotThePowerOfTwoTheLoaderRoundsUpTo()
    {
        // ⚑ The loader copies memcpy(dst, data + 0x400 + width*row, width) and only THEN advances
        // the destination by the rounded-up width, so nothing on disc is padded. A reader that
        // padded rows to 8 here would read row 1 starting three texels late.
        const int width = 5;
        const int height = 2;
        var palette = RampPalette();
        byte[] indices = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

        var texture = BosXboxTexture.Parse(Section(width, height, PalettizedFlags, palette, indices), "rows");

        Assert.Equal(6, texture.Indices[width]);
        Assert.Equal(6, texture.Rgba[width * 4]);
    }

    [Fact]
    public void RejectsASectionWhoseSizeDoesNotAccountForPaletteAndPixels()
    {
        // The size arithmetic is the discriminating half of the probe. ⚠ On retail it is the
        // DIMENSION gate that does the refusing (1,948 of the 1,996 flag-bearing non-textures) and
        // nothing there ever reaches this check — which is exactly why the case needs a synthetic
        // vector: the retail corpus cannot exercise it. What the retail corpus DOES show is that
        // no rival palette or header length satisfies the relation on any of its 21,905 sections.
        var section = Section(4, 4, PalettizedFlags, RampPalette(), new byte[16]);
        var truncated = section.AsSpan(0, section.Length - 1).ToArray();

        Assert.False(BosXboxTexture.IsTexture(truncated));
        Assert.False(BosXboxTexture.TryParse(truncated, "short", out _, out var error));
        Assert.Contains("width × height", error, StringComparison.Ordinal);
    }

    [Fact]
    public void RejectsASectionWithoutThePalettizedFlagTheLoaderTests()
    {
        // 0x00084EC0 acts only when byte(+5) & 0x40 is set; without it the loader relocates the
        // pointer and returns, so the section is not this format however well the size fits.
        var section = Section(4, 4, 0x0014, RampPalette(), new byte[16]);

        Assert.False(BosXboxTexture.IsTexture(section));
    }

    [Fact]
    public void AcceptsAPowerOfTwoTextureAndReportsItAsOne()
    {
        var texture = BosXboxTexture.Parse(
            Section(8, 8, 0xC014, RampPalette(), new byte[64]), "pow2");

        Assert.True(texture.IsPowerOfTwo);
        Assert.Equal(0xC014U, texture.Flags);
        Assert.Equal(8, texture.ToDecodedTexture().Width);
        Assert.Equal(8, texture.ToIndexedBitmap().Width);
    }

    [Theory]
    // Hand-computed from the loader's own arithmetic at 0x00085091-0x00085125:
    // mean = (r + g + b) * 0.33333334, then each component becomes (c - mean) * 1.3 + mean + 0.5,
    // TRUNCATED (cvttss2si) and clamped to 0..255. Alpha is written through untouched.
    // (10,20,30): mean 20 -> -13+20.5=7.5 -> 7 | 20.5 -> 20 | 13+20.5=33.5 -> 33
    [InlineData(10, 20, 30, 7, 20, 33)]
    // (120,130,140): mean 130 -> 117.5 | 130.5 | 143.5
    [InlineData(120, 130, 140, 117, 130, 143)]
    // (3,200,7): mean 70 -> -16.6 clamps LOW, 239.5 -> 239, -11.4 clamps LOW
    [InlineData(3, 200, 7, 0, 239, 0)]
    // (255,0,0): mean 85 -> 306.5 clamps HIGH, -25 clamps LOW twice
    [InlineData(255, 0, 0, 255, 0, 0)]
    // A grey has zero saturation to boost, so it must come back unchanged.
    [InlineData(90, 90, 90, 90, 90, 90)]
    // ⚑ The executable's own output (both boost loops of default.xbe run unmodified over every color, the verified
    // emulation of 2026-10-14): the investigator's six vectors, the verifier's three and (1, 18, 172), which together
    // reject every near miss of TheExecutablesVectors_RejectEveryNearMiss.
    [InlineData(0, 1, 13, 0, 0, 15)]
    [InlineData(0, 1, 3, 0, 1, 4)]
    [InlineData(0, 0, 3, 0, 0, 4)]
    [InlineData(0, 0, 1, 0, 0, 1)]
    [InlineData(200, 100, 50, 225, 95, 30)]
    [InlineData(128, 64, 64, 141, 58, 58)]
    [InlineData(0, 1, 7, 0, 1, 8)]
    [InlineData(0, 1, 43, 0, 0, 52)]
    [InlineData(0, 13, 34, 0, 12, 39)]
    [InlineData(1, 18, 172, 0, 4, 205)]
    public void TheLoadersSaturationBoostIsWhatTheConsoleActuallyDraws(
        byte r, byte g, byte b, byte expectedR, byte expectedG, byte expectedB)
    {
        // ⚑ The loader SKIPS this only when flags bit 0x08 is set (`test byte ptr [esi+4], 8`),
        // and that bit is clear on all 3,686 shipped textures — so this, not the stored byte, is
        // the colour on screen. The expectations are derived from the disassembled formula, not
        // from BosXboxTexture.
        var palette = new byte[BosXboxTexture.PaletteLength];
        palette[0] = r;
        palette[1] = g;
        palette[2] = b;
        palette[3] = BosXboxTexture.OpaqueAlpha;

        var texture = BosXboxTexture.Parse(
            Section(2, 1, PalettizedFlags, palette, new byte[2]), "boost");

        Assert.True(texture.IsSaturationBoosted);
        // Rgba is the STORED colour…
        Assert.Equal(new[] { r, g, b, BosXboxTexture.OpaqueAlpha }, texture.Rgba[..4]);

        // …and RgbaAsDrawn is the boosted one, for every texel.
        var drawn = texture.RgbaAsDrawn();
        Assert.Equal(8, drawn.Length);
        Assert.Equal(new[] { expectedR, expectedG, expectedB, BosXboxTexture.OpaqueAlpha }, drawn[..4]);
        Assert.Equal(new[] { expectedR, expectedG, expectedB, BosXboxTexture.OpaqueAlpha }, drawn[4..]);
    }

    [Fact]
    public void ASuppressedSaturationFlagLeavesThePaletteAlone()
    {
        // ⚠ Bit 0x08 suppresses the boost. NO shipped texture sets it, so this vector is the only
        // exercise that path gets — and it is what makes the "3,686 of 3,686 are boosted" count on
        // the retail side mean something rather than being true by construction.
        var palette = new byte[BosXboxTexture.PaletteLength];
        palette[0] = 10;
        palette[1] = 20;
        palette[2] = 30;
        palette[3] = 255;

        var texture = BosXboxTexture.Parse(
            Section(1, 1, PalettizedFlags | BosXboxTexture.SaturationSuppressedFlag, palette, new byte[1]),
            "suppressed");

        Assert.False(texture.IsSaturationBoosted);
        Assert.Equal(texture.Rgba, texture.RgbaAsDrawn());
        Assert.Equal(new byte[] { 10, 20, 30, 255 }, texture.RgbaAsDrawn());
    }

    /// <summary>
    ///     ⛔ Every near miss of the boost misses at least one of the executable's vectors (<see cref="Executable" />), so
    ///     these vectors pin the arithmetic, not just its shape: each row is one rival reading's output on one vector,
    ///     computed here by the rival's own code (<see cref="Rival" />), which differs from the executable's while
    ///     <see cref="BosXboxTexture.BoostPaletteEntry" /> equals it. The rivals are the verifier's 15, R1 to R15 of its
    ///     out/v_score_boost.txt: float64 arithmetic (exact 1.3 and 1 / 3, or the float32 constants widened), SSE rounding
    ///     toward zero, no +0.5 (truncating, or with the conversion rounding to nearest), the +0.5 added to the mean first,
    ///     a fused multiply-add, the mean as a float division by 3 or an integer division, the conversion rounding to
    ///     nearest after the +0.5, a Rec.601, Rec.709 or fixed 128 pivot, the algebraically equal c x 1.3 - m x 0.3, and no
    ///     boost at all. The investigator's six vectors miss three of them (the +0.5 association, the fused multiply-add
    ///     and no +0.5 with the conversion rounding to nearest), which the verifier's (0, 13, 34), (0, 1, 43) and (0, 1, 7)
    ///     catch. Each was measured over all 16,777,216 colors against the emulated loops
    ///     (TestOutput/bos-xbox-boost-re-20261014-verify); the closest, the +0.5 association, differs on 582.
    /// </summary>
    [Theory]
    [InlineData("double", 0, 1, 13, 0, 0, 16)]
    [InlineData("double", 0, 13, 34, 0, 12, 40)]
    [InlineData("double with single constants", 0, 1, 3, 0, 1, 3)]
    [InlineData("toward zero", 0, 1, 3, 0, 1, 3)]
    [InlineData("toward zero", 0, 1, 43, 0, 0, 51)]
    [InlineData("no rounding offset", 0, 1, 7, 0, 0, 8)]
    [InlineData("no rounding offset", 128, 64, 64, 140, 57, 57)]
    [InlineData("no offset, conversion to nearest", 0, 1, 7, 0, 0, 8)]
    [InlineData("no offset, conversion to nearest", 1, 18, 172, 0, 4, 204)]
    [InlineData("offset added to the mean", 0, 13, 34, 0, 12, 40)]
    [InlineData("fused multiply-add", 0, 1, 43, 0, 0, 51)]
    [InlineData("fused multiply-add", 1, 18, 172, 0, 4, 204)]
    [InlineData("sum divided by 3", 0, 1, 13, 0, 0, 16)]
    [InlineData("conversion to nearest", 0, 0, 1, 0, 0, 2)]
    [InlineData("conversion to nearest", 10, 20, 30, 8, 20, 34)]
    [InlineData("integer mean", 0, 1, 7, 0, 1, 9)]
    [InlineData("Rec.601 pivot", 10, 20, 30, 8, 21, 34)]
    [InlineData("Rec.709 pivot", 0, 1, 13, 0, 1, 16)]
    [InlineData("pivot 128", 90, 90, 90, 79, 79, 79)]
    [InlineData("reordered", 0, 1, 3, 0, 1, 3)]
    [InlineData("no boost", 10, 20, 30, 10, 20, 30)]
    public void TheExecutablesVectors_RejectEveryNearMiss(string rival, int r, int g, int b, int rivalR, int rivalG,
        int rivalB)
    {
        var game = Executable[(r, g, b)];

        Assert.Equal((rivalR, rivalG, rivalB), Rival(rival, r, g, b));
        Assert.NotEqual(game, (rivalR, rivalG, rivalB));
        Assert.Equal(game, Unpack(BosXboxTexture.BoostPaletteEntry(Pack(r, g, b, BosXboxTexture.OpaqueAlpha))));
    }

    /// <summary>
    ///     ⚑ The constants are the executable's own: 1.3f is 0x3FA66666 (.rdata 0x000E6850) and 0.33333334f is 0x3EAAAAAB
    ///     (0x000E40FC). ⛔ Control: float64 1.3 and 1 / 3 round to other bits, so a double port would not match them.
    /// </summary>
    [Fact]
    public void TheBoostConstants_AreTheExecutablesFloats()
    {
        Assert.Equal(0x3FA66666, BitConverter.SingleToInt32Bits(BosXboxTexture.SaturationFactor));
        Assert.Equal(0x3EAAAAAB, BitConverter.SingleToInt32Bits(BosXboxTexture.OneThird));

        // ⛔ Control: the doubles are not the floats widened.
        Assert.NotEqual(BitConverter.DoubleToInt64Bits(1.3), BitConverter.DoubleToInt64Bits(BosXboxTexture.SaturationFactor));
        Assert.NotEqual(BitConverter.DoubleToInt64Bits(1.0 / 3.0), BitConverter.DoubleToInt64Bits(BosXboxTexture.OneThird));
    }

    /// <summary>
    ///     ⚑ Every gray maps to itself and the alpha byte passes through unchanged (256 of 256 grays and every alpha in the
    ///     executable's run): (200, 100, 50) keeps each of its 256 alphas while its RGB becomes (225, 95, 30).
    ///     ⛔ Control: a fixed pivot of 128 moves every gray but 128, so the gray check can fail.
    /// </summary>
    [Fact]
    public void GraysAndAlpha_PassThroughTheBoostUnchanged()
    {
        for (var v = 0; v < 256; v++)
        {
            var gray = Pack(v, v, v, 255 - v);
            Assert.Equal(gray, BosXboxTexture.BoostPaletteEntry(gray));
        }

        for (var alpha = 0; alpha < 256; alpha++)
        {
            Assert.Equal(Pack(225, 95, 30, alpha), BosXboxTexture.BoostPaletteEntry(Pack(200, 100, 50, alpha)));
        }

        // ⛔ Control: the pivot-128 reading moves the gray 90.
        Assert.Equal((79, 79, 79), Rival("pivot 128", 90, 90, 90));
    }

    /// <summary>
    ///     ⚑ <see cref="BosXboxTexture.BoostPalette" /> boosts every entry in place order into a new array and leaves the
    ///     stored palette as it was (the palette rows keep the stored colors).
    /// </summary>
    [Fact]
    public void BoostPalette_BoostsEveryEntryAndLeavesTheStoredPaletteAlone()
    {
        uint[] stored = [Pack(10, 20, 30, 240), Pack(90, 90, 90, 7), Pack(0, 1, 13, 0)];
        uint[] expected = [Pack(7, 20, 33, 240), Pack(90, 90, 90, 7), Pack(0, 0, 15, 0)];
        var copy = (uint[])stored.Clone();

        var boosted = BosXboxTexture.BoostPalette(stored);

        Assert.Equal(expected, boosted);
        Assert.Equal(copy, stored);
        Assert.NotSame(stored, boosted);
    }

    /// <summary>
    ///     ⚑ The decoded image the PNG writer and GUI take is the one the console draws: (200, 100, 50) shows as
    ///     (225, 95, 30). ⛔ Controls: <see cref="BosXboxTexture.Rgba" /> keeps the stored bytes, and the header's bit 0x08
    ///     keeps them in the decoded image too.
    /// </summary>
    [Fact]
    public void ToDecodedTexture_IsTheImageTheConsoleDraws()
    {
        var palette = new byte[BosXboxTexture.PaletteLength];
        palette[0] = 200;
        palette[1] = 100;
        palette[2] = 50;
        palette[3] = BosXboxTexture.OpaqueAlpha;
        byte[] drawn = [225, 95, 30, BosXboxTexture.OpaqueAlpha];
        byte[] stored = [200, 100, 50, BosXboxTexture.OpaqueAlpha];

        var texture = BosXboxTexture.Parse(Section(1, 1, PalettizedFlags, palette, new byte[1]), "drawn");
        var kept = BosXboxTexture.Parse(
            Section(1, 1, PalettizedFlags | BosXboxTexture.SaturationSuppressedFlag, palette, new byte[1]), "kept");

        Assert.Equal(drawn, texture.ToDecodedTexture().Pixels);
        Assert.Equal(stored, texture.Rgba);
        Assert.Equal(stored, kept.ToDecodedTexture().Pixels);
    }

    [Fact]
    public void APs2SectionIsNotAnXboxTexture()
    {
        // ⛔ The two families never overlap: a PS2 .tex is a GIF packet stream whose header has
        // 0x80 at +0x10, which lands nowhere near the size relation this needs.
        var ps2 = new byte[0x80 + 32];
        BinaryPrimitives.WriteUInt16LittleEndian(ps2, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(ps2.AsSpan(2), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(ps2.AsSpan(6), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(ps2.AsSpan(0x10), 0x80);

        Assert.False(BosXboxTexture.IsTexture(ps2));
    }

    /// <summary>A packed palette entry, R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    private static uint Pack(int r, int g, int b, int a)
    {
        return (uint)r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24);
    }

    /// <summary>A packed entry's R, G and B.</summary>
    private static (int R, int G, int B) Unpack(uint packed)
    {
        return ((int)(packed & 0xFF), (int)((packed >> 8) & 0xFF), (int)((packed >> 16) & 0xFF));
    }

    /// <summary>
    ///     A rival reading of the boost on (r, g, b), written out here from its own definition, not the production code.
    /// </summary>
    private static (int R, int G, int B) Rival(string rival, int r, int g, int b)
    {
        return (RivalChannel(rival, r, r, g, b), RivalChannel(rival, g, r, g, b), RivalChannel(rival, b, r, g, b));
    }

    /// <summary>
    ///     One channel <paramref name="c" /> of a rival reading (see <see cref="TheExecutablesVectors_RejectEveryNearMiss" />).
    /// </summary>
    private static int RivalChannel(string rival, int c, int r, int g, int b)
    {
        var sum = r + g + b;
        var mean = sum * 0.33333334f;
        var value = rival switch
        {
            "double" => (int)((c - sum / 3.0) * 1.3 + sum / 3.0 + 0.5),
            "double with single constants" => DoubleWithSingleConstants(c, sum),
            "toward zero" => TowardZeroBoost(c, sum),
            "no rounding offset" => (int)((c - mean) * 1.3f + mean),
            "no offset, conversion to nearest" => (int)MathF.Round((c - mean) * 1.3f + mean),
            "offset added to the mean" => (int)((c - mean) * 1.3f + (mean + 0.5f)),
            "fused multiply-add" => (int)(MathF.FusedMultiplyAdd(c - mean, 1.3f, mean) + 0.5f),
            "sum divided by 3" => Loader(c, sum / 3f),
            "conversion to nearest" => (int)MathF.Round((c - mean) * 1.3f + mean + 0.5f),
            "integer mean" => Loader(c, IntegerThird(sum)),
            "Rec.601 pivot" => Loader(c, r * 0.299f + g * 0.587f + b * 0.114f),
            "Rec.709 pivot" => Loader(c, r * 0.2126f + g * 0.7152f + b * 0.0722f),
            "pivot 128" => Loader(c, 128f),
            "reordered" => (int)(c * 1.3f - mean * 0.3f + 0.5f),
            "no boost" => c,
            _ => throw new ArgumentOutOfRangeException(nameof(rival), rival, "not a modeled rival")
        };
        return Math.Clamp(value, 0, 255);
    }

    /// <summary>The integer-mean rival's mean: the channel sum divided by 3 in integers, the fraction dropped.</summary>
    private static int IntegerThird(int sum)
    {
        return sum / 3;
    }

    /// <summary>The loader's single-precision formula with another mean: ((c - m) x 1.3f + m) + 0.5f, truncated.</summary>
    private static int Loader(int c, float mean)
    {
        return (int)((c - mean) * 1.3f + mean + 0.5f);
    }

    /// <summary>The loader's formula in double with its float32 constants widened.</summary>
    private static int DoubleWithSingleConstants(int c, int sum)
    {
        var mean = sum * (double)0.33333334f;
        return (int)((c - mean) * (double)1.3f + mean + 0.5);
    }

    /// <summary>The loader's formula with every SSE step rounded toward zero (MXCSR rounding control 3).</summary>
    private static int TowardZeroBoost(int c, int sum)
    {
        var mean = TowardZero(sum * (double)0.33333334f);
        var difference = TowardZero(c - (double)mean);
        var product = TowardZero(difference * (double)1.3f);
        var shifted = TowardZero(product + (double)mean);
        return (int)TowardZero(shifted + 0.5);
    }

    /// <summary>An exact result (every step here is exact in double) rounded to float toward zero.</summary>
    private static float TowardZero(double exact)
    {
        var nearest = (float)exact;
        if (Math.Abs((double)nearest) <= Math.Abs(exact))
        {
            return nearest;
        }

        return nearest > 0 ? MathF.BitDecrement(nearest) : MathF.BitIncrement(nearest);
    }
}
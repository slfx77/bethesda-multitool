using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins <see cref="Fallout4BloomReference" /> to FO4-IMGSPACE2's read bloom chain (design rows B1 to B12). Expected
///     values come from outside this code: the weight bits from the emulated initializer (design weights_bits.out.txt
///     row 6), the chain and 8-bit figures from the verifier's float64 model (verify/vchain.py; design figures.out.txt
///     and figures_region.out.txt), and the blue (B10) values and offset bits from the stager's float32 transcription
///     (FO4-BLOOM-LUT s1-vectors/s1_vectors.out.txt), which matches the verifier's model texel for texel on red and
///     green. Inputs are CommonwealthClear Day's band 0x00216A9C (T 0.5, S 0.2, E 0.02, HDR[4] 3.25, HDR[5] 1.6, mid
///     0.18) with the adapted luminance 0.4345, so X = 1.6, and cinematic identity. Scene values are linear.
/// </summary>
public sealed class Fallout4BloomReferenceTests
{
    private const float Threshold = 0.5f;
    private const float Scale = 0.2f;
    private const float Adapted = 0.4345f;

    private static readonly uint[] RowSixBits =
    [
        0x3C827C32, 0x3CDDD244, 0x3D2DC3F7, 0x3D7AE64B, 0x3DA6F002, 0x3DCCBB66, 0x3DE7668B, 0x3DF10A7F,
        0x3DE7668B, 0x3DCCBB66, 0x3DA6F002, 0x3D7AE64B, 0x3D2DC3F7, 0x3CDDD244, 0x3C827C32
    ];

    private static readonly uint[] OffsetBitsAt270 =
    [
        0xBCD4629B, 0xBCB60B60, 0xBC97B426, 0xBC72B9D6, 0xBC360B60, 0xBBF2B9D6, 0xBB72B9D6, 0x00000000,
        0x3B72B9D6, 0x3BF2B9D6, 0x3C360B60, 0x3C72B9D6, 0x3C97B426, 0x3CB60B60, 0x3CD4629B
    ];

    /// <summary>
    ///     B8: row 6 of aBlurWeights bit for bit. Near miss: BMT's FNV radius-7 row, 0x3D7AE64A at distance 4
    ///     (k = 3 and 11).
    /// </summary>
    [Fact]
    public void BlurWeights_AreRowSixBitForBit()
    {
        var weights = Fallout4BloomReference.BlurWeights;

        Assert.Equal(15, weights.Length);
        for (var k = 0; k < 15; k++)
        {
            AssertBits(RowSixBits[k], weights[k]);
        }

        Assert.NotEqual(0x3D7AE64Au, BitConverter.SingleToUInt32Bits(weights[3]));
        Assert.NotEqual(0x3D7AE64Au, BitConverter.SingleToUInt32Bits(weights[11]));
    }

    /// <summary>
    ///     B4a at RT 0x44 height 270: <c>(float(k) - 7f) x (1f / 270f)</c>, 1f / 270f = 0x3B72B9D6, so o_0 = 0xBCD4629B,
    ///     o_7 = 0, o_14 = 0x3CD4629B. Near miss: a division per tap, <c>(k - 7) / 270f</c>, differs in the last bit at
    ///     k - 7 = -6, -3, 3 and 6 (0xBCB60B61 against 0xBCB60B60 at k = 1).
    /// </summary>
    [Fact]
    public void BlurOffsets_UseOneReciprocalInFloat32()
    {
        AssertBits(0x3B72B9D6, 1f / 270f);
        var offsets = Fallout4BloomReference.BlurOffsets(270);

        Assert.Equal(15, offsets.Length);
        var differing = new List<int>();
        for (var k = 0; k < 15; k++)
        {
            AssertBits(OffsetBitsAt270[k], offsets[k]);
            var divided = (k - 7f) / 270f;
            if (BitConverter.SingleToUInt32Bits(divided) != OffsetBitsAt270[k])
            {
                differing.Add(k - 7);
            }
        }

        Assert.Equal(new[] { -6, -3, 3, 6 }, differing);
    }

    /// <summary>
    ///     B2, B7: RT 0x46 is ceil(W / 4), RT 0x44 and RT 0x45 floor(W / 4) with BMT's minimum of 1. At W = 1366 the
    ///     quarter target is 342 and the blur targets 341. Near miss: floor for RT 0x46 (341).
    /// </summary>
    [Fact]
    public void TargetSizes_AreCeilForTheQuarterAndFloorForTheBlur()
    {
        Assert.Equal(342, Fallout4BloomReference.DownsampleSize(1366));
        Assert.Equal(341, Fallout4BloomReference.BlurTargetSize(1366));
        Assert.Equal(40, Fallout4BloomReference.DownsampleSize(160));
        Assert.Equal(40, Fallout4BloomReference.BlurTargetSize(160));
        Assert.Equal(1, Fallout4BloomReference.DownsampleSize(3));
        Assert.Equal(1, Fallout4BloomReference.BlurTargetSize(3));
    }

    /// <summary>Positive dimensions cannot wrap the ceiling or make an impossible image pass validation.</summary>
    [Fact]
    public void DimensionArithmetic_RejectsWrappedPixelCountsBeforeAllocation()
    {
        Assert.Equal(536870912, Fallout4BloomReference.DownsampleSize(int.MaxValue));
        Assert.Equal(536870911, Fallout4BloomReference.DownsampleSize(int.MaxValue - 3));

        // Both the full and quarter products wrap to zero in Int32. Even the broken implementation
        // allocates no large buffer for this regression input; it reaches an invalid empty-image sample.
        const int wrappedSize = 262144;
        var empty = Array.Empty<Vector3>();
        Assert.Throws<ArgumentException>(() => Fallout4BloomReference.Downsample(empty, wrappedSize, wrappedSize));
        Assert.Throws<ArgumentException>(() => Fallout4BloomReference.BlurHorizontal(empty, wrappedSize, wrappedSize));
        Assert.Throws<ArgumentException>(() =>
            Fallout4BloomReference.SampleBilinear(empty, wrappedSize, wrappedSize, Vector2.Zero));

        // The source is valid; only the independently supplied target dimensions exceed Int32 capacity.
        var onePixel = new[] { Vector3.One };
        Assert.Throws<OverflowException>(() =>
            Fallout4BloomReference.BrightPassVertical(onePixel, 1, 1, 65536, 65536, Threshold, Scale));
    }

    /// <summary>
    ///     B1, B9: a 4 x 4 block holding one 20.0 texel on 0.05 (linear) boxes to (20 + 15 x 0.05) / 16 = 1.296875
    ///     (figures_region.out.txt "quarter texel D 1.296875"), stored with 6 mantissa bits on red and green; blue,
    ///     stored with 5, gets 1.3125 (s1_vectors.out.txt): the float32 sum is 1.2968751 or 1.2968752 (bright texel at
    ///     0 and 15, or at 5), just above the tie 41.5 / 32, so it rounds up to 42 / 32 under any tie rule. The bright
    ///     texel may sit anywhere in the block. Near miss: the box in gamma space (decode after filtering) gives
    ///     D = 0.202736, below T, so no bloom at all ("gamma-space box D 0.202736").
    /// </summary>
    [Fact]
    public void Downsample_BoxesTheLinearBlock()
    {
        for (var position = 0; position < 16; position++)
        {
            var block = Uniform(4, 4, new Vector3(0.05f));
            block[position] = new Vector3(20f);

            var quarter = Fallout4BloomReference.Downsample(block, 4, 4);

            var texel = Assert.Single(quarter);
            Assert.Equal(1.296875f, texel.X);
            Assert.Equal(1.296875f, texel.Y);
            Assert.Equal(1.3125f, texel.Z);
        }

        var gammaBox = 0.0;
        for (var i = 0; i < 16; i++)
        {
            gammaBox += Math.Pow(i == 0 ? 20.0 : 0.05, 1.0 / 2.2) / 16.0;
        }

        gammaBox = Math.Pow(gammaBox, 2.2);
        Assert.Equal(0.202736, gammaBox, 1e-6);
        Assert.True(gammaBox < Threshold);
    }

    /// <summary>
    ///     B4: per channel max(D - T, 0) x S: (1.296875 - 0.5) x 0.2 = 0.159375 (figures_region.out.txt "bright pass
    ///     0.159375"); below the threshold and NaN give 0. No near miss: a luminance threshold agrees on grey.
    /// </summary>
    [Fact]
    public void BrightPass_IsPerChannelOverTheThreshold()
    {
        var bright = Fallout4BloomReference.BrightPass(new Vector3(1.296875f, 0.3f, float.NaN), Threshold, Scale);

        Assert.Equal(0.159375f, bright.X, 1e-7f);
        Assert.Equal(0f, bright.Y);
        Assert.Equal(0f, bright.Z);
    }

    /// <summary>
    ///     B1 non-finite rule: an 8 x 8 image of 0.5 with a NaN red at texel (0, 0) and an infinite red at (4, 0). Each
    ///     sits in the first tap of quarter texels (0, 0) and (1, 0), so that tap's red is 0 and the other three taps
    ///     sum as usual: 3 x 0.5 x 0.25 = 0.375; green and blue stay 0.5. Near miss: decoding with max(t, 0) first
    ///     keeps the tap's three other texels, 0.375 x 0.25 + 0.375 = 0.46875.
    /// </summary>
    [Fact]
    public void Downsample_ANonFiniteTexelZeroesThatChannelOfItsTap()
    {
        var image = Uniform(8, 8, new Vector3(0.5f));
        image[0] = new Vector3(float.NaN, 0.5f, 0.5f);
        image[4] = new Vector3(float.PositiveInfinity, 0.5f, 0.5f);

        var quarter = Fallout4BloomReference.Downsample(image, 8, 8);

        Assert.Equal(4, quarter.Length);
        Assert.Equal(new Vector3(0.375f, 0.5f, 0.5f), quarter[0]);
        Assert.Equal(new Vector3(0.375f, 0.5f, 0.5f), quarter[1]);
        Assert.Equal(new Vector3(0.5f), quarter[2]);
        Assert.Equal(new Vector3(0.5f), quarter[3]);
        Assert.NotEqual(0.46875f, quarter[0].X);
    }

    /// <summary>
    ///     B9: R11G11B10 storage rounds to nearest at 6, 6 and 5 mantissa bits; negatives and NaN become 0. 0.6 is
    ///     76.8 / 128 and stores 77 / 128; 0.3 in blue is 38.4 / 128 and stores 38 / 128. Ties go to even: red 1.0078125
    ///     is 64.5 quanta of 1 / 64 and stores 1.0, green 1.0234375 is 65.5 and stores 66 / 64 = 1.03125, blue 1.015625
    ///     is 32.5 quanta of 1 / 32 and stores 1.0 (fix_vectors.out.txt "R11G11B10 ties"). Near misses: ties away from
    ///     zero give (1.015625, 1.03125, 1.03125); ties toward zero give green 1.015625; truncation gives 76 / 128 for
    ///     0.6. The ties pin the reference's stated assumption, not the GPU (R8: its rounding is a device measurement).
    /// </summary>
    [Fact]
    public void StoreR11G11B10_RoundsToTheFormatsMantissa()
    {
        Assert.Equal(new Vector3(0.6015625f, 0.546875f, 0.296875f),
            Fallout4BloomReference.StoreR11G11B10(new Vector3(0.6f, 0.55f, 0.3f)));
        Assert.Equal(Vector3.Zero, Fallout4BloomReference.StoreR11G11B10(new Vector3(-1f, float.NaN, 0f)));

        var ties = Fallout4BloomReference.StoreR11G11B10(new Vector3(1.0078125f, 1.0234375f, 1.015625f));
        Assert.Equal(new Vector3(1f, 1.03125f, 1f), ties);
        Assert.NotEqual(new Vector3(1.015625f, 1.03125f, 1.03125f), ties);
    }

    /// <summary>
    ///     A uniform sunlit wall (0.6, 0.55, 0.5) through the whole chain: the bloom is per channel (0.020264, 0.009399,
    ///     0) after f11 storage (figures.out.txt "sunlit wall bloom"; exactly 83 / 4096 and 77 / 8192). Through the
    ///     identity table, 184,179,173 with bloom and 183,178,173 without (figures.out.txt "no LUT: with [184, 179, 173]
    ///     without [183, 178, 173]", "identity table with bloom [184, 179, 173]"). Near misses: a luminance threshold
    ///     gives blue a bloom of (L - 0.5) x 0.2 = 0.0114; the bloom added after the curve with weight 1 gives
    ///     186,180,173 ("after-curve w1 [186, 180, 173]").
    /// </summary>
    [Fact]
    public void SunlitWall_BloomsPerChannelAndAddsBeforeTheCurve()
    {
        var scene = new Vector3(0.6f, 0.55f, 0.5f);
        var bloom = UniformBloom(scene);

        Assert.Equal(new Vector3(0.020263671875f, 0.0093994140625f, 0f), bloom);
        var luminanceBloom = (0.2125 * 0.6 + 0.7154 * 0.55 + 0.0721 * 0.5 - 0.5) * 0.2;
        Assert.Equal(0.0114, luminanceBloom, 1e-4);

        var settings = DaySettings();
        Assert.Equal(new[] { 184, 179, 173 }, Graded8(Fallout4BloomReference.Composite(scene, bloom, Adapted, settings)));
        Assert.Equal(new[] { 183, 178, 173 }, Graded8(Fallout4BloomReference.Composite(scene, Vector3.Zero, Adapted, settings)));

        var afterCurve = Fallout4BloomReference.Composite(scene, Vector3.Zero, Adapted, settings) + bloom;
        Assert.Equal(new[] { 186, 180, 173 }, Graded8(afterCurve));
    }

    /// <summary>
    ///     A uniform 2.0 sky: bloom (2 - 0.5) x 0.2 = 0.3, stored 0.30078125 on red and green (figures.out.txt "uniform
    ///     2.0 bloom 0.300781") and 0.296875 on blue (B10; s1_vectors.out.txt). Through the identity table red and green
    ///     are 243 with bloom and 238 without (figures.out.txt "no LUT: with [243, ...] without [238, ...]"). Blue with
    ///     bloom lands at 242.4999 in float32 (s1_vectors.out.txt; the verifier's model stores blue with 6 bits and
    ///     gives 243), too near the boundary to pin, so it is held to 242 or 243. Near miss: a plain Gaussian (no
    ///     threshold, no scale) gives 255 ("plain Gaussian [255, 255, 255]").
    /// </summary>
    [Fact]
    public void UniformSky_GlowsThroughTheThreshold()
    {
        var scene = new Vector3(2f);
        var bloom = UniformBloom(scene);
        var settings = DaySettings();

        Assert.Equal(new Vector3(0.30078125f, 0.30078125f, 0.296875f), bloom);
        var withBloom = Graded8(Fallout4BloomReference.Composite(scene, bloom, Adapted, settings));
        Assert.Equal(243, withBloom[0]);
        Assert.Equal(243, withBloom[1]);
        Assert.InRange(withBloom[2], 242, 243);
        Assert.Equal(new[] { 238, 238, 238 }, Graded8(Fallout4BloomReference.Composite(scene, Vector3.Zero, Adapted, settings)));
        Assert.Equal(new[] { 255, 255, 255 }, Graded8(Fallout4BloomReference.Composite(scene, scene, Adapted, settings)));
    }

    /// <summary>
    ///     A uniform 0.3 wall: f11(0.3) = 0.30078125 is below T, so no bloom; 146 through the identity table
    ///     (figures.out.txt "wall 0.3 ... no LUT: with [146, 146, 146]"). Near miss: a plain Gaussian gives 183.
    /// </summary>
    [Fact]
    public void Wall_BelowTheThresholdHasNoBloom()
    {
        var scene = new Vector3(0.3f);
        var bloom = UniformBloom(scene);
        var settings = DaySettings();

        Assert.Equal(Vector3.Zero, bloom);
        Assert.Equal(new[] { 146, 146, 146 }, Graded8(Fallout4BloomReference.Composite(scene, bloom, Adapted, settings)));
        Assert.Equal(new[] { 183, 183, 183 }, Graded8(Fallout4BloomReference.Composite(scene, scene, Adapted, settings)));
    }

    /// <summary>
    ///     The verifier's 160 x 160 region (verify/vchain.py): 0.05 with one 20.0 texel at (64, 64). The quarter texel
    ///     holds D = 1.296875 (red), the bright pass with the vertical blur 0.018798828125 and the horizontal blur
    ///     0.002227783203125 at its centre ("BP centre 0.018799, BL centre 0.002228"; full precision from the model in
    ///     s1_vectors.out.txt). The bilinear bloom added at the bright pixel is 0.00215911865234375 and 8 pixels right
    ///     0.001943349838256836 (figures_region.out.txt "bloom 0.002159", "bloom 0.001943"). Through the identity table
    ///     the dim pixel 8 right is 72 with bloom and 71 without ("no LUT with 72 without 71"). Near misses: a plain
    ///     Gaussian (no threshold, no scale) gives 0.05 + (D - 0.05) x w7^2 = 0.0673 at the centre (report a5); a chain
    ///     without bloom leaves the dim pixel at 71.
    /// </summary>
    [Fact]
    public void RegionChain_MatchesTheVerifiersModel()
    {
        const int size = 160;
        var image = Uniform(size, size, new Vector3(0.05f));
        image[64 * size + 64] = new Vector3(20f);

        var quarter = Fallout4BloomReference.Downsample(image, size, size);
        var quarterSize = Fallout4BloomReference.DownsampleSize(size);
        var blurSize = Fallout4BloomReference.BlurTargetSize(size);
        var brightPass = Fallout4BloomReference.BrightPassVertical(
            quarter, quarterSize, quarterSize, blurSize, blurSize, Threshold, Scale);
        var bloomTarget = Fallout4BloomReference.BlurHorizontal(brightPass, blurSize, blurSize);

        Assert.Equal(1.296875f, quarter[16 * quarterSize + 16].X);
        Assert.Equal(0.018798828125f, brightPass[16 * blurSize + 16].X);
        Assert.Equal(0.002227783203125f, bloomTarget[16 * blurSize + 16].X);

        var atBright = Fallout4BloomReference.SampleBilinear(bloomTarget, blurSize, blurSize, PixelUv(64, 64, size)).X;
        var eightRight = Fallout4BloomReference.SampleBilinear(bloomTarget, blurSize, blurSize, PixelUv(72, 64, size)).X;
        Assert.Equal(0.00215911865234375, atBright, 1e-9);
        Assert.Equal(0.001943349838256836, eightRight, 1e-9);

        var settings = DaySettings();
        var dim = new Vector3(0.05f);
        Assert.Equal(72, Graded8(Fallout4BloomReference.Composite(dim, new Vector3(eightRight), Adapted, settings))[0]);
        Assert.Equal(71, Graded8(Fallout4BloomReference.Composite(dim, Vector3.Zero, Adapted, settings))[0]);

        var w7 = BitConverter.UInt32BitsToSingle(0x3DF10A7Fu);
        var plainGaussian = 0.05 + (1.296875 - 0.05) * w7 * w7;
        Assert.Equal(0.0673, plainGaussian, 1e-4);
        Assert.True(plainGaussian > 10 * bloomTarget[16 * blurSize + 16].X);
    }

    /// <summary>
    ///     B1, B2, B4, B4a, B6, B7 on a non-square image whose sides are not divisible by 4: 26 x 18 of 0.05 with one 20.0
    ///     texel at (17, 13), off the diagonal. RT 0x46 is 7 x 5 (ceil), RT 0x44 and 0x45 are 6 x 4 (floor), so the
    ///     quarter and the blur targets differ in size, the downsample taps take bilinear fractions from 0.07 to 0.93, and
    ///     no point tap of the chain lands exactly on a texel edge (R7; checked in the script). Expected red values from a
    ///     float32 transcription of the reference (fix_vectors.out.txt, section BR-5): the quarter holds 3.5625 at (4, 3)
    ///     and f11(0.05) = 0.0498046875 elsewhere; the bright pass is 0 outside column 3; the bloom is the 24 values below.
    ///     Near misses, each changing a pinned value (same output): (a) the bright pass reads quarter row y + k - 7
    ///     instead of the point at v1 + o_k: bloom (3, 0) 0.005859375; (b) the vertical offsets over the target width 6
    ///     instead of the height 4: bright pass (3, 2) 0.140625; (c) the two blur axes swapped: bright pass (3, 0) 0; (d)
    ///     the downsample averaging texels 4i..4i+3 without pixel centers and bilinear fractions: quarter (4, 3) 1.296875.
    /// </summary>
    [Fact]
    public void NonSquareChain_UsesEachTargetsOwnSizeAndCenters()
    {
        const int width = 26;
        const int height = 18;
        var image = Uniform(width, height, new Vector3(0.05f));
        image[13 * width + 17] = new Vector3(20f);

        var quarterWidth = Fallout4BloomReference.DownsampleSize(width);
        var quarterHeight = Fallout4BloomReference.DownsampleSize(height);
        var blurWidth = Fallout4BloomReference.BlurTargetSize(width);
        var blurHeight = Fallout4BloomReference.BlurTargetSize(height);
        Assert.Equal((7, 5, 6, 4), (quarterWidth, quarterHeight, blurWidth, blurHeight));

        var quarter = Fallout4BloomReference.Downsample(image, width, height);
        var brightPass = Fallout4BloomReference.BrightPassVertical(
            quarter, quarterWidth, quarterHeight, blurWidth, blurHeight, Threshold, Scale);
        var bloomTarget = Fallout4BloomReference.BlurHorizontal(brightPass, blurWidth, blurHeight);

        for (var i = 0; i < quarter.Length; i++)
        {
            Assert.Equal(i == 3 * quarterWidth + 4 ? 3.5625f : 0.0498046875f, quarter[i].X);
        }

        float[] brightColumn = [0.06103515625f, 0.0693359375f, 0.072265625f, 0.0693359375f];
        for (var y = 0; y < blurHeight; y++)
        {
            for (var x = 0; x < blurWidth; x++)
            {
                Assert.Equal(x == 3 ? brightColumn[y] : 0f, brightPass[y * blurWidth + x].X);
            }
        }

        float[] bloom =
        [
            0.0050048828125f, 0.006103515625f, 0.00689697265625f, 0.0072021484375f, 0.00689697265625f, 0.006103515625f,
            0.00567626953125f, 0.0069580078125f, 0.0078125f, 0.0081787109375f, 0.0078125f, 0.0069580078125f,
            0.00592041015625f, 0.0072021484375f, 0.0081787109375f, 0.008544921875f, 0.0081787109375f, 0.0072021484375f,
            0.00567626953125f, 0.0069580078125f, 0.0078125f, 0.0081787109375f, 0.0078125f, 0.0069580078125f
        ];
        for (var i = 0; i < bloom.Length; i++)
        {
            Assert.Equal(bloom[i], bloomTarget[i].X);
        }

        Assert.NotEqual(0.005859375f, bloomTarget[3].X);
        Assert.NotEqual(0.140625f, brightPass[2 * blurWidth + 3].X);
        Assert.NotEqual(0f, brightPass[3].X);
        Assert.NotEqual(1.296875f, quarter[3 * quarterWidth + 4].X);
    }

    /// <summary>
    ///     B10: the composite is <c>ApplyTonemapCinematic(scene + bloom)</c>, the bloom added with weight 1 before the
    ///     exposure. Near miss: the bloom added after the curve (the after-curve rows above).
    /// </summary>
    [Fact]
    public void Composite_AddsTheBloomBeforeTheTonemap()
    {
        var settings = DaySettings();
        var scene = new Vector3(0.6f, 0.55f, 0.5f);
        var bloom = new Vector3(0.020263671875f, 0.0093994140625f, 0f);

        var composite = Fallout4BloomReference.Composite(scene, bloom, Adapted, settings);
        var direct = Fallout4ImageSpaceReference.ApplyTonemapCinematic(scene + bloom, Adapted, settings);
        var afterCurve = Fallout4ImageSpaceReference.ApplyTonemapCinematic(scene, Adapted, settings) + bloom;

        Assert.Equal(direct, composite);
        Assert.True(Vector3.Distance(composite, afterCurve) > 1e-3f);
    }

    /// <summary>The Day band over Fallout 4's defaults, as Fallout4ImageSpaceReferenceTests' row "Day" carries it.</summary>
    private static GpuTonemapSettings DaySettings() => GpuTonemapSettings.Fallout4EngineDefaults with
    {
        TonemapE = BitConverter.UInt32BitsToSingle(0x3CA3D70Au),
        AutoExposureMax = BitConverter.UInt32BitsToSingle(0x40500000u),
        AutoExposureMin = BitConverter.UInt32BitsToSingle(0x3FCCCCCDu),
        MiddleGray = BitConverter.UInt32BitsToSingle(0x3E3851ECu),
        Saturation = 1f,
        Brightness = 1f,
        Contrast = 1f,
        TintAmount = 0f
    };

    /// <summary>The whole chain over a uniform 16 x 16 image; every bloom texel must agree.</summary>
    private static Vector3 UniformBloom(Vector3 value)
    {
        var quarter = Fallout4BloomReference.Downsample(Uniform(16, 16, value), 16, 16);
        var brightPass = Fallout4BloomReference.BrightPassVertical(quarter, 4, 4, 4, 4, Threshold, Scale);
        var bloomTarget = Fallout4BloomReference.BlurHorizontal(brightPass, 4, 4);
        Assert.All(bloomTarget, texel => Assert.Equal(bloomTarget[0], texel));
        return bloomTarget[0];
    }

    private static Vector3[] Uniform(int width, int height, Vector3 value)
    {
        var image = new Vector3[width * height];
        Array.Fill(image, value);
        return image;
    }

    private static Vector2 PixelUv(int x, int y, int size) => new((x + 0.5f) / size, (y + 0.5f) / size);

    /// <summary>The LUT pass through the identity table, then round(255 x saturate(v)), half to even as the model's Python.</summary>
    private static int[] Graded8(Vector3 linear)
    {
        var graded = Fallout4ColorLookupTable.Grade(linear, Fallout4LutBinding.Identity);
        return
        [
            (int)Math.Round(255.0 * Math.Clamp((double)graded.X, 0.0, 1.0)),
            (int)Math.Round(255.0 * Math.Clamp((double)graded.Y, 0.0, 1.0)),
            (int)Math.Round(255.0 * Math.Clamp((double)graded.Z, 0.0, 1.0))
        ];
    }

    private static void AssertBits(uint expected, float actual) =>
        Assert.Equal($"0x{expected:X8}", $"0x{BitConverter.SingleToUInt32Bits(actual):X8}");
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins <see cref="Fallout4ImageSpaceReference" /> to FO4-NIGHT's read rules (Fallout4.exe 1.10.155 ImageSpaceEffectHDR
///     and Shaders011.fxp groups 44/49/50/52; docs/formats/fallout4-hdr-imagespace-20261029.md). Every expected value
///     is a float32 bit pattern from the design's own transcription (TestOutput FO4-NIGHT design/vectors.py, numpy) or
///     the stager's emulation of the same rules (stage/stage_vectors.py, which reproduces all eight design bands bit for
///     bit first); none is computed by the code under test. Each rule carries a near miss on the same inputs.
/// </summary>
public sealed class Fallout4ImageSpaceReferenceTests
{
    /// <summary>
    ///     CommonwealthClear's eight IMSP bands in ColorTime order (C10) with their HNAM/CNAM/TNAM floats, the verified
    ///     R1 proxy luminance, the dark wall (albedo 0.05 under the side-facing DALC mean, decoded by 2.2), the exposure,
    ///     the linear output and the 8-bit wall after BMT's 1/2.2 encode (design/vectors.json), plus the "no
    ///     adaptation" column (exposure fixed at 1; the verifier's score table).
    /// </summary>
    private static readonly BandRow[] Bands =
    [
        new("Sunrise", 0x001955D1, 0x3CA3D70A, 0x3FF33333, 0x3F800000, 0x3E3851EC, 0x3EB020A6,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F24A4A5, 0x3D30B0B1],
            [0x3A8A73C0, 0x3AF2AB8A, 0x3B49D3A8],
            0x3F800000, [0x3A543000, 0x3AB9F700, 0x3B1AAD80], [10, 13, 16], [10, 13, 16]),
        new("Day", 0x00216A9C, 0x3CA3D70A, 0x40500000, 0x3FCCCCCD, 0x3E3851EC, 0x3EDE789D,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F28A8A9, 0x3DA8A8A9],
            [0x3B85D2A4, 0x3BD0F1DE, 0x3C19A743],
            0x3FCCCCCD, [0x3BA41CC0, 0x3C001A40, 0x3C3C5160], [23, 28, 33], [19, 23, 27]),
        new("Sunset", 0x001955CF, 0x3CA3D70A, 0x40000000, 0x3F800000, 0x3E3851EC, 0x3E7A54A8,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F0F8F90, 0x3E008081],
            [0x3AB73BCC, 0x3B0C03B8, 0x3B730EB9],
            0x3F800000, [0x3A8C6980, 0x3AD69900, 0x3B3A48C0], [11, 14, 18], [11, 14, 18]),
        new("Night", 0x001955D0, 0x3CA3D70A, 0x40900000, 0x3F800000, 0x3E3851EC, 0x3D6B2F37,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3ED8D8DA, 0x3F50D0D2, 0x3F26A6A7],
            [0x391CE315, 0x39AA3218, 0x3A1BBB25],
            0x40453302, [0x39B93380, 0x3A48EB80, 0x3AB7DBE0], [7, 10, 13], [4, 6, 8]),
        new("EarlySunrise", 0x001C8576, 0x3CA3D70A, 0x3FC00000, 0x3FC00000, 0x3E3851EC, 0x3E3E339A,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F24A4A5, 0x3D30B0B1],
            [0x3A4AC37C, 0x3AB490D6, 0x3B1120C9],
            0x3FC00000, [0x3A690F00, 0x3ACF8F80, 0x3B26D6C0], [10, 14, 17], [9, 11, 14]),
        new("LateSunrise", 0x001955D3, 0x3CA3D70A, 0x3FC00000, 0x3FC00000, 0x3E3851EC, 0x3EF2368C,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F24A4A5, 0x3D30B0B1],
            [0x3B647B51, 0x3BA25BFA, 0x3BFC9025],
            0x3FC00000, [0x3B835740, 0x3BBAA980, 0x3C1126E0], [21, 24, 30], [17, 20, 25]),
        new("EarlySunset", 0x001955D4, 0x3CA3D70A, 0x40333333, 0x3FCCCCCD, 0x3E3851EC, 0x3EC149C7,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F34B4B5, 0x3DA8A8A9],
            [0x3B4DF877, 0x3B8F0052, 0x3BE630C4],
            0x3FCCCCCD, [0x3B7C9680, 0x3BAF5E40, 0x3C0D1E00], [20, 24, 29], [16, 19, 24]),
        new("LateSunset", 0x001955D5, 0x3CA3D70A, 0x40000000, 0x3F800000, 0x3E3851EC, 0x3E373825,
            [0x3F800000, 0x3F800000, 0x3F800000], [0x00000000, 0x3F800000, 0x3F0F8F90, 0x3E008081],
            [0x3A6F5269, 0x3AC380E5, 0x3B269666],
            0x3F800DA4, [0x3A377600, 0x3A95E080, 0x3AFF7080], [9, 12, 15], [9, 12, 15])
    ];

    /// <summary>
    ///     C4: k = 1 - powf(1 - 0.01 speed, 30 dt) (design/vectors.txt). Near misses: the FO3/FNV form
    ///     speed^clamp(15 dt, 0, 1) on the same speed (0.99975) and k = 0.01 speed without the time scale (0.03).
    /// </summary>
    [Fact]
    public void AdaptationFactor_IsOneMinusPowfOfOnePercentSpeed()
    {
        AssertWithinUlps(0x3C24AAC0, Fallout4ImageSpaceReference.ResolveAdaptationFactor(2f, 1f / 60f), 1);
        AssertWithinUlps(0x3C77A180, Fallout4ImageSpaceReference.ResolveAdaptationFactor(3f, 1f / 60f), 1);
        AssertWithinUlps(0x3CCF6D20, Fallout4ImageSpaceReference.ResolveAdaptationFactor(5f, 1f / 60f), 1);
        AssertWithinUlps(0x3CF5C280, Fallout4ImageSpaceReference.ResolveAdaptationFactor(3f, 1f / 30f), 1);
        Assert.Equal(0f, Fallout4ImageSpaceReference.ResolveAdaptationFactor(3f, 0f));
        Assert.Equal(0f, Fallout4ImageSpaceReference.ResolveAdaptationFactor(0f, 1f / 60f));

        var k = Fallout4ImageSpaceReference.ResolveAdaptationFactor(3f, 1f / 60f);
        var fnvForm = MathF.Pow(Math.Clamp(3f, 0.01f, 0.999f), Math.Clamp(15f / 60f, 0f, 1f));
        Assert.True(MathF.Abs(fnvForm - k) > 0.9f, $"the FO3/FNV form {fnvForm} must not match {k}");
        Assert.True(MathF.Abs(0.03f - k) > 0.01f, $"the unscaled 0.01 speed must not match {k}");
    }

    /// <summary>
    ///     C16 groups 50/52: prev + (cur - prev) k, previous kept on a NaN current; no minimum step. Near miss: Skyrim's
    ///     1/256 minimum step on the same inputs gives 0.49609375.
    /// </summary>
    [Fact]
    public void StepAdaptedLuminance_HasNoMinimumStepAndKeepsPreviousOnNaN()
    {
        var k = BitConverter.Int32BitsToSingle(0x3C77A180); // k(3, 1/60)

        AssertBits(0x3EFC9330, Fallout4ImageSpaceReference.StepAdaptedLuminance(0.5f, 0.0574f, k));
        AssertBits(0x3EFFEC31, Fallout4ImageSpaceReference.StepAdaptedLuminance(0.5f, 0.49f, k));
        Assert.Equal(0.5f, Fallout4ImageSpaceReference.StepAdaptedLuminance(0.5f, float.NaN, k));

        var skyrim = SkyrimImageSpaceReference.StepAdaptedLuminance(0.5f, 0.49f, k);
        Assert.Equal(0.49609375f, skyrim);
        Assert.NotEqual(skyrim, Fallout4ImageSpaceReference.StepAdaptedLuminance(0.5f, 0.49f, k));
    }

    /// <summary>
    ///     C15: X = mg / (La + 0.001), raised to HDR[5] (AutoExposureMin) first, then lowered to HDR[4]
    ///     (AutoExposureMax). Near misses: BMT's CreationModern sorted clamp (2.5 where the read order gives 1.5), and
    ///     the enum-name order (HDR[4] as the lower bound) at the Night luminance (1.0 against 3.08219194).
    /// </summary>
    [Fact]
    public void Exposure_ClampsLowerHdr5ThenUpperHdr4()
    {
        AssertBits(0x404542A2, Fallout4ImageSpaceReference.ResolveExposure(0.0574f, 1f, 4.5f, 0.18f));
        Assert.Equal(4.5f, Fallout4ImageSpaceReference.ResolveExposure(0.0059f, 1f, 4.5f, 0.18f));
        Assert.Equal(1.5f, Fallout4ImageSpaceReference.ResolveExposure(0.01f, 2.5f, 1.5f, 0.18f));
        Assert.Equal(1.5f, Fallout4ImageSpaceReference.ResolveExposure(2f, 2.5f, 1.5f, 0.18f));

        var sorted = Math.Clamp(0.18f / MathF.Max(0.01f, 1e-6f), 1.5f, 2.5f);
        Assert.Equal(2.5f, sorted);
        var enumNames = Fallout4ImageSpaceReference.ResolveExposure(0.0574f, 4.5f, 1f, 0.18f);
        Assert.Equal(1f, enumNames);
        Assert.NotEqual(enumNames, Fallout4ImageSpaceReference.ResolveExposure(0.0574f, 1f, 4.5f, 0.18f));
    }

    /// <summary>
    ///     C15: Hable at x = 2c over F(11.2) through the shader's literal constants, e = 0.02. Near misses at c 0.0025:
    ///     the curve without the 2x bias (0.000957859) and BMT's ACES stand-in (0.000640946).
    /// </summary>
    [Fact]
    public void Curve_IsHableOverTwoCAndWhiteElevenPointTwo()
    {
        AssertWithinUlps(0x32B0859A, Fallout4ImageSpaceReference.ApplyCurve(0f, 0.02f), 1);
        AssertWithinUlps(0x3AFB1F10, Fallout4ImageSpaceReference.ApplyCurve(0.0025f, 0.02f), 1);
        AssertWithinUlps(0x3E036B79, Fallout4ImageSpaceReference.ApplyCurve(0.18f, 0.02f), 1);
        AssertWithinUlps(0x3EFC6070, Fallout4ImageSpaceReference.ApplyCurve(1f, 0.02f), 1);
        AssertWithinUlps(0x3F80004F, Fallout4ImageSpaceReference.ApplyCurve(5.6f, 0.02f), 1);
        AssertWithinUlps(0x3FA225D1, Fallout4ImageSpaceReference.ApplyCurve(100f, 0.02f), 1);
        Assert.Equal(1.0, Fallout4ImageSpaceReference.ApplyCurve(5.6f, 0.02f), 1e-5);

        var read = Fallout4ImageSpaceReference.ApplyCurve(0.0025f, 0.02f);
        const float e = 0.02f;
        const float v = 0.0025f;
        var white = (e * 0.2f + 19.375999f) * 0.040856f - e * 3.333333f;
        var noBias = ((v * (v * 0.15f + 0.05f) + e * 0.2f) / (v * (v * 0.15f + 0.5f) + 0.06f) - e * 3.333333f)
                     * (1f / white);
        var aces = Math.Clamp(v * (2.51f * v + 0.03f) / (v * (2.43f * v + 0.59f) + 0.14f), 0f, 1f);
        Assert.Equal(0.000957859, noBias, 1e-8);
        Assert.Equal(0.000640946, aces, 1e-8);
        Assert.True(MathF.Abs(read - noBias) > 5e-4f);
        Assert.True(MathF.Abs(read - aces) > 5e-4f);
    }

    /// <summary>C4: HDR[1] above 1 becomes 0.02 (0x142C66A40); NaN stays. Near miss: the unsubstituted e = 7 at c 0.18.</summary>
    [Fact]
    public void CurveToe_SubstitutesTwoHundredthsAboveOne()
    {
        Assert.Equal(0.02f, Fallout4ImageSpaceReference.ResolveCurveToe(1.5f));
        Assert.Equal(0.02f, Fallout4ImageSpaceReference.ResolveCurveToe(7f));
        Assert.Equal(1f, Fallout4ImageSpaceReference.ResolveCurveToe(1f));
        Assert.True(float.IsNaN(Fallout4ImageSpaceReference.ResolveCurveToe(float.NaN)));

        var substituted = Fallout4ImageSpaceReference.ApplyCurve(
            0.18f, Fallout4ImageSpaceReference.ResolveCurveToe(7f));
        AssertWithinUlps(0x3E036B79, substituted, 1);
        var unsubstituted = Fallout4ImageSpaceReference.ApplyCurve(0.18f, 7f);
        Assert.Equal(0.791335285, unsubstituted, 1e-6);
        Assert.NotEqual(substituted, unsubstituted);
    }

    /// <summary>
    ///     C19's verified model, band by band (R1 proxy): the exposure bits exactly, the linear output within 2 ulp and
    ///     the 8-bit wall exactly. Near miss: exposure fixed at 1 ("no adaptation") gives the verifier's column, which
    ///     is blind at Sunrise, Sunset and LateSunset (E 1.00, 1.00, 1.0004) and differs at the other five bands.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    public void TonemapCinematic_EightCommonwealthBands_MatchTheVerifiedModel(int band)
    {
        var row = Bands[band];
        var settings = row.Settings();
        var adapted = Bits(row.AdaptedBits);
        var wall = new Vector3(Bits(row.WallIn[0]), Bits(row.WallIn[1]), Bits(row.WallIn[2]));

        AssertBits(row.ExposureBits, Fallout4ImageSpaceReference.ResolveExposure(
            adapted, settings.AutoExposureMin, settings.AutoExposureMax, settings.MiddleGray));
        var output = Fallout4ImageSpaceReference.ApplyTonemapCinematic(wall, adapted, settings);
        AssertWithinUlps(row.WallOut[0], output.X, 2);
        AssertWithinUlps(row.WallOut[1], output.Y, 2);
        AssertWithinUlps(row.WallOut[2], output.Z, 2);
        Assert.Equal(row.Wall8, Encode8(output));

        var fixedExposure = settings with { AutoExposureMin = 1f, AutoExposureMax = 1f };
        var noAdaptation = Encode8(Fallout4ImageSpaceReference.ApplyTonemapCinematic(wall, adapted, fixedExposure));
        Assert.Equal(row.NoAdaptation8, noAdaptation);
        var blind = row.Name is "Sunrise" or "Sunset" or "LateSunset";
        Assert.Equal(blind, noAdaptation.SequenceEqual(row.Wall8));
    }

    /// <summary>
    ///     Design review DR-04: BMT decodes the sky as well, which is the verifier's R2 proxy (night Ls 0.00594). The
    ///     night exposure then reaches the HDR[4] ceiling 4.5 exactly and the wall is 8,12,15 (the verifier's R2 row);
    ///     the stager's emulation gives the linear bits. Near miss: the R1 row (sky raw) is 7,10,13.
    /// </summary>
    [Fact]
    public void TonemapCinematic_NightUnderTheSkyDecodedProxy_ReachesTheCeiling()
    {
        var row = Bands[3];
        var settings = row.Settings();
        var wall = new Vector3(Bits(row.WallIn[0]), Bits(row.WallIn[1]), Bits(row.WallIn[2]));

        Assert.Equal(4.5f, Fallout4ImageSpaceReference.ResolveExposure(
            0.00594f, settings.AutoExposureMin, settings.AutoExposureMax, settings.MiddleGray));
        var output = Fallout4ImageSpaceReference.ApplyTonemapCinematic(wall, 0.00594f, settings);
        AssertWithinUlps(0x3A073DB8, output.X, 2);
        AssertWithinUlps(0x3A92B8E4, output.Y, 2);
        AssertWithinUlps(0x3B06441F, output.Z, 2);
        Assert.Equal(new[] { 8, 12, 15 }, Encode8(output));
        Assert.NotEqual(row.Wall8, Encode8(output));
    }

    /// <summary>
    ///     C9 + C15 on a synthetic grade (design review DR-14: the bits come from stage/stage_vectors.py, not from this
    ///     code): the tint RGB premultiplied by its amount and the contrast pivoting on the adapted luminance. Near
    ///     misses from the same script: the raw tint (BMT's CreationModern) and the ContrastAvgLum pivot 0.5.
    /// </summary>
    [Fact]
    public void TonemapCinematic_TintPremultipliesAndPivotsOnAdapted()
    {
        var settings = GpuTonemapSettings.Fallout4EngineDefaults with
        {
            AutoExposureMin = 1f,
            AutoExposureMax = 5f,
            MiddleGray = 0.18f,
            TonemapE = 0.02f,
            Saturation = 0.5f,
            Brightness = 0.9f,
            Contrast = 1.2f,
            TintAmount = 0.5f,
            TintR = 1f,
            TintG = 0.5f,
            TintB = 0.25f,
            ContrastAvgLum = 0.5f
        };

        var output = Fallout4ImageSpaceReference.ApplyTonemapCinematic(new Vector3(0.2f, 0.1f, 0.05f), 0.3f, settings);

        AssertWithinUlps(0x3CC85170, output.X, 2);
        AssertWithinUlps(0xBBAA86C0, output.Y, 2);
        AssertWithinUlps(0xBCAA5870, output.Z, 2);
        var rawTint = new Vector3(Bits(0x3D431230), Bits(0x3BD11F40), Bits(0xBC75C780));
        var averagePivot = new Vector3(Bits(0xBC7EB980), Bits(0xBD3927E0), Bits(0xBD790340));
        Assert.True(Vector3.Distance(output, rawTint) > 1e-2f);
        Assert.True(Vector3.Distance(output, averagePivot) > 1e-2f);
    }

    /// <summary>
    ///     R2 level 0: each texel decoded by 2.2 and its non-finite components zeroed before the mean (C16, SA-1).
    ///     Near miss: decoding the mean (the bilinear-first order) gives 0.75^2.2.
    /// </summary>
    [Fact]
    public void ReduceLuminance16_DecodesBeforeAveragingAndZeroesNonFinite()
    {
        var lumaSum = 0.2125 + 0.7154 + 0.0721;
        var texels = new Vector3[16];
        for (var i = 0; i < 16; i++)
        {
            texels[i] = i < 8 ? new Vector3(0.5f) : Vector3.One;
        }

        var reduced = Fallout4ImageSpaceReference.ReduceLuminance16(texels);
        var expected = 0.5 * lumaSum * (Math.Pow(0.5, 2.2) + 1.0);
        Assert.Equal(expected, reduced, 1e-6);
        Assert.True(Math.Abs(lumaSum * Math.Pow(0.75, 2.2) - reduced) > 1e-2);

        var withInfinity = new Vector3[16];
        for (var i = 0; i < 16; i++)
        {
            withInfinity[i] = i == 0 ? new Vector3(float.PositiveInfinity) : new Vector3(0.5f);
        }

        Assert.Equal(15.0 / 16.0 * lumaSum * Math.Pow(0.5, 2.2),
            Fallout4ImageSpaceReference.ReduceLuminance16(withInfinity), 1e-6);
        Assert.Throws<ArgumentException>(() => Fallout4ImageSpaceReference.ReduceLuminance16(new Vector3[15]));
    }

    private static float Bits(uint bits) => BitConverter.Int32BitsToSingle(unchecked((int)bits));

    private static void AssertBits(uint expected, float actual) =>
        Assert.Equal($"0x{expected:X8}", $"0x{BitConverter.SingleToUInt32Bits(actual):X8}");

    private static void AssertWithinUlps(uint expected, float actual, int ulps)
    {
        long expectedBits = unchecked((int)expected);
        long actualBits = BitConverter.SingleToInt32Bits(actual);
        Assert.True(Math.Abs(expectedBits - actualBits) <= ulps,
            $"expected 0x{expected:X8} ({Bits(expected):R}) within {ulps} ulp, got " +
            $"0x{BitConverter.SingleToUInt32Bits(actual):X8} ({actual:R})");
    }

    /// <summary>BMT's 8-bit display value: round(255 x saturate(v)^(1/2.2)), half to even as the design's Python.</summary>
    private static int[] Encode8(Vector3 linear) =>
    [
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.X, 0.0, 1.0), 1.0 / 2.2)),
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.Y, 0.0, 1.0), 1.0 / 2.2)),
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.Z, 0.0, 1.0), 1.0 / 2.2))
    ];

    private sealed record BandRow(
        string Name,
        uint FormId,
        uint TonemapEBits,
        uint AutoExposureMaxBits,
        uint AutoExposureMinBits,
        uint MiddleGrayBits,
        uint AdaptedBits,
        uint[] Cinematic,
        uint[] Tint,
        uint[] WallIn,
        uint ExposureBits,
        uint[] WallOut,
        int[] Wall8,
        int[] NoAdaptation8)
    {
        /// <summary>The band's IMGS over Fallout 4's defaults: HNAM [1], [4], [5], [8]; CNAM sat/bri/con; TNAM amount/RGB.</summary>
        internal GpuTonemapSettings Settings() => GpuTonemapSettings.Fallout4EngineDefaults with
        {
            TonemapE = Bits(TonemapEBits),
            AutoExposureMax = Bits(AutoExposureMaxBits),
            AutoExposureMin = Bits(AutoExposureMinBits),
            MiddleGray = Bits(MiddleGrayBits),
            Saturation = Bits(Cinematic[0]),
            Brightness = Bits(Cinematic[1]),
            Contrast = Bits(Cinematic[2]),
            TintAmount = Bits(Tint[0]),
            TintR = Bits(Tint[1]),
            TintG = Bits(Tint[2]),
            TintB = Bits(Tint[3])
        };
    }
}

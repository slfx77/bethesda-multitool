using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     FO4-NIGHT on the installed Fallout4.esm (docs/formats/fallout4-hdr-imagespace-20261029.md). The master is parsed
///     once through <see cref="RealAssetEsmCache.LoadAsync" />, the entry <c>Fallout4SchemaParseIntegrationTests</c>
///     already shares (330,776,576 B; about 3.3 GB of parse by the cache's 10x rule, inside its budget), and every pin
///     reads single records from the parsed collection. The values were measured independently from the same master
///     by the verifier's own record stream (FO4-NIGHT verify/r2/r2_esm_records.json) and the design's vectors.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout4NightImageSpaceRetailTests
{
    private const uint CommonwealthClearFormId = 0x0002B52A;
    private const uint DefaultClimateFormId = 0x0000015F;

    /// <summary>CommonwealthClear's IMSP in ColorTime order (C10): DAWN, DAY, DUSK, NIGHT, DAWN_E, DAWN_L, DUSK_E, DUSK_L.</summary>
    private static readonly uint[] CommonwealthClearImageSpaces =
        [0x001955D1, 0x00216A9C, 0x001955CF, 0x001955D0, 0x001C8576, 0x001955D3, 0x001955D4, 0x001955D5];

    /// <summary>The verified R1 proxy luminance per band (VERDICT score table; the investigator's stated proxy, not BMT code).</summary>
    private static readonly float[] ProxyLuminance =
        [0.3439991f, 0.434514f, 0.2444636f, 0.0574181f, 0.1857437f, 0.4730724f, 0.377516f, 0.1789251f];

    /// <summary>The read 8-bit wall per band (C19, R1 proxy).</summary>
    private static readonly int[][] ReadWall8 =
    [
        [10, 13, 16], [23, 28, 33], [11, 14, 18], [7, 10, 13], [10, 14, 17], [21, 24, 30], [20, 24, 29], [9, 12, 15]
    ];

    /// <summary>BMT's former GammaAces column on the same walls (the near miss).</summary>
    private static readonly int[][] GammaAcesWall8 =
    [
        [6, 8, 10], [12, 15, 19], [7, 8, 11], [2, 3, 4], [5, 7, 8], [11, 13, 17], [10, 12, 16], [5, 7, 9]
    ];

    /// <summary>Requires the repository's explicit real-asset test opt-in.</summary>
    public Fallout4NightImageSpaceRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>
    ///     K1: Fallout4.esm authors GMST fDaytimeColorExtension 0x00176863 = 2.0 (bits 0x40000000; the exe default is
    ///     0.5), and the schema bridge keeps Fallout 4's typed GMSTs so the world view reads it. The bridge also
    ///     delivers the other authored atmosphere settings the viewer reads by name (stager call S-1; measured in
    ///     stage/gmst_group_scan.txt): fSunXExtreme 600, fSunYExtreme -325, fSunAlphaTransTime 0.15, iSecundaSize 75.
    /// </summary>
    [Fact]
    public async Task Gmst_AtmosphereSettingsReachTheTypedList()
    {
        var records = await LoadRecordsAsync();
        var settings = GameSettingRegistry.BuildIndex(records.GameSettings);

        var extension = settings["fDaytimeColorExtension"];
        Assert.Equal(0x00176863u, extension.FormId);
        Assert.Equal(0x40000000u, BitConverter.SingleToUInt32Bits(extension.FloatValue!.Value));
        Assert.Equal(600f, settings["fSunXExtreme"].FloatValue);
        Assert.Equal(-325f, settings["fSunYExtreme"].FloatValue);
        Assert.Equal(0.15f, settings["fSunAlphaTransTime"].FloatValue);
        Assert.Equal(75, settings["iSecundaSize"].IntValue);
    }

    /// <summary>
    ///     C10, C12: CommonwealthClear's eight IMGS and their HNAM values as BMT's parser reads them (C2's mapping:
    ///     +16 AutoExposureMax = HDR[4], +20 AutoExposureMin = HDR[5]); every band has BloomThreshold 0.5, BloomScale
    ///     0.2, CNAM 1/1/1 and tint amount 0. DefaultImageSpace 0x167 equals <see cref="GpuTonemapSettings.Fallout4EngineDefaults" />
    ///     but for SkyScale (0 authored, 1 in the defaults: SA-10).
    /// </summary>
    [Fact]
    public async Task CommonwealthClear_ImageSpaceBandsAndValues()
    {
        var records = await LoadRecordsAsync();
        var weather = records.Weather.Single(static w => w.FormId == CommonwealthClearFormId);
        var ids = Assert.IsType<WeatherTimeBands<uint>>(weather.ImageSpaceModifiers);
        Assert.Equal(CommonwealthClearImageSpaces,
            new[]
            {
                ids.Sunrise, ids.Day, ids.Sunset, ids.Night, ids.EarlySunrise ?? 0, ids.LateSunrise ?? 0,
                ids.EarlySunset ?? 0, ids.LateSunset ?? 0
            });

        // EyeAdaptSpeed, TonemapE, AutoExposureMax (HDR[4]), AutoExposureMin (HDR[5]), SunlightScale, SkyScale, MiddleGray.
        float[][] expected =
        [
            [5f, 0.02f, 1.9f, 1f, 1f, 3.5f, 0.18f],
            [3f, 0.02f, 3.25f, 1.6f, 4.5f, 2.4f, 0.18f],
            [5f, 0.02f, 2f, 1f, 1.5f, 2.5f, 0.18f],
            [3f, 0.02f, 4.5f, 1f, 1f, 3f, 0.18f],
            [2f, 0.02f, 1.5f, 1.5f, 2.6f, 3.4f, 0.18f],
            [2f, 0.02f, 1.5f, 1.5f, 3.5f, 3.4f, 0.18f],
            [5f, 0.02f, 2.8f, 1.6f, 4.5f, 3f, 0.18f],
            [5f, 0.02f, 2f, 1f, 1f, 4.2f, 0.18f]
        ];
        for (var band = 0; band < CommonwealthClearImageSpaces.Length; band++)
        {
            var record = records.ImageSpaces.Single(r => r.FormId == CommonwealthClearImageSpaces[band]);
            var hdr = Assert.IsType<ImageSpaceModernHdr>(record.ModernHdr);
            Assert.Equal(ImageSpaceModernFamily.Fallout4, hdr.Family);
            Assert.False(hdr.IsLegacyPackedEnam);
            float[] actual =
            [
                hdr.EyeAdaptSpeed, hdr.TonemapE ?? float.NaN, hdr.AutoExposureMax ?? float.NaN,
                hdr.AutoExposureMin ?? float.NaN, hdr.SunlightScale, hdr.SkyScale, hdr.MiddleGray ?? float.NaN
            ];
            for (var field = 0; field < actual.Length; field++)
            {
                Assert.True(MathF.Abs(expected[band][field] - actual[field]) <= 1e-6f,
                    $"band {band} field {field}: expected {expected[band][field]:R}, got {actual[field]:R}");
            }

            Assert.Equal(0.5f, hdr.BloomThreshold);
            Assert.Equal(0.2f, hdr.BloomScale);
            Assert.Equal(new[] { 1f, 1f, 1f },
                new[] { record.Cinematic!.Saturation, record.Cinematic.Brightness, record.Cinematic.Contrast });
            Assert.Equal(0f, record.Tint!.Amount);
        }

        var defaultRecord = records.ImageSpaces.Single(static r => r.FormId == 0x00000167);
        var applied = GpuTonemapSettings.ApplyModernImageSpace(GpuTonemapSettings.Fallout4EngineDefaults, defaultRecord);
        var defaults = GpuTonemapSettings.Fallout4EngineDefaults;
        (string Field, float Expected, float Actual)[] fields =
        [
            ("EyeAdaptSpeed", defaults.EyeAdaptSpeed, applied.EyeAdaptSpeed),
            ("TonemapE", defaults.TonemapE, applied.TonemapE),
            ("BrightClamp", defaults.BrightClamp, applied.BrightClamp),
            ("BrightScale", defaults.BrightScale, applied.BrightScale),
            ("AutoExposureMax", defaults.AutoExposureMax, applied.AutoExposureMax),
            ("AutoExposureMin", defaults.AutoExposureMin, applied.AutoExposureMin),
            ("SunlightScale", defaults.SunlightScale, applied.SunlightScale),
            ("MiddleGray", defaults.MiddleGray, applied.MiddleGray),
            ("Saturation", defaults.Saturation, applied.Saturation),
            ("Brightness", defaults.Brightness, applied.Brightness),
            ("Contrast", defaults.Contrast, applied.Contrast),
            ("TintAmount", defaults.TintAmount, applied.TintAmount)
        ];
        foreach (var (field, expectedValue, actualValue) in fields)
        {
            Assert.True(MathF.Abs(expectedValue - actualValue) <= 1e-6f,
                $"{field}: the defaults {expectedValue:R} and DefaultImageSpace 0x167 {actualValue:R} differ.");
        }

        Assert.Equal(0f, applied.SkyScale);
        Assert.Equal(1f, defaults.SkyScale);
    }

    /// <summary>
    ///     C3, C12 and design review DR-08: of the IMGS with a split HNAM (292), 14 have AutoExposureMax &lt;
    ///     AutoExposureMin and 27 have TonemapE &gt; 1, so R5's clamp order and R6's substitution are live on retail
    ///     data. The one ENAM-only record, DefaultImageSpaceExterior 0x161, puts e4 into both bounds (0.15) and its e1
    ///     7.0 into TonemapE; counting it would give 293 and 28 (the near miss the packed-flag filter avoids).
    /// </summary>
    [Fact]
    public async Task ImageSpaceCensus_ClampOrderMatters()
    {
        var records = await LoadRecordsAsync();
        var split = records.ImageSpaces
            .Where(static r => r.ModernHdr is { IsLegacyPackedEnam: false })
            .ToList();
        Assert.Equal(292, split.Count);

        var inverted = split
            .Where(static r => r.ModernHdr!.AutoExposureMax < r.ModernHdr.AutoExposureMin)
            .Select(static r => r.FormId)
            .ToHashSet();
        Assert.Equal(14, inverted.Count);
        Assert.Contains(0x001BD482u, inverted);
        Assert.Contains(0x00072D86u, inverted);
        Assert.Contains(0x0003B339u, inverted);

        var substituted = split
            .Where(static r => r.ModernHdr!.TonemapE > 1f)
            .Select(static r => r.FormId)
            .ToHashSet();
        Assert.Equal(27, substituted.Count);
        Assert.Contains(0x00139D89u, substituted);
        Assert.Contains(0x00139D71u, substituted);
        Assert.Contains(0x000C5DC0u, substituted);

        // Review PB-02 (SA-10): 19 of the 292 author SkyScale (HDR[7]) 0, exterior-capable ones among them, which BMT
        // draws as 1 rather than a black sky. Near miss: the fallback 0x167 alone (a count of 1, not 19).
        var zeroSky = split
            .Where(static r => r.ModernHdr!.SkyScale == 0f)
            .Select(static r => r.FormId)
            .ToHashSet();
        Assert.Equal(19, zeroSky.Count);
        Assert.Contains(0x00000167u, zeroSky);
        Assert.Contains(0x0002330Du, zeroSky);
        Assert.Contains(0x001209B0u, zeroSky);
        Assert.Contains(0x000016CBu, zeroSky);

        var packed = Assert.Single(records.ImageSpaces, static r => r.ModernHdr is { IsLegacyPackedEnam: true });
        Assert.Equal(0x00000161u, packed.FormId);
        Assert.Equal(0.15f, packed.ModernHdr!.AutoExposureMax);
        Assert.Equal(0.15f, packed.ModernHdr.AutoExposureMin);
        Assert.Equal(7f, packed.ModernHdr.TonemapE);
        Assert.Equal(28, records.ImageSpaces.Count(static r => r.ModernHdr is { TonemapE: > 1f }));
    }

    /// <summary>
    ///     C17-C19 on the parsed record: each band's dark wall (albedo 0.05 under the side-facing DALC mean, decoded by
    ///     2.2) through <see cref="Fallout4ImageSpaceReference.ApplyTonemapCinematic" /> at the pinned R1 proxy
    ///     luminance gives the verified read column. BMT's gamma wall (0.05^(1/2.2) x mean6, decoded) gives the same rows
    ///     (the C18 identity). Near miss in the same test: BMT's former GammaAces column, different at all eight bands.
    /// </summary>
    [Fact]
    public async Task CommonwealthClear_WallMatchesTheVerifiedModel()
    {
        var records = await LoadRecordsAsync();
        var weather = records.Weather.Single(static w => w.FormId == CommonwealthClearFormId);
        var cubes = Assert.IsType<WeatherTimeBands<WeatherAmbientCube>>(weather.DirectionalAmbientCubes);
        Assert.True(cubes.HasModernTransitions);
        WeatherAmbientCube[] bands =
        [
            cubes.Sunrise, cubes.Day, cubes.Sunset, cubes.Night,
            cubes.EarlySunrise!.Value, cubes.LateSunrise!.Value, cubes.EarlySunset!.Value, cubes.LateSunset!.Value
        ];
        var spaces = records.ImageSpaces.ToDictionary(static r => r.FormId);

        for (var band = 0; band < bands.Length; band++)
        {
            var mean6 = Mean6(bands[band]);
            var settings = GpuTonemapSettings.ApplyModernImageSpace(
                GpuTonemapSettings.Fallout4EngineDefaults, spaces[CommonwealthClearImageSpaces[band]]);
            var wall = new Vector3(
                (float)(0.05 * Math.Pow(mean6.X, 2.2)),
                (float)(0.05 * Math.Pow(mean6.Y, 2.2)),
                (float)(0.05 * Math.Pow(mean6.Z, 2.2)));
            var read = Encode8(Fallout4ImageSpaceReference.ApplyTonemapCinematic(wall, ProxyLuminance[band], settings));
            Assert.Equal(ReadWall8[band], read);

            var gamma = new Vector3(
                (float)(Math.Pow(0.05, 1.0 / 2.2) * mean6.X),
                (float)(Math.Pow(0.05, 1.0 / 2.2) * mean6.Y),
                (float)(Math.Pow(0.05, 1.0 / 2.2) * mean6.Z));
            var decoded = new Vector3(
                (float)Math.Pow(gamma.X, 2.2), (float)Math.Pow(gamma.Y, 2.2), (float)Math.Pow(gamma.Z, 2.2));
            Assert.Equal(ReadWall8[band],
                Encode8(Fallout4ImageSpaceReference.ApplyTonemapCinematic(decoded, ProxyLuminance[band], settings)));

            var aces = Encode8(new Vector3(Aces(wall.X), Aces(wall.Y), Aces(wall.Z)));
            Assert.Equal(GammaAcesWall8[band], aces);
            Assert.NotEqual(read, aces);
        }
    }

    /// <summary>
    ///     C11's rule with K1's GMST: the Commonwealth's DefaultClimate 0x15F (TNAM 5/9/17/21 h) widened by the authored
    ///     2.0 h puts 21:30 at LateSunset 0x1955D5 and 04:30 at EarlySunrise 0x1C8576, each at weight 1. Near miss: the
    ///     exe default 0.5 (no GMST) puts 21:30 at Night 0x1955D0.
    /// </summary>
    [Fact]
    public async Task CommonwealthClear_ScheduleUsesTheGmst()
    {
        var records = await LoadRecordsAsync();
        var settings = GameSettingRegistry.BuildIndex(records.GameSettings);
        var weather = records.Weather.Single(static w => w.FormId == CommonwealthClearFormId);
        var climate = records.Climate.Single(static c => c.FormId == DefaultClimateFormId);
        var timing = AtmosphereState.ClimateTiming.FromClimateData(climate.Timing) with
        {
            DaytimeColorExtensionHours = settings["fDaytimeColorExtension"].FloatValue
        };
        Assert.Equal(new[] { 5f, 9f, 17f, 21f },
            new[] { timing.SunriseBeginHour, timing.SunriseEndHour, timing.SunsetBeginHour, timing.SunsetEndHour });
        var spaces = records.ImageSpaces.ToDictionary(static r => r.FormId);

        Assert.Equal(0x001955D5u, Dominant(21.5f, timing));
        Assert.Equal(0x001C8576u, Dominant(4.5f, timing));
        Assert.Equal(0x001955D0u, Dominant(21.5f, timing with { DaytimeColorExtensionHours = null }));

        uint Dominant(float hour, AtmosphereState.ClimateTiming at)
        {
            var evaluation = WeatherImageSpaceEvaluator.EvaluateModern(
                GpuTonemapSettings.Fallout4EngineDefaults, hour, at, weather, null, 1f, spaces, BethesdaGame.Fallout4);
            var contribution = Assert.Single(evaluation.Contributions);
            Assert.Equal(1f, contribution.Weight);
            return contribution.ModifierFormId;
        }
    }

    private static Vector3 Mean6(WeatherAmbientCube cube)
    {
        WeatherRgba[] faces =
            [cube.PositiveX, cube.NegativeX, cube.PositiveY, cube.NegativeY, cube.PositiveZ, cube.NegativeZ];
        double r = 0, g = 0, b = 0;
        foreach (var face in faces)
        {
            r += face.R / 255.0;
            g += face.G / 255.0;
            b += face.B / 255.0;
        }

        return new Vector3((float)(r / 6), (float)(g / 6), (float)(b / 6));
    }

    private static float Aces(float x) =>
        Math.Clamp(x * (2.51f * x + 0.03f) / (x * (2.43f * x + 0.59f) + 0.14f), 0f, 1f);

    private static int[] Encode8(Vector3 linear) =>
    [
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.X, 0.0, 1.0), 1.0 / 2.2)),
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.Y, 0.0, 1.0), 1.0 / 2.2)),
        (int)Math.Round(255.0 * Math.Pow(Math.Clamp((double)linear.Z, 0.0, 1.0), 1.0 / 2.2))
    ];

    private static async Task<RecordCollection> LoadRecordsAsync()
    {
        var path = RealAssetPaths.Masters.Fallout4();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Fallout4.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return loaded.Records;
    }
}

using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

public sealed class WeatherImageSpaceEvaluatorTests
{
    private static readonly AtmosphereState.ClimateTiming Timing = new(6f, 8f, 18f, 20f);

    [Fact]
    public void RecoveredComposition_UsesWeightedAbsoluteMultiplyThenAdd()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.EyeAdaptSpeed,
            [new ImageSpaceModifierFloatKey(0f, 2f)], [new ImageSpaceModifierFloatKey(0f, 3f)]);
        var weather = Weather(0x200, 0x100, 0x100, 0x100, 0x100,
            0x100, 0xDEADBEEF);
        var baseSettings = GpuTonemapSettings.EngineExteriorDefaults with { EyeAdaptSpeed = 10f };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            baseSettings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [modifier.FormId] = modifier });

        // Independent recovered oracle: 10 * (1 * 2) + (1 * 3) = 23.
        Assert.Equal(23f, result.Settings.EyeAdaptSpeed, 6);
        Assert.Single(result.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Night, result.Contributions[0].Band);
        Assert.DoesNotContain(result.Contributions, c => c.ModifierFormId == 0xDEADBEEF);
    }

    [Fact]
    public void RecoveredCinematicOrdinals_MapPivotContrastAndBrightnessWithoutAlias()
    {
        // Recovered TESImageSpaceModifier enum/PDB order is saturation=17, contrast pivot=18,
        // contrast=19, brightness=20. FO3 WastelandDayISFX is the retail sentinel: ordinal 18
        // begins at zero while ordinal 20 adds 1.1, so aliasing 18 to brightness blackens noon.
        Assert.Equal(17, (int)ImageSpaceModifierParameter.CinematicSaturation);
        Assert.Equal(18, (int)ImageSpaceModifierParameter.CinematicContrastAvgLum);
        Assert.Equal(19, (int)ImageSpaceModifierParameter.CinematicContrast);
        Assert.Equal(20, (int)ImageSpaceModifierParameter.CinematicBrightness);

        var timelines = Enumerable.Range(0, 21)
            .Select(i => new ImageSpaceModifierParameterTimeline((ImageSpaceModifierParameter)i, [], []))
            .ToArray();
        timelines[18] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.CinematicContrastAvgLum,
            [new ImageSpaceModifierFloatKey(0f, 2f)], [new ImageSpaceModifierFloatKey(0f, 0.1f)]);
        timelines[19] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.CinematicContrast,
            [new ImageSpaceModifierFloatKey(0f, 3f)], [new ImageSpaceModifierFloatKey(0f, 0.2f)]);
        timelines[20] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.CinematicBrightness,
            [new ImageSpaceModifierFloatKey(0f, 4f)], [new ImageSpaceModifierFloatKey(0f, 0.3f)]);
        var modifier = new ImageSpaceModifierRecord { FormId = 0x100, Parameters = timelines };
        var weather = Weather(0x200, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var basis = GpuTonemapSettings.EngineExteriorDefaults with
        {
            ContrastAvgLum = 0.25f,
            Contrast = 0.5f,
            Brightness = 0.75f
        };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            basis, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [modifier.FormId] = modifier });

        Assert.Equal(0.6f, result.Settings.ContrastAvgLum, 6); // .25*2 + .1
        Assert.Equal(1.7f, result.Settings.Contrast, 6); // .5*3 + .2
        Assert.Equal(3.3f, result.Settings.Brightness, 6); // .75*4 + .3
    }

    [Fact]
    public void RecoveredHdrOrdinals_RouteEmissiveBrightScaleAndClamp_NotSkinDimmer()
    {
        var timelines = Enumerable.Range(0, 21)
            .Select(i => new ImageSpaceModifierParameterTimeline((ImageSpaceModifierParameter)i, [], []))
            .ToArray();
        // Slot 2 is SkinDimmer and is intentionally not a display-tonemap field. A zero sentinel here
        // must not overwrite BrightClamp (the old ordinal alias did exactly that).
        timelines[2] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.HdrSkinDimmer,
            [new ImageSpaceModifierFloatKey(0f, 0f)], [new ImageSpaceModifierFloatKey(0f, 0f)]);
        timelines[3] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.HdrEmissiveMult,
            [new ImageSpaceModifierFloatKey(0f, 2f)], [new ImageSpaceModifierFloatKey(0f, 1f)]);
        timelines[6] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.HdrBrightScale,
            [new ImageSpaceModifierFloatKey(0f, 3f)], [new ImageSpaceModifierFloatKey(0f, 2f)]);
        timelines[7] = new ImageSpaceModifierParameterTimeline(ImageSpaceModifierParameter.HdrBrightClamp,
            [new ImageSpaceModifierFloatKey(0f, 4f)], [new ImageSpaceModifierFloatKey(0f, 3f)]);
        var modifier = new ImageSpaceModifierRecord { FormId = 0x100, Parameters = timelines };
        var weather = Weather(0x200, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var basis = GpuTonemapSettings.EngineExteriorDefaults with
        {
            EmissiveMult = 1f,
            BrightScale = 2f,
            BrightClamp = 0.5f
        };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            basis, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [modifier.FormId] = modifier });

        Assert.Equal(3f, result.Settings.EmissiveMult, 6); // 1*2 + 1
        Assert.Equal(8f, result.Settings.BrightScale, 6); // 2*3 + 2
        Assert.Equal(5f, result.Settings.BrightClamp, 6); // .5*4 + 3, not slot-2 zero
    }

    [Fact]
    public void RecoveredSunlightDimmer_RoutesClassicSlot11ToDirectionalSceneScale()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.HdrSunlightDimmer,
            [new ImageSpaceModifierFloatKey(0f, 1.1f)], [new ImageSpaceModifierFloatKey(0f, 0f)]);
        var weather = Weather(0x200, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var basis = GpuTonemapSettings.EngineExteriorDefaults with { SunlightScale = 1.1f };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            basis, 12f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [modifier.FormId] = modifier });

        // Retail Wasteland contract: NVDefaultExterior 1.1 * NVWastelandIS 1.1 = 1.21.
        Assert.Equal(1.21f, result.Settings.SunlightScale, 6);
        Assert.Contains("scene(sun=1.21[1.1+0]", result.Telemetry, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, 5.75f, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 5.75f, true)]
    [InlineData(BethesdaGame.Fallout3, 20.25f, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, 20.25f, false)]
    public void ClassicImadWindowsIncludeTheHalfHourBeyondTheClimate(BethesdaGame game, float hour, bool rising)
    {
        var weather = Weather(1, 10, 11, 12, 13, 14, 15);
        var result = WeatherImageSpaceEvaluator.Evaluate(game, GpuTonemapSettings.EngineExteriorDefaults,
            hour, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());

        var twilight = rising ? WeatherImageSpaceBand.Sunrise : WeatherImageSpaceBand.Sunset;
        Assert.Equal(2, result.Contributions.Count);
        Assert.Equal(0.2f, Assert.Single(result.Contributions, c => c.Band == twilight).Weight, 6);
        Assert.Equal(0.8f, Assert.Single(result.Contributions, c => c.Band == WeatherImageSpaceBand.Night).Weight, 6);
    }

    [Fact]
    public void WeatherTransition_ProducesTwoBandsTimesTwoWeathers()
    {
        var current = Weather(1, 10, 11, 12, 13, 14, 15);
        var outgoing = Weather(2, 20, 21, 22, 23, 24, 25);

        // At 06:30 the 05:30–06:45 ramp is 80% sunrise. The current/outgoing weights are 0.6/0.4.
        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            6.5f, Timing, current, outgoing, 0.6f, new Dictionary<uint, ImageSpaceModifierRecord>());

        Assert.Equal(4, result.Contributions.Count);
        Assert.Equal(1f, result.Contributions.Sum(c => c.Weight), 6);
        Assert.Contains(result.Contributions, c => c.WeatherFormId == 1 && c.Band == WeatherImageSpaceBand.Sunrise
                                                                        && Math.Abs(c.Weight - 0.48f) < 1e-6f);
        Assert.Contains(result.Contributions, c => c.WeatherFormId == 1 && c.Band == WeatherImageSpaceBand.Night
                                                                        && Math.Abs(c.Weight - 0.12f) < 1e-6f);
        Assert.Contains(result.Contributions, c => c.WeatherFormId == 2 && c.Band == WeatherImageSpaceBand.Sunrise
                                                                        && Math.Abs(c.Weight - 0.32f) < 1e-6f);
        Assert.Contains(result.Contributions, c => c.WeatherFormId == 2 && c.Band == WeatherImageSpaceBand.Night
                                                                        && Math.Abs(c.Weight - 0.08f) < 1e-6f);
    }

    [Fact]
    public void DayPeaksAtNoon_HighNoonOccupiesShoulders_AndMidnightNeverIsSelected()
    {
        var weather = Weather(1, 10, 11, 12, 13, 14, 15);
        var noon = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            12f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());
        var morningShoulder = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            10f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());
        var afternoonShoulder = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            15f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());
        var sunsetBegin = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            18f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());
        var midnight = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            0f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());

        Assert.Single(noon.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Day, noon.Contributions[0].Band);
        Assert.Equal(11u, noon.Contributions[0].ModifierFormId);
        Assert.Contains(morningShoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.Day && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Contains(morningShoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.HighNoon && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Contains(afternoonShoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.Day && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Contains(afternoonShoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.HighNoon && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Single(sunsetBegin.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Day, sunsetBegin.Contributions[0].Band);
        Assert.Equal(11u, sunsetBegin.Contributions[0].ModifierFormId);
        Assert.Single(midnight.Contributions);
        Assert.Equal(13u, midnight.Contributions[0].ModifierFormId);
        Assert.DoesNotContain(midnight.Contributions, c => c.ModifierFormId == 15);
    }

    [Fact]
    public void AbsentHighNoon_FallsBackToDayInsteadOfNeutralModifier()
    {
        var weather = new WeatherRecord
        {
            FormId = 1,
            // FO3 authors only these four bands. HighNoon must remain absent (null), not an
            // authored zero FormID, so the classic daytime pivot retains the Day modifier.
            ImageSpaceModifiers = new WeatherTimeBands<uint>(10, 11, 12, 13)
        };

        var shoulder = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            GpuTonemapSettings.EngineExteriorDefaults,
            10f, Timing, weather, null, 1f, new Dictionary<uint, ImageSpaceModifierRecord>());

        Assert.Equal(2, shoulder.Contributions.Count);
        Assert.Contains(shoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.HighNoon && c.ModifierFormId == 11u);
        Assert.Contains(shoulder.Contributions,
            c => c.Band == WeatherImageSpaceBand.Day && c.ModifierFormId == 11u);
        Assert.Equal(1f, shoulder.Contributions.Sum(c => c.Weight), 6);
    }

    [Fact]
    public void AnimatableTimeline_InterpolatesIndependentlyAtElapsedTime()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.HdrBrightScale,
            [new ImageSpaceModifierFloatKey(0f, 1f), new ImageSpaceModifierFloatKey(1f, 3f)],
            [new ImageSpaceModifierFloatKey(0f, 0f), new ImageSpaceModifierFloatKey(1f, 4f)],
            true, 4f);
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var baseSettings = GpuTonemapSettings.EngineExteriorDefaults with { BrightScale = 2f };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            baseSettings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier },
            1f);

        // t=0.25: mult=1.5, add=1.0 => 2*1.5+1 = 4.
        Assert.Equal(4f, result.Settings.BrightScale, 6);
        Assert.Equal(0.25f, result.Contributions[0].TimelineTime!.Value, 6);
    }

    [Fact]
    public void AnimatableTimeline_WithUnknownElapsedClock_IsExplicitlyNeutral()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.HdrBrightScale,
                [new ImageSpaceModifierFloatKey(0f, 9f), new ImageSpaceModifierFloatKey(1f, 11f)],
                [new ImageSpaceModifierFloatKey(0f, 7f), new ImageSpaceModifierFloatKey(1f, 8f)],
                true, 4f) with
            {
                TintColorTimeline =
                [
                    new ImageSpaceModifierColorKey(0f, 1f, 0f, 0f, 0.25f),
                    new ImageSpaceModifierColorKey(1f, 0f, 1f, 0f, 0.75f)
                ]
            };
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var baseSettings = GpuTonemapSettings.EngineExteriorDefaults with
        {
            BrightScale = 2f,
            TintR = 0.2f,
            TintG = 0.3f,
            TintB = 0.4f,
            TintAmount = 0.5f
        };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            baseSettings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier });

        Assert.Equal(2f, result.Settings.BrightScale, 6);
        Assert.Equal(0.2f, result.Settings.TintR, 6);
        Assert.Equal(0.3f, result.Settings.TintG, 6);
        Assert.Equal(0.4f, result.Settings.TintB, 6);
        Assert.Equal(0.5f, result.Settings.TintAmount, 6);
        Assert.Null(result.Contributions[0].TimelineTime);
        Assert.Contains("[t=unknown]", result.Telemetry, StringComparison.Ordinal);
    }

    [Fact]
    public void AnimatableTimeline_WithUnknownElapsedClock_RetainsTimeInvariantScalarCurves()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.HdrBrightScale,
            [new ImageSpaceModifierFloatKey(0f, 3f)],
            [
                new ImageSpaceModifierFloatKey(0f, 4f), new ImageSpaceModifierFloatKey(0.4f, 4f),
                new ImageSpaceModifierFloatKey(1f, 4f)
            ],
            true, 4f);
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var baseSettings = GpuTonemapSettings.EngineExteriorDefaults with { BrightScale = 2f };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            baseSettings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier });

        // Both authored curves are independent of time: 2*3+4 = 10.
        Assert.Equal(10f, result.Settings.BrightScale, 6);
        Assert.Equal(new WeatherImageSpaceChannel(3f, 4f),
            result.Channels[ImageSpaceModifierParameter.HdrBrightScale]);
    }

    [Fact]
    public void AnimatableTimeline_WithUnknownElapsedClock_NeutralizesOnlyVaryingScalarComponent()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.HdrBrightScale,
            [new ImageSpaceModifierFloatKey(0f, 3f), new ImageSpaceModifierFloatKey(1f, 3f)],
            [new ImageSpaceModifierFloatKey(0f, 4f), new ImageSpaceModifierFloatKey(1f, 8f)],
            true, 4f);
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var baseSettings = GpuTonemapSettings.EngineExteriorDefaults with { BrightScale = 2f };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            baseSettings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier });

        // Multiply is provably 3 at every time; the varying add curve contributes neutral zero.
        Assert.Equal(6f, result.Settings.BrightScale, 6);
        Assert.Equal(new WeatherImageSpaceChannel(3f, 0f),
            result.Channels[ImageSpaceModifierParameter.HdrBrightScale]);
    }

    [Fact]
    public void AnimatableTimeline_WithUnknownElapsedClock_RetainsTimeInvariantTint()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.EyeAdaptSpeed, [], [],
                true, 4f) with
            {
                TintColorTimeline =
                [
                    new ImageSpaceModifierColorKey(0f, 1f, 0f, 0f, 0.5f),
                    new ImageSpaceModifierColorKey(1f, 1f, 0f, 0f, 0.5f)
                ]
            };
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var settings = GpuTonemapSettings.EngineExteriorDefaults with
        {
            TintR = 0f, TintG = 0f, TintB = 1f, TintAmount = 0.25f
        };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            settings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier });

        // Independent premultiplied oracle: ((red*.5) + (blue*.25)) / .75.
        Assert.Equal(2f / 3f, result.Settings.TintR, 6);
        Assert.Equal(0f, result.Settings.TintG, 6);
        Assert.Equal(1f / 3f, result.Settings.TintB, 6);
        Assert.Equal(0.5f, result.Settings.TintAmount, 6);
    }

    [Fact]
    public void Tint_ComposesLikeRecoveredManagerPremultiplyAndMaxAlpha()
    {
        var modifier = Modifier(0x100, ImageSpaceModifierParameter.EyeAdaptSpeed, [], []) with
        {
            TintColorTimeline = [new ImageSpaceModifierColorKey(0f, 1f, 0f, 0f, 0.5f)]
        };
        var weather = Weather(1, 0x100, 0x100, 0x100, 0x100, 0x100, 0);
        var settings = GpuTonemapSettings.EngineExteriorDefaults with
        {
            TintR = 0f, TintG = 0f, TintB = 1f, TintAmount = 0.25f
        };

        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            settings, 2f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord> { [0x100] = modifier });

        // Independent manager oracle: (base.rgb*.25 + weather.rgb*.5) / .75; alpha=max(.25,.5).
        Assert.Equal(2f / 3f, result.Settings.TintR, 6);
        Assert.Equal(0f, result.Settings.TintG, 6);
        Assert.Equal(1f / 3f, result.Settings.TintB, 6);
        Assert.Equal(0.5f, result.Settings.TintAmount, 6);
        Assert.Contains("bands=[", result.Telemetry, StringComparison.Ordinal);
    }

    [Fact]
    public void Tint_PremultipliesAggregateWeatherColorAfterBandAccumulation()
    {
        var sunrise = Modifier(0x101, ImageSpaceModifierParameter.EyeAdaptSpeed, [], []) with
        {
            TintColorTimeline = [new ImageSpaceModifierColorKey(0f, 1f, 0f, 0f, 1f)]
        };
        var night = Modifier(0x102, ImageSpaceModifierParameter.EyeAdaptSpeed, [], []) with
        {
            TintColorTimeline = [new ImageSpaceModifierColorKey(0f, 0f, 1f, 0f, 0.25f)]
        };
        var weather = Weather(1, 0x101, 0, 0, 0x102, 0, 0);
        var settings = GpuTonemapSettings.EngineExteriorDefaults with
        {
            TintR = 0f, TintG = 0f, TintB = 1f, TintAmount = 0.25f
        };

        // At 06:07:30 Sunrise and Night each have weight 0.5. ApplyWeather first accumulates raw
        // weather RGBA=(.5,.5,0,.625), then the manager premultiplies that aggregate once:
        // weather=(.3125,.3125,0), base=(0,0,.25), denominator=.875.
        var result = WeatherImageSpaceEvaluator.Evaluate(BethesdaGame.FalloutNewVegas,
            settings, 6.125f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceModifierRecord>
            {
                [sunrise.FormId] = sunrise,
                [night.FormId] = night
            });

        Assert.Equal(5f / 14f, result.Settings.TintR, 6);
        Assert.Equal(5f / 14f, result.Settings.TintG, 6);
        Assert.Equal(2f / 7f, result.Settings.TintB, 6);
        Assert.Equal(0.625f, result.Settings.TintAmount, 6);
    }

    [Fact]
    public void ScalarSampler_ClampsAndLinearlyInterpolatesWithoutProductionExpectedValues()
    {
        ImageSpaceModifierFloatKey[] keys = [new(0f, 2f), new(0.5f, 4f), new(1f, 10f)];
        Assert.Equal(2f, WeatherImageSpaceEvaluator.Sample(keys, -1f, 99f));
        Assert.Equal(3f, WeatherImageSpaceEvaluator.Sample(keys, 0.25f, 99f), 6);
        Assert.Equal(7f, WeatherImageSpaceEvaluator.Sample(keys, 0.75f, 99f), 6);
        Assert.Equal(10f, WeatherImageSpaceEvaluator.Sample(keys, 2f, 99f));
        Assert.Equal(99f, WeatherImageSpaceEvaluator.Sample([], 0.5f, 99f));
    }

    [Fact]
    public void ModernEightBandSchedule_BlendsAdjacentAuthoredImageSpaces()
    {
        var weather = new WeatherRecord
        {
            FormId = 0x200,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(10, 11, 12, 13)
            {
                EarlySunrise = 14,
                LateSunrise = 15,
                EarlySunset = 16,
                LateSunset = 17
            }
        };
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        var basis = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4);

        // Sunrise window 6..8 is split into four equal segments. 06:25 is halfway Night(13)
        // -> EarlySunrise(14), so the recovered WeightedAdd result is 13.5.
        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 6.25f, Timing, weather, null, 1f, spaces, BethesdaGame.Unknown);

        Assert.Equal(2, result.Contributions.Count);
        Assert.Equal(13.5f, result.Settings.SunlightScale, 6);
        Assert.Contains(result.Contributions, c => c.Band == WeatherImageSpaceBand.Night
                                                   && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Contains(result.Contributions, c => c.Band == WeatherImageSpaceBand.EarlySunrise
                                                   && Math.Abs(c.Weight - 0.5f) < 1e-6f);
        Assert.Contains("retained-only", result.Telemetry, StringComparison.Ordinal);
    }

    [Fact]
    public void ModernFourBandSchedule_DoesNotInventHighNoon()
    {
        var weather = new WeatherRecord
        {
            FormId = 0x200,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(10, 11, 12, 13)
        };
        var spaces = Enumerable.Range(10, 4).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4),
            12f, Timing, weather, null, 1f, spaces, BethesdaGame.Unknown);

        Assert.Single(result.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Day, result.Contributions[0].Band);
        Assert.Equal(11u, result.Contributions[0].ModifierFormId);
        Assert.DoesNotContain(result.Contributions, c => c.Band == WeatherImageSpaceBand.HighNoon);
    }

    [Fact]
    public void ModernEvaluation_IsSemanticAndPreservesGammaAcesDisplayMode()
    {
        var weather = new WeatherRecord
        {
            FormId = 0x200,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(10, 11, 12, 13)
        };
        var day = new ImageSpaceRecord
        {
            FormId = 11,
            ModernHdr = new ImageSpaceModernHdr
            {
                Family = ImageSpaceModernFamily.Skyrim,
                EyeAdaptSpeed = 45f,
                BloomBlurRadius = 7f,
                BloomThreshold = 0.65f,
                BloomScale = 4f,
                ReceiveBloomThreshold = 0.625f,
                White = 1f,
                SunlightScale = 2.7f,
                SkyScale = 0.235f,
                EyeAdaptStrength = 5f
            },
            Cinematic = new ImageSpaceCinematic
            {
                Saturation = 0.8f,
                Brightness = 1.035f,
                Contrast = 1.25f
            },
            Tint = new ImageSpaceTint
            {
                Amount = 0.42f,
                Red = 0.894118f,
                Green = 0.839216f,
                Blue = 0.772549f
            }
        };
        var basis = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with
        {
            Mode = GpuTonemapMode.GammaAces
        };

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 12f, Timing, weather, null, 1f,
            new Dictionary<uint, ImageSpaceRecord> { [day.FormId] = day }, BethesdaGame.Skyrim);

        Assert.Equal(GpuTonemapMode.GammaAces, result.Settings.Mode);
        Assert.Equal(ImageSpaceModernFamily.Skyrim, result.Settings.ModernFamily);
        Assert.Equal(2.7f, result.Settings.SunlightScale);
        Assert.Equal(0.235f, result.Settings.SkyScale);
        Assert.Equal(0.8f, result.Settings.Saturation);
        Assert.Equal(1.035f, result.Settings.Brightness);
        Assert.Equal(1.25f, result.Settings.Contrast);
        Assert.Single(result.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Day, result.Contributions[0].Band);
    }

    [Fact]
    public void ModernChannelMapping_UsesFamilySpecificOrdinalsWithoutClassicAliases()
    {
        var channels = Enumerable.Range(0, 21).ToDictionary(
            i => (ImageSpaceModifierParameter)i, _ => new WeatherImageSpaceChannel(1f, 0f));
        channels[ImageSpaceModifierParameter.HdrBlurRadius] = new WeatherImageSpaceChannel(2f, 1f);
        channels[ImageSpaceModifierParameter.HdrTargetLum] = new WeatherImageSpaceChannel(3f, 2f);
        channels[ImageSpaceModifierParameter.HdrLumRampNoTex] = new WeatherImageSpaceChannel(4f, 3f);

        var fo4 = WeatherImageSpaceEvaluator.ApplyModernChannels(
            GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
            {
                TonemapE = 5f, AutoExposureMax = 7f, MiddleGray = 11f
            }, channels);
        Assert.Equal(11f, fo4.TonemapE); // 5*2+1
        Assert.Equal(23f, fo4.AutoExposureMax); // 7*3+2
        Assert.Equal(47f, fo4.MiddleGray); // 11*4+3

        var skyrim = WeatherImageSpaceEvaluator.ApplyModernChannels(
            GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with
            {
                BlurRadius = 5f, ReceiveBloomThreshold = 7f, EyeAdaptStrength = 11f
            }, channels);
        Assert.Equal(11f, skyrim.BlurRadius);
        Assert.Equal(23f, skyrim.ReceiveBloomThreshold);
        Assert.Equal(47f, skyrim.EyeAdaptStrength);
    }

    /// <summary>
    ///     FO4-NIGHT R9 (C11 rule, K1): Fallout 4's IMGS bands run over the color windows widened by the load order's
    ///     fDaytimeColorExtension. CommonwealthClear's climate 5/9/17/21 h with Fallout4.esm's 2.0 gives the first
    ///     column of design/vectors.txt's schedule table (each band's id value here equals its IMGS id, so the
    ///     blended SunlightScale names the bands and weights). Near misses on the same hours: no GMST (the exe's 0.5)
    ///     and Skyrim's unwidened schedule (HEAD's, byte-identical).
    /// </summary>
    [Theory]
    [InlineData(1f, 13f, 13f, 13f)]
    [InlineData(3f, 13f, 13f, 13f)]
    [InlineData(4.5f, 14f, 13f, 13f)]
    [InlineData(5.625f, 11f, 14f, 13.625f)]
    [InlineData(6f, 10f, 12.6667f, 14f)]
    [InlineData(6.75f, 12.5f, 10f, 11f)]
    [InlineData(7.5f, 15f, 13.3333f, 12.5f)]
    [InlineData(7.875f, 14f, 15f, 14.375f)]
    [InlineData(9f, 11f, 11f, 11f)]
    [InlineData(18.125f, 14.75f, 16f, 15.5f)]
    [InlineData(18.5f, 16f, 14.6667f, 14f)]
    [InlineData(19.25f, 14f, 12f, 13.25f)]
    [InlineData(20f, 12f, 15.3333f, 17f)]
    [InlineData(20.375f, 13.25f, 17f, 15.5f)]
    [InlineData(21.5f, 17f, 13f, 13f)]
    [InlineData(23f, 13f, 13f, 13f)]
    public void ModernSchedule_Fallout4WidensByTheGmst(
        float hour, float fallout4Gmst, float fallout4ExeDefault, float skyrimAuthored)
    {
        var timing = new AtmosphereState.ClimateTiming(5f, 9f, 17f, 21f) { DaytimeColorExtensionHours = 2f };
        var weather = EightBandWeather(10, 11, 12, 13);
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        var basis = GpuTonemapSettings.Fallout4EngineDefaults;

        var gmst = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, hour, timing, weather, null, 1f, spaces, BethesdaGame.Fallout4);
        var exeDefault = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, hour, timing with { DaytimeColorExtensionHours = null }, weather, null, 1f, spaces,
            BethesdaGame.Fallout4);
        var skyrim = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, hour, timing, weather, null, 1f, spaces, BethesdaGame.Skyrim);

        Assert.Equal(fallout4Gmst, gmst.Settings.SunlightScale, 4);
        Assert.Equal(fallout4ExeDefault, exeDefault.Settings.SunlightScale, 4);
        Assert.Equal(skyrimAuthored, skyrim.Settings.SunlightScale, 4);
    }

    /// <summary>
    ///     FO4-NIGHT C9: TESWeather::GetImageSpace falls back to DefaultImageSpace 0x167 when a band's IMSP is 0 or
    ///     names no held record. A zero enters the weather blend with its authored value.
    /// </summary>
    [Fact]
    public void ModernSchedule_Fallout4MissingBandUsesDefaultImageSpace()
    {
        var timing = new AtmosphereState.ClimateTiming(5f, 9f, 17f, 21f) { DaytimeColorExtensionHours = 2f };
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        spaces[0x167] = DefaultImageSpace167();
        var basis = GpuTonemapSettings.Fallout4EngineDefaults with { EyeAdaptSpeed = 9f };
        var nightMissing = EightBandWeather(10, 11, 12, 0);

        var fallback = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, nightMissing, null, 1f, spaces, BethesdaGame.Fallout4);
        var contribution = Assert.Single(fallback.Contributions);
        Assert.Equal(WeatherImageSpaceBand.Night, contribution.Band);
        Assert.Equal(0x167u, contribution.ModifierFormId);
        Assert.Equal(2f, fallback.Settings.EyeAdaptSpeed);
        Assert.Equal(5f, fallback.Settings.AutoExposureMax);
        Assert.Equal(0f, fallback.Settings.SkyScale);
        Assert.Equal(0f, spaces[0x167].ModernHdr!.SkyScale);

        var unresolved = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, EightBandWeather(10, 11, 12, 0xDEAD), null, 1f, spaces, BethesdaGame.Fallout4);
        Assert.Equal(0x167u, Assert.Single(unresolved.Contributions).ModifierFormId);

        var withoutDefault = spaces.Where(static p => p.Key != 0x167).ToDictionary(static p => p.Key, static p => p.Value);
        var bare = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, nightMissing, null, 1f, withoutDefault, BethesdaGame.Fallout4);
        Assert.Equal(0u, Assert.Single(bare.Contributions).ModifierFormId);
        Assert.Equal(9f, bare.Settings.EyeAdaptSpeed);

        var skyrim = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, nightMissing, null, 1f, spaces, BethesdaGame.Skyrim);
        Assert.Equal(0u, Assert.Single(skyrim.Contributions).ModifierFormId);
        Assert.Equal(9f, skyrim.Settings.EyeAdaptSpeed);

        var marshOvercast = EightBandWeather(0, 0, 0, 0, early: 0, late: 0, formId: 0x0010F781);
        foreach (var hour in new[] { 1f, 6.75f, 12f, 19.25f })
        {
            var evaluation = WeatherImageSpaceEvaluator.EvaluateModern(
                basis, hour, timing, marshOvercast, null, 1f, spaces, BethesdaGame.Fallout4);
            Assert.All(evaluation.Contributions, static c => Assert.Equal(0x167u, c.ModifierFormId));
            Assert.Equal(0f, evaluation.Settings.SkyScale, 6);
        }

        var authored = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, EightBandWeather(10, 11, 12, 0x167), null, 1f, spaces, BethesdaGame.Fallout4);
        Assert.Equal(0x167u, Assert.Single(authored.Contributions).ModifierFormId);
        Assert.Equal(0f, authored.Settings.SkyScale);

        // An explicitly referenced night IMGS also carries zero into the blend.
        var clearNight = ModernSpace(0x2330D, 3f);
        spaces[0x2330D] = clearNight with { ModernHdr = clearNight.ModernHdr! with { SkyScale = 0f } };
        var authoredNight = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, EightBandWeather(10, 11, 12, 0x2330D), null, 1f, spaces, BethesdaGame.Fallout4);
        Assert.Equal(0x2330Du, Assert.Single(authoredNight.Contributions).ModifierFormId);
        Assert.Equal(0f, authoredNight.Settings.SkyScale);
        Assert.Equal(3f, authoredNight.Settings.EyeAdaptSpeed);

        // A weather transition at night, half and half with an outgoing weather whose Night band is 0x10 (SkyScale
        // 16) gives a raw scale of 8.
        var transition = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, EightBandWeather(10, 11, 12, 0x2330D), EightBandWeather(10, 11, 12, 0x10,
                formId: 0x201), 0.5f, spaces, BethesdaGame.Fallout4);
        Assert.Equal(2, transition.Contributions.Count);
        Assert.Equal(8f, transition.Settings.SkyScale, 4);

        // Skyrim keeps the authored 0 (its SkyScale is an additive bias).
        var skyrimAuthored = WeatherImageSpaceEvaluator.EvaluateModern(
            basis, 1f, timing, EightBandWeather(10, 11, 12, 0x2330D), null, 1f, spaces, BethesdaGame.Skyrim);
        Assert.Equal(0f, skyrimAuthored.Settings.SkyScale);
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6: Sky::UpdateHDRValues fills the four color-table slots in contribution order, current weather
    ///     band A (w_A x T), band B (w_B x T), then the outgoing weather's bands ((1 - T) x w_A, (1 - T) x w_B), each with
    ///     its weight as computed. At 06:36 in a 6/8/18/20 climate with no color extension the four-band schedule gives
    ///     Sunrise 0.6 and Night 0.4; at T = 0.75 the slots are 0.45, 0.3, 0.15 and 0.1 (float32: 0x3EE66664, 0x3E99999C,
    ///     0x3E199998, 0x3DCCCCD0). Near miss: HEAD's dominant pick, one table with weight 1 (the current Sunrise band's
    ///     name only). The weather telemetry's table list stays HEAD's text.
    /// </summary>
    [Fact]
    public void ModernLutSlots_Fallout4FillsFourSlotsInTheGamesOrder()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.75f, spaces, BethesdaGame.Fallout4);

        var luts = Assert.NotNull(result.Settings.Fallout4Luts);
        Assert.Equal("textures\\lut10.dds", luts.Path0);
        Assert.Equal(0.45f, luts.Weight0, 6);
        Assert.Equal("textures\\lut13.dds", luts.Path1);
        Assert.Equal(0.3f, luts.Weight1, 6);
        Assert.Equal("textures\\lut14.dds", luts.Path2);
        Assert.Equal(0.15f, luts.Weight2, 6);
        Assert.Equal("textures\\lut17.dds", luts.Path3);
        Assert.Equal(0.1f, luts.Weight3, 6);
        Assert.Equal(4, result.Contributions.Count);
        for (var slot = 0; slot < Fallout4LutBlend.SlotCount; slot++)
        {
            // Exactly the WeightedAdd weight of the slot's contribution: no renormalization.
            Assert.Equal(result.Contributions[slot].Weight, luts.WeightAt(slot));
        }

        Assert.NotEqual(Fallout4LutBlend.Single("textures\\lut10.dds"), luts);
        Assert.Contains(
            "luts=[textures\\lut10.dds@0.45,textures\\lut13.dds@0.3,textures\\lut14.dds@0.15,textures\\lut17.dds@0.1]" +
            "(retained-only)",
            result.Telemetry, StringComparison.Ordinal);
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6: the slot order is the contribution order, not the weight order. Early in a transition
    ///     (T = 0.25) the current weather's bands come first with the smaller weights: (lut10, 0.15), (lut13, 0.1),
    ///     (lut14, 0.45), (lut17, 0.3) (float32 0x3E199998, 0x3DCCCCD0, 0x3EE66664, 0x3E99999C: fix_vectors.out.txt,
    ///     section BS-1). Near miss: the slots sorted by descending weight (HEAD's dominant pick sorted so), which gives
    ///     lut14, lut17, lut10, lut13.
    /// </summary>
    [Fact]
    public void ModernLutSlots_KeepTheGamesOrderWhenItIsNotTheWeightOrder()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.25f, spaces, BethesdaGame.Fallout4);

        Assert.Equal(4, result.Contributions.Count);
        var luts = Assert.NotNull(result.Settings.Fallout4Luts);
        Assert.Equal("textures\\lut10.dds", luts.Path0);
        Assert.Equal(0x3E199998u, BitConverter.SingleToUInt32Bits(luts.Weight0));
        Assert.Equal("textures\\lut13.dds", luts.Path1);
        Assert.Equal(0x3DCCCCD0u, BitConverter.SingleToUInt32Bits(luts.Weight1));
        Assert.Equal("textures\\lut14.dds", luts.Path2);
        Assert.Equal(0x3EE66664u, BitConverter.SingleToUInt32Bits(luts.Weight2));
        Assert.Equal("textures\\lut17.dds", luts.Path3);
        Assert.Equal(0x3E99999Cu, BitConverter.SingleToUInt32Bits(luts.Weight3));
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6 and L10: a band whose IMSP is 0 takes DefaultImageSpace 0x167, which names no table, so its
    ///     slot is empty and keeps its weight (0.4 beside the Sunrise band's 0.6; the identity table draws with it). Near
    ///     misses: dropping the empty slot and renormalizing (one table with weight 1, HEAD's dominant pick too) and
    ///     dropping it without renormalizing (slot 1 weight 0).
    /// </summary>
    [Fact]
    public void ModernLutSlots_ABandWithoutATableKeepsAnEmptySlotWithItsWeight()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        spaces[0x167] = DefaultImageSpace167();

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 0),
            null, 1f, spaces, BethesdaGame.Fallout4);

        Assert.Equal(2, result.Contributions.Count);
        Assert.Equal(0x167u, result.Contributions[1].ModifierFormId);
        var luts = Assert.NotNull(result.Settings.Fallout4Luts);
        Assert.Equal("textures\\lut10.dds", luts.Path0);
        Assert.Equal(0.6f, luts.Weight0, 6);
        Assert.Null(luts.Path1);
        Assert.Equal(0.4f, luts.Weight1, 6);
        Assert.Null(luts.Path2);
        Assert.Equal(0f, luts.Weight2);
        Assert.Null(luts.Path3);
        Assert.Equal(0f, luts.Weight3);
        Assert.NotEqual(Fallout4LutBlend.Single("textures\\lut10.dds"), luts);
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6: an empty slot in the middle keeps its place. The current weather of the test above (its Night
    ///     band takes 0x167, which names no table) in a transition with a four-band outgoing weather at T = 0.75 gives
    ///     (lut10, 0.45), (empty, 0.3), (lut14, 0.15), (lut17, 0.1): an empty slot followed by named ones. Near misses:
    ///     compacting the named tables first ((lut10, lut14, lut17, empty)) and removing the empty slot.
    /// </summary>
    [Fact]
    public void ModernLutSlots_AnEmptySlotBeforeNamedOnesKeepsItsPlace()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        spaces[0x167] = DefaultImageSpace167();

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 0),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.75f, spaces, BethesdaGame.Fallout4);

        Assert.Equal(4, result.Contributions.Count);
        Assert.Equal(0x167u, result.Contributions[1].ModifierFormId);
        var luts = Assert.NotNull(result.Settings.Fallout4Luts);
        Assert.Equal("textures\\lut10.dds", luts.Path0);
        Assert.Equal(0.45f, luts.Weight0, 6);
        Assert.Null(luts.Path1);
        Assert.Equal(0.3f, luts.Weight1, 6);
        Assert.Equal("textures\\lut14.dds", luts.Path2);
        Assert.Equal(0.15f, luts.Weight2, 6);
        Assert.Equal("textures\\lut17.dds", luts.Path3);
        Assert.Equal(0.1f, luts.Weight3, 6);
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6, nothing renormalizes: a current weather with no image spaces adds no contribution, so in a
    ///     transition at T = 0.75 only the outgoing weather's bands fill slots, (lut14, 0.15) and (lut17, 0.1), and the two
    ///     unused slots are empty with weight 0 (the weights sum to 0.25, not 1). Near miss: dividing each slot by the sum
    ///     (0.6 and 0.4). The missing contribution of a weather without IMSP is BMT's list, not L6 (L6 gives its bands
    ///     0x167, empty slots of weights 0.45 and 0.3): see FillFallout4LutSlots, departure (a), open for S3 or RD-1.
    /// </summary>
    [Fact]
    public void ModernLutSlots_WeightsBelowOneAreNotRenormalized()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var result = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, new WeatherRecord { FormId = 0x200 },
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.75f, spaces, BethesdaGame.Fallout4);

        Assert.Equal(2, result.Contributions.Count);
        var luts = Assert.NotNull(result.Settings.Fallout4Luts);
        Assert.Equal("textures\\lut14.dds", luts.Path0);
        Assert.Equal(0.15f, luts.Weight0, 6);
        Assert.Equal("textures\\lut17.dds", luts.Path1);
        Assert.Equal(0.1f, luts.Weight1, 6);
        Assert.Null(luts.Path2);
        Assert.Equal(0f, luts.Weight2);
        Assert.Null(luts.Path3);
        Assert.Equal(0f, luts.Weight3);
    }

    /// <summary>
    ///     FO4-IMGSPACE2 L6: one weather at T = 1 fills two slots (Sunrise 0.6, Night 0.4) and leaves two empty with weight
    ///     0. An outgoing weather at T = 1 has weight 0 and adds no slot. Near misses: HEAD's dominant pick (one table
    ///     with weight 1) and an outgoing weather's names written into slots 2 and 3 with weight 0.
    /// </summary>
    [Fact]
    public void ModernLutSlots_OneWeatherFillsTwoSlots()
    {
        var spaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var single = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            null, 1f, spaces, BethesdaGame.Fallout4);
        var settled = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 1f, spaces, BethesdaGame.Fallout4);

        foreach (var result in new[] { single, settled })
        {
            var luts = Assert.NotNull(result.Settings.Fallout4Luts);
            Assert.Equal("textures\\lut10.dds", luts.Path0);
            Assert.Equal(0.6f, luts.Weight0, 6);
            Assert.Equal("textures\\lut13.dds", luts.Path1);
            Assert.Equal(0.4f, luts.Weight1, 6);
            Assert.Null(luts.Path2);
            Assert.Equal(0f, luts.Weight2);
            Assert.Null(luts.Path3);
            Assert.Equal(0f, luts.Weight3);
            Assert.NotEqual(Fallout4LutBlend.Single("textures\\lut10.dds"), luts);
        }

        Assert.Equal(single.Settings, settled.Settings);
    }

    /// <summary>
    ///     The settings stay value-compared with the slots in them: two evaluations of the same inputs, whose image spaces
    ///     carry equal names in different string instances, give equal settings. Near miss: a blend compared by
    ///     reference (an array of slots, or a class) makes them unequal.
    /// </summary>
    [Fact]
    public void ModernLutSlots_TwoEvaluationsOfTheSameInputsAreEqual()
    {
        var firstSpaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));
        var secondSpaces = Enumerable.Range(10, 8).ToDictionary(i => (uint)i, i => ModernSpace((uint)i, i));

        var first = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.75f, firstSpaces, BethesdaGame.Fallout4);
        var second = WeatherImageSpaceEvaluator.EvaluateModern(
            GpuTonemapSettings.Fallout4EngineDefaults, 6.6f, NoExtensionTiming, FourBandWeather(10, 11, 12, 13),
            FourBandWeather(14, 15, 16, 17, formId: 0x201), 0.75f, secondSpaces, BethesdaGame.Fallout4);

        Assert.NotSame(first.Settings.Fallout4Luts?.Path0, second.Settings.Fallout4Luts?.Path0);
        Assert.Equal(first.Settings.Fallout4Luts, second.Settings.Fallout4Luts);
        Assert.Equal(first.Settings, second.Settings);
    }

    /// <summary>A 6/8/18/20 climate with no color-window extension (Fallout 4 reads the GMST value 0 as authored).</summary>
    private static readonly AtmosphereState.ClimateTiming NoExtensionTiming =
        new(6f, 8f, 18f, 20f) { DaytimeColorExtensionHours = 0f };

    private static WeatherRecord FourBandWeather(uint sunrise, uint day, uint sunset, uint night, uint formId = 0x200)
    {
        return new WeatherRecord
        {
            FormId = formId,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(sunrise, day, sunset, night)
        };
    }

    private static WeatherRecord EightBandWeather(
        uint sunrise, uint day, uint sunset, uint night, uint? early = null, uint? late = null, uint formId = 0x200)
    {
        return new WeatherRecord
        {
            FormId = formId,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(sunrise, day, sunset, night)
            {
                EarlySunrise = early ?? 14,
                LateSunrise = late ?? 15,
                EarlySunset = early ?? 16,
                LateSunset = late ?? 17
            }
        };
    }

    /// <summary>Fallout4.esm's DefaultImageSpace 0x167 (VERDICT C3 by hand): HNAM 2, 0.02, 0.33, 0.1, 5, 1, 1, 0, 0.18.</summary>
    private static ImageSpaceRecord DefaultImageSpace167()
    {
        return new ImageSpaceRecord
        {
            FormId = 0x167,
            EditorId = "DefaultImageSpace",
            ModernHdr = new ImageSpaceModernHdr
            {
                Family = ImageSpaceModernFamily.Fallout4,
                EyeAdaptSpeed = 2f,
                TonemapE = 0.02f,
                BloomThreshold = 0.33f,
                BloomScale = 0.1f,
                AutoExposureMax = 5f,
                AutoExposureMin = 1f,
                SunlightScale = 1f,
                SkyScale = 0f,
                MiddleGray = 0.18f
            },
            Cinematic = new ImageSpaceCinematic { Saturation = 1f, Brightness = 1f, Contrast = 1f },
            Tint = new ImageSpaceTint { Amount = 0f, Red = 1f, Green = 1f, Blue = 1f }
        };
    }

    private static ImageSpaceRecord ModernSpace(uint formId, float value)
    {
        return new ImageSpaceRecord
        {
            FormId = formId,
            ModernHdr = new ImageSpaceModernHdr
            {
                Family = ImageSpaceModernFamily.Fallout4,
                EyeAdaptSpeed = value,
                TonemapE = value,
                BloomThreshold = value,
                BloomScale = value,
                AutoExposureMax = value,
                AutoExposureMin = value,
                SunlightScale = value,
                SkyScale = value,
                MiddleGray = value
            },
            Cinematic = new ImageSpaceCinematic { Saturation = value, Brightness = value, Contrast = value },
            Tint = new ImageSpaceTint { Amount = value, Red = value, Green = value, Blue = value },
            LutTexturePath = $"textures\\lut{formId}.dds"
        };
    }

    private static WeatherRecord Weather(
        uint formId, uint sunrise, uint day, uint sunset, uint night, uint highNoon, uint midnight)
    {
        return new WeatherRecord
        {
            FormId = formId,
            ImageSpaceModifiers = new WeatherTimeBands<uint>(sunrise, day, sunset, night)
            {
                HighNoon = highNoon,
                Midnight = midnight
            }
        };
    }

    private static ImageSpaceModifierRecord Modifier(
        uint formId,
        ImageSpaceModifierParameter parameter,
        IReadOnlyList<ImageSpaceModifierFloatKey> multiply,
        IReadOnlyList<ImageSpaceModifierFloatKey> add,
        bool animatable = false,
        float duration = 1f)
    {
        var timelines = Enumerable.Range(0, 21)
            .Select(i => new ImageSpaceModifierParameterTimeline((ImageSpaceModifierParameter)i, [], []))
            .ToArray();
        timelines[(int)parameter] = new ImageSpaceModifierParameterTimeline(parameter, multiply, add);
        return new ImageSpaceModifierRecord
        {
            FormId = formId,
            Data = new ImageSpaceModifierData { AnimatableFlag = animatable ? 1u : 0u, Duration = duration },
            Parameters = timelines
        };
    }
}
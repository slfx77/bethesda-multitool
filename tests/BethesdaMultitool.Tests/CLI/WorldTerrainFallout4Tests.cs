// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>FO4 terrain capture uses the live viewer's authored clock, weather grade and lighting inputs.</summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class WorldTerrainFallout4Tests
{
    /// <summary>The authored two-hour extension selects the early/late bands, rather than the executable's half hour.</summary>
    [Theory]
    [InlineData(4.5f, 0x504u)]
    [InlineData(21.5f, 0x507u)]
    [InlineData(12f, 0x501u)]
    [InlineData(0f, 0x503u)]
    public void AutomaticUsesAuthoredHourAndModernImageSpaceBands(float hour, uint expectedImageSpace)
    {
        var context = Context() with { GameHour = hour };
        var result = Resolve(context);
        var contribution = Assert.Single(Assert.IsType<WeatherImageSpaceEvaluation>(result.WeatherEvaluation).Contributions);
        Assert.Equal(expectedImageSpace, contribution.ModifierFormId);
        Assert.Equal(1f, contribution.Weight);
        Assert.Equal(0x400u, contribution.WeatherFormId);
        Assert.Equal(0f, contribution.TimelineTime);
        Assert.Equal(GpuTonemapMode.EngineFallout4, result.Settings.Mode);
        Assert.Equal((float)(expectedImageSpace - 0x500u + 1u), result.Settings.SunlightScale);
        Assert.Equal(0x300u, result.ClimateFormId);
        Assert.Equal(0x400u, result.WeatherFormId);
        Assert.Equal(2f, context.ResolveClimateTiming(context.Climates[0]).DaytimeColorExtensionHours);
    }

    /// <summary>An absent or non-finite extension follows the existing profile fallback, without changing the system clock.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrNonFiniteExtensionKeepsViewerFallback(bool malformed)
    {
        var context = Context() with
        {
            GameHour = 21.5f,
            GameSettings = malformed ? [new GameSettingRecord { EditorId = "fDaytimeColorExtension", FloatValue = float.NaN }] : []
        };
        var result = Resolve(context);
        Assert.Equal(0x503u, Assert.Single(result.WeatherEvaluation!.Contributions).ModifierFormId);
    }

    /// <summary>Explicit IMGS is atomic; None retains the command's neutral default, the plain clamp, and needs no weather records.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("SyntheticBase")]
    public void ExplicitAndNoneDoNotApplyAutomaticWeather(string selector)
    {
        var context = Context() with { Selector = selector, GameHour = 21.5f, Climates = [], Weathers = [] };
        var result = Resolve(context);
        Assert.Null(result.WeatherEvaluation);
        Assert.Equal("not-requested", result.WeatherSource);
        if (selector == "none")
        {
            Assert.Equal(GpuTonemapSettings.ClampDefaults, result.Settings);
        }
        else
        {
            Assert.Equal("explicit", result.Source);
            Assert.Equal(0x200u, result.FormId);
            Assert.Equal(GpuTonemapMode.EngineFallout4, result.Settings.Mode);
            Assert.Equal(0.25f, result.Settings.SunlightScale);
        }
    }

    /// <summary>A missing selected weather band uses the measured DefaultImageSpace reference, not an IMAD or guessed value.</summary>
    [Fact]
    public void MissingBandUsesRetainedFallout4DefaultImageSpace()
    {
        var context = Context() with { GameHour = 0f };
        context = context with { ImageSpaces = context.ImageSpaces.Where(image => image.FormId != 0x503u).ToArray() };
        var result = Resolve(context);
        Assert.Equal(0x167u, Assert.Single(result.WeatherEvaluation!.Contributions).ModifierFormId);
        Assert.Equal(0.75f, result.Settings.SunlightScale);
    }

    /// <summary>Unknown or malformed selected HDR data cannot silently publish a base-only weather grade.</summary>
    [Theory]
    [InlineData("missing-band-and-fallback")]
    [InlineData("missing-hdr")]
    [InlineData("wrong-family")]
    [InlineData("duplicate")]
    public void AutomaticRefusesUnresolvedSelectedHdr(string problem)
    {
        var context = Context() with { GameHour = 0f };
        var night = context.ImageSpaces.Single(image => image.FormId == 0x503u);
        context = context with
        {
            ImageSpaces = problem switch
            {
                "missing-band-and-fallback" => context.ImageSpaces.Where(image => image.FormId is not (0x503u or 0x167u)).ToArray(),
                "missing-hdr" => context.ImageSpaces.Select(image => image.FormId == 0x503u ? image with { ModernHdr = null } : image).ToArray(),
                "wrong-family" => context.ImageSpaces.Select(image => image.FormId == 0x503u
                    ? image with { ModernHdr = image.ModernHdr! with { Family = ImageSpaceModernFamily.Skyrim } } : image).ToArray(),
                "duplicate" => [.. context.ImageSpaces, night],
                _ => throw new ArgumentOutOfRangeException(nameof(problem))
            }
        };
        Assert.Throws<InvalidDataException>(() => Resolve(context));
    }

    /// <summary>Lighting and grading share the same selected WTHR, authored climate extension and case-insensitive GMSTs.</summary>
    [Fact]
    public void LightingAndGradeUseOneExplicitWeatherAndAuthoredClock()
    {
        var context = Context() with { GameHour = 21.5f, WeatherSelector = "OtherWeather" };
        var other = context.Weathers[0] with { FormId = 0x401u, EditorId = "OtherWeather" };
        context = context with { Weathers = [.. context.Weathers, other] };
        var grade = Resolve(context);
        var lighting = WorldAtmosphereCaptureContext.Create(context, context.GameHour, context.GameSettings);
        var expected = AtmosphereState.ResolveWeatherTransition(context.GameHour, other, null, 1f,
            context.ResolveClimateTiming(context.Climates[0]), true, BethesdaGame.Fallout4, 600f, -325f, 0.15f, null);
        Assert.Equal(expected, lighting.Resolve());
        Assert.Equal(0x401u, grade.WeatherFormId);
        Assert.Equal(grade.WeatherFormId, lighting.WeatherFormId);
        Assert.Equal(grade.WeatherSource, lighting.WeatherSource);
        Assert.Equal(2f, lighting.Climate.DaytimeColorExtensionHours);
        Assert.Equal(MathF.Pow(grade.Settings.SunlightScale, 1f / 2.2f),
                lighting.ResolveSunlightScale(grade), precision: 6);
    }

    /// <summary>Selected record absence remains an error; the source is never replaced by a synthetic climate or weather.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AutomaticRefusesMissingAuthoredClimateOrWeather(bool climateMissing)
    {
        var context = Context();
        context = climateMissing ? context with { Climates = [] } : context with { Weathers = [] };
        Assert.Throws<InvalidDataException>(() => Resolve(context));
        Assert.Throws<InvalidDataException>(() => WorldAtmosphereCaptureContext.Create(context, 12f, context.GameSettings));
    }

    private static WorldTerrainImageSpace Resolve(WorldTerrainImageSpaceContext context) =>
        context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);

    private static WorldTerrainImageSpaceContext Context()
    {
        var world = new WorldspaceRecord { FormId = 0x100, ClimateFormId = 0x300, ImageSpaceFormId = 0x200 };
        var color = new WeatherColor(new(40, 50, 60, 255), new(80, 90, 100, 255),
            new(120, 130, 140, 255), new(10, 20, 30, 255));
        return new WorldTerrainImageSpaceContext(BethesdaGame.Fallout4, world, [world],
            [Image(0x200, 0.25f) with { EditorId = "SyntheticBase" }, Image(0x167, 0.75f),
                .. Enumerable.Range(0, 8).Select(index => Image(0x500u + (uint)index, index + 1))], "automatic")
        {
            Climates = [new ClimateRecord { FormId = 0x300, Timing = new(30, 54, 102, 126, 0, 0),
                WeatherTypes = [new(0x400, 100, 0)] }],
            Weathers = [new WeatherRecord { FormId = 0x400, EditorId = "SyntheticClear",
                Colors = Enumerable.Repeat(color, 10).ToArray(),
                ImageSpaceModifiers = new(0x500, 0x501, 0x502, 0x503)
                { EarlySunrise = 0x504, LateSunrise = 0x505, EarlySunset = 0x506, LateSunset = 0x507 } }],
            GameSettings = [new() { EditorId = "FDAYTIMECOLOrEXTENSION", FloatValue = 2f },
                new() { EditorId = "fSunXExtreme", FloatValue = 600f },
                new() { EditorId = "fSunYExtreme", FloatValue = -325f },
                new() { EditorId = "fSunAlphaTransTime", FloatValue = 0.15f }]
        };
    }

    private static ImageSpaceRecord Image(uint id, float sunlight) => new()
    {
        FormId = id,
        ModernHdr = new ImageSpaceModernHdr { Family = ImageSpaceModernFamily.Fallout4,
            EyeAdaptSpeed = 2f, TonemapE = 0.02f, AutoExposureMin = 1f, AutoExposureMax = 4f,
            MiddleGray = 0.18f, SunlightScale = sunlight, SkyScale = 2f }
    };
}

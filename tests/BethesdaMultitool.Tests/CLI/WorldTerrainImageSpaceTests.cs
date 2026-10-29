// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Behavioral coverage for source-qualified native terrain display selection without a graphics device.</summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class WorldTerrainImageSpaceTests
{
    /// <summary>The original default remains neutral, even when the world authors a monochrome grade.</summary>
    [Fact]
    public void NonePreservesNeutralCaptureDefault()
    {
        var context = Context("none");
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(GpuTonemapSettings.GammaAcesDefaults, result.Settings);
        Assert.Null(result.FormId);
        Assert.Equal("neutral", result.Source);
        Assert.False(result.UsesBuiltInDefault);
    }

    /// <summary>Projection focus uses floor for negative coordinates; a CELL override outranks the world.</summary>
    [Fact]
    public void AutomaticUsesProjectionFocusCellBeforeWorld()
    {
        var cell = new CellRecord { FormId = 0x700, GridX = -1, GridY = 0, ImageSpaceFormId = 0x201 };
        var cells = new Dictionary<(int, int), CellRecord> { [(-1, 0)] = cell };
        var context = Context("automatic") with { ImageSpaces = [Image(0x200, 0f), Image(0x201, 0.25f)] };
        var result = context.Resolve(cells, new(-1, 1, 0));
        Assert.Equal(0x201u, result.FormId);
        Assert.Equal(0x700u, result.FocusCellFormId);
        Assert.Equal("cell-xcim", result.Source);
        Assert.Equal(0.25f, result.Settings.Saturation);
        Assert.False(result.UsesBuiltInDefault);
    }

    /// <summary>World grade follows the existing inherited component instead of a same-name record.</summary>
    [Fact]
    public void AutomaticFollowsParentWorldImageSpace()
    {
        var parent = new WorldspaceRecord { FormId = 0x101, ImageSpaceFormId = 0x200 };
        var child = new WorldspaceRecord { FormId = 0x100, ImageSpaceFormId = 0x201,
            ParentWorldspaceFormId = 0x101, ParentUseFlags = 1 << 5 };
        var context = Context("automatic") with { World = child, Worlds = [child, parent] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(0x200u, result.FormId);
        Assert.Equal("parent-worldspace-inam", result.Source);
        Assert.Equal(0f, result.Settings.Saturation);
        Assert.False(result.UsesBuiltInDefault);
    }

    /// <summary>Missing authored records, duplicate identities and broken parent routes cannot quietly become neutral.</summary>
    [Theory]
    [InlineData("missing-record")]
    [InlineData("duplicate-record")]
    [InlineData("missing-parent")]
    [InlineData("parent-cycle")]
    public void AutomaticRefusesUnresolvedAuthoredSelection(string problem)
    {
        var context = Context("automatic");
        context = problem switch
        {
            "missing-record" => context with { ImageSpaces = [] },
            "duplicate-record" => context with { ImageSpaces = [Image(0x200, 0f), Image(0x200, 1f)] },
            "missing-parent" => context with { World = context.World with { ParentWorldspaceFormId = 0x101, ParentUseFlags = 1 << 5 } },
            "parent-cycle" => context with { World = context.World with { ParentWorldspaceFormId = 0x100, ParentUseFlags = 1 << 5 },
                Worlds = [context.World with { ParentWorldspaceFormId = 0x100, ParentUseFlags = 1 << 5 }] },
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };
        Assert.Throws<InvalidDataException>(() => context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero));
    }

    /// <summary>A truly unassigned classic world identifies the shipped fallback rather than pretending it loaded IMGS.</summary>
    [Fact]
    public void MissingDefaultRecordUsesLabeledFamilyFallback()
    {
        var context = Context("automatic") with { World = new WorldspaceRecord { FormId = 0x100 }, ImageSpaces = [] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(0x161u, result.FormId);
        Assert.Equal("default-exterior", result.Source);
        Assert.Equal(GpuTonemapMode.EngineFo3Fnv, result.Settings.Mode);
        Assert.True(result.UsesBuiltInDefault);
    }

    /// <summary>Explicit selection supports exact FormID and case-insensitive EditorID without substring guessing.</summary>
    [Theory]
    [InlineData("0x00000201")]
    [InlineData("AlternateGrade")]
    [InlineData("alternategrade")]
    public void ExplicitSelectionOverridesAutomaticWorld(string selector)
    {
        var context = Context(selector) with { ImageSpaces = [Image(0x200, 0), Image(0x201, 0.75f) with { EditorId = "AlternateGrade" }] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(0x201u, result.FormId);
        Assert.Equal("AlternateGrade", result.EditorId);
        Assert.Equal("explicit", result.Source);
        Assert.Equal(0.75f, result.Settings.Saturation);
    }

    /// <summary>Missing or ambiguous names require correction, not an arbitrary first match.</summary>
    [Theory]
    [InlineData("Grade")]
    [InlineData("MonochromeGrade")]
    public void ExplicitSelectionRejectsMissingOrAmbiguousIdentity(string selector)
    {
        var context = Context(selector) with { ImageSpaces = [Image(0x200, 0), Image(0x201, 1)] };
        Assert.Throws<ArgumentException>(() => context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero));
    }

    /// <summary>Copying authored classic values preserves zero; the same function serves the GUI and CLI.</summary>
    [Fact]
    public void ClassicProjectionPreservesCompleteAuthoredBlockAndOptionalFlags()
    {
        var image = Image(0x200, 0) with
        {
            Hdr = new ImageSpaceHdr { TargetLum = 0.4f, UpperLumClamp = 0.7f, EyeAdaptSpeed = 0.8f,
                EmissiveMult = 0, BlurRadius = 2, BlurPasses = 3, BrightScale = 0, BrightClamp = 0, SunlightDimmer = 0.6f },
            Cinematic = new ImageSpaceCinematic { Saturation = 0, ContrastAvgLum = 0.2f, Contrast = 1.5f,
                Brightness = 0.9f, HasExplicitFlags = false },
            Tint = new ImageSpaceTint { Red = 0.1f, Green = 0.3f, Blue = 0.8f, Amount = 0.4f }
        };
        var settings = GpuTonemapSettings.ApplyImageSpace(GpuTonemapSettings.EngineExteriorDefaults, image, true);
        Assert.Equal((0.4f, 0.7f, 0.8f, 0f), (settings.TargetLum, settings.UpperLumClamp, settings.EyeAdaptSpeed, settings.EmissiveMult));
        Assert.Equal((2f, 3f, 0f, 0f, 0.6f), (settings.BlurRadius, settings.BlurPasses, settings.BrightScale, settings.BrightClamp, settings.SunlightScale));
        Assert.Equal((0f, 0.2f, 1.5f, 0.9f), (settings.Saturation, settings.ContrastAvgLum, settings.Contrast, settings.Brightness));
        Assert.Equal((0.1f, 0.3f, 0.8f, 0.4f), (settings.TintR, settings.TintG, settings.TintB, settings.TintAmount));
        Assert.Equal(GpuTonemapSettings.EngineExteriorDefaults.CinematicFlags, settings.CinematicFlags);
        Assert.Equal(1f, GpuTonemapSettings.ApplyImageSpace(settings, image, false).EmissiveMult);
    }

    /// <summary>Skyrim retains its family HDR projection rather than interpreting modern data as classic DNAM.</summary>
    [Fact]
    public void SkyrimUsesModernHdrFieldsAndAuthoredGrade()
    {
        var image = Image(0x200, 0.5f) with
        {
            ModernHdr = new ImageSpaceModernHdr { Family = ImageSpaceModernFamily.Skyrim, White = 3f,
                EyeAdaptStrength = 0.7f, BloomThreshold = 0.8f, BloomScale = 0.9f, BloomBlurRadius = 4f }
        };
        var context = Context("automatic") with { Game = BethesdaGame.Skyrim, ImageSpaces = [image] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(GpuTonemapMode.EngineSkyrim, result.Settings.Mode);
        Assert.Equal((3f, 0.7f, 0.8f, 0.9f, 4f, 0.5f), (result.Settings.White, result.Settings.EyeAdaptStrength,
            result.Settings.BrightClamp, result.Settings.BrightScale, result.Settings.BlurRadius, result.Settings.Saturation));
    }

    /// <summary>The authored Tranquility weather applies near-monochrome and tint without a runtime clock.</summary>
    [Fact]
    public void AutomaticAppliesNonAnimatedWeatherModifierAtAuthoredFirstValues()
    {
        var context = WeatherContext("automatic");
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), new(1, 1, 10000));
        Assert.Equal(0.05f, result.Settings.Saturation, precision: 6);
        Assert.Equal(0.8f, result.Settings.TintR, precision: 6);
        Assert.Equal(0.5f, result.Settings.TintAmount, precision: 6);
        Assert.Equal(0x300u, result.ClimateFormId);
        Assert.Equal(0x400u, result.WeatherFormId);
        Assert.Equal("climate-default-noon", result.WeatherSource);
        Assert.NotNull(result.WeatherEvaluation);
        Assert.All(result.WeatherEvaluation.Contributions, contribution =>
        {
            Assert.Equal(0x500u, contribution.ModifierFormId);
            Assert.Equal(0f, contribution.TimelineTime);
        });
    }

    /// <summary>Explicit and neutral display requests do not resolve even malformed weather references.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("0x00000200")]
    public void WeatherDoesNotChangeNeutralOrExplicitImageSpace(string selector)
    {
        var context = WeatherContext(selector) with { Climates = [] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(selector == "none" ? GpuTonemapSettings.GammaAcesDefaults.Saturation : 0.55f,
            result.Settings.Saturation);
        Assert.Null(result.WeatherEvaluation);
        Assert.Equal("not-requested", result.WeatherSource);
    }

    /// <summary>Climate inheritance is independent of base imagespace inheritance and skips gated defaults.</summary>
    [Fact]
    public void WeatherFollowsClimateParentAndFirstUngatedEntry()
    {
        var context = WeatherContext("automatic");
        var parent = new WorldspaceRecord { FormId = 0x101, ClimateFormId = 0x300 };
        var child = context.World with { ClimateFormId = 0x999, ParentWorldspaceFormId = 0x101, ParentUseFlags = 1 << 4 };
        var climate = context.Climates[0] with
        { WeatherTypes = [new(0x999, 100, 0x888), new(0x400, 100, 0)] };
        context = context with { World = child, Worlds = [child, parent], Climates = [climate] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(0x101u, result.ClimateWorldFormId);
        Assert.Equal(0x200u, result.FormId);
        Assert.Equal(0x400u, result.WeatherFormId);
        Assert.Equal(0.05f, result.Settings.Saturation, precision: 6);
    }

    /// <summary>An unknown runtime clock cannot silently choose the first animated key.</summary>
    [Fact]
    public void AnimatedWeatherKeepsUnknownElapsedClockVisible()
    {
        var context = WeatherContext("automatic");
        context = context with { Modifiers = [context.Modifiers[0] with
        { Data = new ImageSpaceModifierData { AnimatableFlag = 1, Duration = 1 } }] };
        var result = context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        Assert.Equal(0.55f, result.Settings.Saturation, precision: 6);
        Assert.NotNull(result.WeatherEvaluation);
        Assert.All(result.WeatherEvaluation.Contributions, contribution => Assert.Null(contribution.TimelineTime));
        Assert.Contains("t=unknown", result.WeatherEvaluation.Telemetry);
    }

    /// <summary>Missing and duplicate authored identities cannot silently produce an ungraded successful capture.</summary>
    [Theory]
    [InlineData("missing-climate")]
    [InlineData("duplicate-climate")]
    [InlineData("missing-weather")]
    [InlineData("duplicate-weather")]
    [InlineData("missing-modifier")]
    [InlineData("duplicate-modifier")]
    [InlineData("missing-climate-parent")]
    public void AutomaticWeatherRejectsUnresolvedAuthoredReferences(string problem)
    {
        var context = WeatherContext("automatic");
        context = problem switch
        {
            "missing-climate" => context with { Climates = [] },
            "duplicate-climate" => context with { Climates = [context.Climates[0], context.Climates[0]] },
            "missing-weather" => context with { Weathers = [] },
            "duplicate-weather" => context with { Weathers = [context.Weathers[0], context.Weathers[0]] },
            "missing-modifier" => context with { Modifiers = [] },
            "duplicate-modifier" => context with { Modifiers = [context.Modifiers[0], context.Modifiers[0]] },
            "missing-climate-parent" => context with { World = context.World with
            { ParentWorldspaceFormId = 0x101, ParentUseFlags = 1 << 4 } },
            _ => throw new ArgumentOutOfRangeException(nameof(problem))
        };
        Assert.Throws<InvalidDataException>(() => context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero));
    }

    /// <summary>Conditional-only weather needs game state instead of guessing a branch.</summary>
    [Fact]
    public void ConditionalOnlyWeatherIsExplicitlyUnsupported()
    {
        var context = WeatherContext("automatic");
        context = context with { Climates = [context.Climates[0] with
        { WeatherTypes = [new(0x400, 100, 0x888)] }] };
        Assert.Throws<NotSupportedException>(() => context.Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero));
        Assert.Throws<NotSupportedException>(() => context.ResolveWeatherRoute(null));
        // Near miss: an explicit --weather needs no runtime global and is admitted.
        Assert.Equal(0x400u, context.ResolveWeatherRoute("0x00000400").Weather?.FormId);
    }

    /// <summary>The capture's weather route: the first ungated default, or an exact unique selection.</summary>
    [Fact]
    public void WeatherRouteTakesTheFirstUngatedDefaultOrTheExactSelection()
    {
        var context = WeatherContext("automatic");
        context = context with
        {
            Climates = [context.Climates[0] with { WeatherTypes = [new(0x401, 100, 0x888), new(0x400, 100, 0)] }],
            Weathers = [.. context.Weathers, new WeatherRecord { FormId = 0x401, EditorId = "GatedStorm" },
                new WeatherRecord { FormId = 0x402, EditorId = "DuskHaze" }]
        };

        var climateDefault = context.ResolveWeatherRoute(null);
        Assert.Equal(0x400u, climateDefault.Weather?.FormId);
        Assert.Equal(0x300u, climateDefault.Climate?.FormId);
        Assert.Equal("climate-default", climateDefault.Source);
        var byEditorId = context.ResolveWeatherRoute("duskhaze");
        Assert.Equal(0x402u, byEditorId.Weather?.FormId);
        Assert.Equal("explicit-weather", byEditorId.Source);
        // A gated climate entry is still selectable by name: the selection replaces the climate list.
        Assert.Equal(0x401u, context.ResolveWeatherRoute("0x00000401").Weather?.FormId);
        Assert.Throws<ArgumentException>(() => context.ResolveWeatherRoute("Missing"));
        var ambiguous = context with { Weathers = [.. context.Weathers, new WeatherRecord { FormId = 0x403, EditorId = "DuskHaze" }] };
        Assert.Throws<ArgumentException>(() => ambiguous.ResolveWeatherRoute("DuskHaze"));
    }

    /// <summary>Routes without an authored climate or weather are labeled, not invented.</summary>
    [Fact]
    public void WeatherRouteLabelsMissingClimateAndWeather()
    {
        var context = WeatherContext("automatic");
        var noClimate = context with { World = context.World with { ClimateFormId = 0 } };
        Assert.Null(noClimate.ResolveWeatherRoute(null).Climate);
        Assert.Equal("no-authored-climate", noClimate.ResolveWeatherRoute(null).Source);
        var noWeather = context with { Climates = [context.Climates[0] with { WeatherTypes = [] }] };
        Assert.Null(noWeather.ResolveWeatherRoute(null).Weather);
        Assert.Equal("no-authored-weather", noWeather.ResolveWeatherRoute(null).Source);
    }

    /// <summary>
    ///     --hour moves the automatic grade's evaluation hour and its label; the default stays the noon preview
    ///     (near miss) so existing receipts keep climate-default-noon.
    /// </summary>
    [Fact]
    public void GameHourMovesTheAutomaticWeatherGradeAndItsLabel()
    {
        var noon = WeatherContext("automatic").Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        var dusk = (WeatherContext("automatic") with { GameHour = 18.5f })
            .Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);
        var explicitWeather = (WeatherContext("automatic") with { WeatherSelector = "0x00000400" })
            .Resolve(new Dictionary<(int, int), CellRecord>(), Vector3.Zero);

        Assert.Equal("climate-default-noon", noon.WeatherSource);
        Assert.StartsWith("hour=12 ", noon.WeatherEvaluation?.Telemetry, StringComparison.Ordinal);
        Assert.Equal("climate-default-18.5h", dusk.WeatherSource);
        Assert.StartsWith("hour=18.5 ", dusk.WeatherEvaluation?.Telemetry, StringComparison.Ordinal);
        Assert.Equal("explicit-weather-noon", explicitWeather.WeatherSource);
        Assert.Equal(0x400u, explicitWeather.WeatherFormId);
    }

    private static WorldTerrainImageSpaceContext WeatherContext(string selector)
    {
        var parameters = Enumerable.Range(0, 21).Select(index => new ImageSpaceModifierParameterTimeline(
            (ImageSpaceModifierParameter)index, [], [])).ToArray();
        parameters[(int)ImageSpaceModifierParameter.CinematicSaturation] = new(
            ImageSpaceModifierParameter.CinematicSaturation, [new(0, 0), new(1, 1)], [new(0, 0.05f), new(1, 0)]);
        var context = Context(selector);
        return context with
        {
            World = context.World with { ClimateFormId = 0x300 },
            ImageSpaces = [Image(0x200, 0.55f) with { Tint = new ImageSpaceTint() }],
            Climates = [new ClimateRecord { FormId = 0x300, WeatherTypes = [new(0x400, 100, 0)] }],
            Weathers = [new WeatherRecord { FormId = 0x400, ImageSpaceModifiers = new(0x500, 0x500, 0x500, 0x500) }],
            Modifiers = [new ImageSpaceModifierRecord
            {
                FormId = 0x500, Data = new ImageSpaceModifierData { AnimatableFlag = 0, Duration = 1 },
                Parameters = parameters, TintColorTimeline = [new(0, 0.8f, 0.7f, 0.6f, 0.5f), new(1, 0, 0, 1, 1)]
            }]
        };
    }

    private static WorldTerrainImageSpaceContext Context(string selector) => new(BethesdaGame.Fallout3,
        new WorldspaceRecord { FormId = 0x100, ImageSpaceFormId = 0x200 }, [], [Image(0x200, 0)], selector);

    private static ImageSpaceRecord Image(uint id, float saturation) => new()
    {
        FormId = id, EditorId = "MonochromeGrade", Cinematic = new ImageSpaceCinematic
        { Saturation = saturation, Brightness = 1, Contrast = 1, ContrastAvgLum = 0.5f }
    };
}

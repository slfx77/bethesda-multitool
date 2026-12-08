using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Locks the tonemap parameter presets to the shipped FalloutNV.esm imagespace records
///     (DefaultImageSpaceInterior 0x160 / DefaultImageSpaceExterior 0x161 — see
///     docs/research/fnv_engine_hdr_imagespace.md) and the bloom gating rules: bloom is engine-mode
///     only this cut, and FALLOUT_VIEWER_BLOOM=0|off kills it for A/Bs.
///     <para>
///         In <see cref="ProcessEnvironmentGroup" /> because the override tests set the real
///         process-wide <c>FALLOUT_VIEWER_TONEMAP</c> / <c>_BLOOM</c> /
///         <c>_TES4_BLOOM_PASSES</c> / <c>_MODERN_IMAGESPACE</c>
///         variables. Restoring them in a <c>finally</c> only protects the next test — every
///         other case in this class calls <c>ApplyOverrides</c>/<c>ForGame</c>, which read those
///         same variables, so without serialization a parallel run observes another test's
///         override and asserts against the wrong preset.
///     </para>
/// </summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class GpuTonemapSettingsTests
{
    [Theory]
    // --- Sdr (the launcher's "None"): FO3/FNV keep their standalone cinematic grade. ---
    [InlineData(BethesdaGame.Fallout3, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.CinematicFo3Fnv, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.CinematicFo3Fnv, false, true)]
    [InlineData(BethesdaGame.Fallout3, (int)GpuTonemapGuiMode.Sdr, false, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Sdr, true, (int)GpuTonemapMode.LegacyClamp,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Sdr, true, (int)GpuTonemapMode.GammaAces,
        (int)GpuTonemapMode.GammaAces, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Sdr, true, (int)GpuTonemapMode.EngineFo3Fnv,
        (int)GpuTonemapMode.EngineFo3Fnv, true, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Sdr, true, (int)GpuTonemapMode.CreationModern,
        (int)GpuTonemapMode.CreationModern, false, true)]
    [InlineData(BethesdaGame.Oblivion, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    [InlineData(BethesdaGame.Morrowind, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    [InlineData(BethesdaGame.Skyrim, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    [InlineData(BethesdaGame.Fallout4, (int)GpuTonemapGuiMode.Sdr, true, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    // --- SdrBloom (the launcher's middle "Bloom"): SDR clamp + classic bright-pass bloom. ---
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.SdrBloom, true, -1,
        (int)GpuTonemapMode.ClassicSdrBloom, true, true)]
    [InlineData(BethesdaGame.Fallout3, (int)GpuTonemapGuiMode.SdrBloom, true, -1,
        (int)GpuTonemapMode.ClassicSdrBloom, true, true)]
    [InlineData(BethesdaGame.Oblivion, (int)GpuTonemapGuiMode.SdrBloom, true, -1,
        (int)GpuTonemapMode.ClassicSdrBloom, true, true)]
    // Defensive: the UI hides/coerces Bloom for non-classic games (LoadData coercion), but the
    // finalize policy itself is game-agnostic — pin what the code DOES if the state ever leaks.
    [InlineData(BethesdaGame.Skyrim, (int)GpuTonemapGuiMode.SdrBloom, true, -1,
        (int)GpuTonemapMode.ClassicSdrBloom, true, true)]
    // A diagnostic operator override still wins under SdrBloom; bloom stays truthful per operator.
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.SdrBloom, true, (int)GpuTonemapMode.EngineFo3Fnv,
        (int)GpuTonemapMode.EngineFo3Fnv, true, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.SdrBloom, true, (int)GpuTonemapMode.GammaAces,
        (int)GpuTonemapMode.GammaAces, false, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.SdrBloom, true, (int)GpuTonemapMode.LegacyClamp,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    // The FALLOUT_VIEWER_HDR=0 kill-switch path is unchanged: no operator can be honored.
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.SdrBloom, false, -1,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    // --- Hdr: each family's engine HDR operator; authored scene multipliers survive. ---
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Hdr, true, -1,
        (int)GpuTonemapMode.EngineFo3Fnv, true, false)]
    [InlineData(BethesdaGame.Skyrim, (int)GpuTonemapGuiMode.Hdr, true, -1,
        (int)GpuTonemapMode.EngineSkyrim, true, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Hdr, true, (int)GpuTonemapMode.LegacyClamp,
        (int)GpuTonemapMode.LegacyClamp, false, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Hdr, true, (int)GpuTonemapMode.GammaAces,
        (int)GpuTonemapMode.GammaAces, false, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapGuiMode.Hdr, false, (int)GpuTonemapMode.EngineFo3Fnv,
        (int)GpuTonemapMode.LegacyClamp, false, true)]
    public void FinalizeViewerPostProcessing_GuiModeMatrixIsExplicitlyGameScoped(
        BethesdaGame game,
        int guiModeValue,
        bool tonemapAvailable,
        int operatorOverrideValue,
        int expectedMode,
        bool expectedBloom,
        bool expectedNeutralEmissive)
    {
        const ulong historyKey = 0x1234_5678_9ABC_DEF0;
        var authored = GpuTonemapSettings.EngineExteriorDefaults with
        {
            Mode = game == BethesdaGame.Skyrim
                ? GpuTonemapMode.EngineSkyrim
                : GpuTonemapMode.EngineFo3Fnv,
            EmissiveMult = 7f,
            BloomEnabled = true,
            Saturation = 0.37f,
            ContrastAvgLum = 0.19f,
            Contrast = 1.47f,
            Brightness = 0.83f,
            TintR = 0.2f,
            TintG = 0.4f,
            TintB = 0.6f,
            TintAmount = 0.7f
        };

        var operatorOverride = operatorOverrideValue < 0
            ? null
            : (GpuTonemapMode?)operatorOverrideValue;
        var result = GpuTonemapSettings.FinalizeViewerPostProcessing(
            authored, game, (GpuTonemapGuiMode)guiModeValue, tonemapAvailable, operatorOverride,
            true, historyKey);

        Assert.Equal((GpuTonemapMode)expectedMode, result.Mode);
        Assert.Equal(historyKey, result.HistoryKey);
        // Final policy must not discard the already-resolved IMGS/IMAD grade.
        Assert.Equal(authored.Saturation, result.Saturation);
        Assert.Equal(authored.ContrastAvgLum, result.ContrastAvgLum);
        Assert.Equal(authored.Contrast, result.Contrast);
        Assert.Equal(authored.Brightness, result.Brightness);
        Assert.Equal(authored.TintAmount, result.TintAmount);
        Assert.Equal(expectedBloom, result.BloomEnabled);
        Assert.Equal(expectedNeutralEmissive ? 1f : 7f, result.EmissiveMult);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void FinalizeViewerPostProcessing_SdrBloomRequiresBothAuthoredAndGuiBloom(
        bool authoredBloom, bool guiBloom, bool expectedBloom)
    {
        var authored = GpuTonemapSettings.EngineExteriorDefaults with { BloomEnabled = authoredBloom };

        var result = GpuTonemapSettings.FinalizeViewerPostProcessing(
            authored, BethesdaGame.FalloutNewVegas, GpuTonemapGuiMode.SdrBloom,
            true, null, guiBloom, 0);

        Assert.Equal(GpuTonemapMode.ClassicSdrBloom, result.Mode);
        Assert.Equal(expectedBloom, result.BloomEnabled);
        Assert.Equal(1f, result.EmissiveMult);
    }

    [Fact]
    public void ClassicSdrBloomTraits_SdrDisplayThatStillRunsTheAdaptationChainForBloom()
    {
        // SDR display (no HDR operator), but the classic reduction + adaptation still run: the
        // bright pass thresholds against the adapted average even though the mode-5 composite
        // never samples uAvgLum.
        var traits = GpuTonemapModeTraits.For(GpuTonemapMode.ClassicSdrBloom, true);

        Assert.False(traits.IsHdrDisplayOperator);
        Assert.True(traits.UsesClassicReduction);
        Assert.True(traits.UsesAdaptation);
        Assert.True(traits.AllowsClassicBloom);

        Assert.True(GpuTonemapModeTraits.IsBloomActive(
            GpuTonemapMode.ClassicSdrBloom, true, true, 1.5f));
        Assert.False(GpuTonemapModeTraits.IsBloomActive(
            GpuTonemapMode.ClassicSdrBloom, true, false, 1.5f));
        Assert.False(GpuTonemapModeTraits.IsBloomActive(
            GpuTonemapMode.ClassicSdrBloom, true, true, 0f));
        Assert.False(GpuTonemapModeTraits.IsBloomActive(
            GpuTonemapMode.ClassicSdrBloom, false, true, 1.5f));
    }

    [Fact]
    public void WithoutImagespaceModifiers_NeutralizesEverySceneAndGradeConsumer()
    {
        var poisoned = GpuTonemapSettings.EngineExteriorDefaults with
        {
            EmissiveMult = 2f,
            SunlightScale = 3f,
            GrassScale = 4f,
            SkyScale = 5f,
            Saturation = 0.2f,
            ContrastAvgLum = 0.3f,
            Contrast = 1.4f,
            Brightness = 1.5f,
            TintR = 0.6f,
            TintG = 0.7f,
            TintB = 0.8f,
            TintAmount = 0.9f,
            CinematicFlags = ImageSpaceCinematicFlags.None,
            Fallout4Luts = Fallout4LutBlend.Single("Effects\\LUTs\\x.dds")
        };

        var neutral = GpuTonemapSettings.WithoutImagespaceModifiers(poisoned);

        Assert.Equal(1f, neutral.EmissiveMult);
        Assert.Equal(1f, neutral.SunlightScale);
        Assert.Equal(1f, neutral.GrassScale);
        Assert.Equal(1f, neutral.SkyScale);
        Assert.Equal(1f, neutral.Saturation);
        Assert.Equal(0.5f, neutral.ContrastAvgLum);
        Assert.Equal(1f, neutral.Contrast);
        Assert.Equal(1f, neutral.Brightness);
        Assert.Equal(Vector3.One, new Vector3(neutral.TintR, neutral.TintG, neutral.TintB));
        Assert.Equal(0f, neutral.TintAmount);
        Assert.Equal(ImageSpaceCinematicFlags.All, neutral.CinematicFlags);
        // The GUI's "(None)" names no color table (the identity). Near miss: the incoming blend passed through.
        Assert.Null(neutral.Fallout4Luts);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("bogus", null)]
    [InlineData("OFF", (int)GpuTonemapMode.LegacyClamp)]
    [InlineData("aces", (int)GpuTonemapMode.GammaAces)]
    [InlineData("engine", (int)GpuTonemapMode.EngineFo3Fnv)]
    [InlineData("modern", (int)GpuTonemapMode.CreationModern)]
    public void ParseTonemapModeOverride_RecognizesOnlyAdvertisedValues(string? value, int? expected)
    {
        var parsed = GpuTonemapSettings.ParseTonemapModeOverride(value);

        Assert.Equal(expected is null ? null : (GpuTonemapMode?)expected.Value, parsed);
    }

    [Theory]
    [InlineData(false, (int)GpuTonemapMode.EngineFo3Fnv, true, 1f, false, false, false)]
    [InlineData(true, (int)GpuTonemapMode.LegacyClamp, true, 1f, false, false, false)]
    [InlineData(true, (int)GpuTonemapMode.GammaAces, true, 1f, false, false, false)]
    [InlineData(true, (int)GpuTonemapMode.EngineFo3Fnv, true, 1f, true, true, true)]
    [InlineData(true, (int)GpuTonemapMode.EngineFo3Fnv, false, 1f, true, true, false)]
    [InlineData(true, (int)GpuTonemapMode.EngineFo3Fnv, true, 0f, true, true, false)]
    [InlineData(true, (int)GpuTonemapMode.CreationModern, true, 1f, false, true, false)]
    [InlineData(true, (int)GpuTonemapMode.EngineSkyrim, true, 1f, true, true, true)]
    // Fallout 4's read stage reduces and adapts but never schedules the classic bloom graph (FO4-NIGHT SA-3).
    [InlineData(true, (int)GpuTonemapMode.EngineFallout4, true, 1f, true, true, false)]
    [InlineData(true, (int)GpuTonemapMode.CinematicFo3Fnv, true, 1f, false, false, false)]
    // ClassicSdrBloom schedules the full classic chain (the bright pass thresholds against the
    // adapted average) even though its composite is an SDR clamp.
    [InlineData(true, (int)GpuTonemapMode.ClassicSdrBloom, true, 1f, true, true, true)]
    [InlineData(true, (int)GpuTonemapMode.ClassicSdrBloom, false, 1f, true, true, false)]
    [InlineData(false, (int)GpuTonemapMode.ClassicSdrBloom, true, 1f, false, false, false)]
    public void ExecutionPlan_OnlyEngineModeSchedulesClassicHdrWork(
        bool enabled,
        int mode,
        bool bloomEnabled,
        float brightScale,
        bool expectedEngine,
        bool expectedAdaptive,
        bool expectedBloom)
    {
        var plan = GpuTonemapExecutionPlan.Create(
            enabled, (GpuTonemapMode)mode, bloomEnabled, brightScale);

        Assert.Equal(expectedEngine, plan.EngineMode);
        Assert.Equal(expectedAdaptive, plan.AdaptiveMode);
        Assert.Equal(expectedBloom, plan.BloomActive);
        Assert.Equal(1, GpuTonemapModeTraits.CompositeDrawCount);
    }

    [Fact]
    public void CinematicOnlyTraits_AreGradeWithoutHdrOrBloomSemantics()
    {
        var traits = GpuTonemapModeTraits.For(GpuTonemapMode.CinematicFo3Fnv, true);

        Assert.False(traits.IsHdrDisplayOperator);
        Assert.False(traits.UsesClassicReduction);
        Assert.False(traits.UsesAdaptation);
        Assert.False(traits.AllowsClassicBloom);
        Assert.False(GpuTonemapModeTraits.IsBloomActive(
            GpuTonemapMode.CinematicFo3Fnv, true, true, 999f));
    }

    [Fact]
    public void ModeTraits_ProfilerEffectiveStateDistinguishesHdrFromStandaloneGrade()
    {
        var cinematic = GpuTonemapModeTraits.For(GpuTonemapMode.CinematicFo3Fnv, true);
        var engine = GpuTonemapModeTraits.For(GpuTonemapMode.EngineFo3Fnv, true);
        var killed = GpuTonemapModeTraits.For(GpuTonemapMode.EngineFo3Fnv, false);

        Assert.False(cinematic.IsHdrDisplayOperator);
        Assert.True(engine.IsHdrDisplayOperator);
        Assert.False(killed.IsHdrDisplayOperator);
        Assert.False(killed.AllowsClassicBloom);
    }

    [Fact]
    public void OblivionWeatherFactory_UsesHnamWithoutFnvCinematicGrade()
    {
        var hdr = new WeatherHdr
        {
            EyeAdaptSpeed = 0.25f,
            BlurRadius = 3f,
            BlurPasses = 0f,
            EmissiveMult = 0.75f,
            TargetLum = 0.5f,
            UpperLumClamp = 2f,
            BrightScale = 0f,
            BrightClamp = 0.2f
        };

        var s = GpuTonemapSettings.ForOblivionWeather(hdr);
        Assert.Equal(0.25f, s.EyeAdaptSpeed);
        Assert.Equal(0.5f, s.TargetLum);
        Assert.Equal(0.2f, s.BrightClamp);
        // Sky::UpdateHDRValues substitutes engine defaults for authored <= 0 fields — even on
        // active weathers. An authored 0 never reaches the shader.
        Assert.Equal(GpuTonemapSettings.EngineTes4Defaults.BlurPasses, s.BlurPasses);
        Assert.Equal(GpuTonemapSettings.EngineTes4Defaults.BrightScale, s.BrightScale);
        Assert.Equal(1f, s.Saturation);
        Assert.Equal(1f, s.Contrast);
        Assert.Equal(1f, s.Brightness);
        Assert.Equal(0f, s.TintAmount);
    }

    [Fact]
    public void OblivionWeatherFactory_AllZeroPlaceholderFallsOutToEngineDefaults()
    {
        // Retail DefaultWeather (0x0000015E) has a required but wholly zero HNAM. Per-field
        // substitution handles it with no special case: every field takes the engine default.
        var s = GpuTonemapSettings.ForOblivionWeather(new WeatherHdr());

        Assert.Equal(GpuTonemapSettings.EngineTes4Defaults, s);
    }

    [Fact]
    public void EngineTes4Defaults_MatchRecoveredBlurShaderHdrSettings()
    {
        // Sky::UpdateHDRValues field mapping + Oblivion_default.ini [BlurShaderHDR]
        // (tools/GhidraProject/tes4_hdr_engine_defaults_decompiled.txt).
        var s = GpuTonemapSettings.EngineTes4Defaults;

        Assert.Equal(GpuTonemapMode.EngineFo3Fnv, s.Mode);
        Assert.True(s.BloomEnabled);
        Assert.Equal(0.7f, s.EyeAdaptSpeed); // fEyeAdaptSpeed
        Assert.Equal(4f, s.BlurRadius); // fBlurRadius (FNV widened to 8)
        Assert.Equal(2f, s.BlurPasses); // iNumBlurpasses
        Assert.Equal(
            ClassicHdrBloomTopology.Tes4SeparateBrightPassCumulative,
            s.ClassicBloomTopology);
        Assert.Equal(1f, s.EmissiveMult); // fEmissiveHDRMult
        Assert.Equal(1.2f, s.TargetLum); // fTargetLUM
        Assert.Equal(1f, s.UpperLumClamp); // fUpperLUMClamp
        Assert.Equal(1.5f, s.BrightScale); // fBrightScale
        Assert.Equal(0.35f, s.BrightClamp); // fBrightClamp
        // Neutral cinematic — TES4 has no IMGS grade; FNV's tint must not leak in.
        Assert.Equal(1f, s.Saturation);
        Assert.Equal(0f, s.TintAmount);
        Assert.Equal(1f, s.SunlightScale);
    }

    [Fact]
    public void ExteriorCinematicMask_IsRetainedAsSourceMetadata()
    {
        var flags = GpuTonemapSettings.EngineExteriorDefaults.CinematicFlags;
        Assert.True(flags.HasFlag(ImageSpaceCinematicFlags.Saturation));
        Assert.True(flags.HasFlag(ImageSpaceCinematicFlags.Contrast));
        Assert.True(flags.HasFlag(ImageSpaceCinematicFlags.Tint));
        Assert.False(flags.HasFlag(ImageSpaceCinematicFlags.Brightness));
    }

    [Fact]
    public void CnamWithoutStoredMask_RetainsCurrentMaskForTelemetry()
    {
        var exterior = GpuTonemapSettings.EngineExteriorDefaults;
        var cnam = new ImageSpaceCinematic
        {
            HasExplicitFlags = false,
            Flags = ImageSpaceCinematicFlags.All,
            Saturation = 0.875f,
            Contrast = 1.02f,
            Brightness = 0f
        };

        var resolved = GpuTonemapSettings.ResolveCinematicFlags(exterior.CinematicFlags, cnam);

        Assert.Equal(exterior.CinematicFlags, resolved);
        Assert.False(resolved.HasFlag(ImageSpaceCinematicFlags.Brightness));
    }

    [Fact]
    public void CinematicWithStoredMask_ReplacesDestinationMaskForTelemetry()
    {
        var explicitMask = new ImageSpaceCinematic
        {
            HasExplicitFlags = true,
            Flags = ImageSpaceCinematicFlags.Brightness
        };

        Assert.Equal(
            ImageSpaceCinematicFlags.Brightness,
            GpuTonemapSettings.ResolveCinematicFlags(
                GpuTonemapSettings.EngineExteriorDefaults.CinematicFlags,
                explicitMask));
    }

    [Fact]
    public void EngineExteriorDefaults_MatchShippedImageSpace0x161()
    {
        var s = GpuTonemapSettings.EngineExteriorDefaults;

        Assert.True(s.BloomEnabled);
        Assert.Equal(8f, s.BlurRadius);
        Assert.Equal(2f, s.BlurPasses);
        Assert.Equal(1.5f, s.BrightScale);
        Assert.Equal(0.35f, s.BrightClamp);
        Assert.Equal(1.2f, s.EmissiveMult);
        Assert.Equal(1.2f, s.TargetLum);
        Assert.Equal(1.3f, s.SunlightScale);
    }

    [Fact]
    public void EngineInteriorDefaults_MatchShippedImageSpace0x160()
    {
        var s = GpuTonemapSettings.EngineInteriorDefaults;

        Assert.True(s.BloomEnabled);
        Assert.Equal(7f, s.BlurRadius);
        Assert.Equal(2f, s.BlurPasses);
        Assert.Equal(2f, s.BrightScale);
        Assert.Equal(0.35f, s.BrightClamp);
        Assert.Equal(1f, s.EmissiveMult);
        Assert.Equal(1.0f, s.TargetLum);
        Assert.Equal(1.5f, s.SunlightScale);
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, false, true, 1.43f)]
    [InlineData(BethesdaGame.Fallout3, false, true, 1.43f)]
    [InlineData(BethesdaGame.FalloutNewVegas, true, true, 1f)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, false, 1f)]
    [InlineData(BethesdaGame.Oblivion, false, true, 1f)]
    public void ResolveSceneSunlightScale_ClassicConsumerIsExteriorHdrDirectionalOnly(
        BethesdaGame game, bool isInterior, bool hdrActive, float expected)
    {
        var settings = GpuTonemapSettings.EngineExteriorDefaults with { SunlightScale = 1.43f };

        Assert.Equal(expected, GpuTonemapSettings.ResolveSceneSunlightScale(
            settings, game, hdrActive, isInterior), 6);
    }

    /// <summary>
    ///     A Fallout 4-family IMGS keeps its raw scene sunlight multiplier under a display-operator override for Fallout
    ///     76 (FO4-NIGHT R8 leaves Fallout 76 unchanged). Fallout 4 itself now encodes it for its gamma scene: design
    ///     review DR-01 moved that expectation to <see cref="SceneScales_Fallout4EncodesSunAndSky" />.
    /// </summary>
    [Fact]
    public void ResolveSceneSunlightScale_ModernFamilySurvivesDisplayOperatorOverride()
    {
        var settings = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
        {
            Mode = GpuTonemapMode.GammaAces,
            SunlightScale = 2.5f
        };

        Assert.Equal(2.5f, GpuTonemapSettings.ResolveSceneSunlightScale(
            settings, BethesdaGame.Fallout76, true, true));
    }

    /// <summary>
    ///     FO4-NIGHT R8: Fallout 4's HDR[6] (GeometrySetupConstantDirectionalLight's powf(c, 2.2) x HDR[6], C13) and
    ///     HDR[7] (owner call 7.2 (a)) enter BMT's gamma scene encoded, so the composite's 2.2 decode multiplies the
    ///     linear light and sky by the authored values, whatever the display operator. Near misses: the raw 4.5, which
    ///     the decode would turn into 27x linear, and the former test's raw 2.5 for Fallout 4 (now 1.5166; DR-01).
    ///     Fallout 76 with the same family keeps the raw values; HDR off is neutral.
    /// </summary>
    [Fact]
    public void SceneScales_Fallout4EncodesSunAndSky()
    {
        var engine = GpuTonemapSettings.Fallout4EngineDefaults with { SunlightScale = 4.5f, SkyScale = 3f };
        var gammaOverride = engine with { Mode = GpuTonemapMode.GammaAces };
        var expectedSun = MathF.Pow(4.5f, 1f / 2.2f);
        var expectedSky = MathF.Pow(3f, 1f / 2.2f);
        Assert.Equal(1.98f, expectedSun, 2);
        Assert.Equal(1.6477f, expectedSky, 4);

        foreach (var settings in new[] { engine, gammaOverride })
        {
            var sun = GpuTonemapSettings.ResolveSceneSunlightScale(settings, BethesdaGame.Fallout4, true, false);
            Assert.Equal(expectedSun, sun, 6);
            Assert.Equal(expectedSun, GpuTonemapSettings.ResolveSceneSunlightScale(
                settings, BethesdaGame.Fallout4, true, true), 6);
            Assert.NotEqual(4.5f, sun);
            Assert.Equal(new SceneSkyColorTransform(expectedSky, 0f, expectedSky),
                GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Fallout4, true, false));

            // Fallout 4 grass draws through the shared reference path, lit by the sun term above, and reads no grass
            // scale, so the grass scale stays HEAD's neutral 1 (final verification F1). Near miss: the encoded sun.
            Assert.Equal(1f, GpuTonemapSettings.ResolveSceneGrassScale(settings, BethesdaGame.Fallout4, true, false));
        }

        var former = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
        {
            Mode = GpuTonemapMode.GammaAces,
            SunlightScale = 2.5f
        };
        var formerSun = GpuTonemapSettings.ResolveSceneSunlightScale(former, BethesdaGame.Fallout4, true, true);
        Assert.Equal(1.5166f, formerSun, 4);
        Assert.NotEqual(2.5f, formerSun);

        // The Fallout 4 shader leaves RGB unchanged at zero and below.
        var zeroSky = engine with { SkyScale = 0f };
        var zeroTransform = GpuTonemapSettings.ResolveSceneSkyColorTransform(
            zeroSky, BethesdaGame.Fallout4, true, false);
        Assert.Equal(new SceneSkyColorTransform(1f, 0f), zeroTransform);
        Assert.NotEqual(new SceneSkyColorTransform(0f, 0f), zeroTransform);
        var negative = GpuTonemapSettings.ResolveSceneSkyColorTransform(
            engine with { SkyScale = -2f }, BethesdaGame.Fallout4, true, false);
        Assert.Equal(SceneSkyColorTransform.Identity, negative);
        var dim = GpuTonemapSettings.ResolveSceneSkyColorTransform(
            engine with { SkyScale = 0.25f }, BethesdaGame.Fallout4, true, false);
        Assert.Equal(0.53252f, dim.Scale, 5);
        Assert.Equal(dim.Scale, dim.CloudScale);

        var fallout76 = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
        {
            SunlightScale = 4.5f,
            SkyScale = 3f
        };
        Assert.Equal(4.5f, GpuTonemapSettings.ResolveSceneSunlightScale(
            fallout76, BethesdaGame.Fallout76, true, false));
        Assert.Equal(new SceneSkyColorTransform(3f, 0f),
            GpuTonemapSettings.ResolveSceneSkyColorTransform(fallout76, BethesdaGame.Fallout76, true, false));

        Assert.Equal(1f, GpuTonemapSettings.ResolveSceneSunlightScale(engine, BethesdaGame.Fallout4, false, false));
        Assert.Equal(SceneSkyColorTransform.Identity,
            GpuTonemapSettings.ResolveSceneSkyColorTransform(engine, BethesdaGame.Fallout4, false, false));
    }

    [Fact]
    public void ResolveSceneTransforms_SkyrimUsesRecoveredAdditiveSkyBiasAcrossDisplayOperators()
    {
        Assert.Equal(0f,
            GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim).SkyScale);
        Assert.Equal(1f,
            GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4).SkyScale);

        var gamma = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with
        {
            Mode = GpuTonemapMode.GammaAces,
            SunlightScale = 2.7f,
            SkyScale = 0.235f
        };
        var expectedSun = MathF.Pow(2.7f, 1f / 2.2f);

        Assert.Equal(expectedSun, GpuTonemapSettings.ResolveSceneSunlightScale(
            gamma, BethesdaGame.Skyrim, true, false), 6);
        Assert.Equal(new SceneSkyColorTransform(1f, 0.235f),
            GpuTonemapSettings.ResolveSceneSkyColorTransform(
                gamma, BethesdaGame.Skyrim, true, false));

        var legacyClamp = gamma with { Mode = GpuTonemapMode.LegacyClamp };
        Assert.Equal(expectedSun, GpuTonemapSettings.ResolveSceneSunlightScale(
            legacyClamp, BethesdaGame.Skyrim, true, false), 6);
        Assert.Equal(new SceneSkyColorTransform(1f, 0.235f),
            GpuTonemapSettings.ResolveSceneSkyColorTransform(
                legacyClamp, BethesdaGame.Skyrim, true, false));

        var modern = gamma with { Mode = GpuTonemapMode.CreationModern };
        Assert.Equal(2.7f, GpuTonemapSettings.ResolveSceneSunlightScale(
            modern, BethesdaGame.Skyrim, true, false));
        Assert.Equal(new SceneSkyColorTransform(1f, 0.235f),
            GpuTonemapSettings.ResolveSceneSkyColorTransform(
                modern, BethesdaGame.Skyrim, true, false));

        Assert.Equal(1f, GpuTonemapSettings.ResolveSceneSunlightScale(
            gamma, BethesdaGame.Skyrim, false, false));
        Assert.Equal(SceneSkyColorTransform.Identity,
            GpuTonemapSettings.ResolveSceneSkyColorTransform(
                gamma, BethesdaGame.Skyrim, false, false));

        var authored = new Vector3(0.1f, 0.2f, 0.3f);
        var transformed = AtmosphereState.ApplySkyColorTransform(
            AtmosphereState.Resolve(12f) with
            {
                SkyTopColor = authored,
                SkyLowerColor = authored,
                AuthoredHorizonColor = authored,
                SkyHorizonColor = authored
            },
            1f,
            0.235f);
        Assert.Equal(new Vector3(0.335f, 0.435f, 0.535f), transformed.SkyTopColor);
        Assert.NotEqual(authored * 0.235f, transformed.SkyTopColor);
    }

    [Fact]
    public void GammaAcesDefaults_BloomOff()
    {
        // Skyrim/FO4/76 bloom rides their imagespace port; the ACES stand-in must not bloom.
        Assert.False(GpuTonemapSettings.GammaAcesDefaults.BloomEnabled);
        Assert.Equal(1f, GpuTonemapSettings.GammaAcesDefaults.EmissiveMult);
    }

    [Fact]
    public void ResolveEmissiveMult_PreservesAuthoredZero()
    {
        Assert.Equal(0f, GpuTonemapSettings.ResolveEmissiveMult(
            1.2f, 0f, true,
            true));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void ResolveEmissiveMult_InactivePathIsNeutral(
        bool hdrEnabled, bool imagespaceModifiersEnabled)
    {
        Assert.Equal(1f, GpuTonemapSettings.ResolveEmissiveMult(
            1.2f, 4f, hdrEnabled,
            imagespaceModifiersEnabled));
    }

    [Fact]
    public void ResolveEmissiveMult_MissingAuthoredValueUsesFamilyDefault()
    {
        Assert.Equal(1.2f, GpuTonemapSettings.ResolveEmissiveMult(
            1.2f, null, true,
            true));
    }

    [Fact]
    public void ApplyOverrides_TonemapOperatorDoesNotChangeEmissiveMult()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP", "aces");
            var s = GpuTonemapSettings.ApplyOverrides(
                GpuTonemapSettings.EngineExteriorDefaults with { EmissiveMult = 0f });

            Assert.Equal(GpuTonemapMode.GammaAces, s.Mode);
            Assert.Equal(0f, s.EmissiveMult);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP", previous);
        }
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, (int)GpuTonemapMode.EngineFo3Fnv, true)]
    [InlineData(BethesdaGame.Fallout3, (int)GpuTonemapMode.EngineFo3Fnv, true)]
    [InlineData(BethesdaGame.Oblivion, (int)GpuTonemapMode.EngineFo3Fnv, true)]
    [InlineData(BethesdaGame.Skyrim, (int)GpuTonemapMode.EngineSkyrim, true)]
    [InlineData(BethesdaGame.Fallout4, (int)GpuTonemapMode.EngineFallout4, false)]
    [InlineData(BethesdaGame.Morrowind, (int)GpuTonemapMode.LegacyClamp, false)]
    public void ForGame_BloomFollowsEngineMode(BethesdaGame game, int expectedMode, bool expectedBloom)
    {
        var s = GpuTonemapSettings.ForGame(game);

        Assert.Equal((GpuTonemapMode)expectedMode, s.Mode);
        Assert.Equal(expectedBloom, s.BloomEnabled);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("off")]
    [InlineData("OFF")]
    public void ApplyOverrides_BloomKillSwitch(string value)
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", value);
            var s = GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.EngineExteriorDefaults);
            Assert.False(s.BloomEnabled);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", previous);
        }
    }

    [Fact]
    public void ApplyOverrides_NoEnv_KeepsBloom()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", null);
            var s = GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.EngineExteriorDefaults);
            Assert.True(s.BloomEnabled);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", previous);
        }
    }

    [Fact]
    public void ApplyOverrides_Tes4PairOverrideCannotAlterTheSharedFnvGraph()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TES4_BLOOM_PASSES");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TES4_BLOOM_PASSES", "1");

            var tes4 = GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.EngineTes4Defaults);
            var fnv = GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.EngineExteriorDefaults);

            Assert.Equal(1f, tes4.BlurPasses);
            Assert.Equal(GpuTonemapSettings.EngineExteriorDefaults.BlurPasses, fnv.BlurPasses);
            Assert.Equal(ClassicHdrBloomTopology.FusedBrightPassBlur, fnv.ClassicBloomTopology);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TES4_BLOOM_PASSES", previous);
        }
    }

    [Fact]
    public void ApplyOverrides_ForceOn_EnablesBloomOnAcesPreset()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", "1");
            var s = GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.GammaAcesDefaults);
            Assert.True(s.BloomEnabled);
            // The ACES preset carries usable engine bloom params so the force-on actually blooms.
            Assert.True(s.BrightScale > 0f);
            Assert.True(s.BlurPasses >= 1f);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", previous);
        }
    }

    [Fact]
    public void ApplyOverrides_ForceOnDoesNotBorrowClassicBloomForModernMode()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", "1");
            var s = GpuTonemapSettings.ApplyOverrides(
                GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4));
            Assert.False(s.BloomEnabled);
            Assert.Equal(1f, s.AdaptFactor);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", previous);
        }
    }

    /// <summary>
    ///     FO4-NIGHT R1: Fallout 4 always draws its read ImageSpaceEffectHDR stage with DefaultImageSpace 0x167's
    ///     values, exteriors and interiors alike, whatever FALLOUT_VIEWER_MODERN_IMAGESPACE says, and bloom stays off
    ///     even under FALLOUT_VIEWER_BLOOM=1. Fallout 76 keeps GammaAces unless the variable opts it into
    ///     CreationModern (owner call 7.3). Near miss: HEAD's GammaAces for Fallout 4.
    /// </summary>
    [Fact]
    public void Fallout4UsesTheEngineStage_Fallout76KeepsTheModernOptIn()
    {
        var previous = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_MODERN_IMAGESPACE");
        var previousTonemap = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP");
        var previousBloom = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        try
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_MODERN_IMAGESPACE", null);
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP", null);
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", null);
            var skyrimDefault = GpuTonemapSettings.ForGame(BethesdaGame.Skyrim);
            Assert.Equal(GpuTonemapMode.EngineSkyrim, skyrimDefault.Mode);
            Assert.Equal(ImageSpaceModernFamily.Skyrim, skyrimDefault.ModernFamily);
            Assert.True(skyrimDefault.BloomEnabled);
            AssertFallout4EngineDefaults(GpuTonemapSettings.ForGame(BethesdaGame.Fallout4));
            AssertFallout4EngineDefaults(GpuTonemapSettings.ForGame(BethesdaGame.Fallout4, interior: true));
            Assert.NotEqual(GpuTonemapMode.GammaAces, GpuTonemapSettings.ForGame(BethesdaGame.Fallout4).Mode);
            var fallout76Default = GpuTonemapSettings.ForGame(BethesdaGame.Fallout76);
            Assert.Equal(GpuTonemapMode.GammaAces, fallout76Default.Mode);
            Assert.Null(fallout76Default.ModernFamily);

            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_MODERN_IMAGESPACE", "1");
            var skyrimEnabled = GpuTonemapSettings.ForGame(BethesdaGame.Skyrim);
            Assert.Equal(GpuTonemapMode.EngineSkyrim, skyrimEnabled.Mode);
            Assert.Equal(ImageSpaceModernFamily.Skyrim, skyrimEnabled.ModernFamily);
            Assert.True(skyrimEnabled.BloomEnabled);
            AssertFallout4EngineDefaults(GpuTonemapSettings.ForGame(BethesdaGame.Fallout4));
            var fallout76Enabled = GpuTonemapSettings.ForGame(BethesdaGame.Fallout76);
            Assert.Equal(GpuTonemapMode.CreationModern, fallout76Enabled.Mode);
            Assert.Equal(ImageSpaceModernFamily.Fallout4, fallout76Enabled.ModernFamily);
            Assert.False(fallout76Enabled.BloomEnabled); // modern bloom topology is not borrowed from FNV

            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", "1");
            Assert.False(GpuTonemapSettings.ForGame(BethesdaGame.Fallout4).BloomEnabled);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_MODERN_IMAGESPACE", previous);
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP", previousTonemap);
            Environment.SetEnvironmentVariable("FALLOUT_VIEWER_BLOOM", previousBloom);
        }
    }

    /// <summary>
    ///     FO4-NIGHT R3: the frame's AdaptFactor is k = 1 - powf(1 - 0.01 speed, 30 dt) (C4): speed 3 at 1/60 s gives
    ///     0x3C77A180 (design/vectors.txt), within 1 ulp of powf. Near misses: the CreationModern snap (1) and the
    ///     FO3/FNV factor speed^clamp(15 dt) (0.99975 for a clamped speed). dt 0, negative or NaN holds the history.
    /// </summary>
    [Fact]
    public void ResolvePerFrameAdaptation_Fallout4UsesThePowfFactor()
    {
        var settings = GpuTonemapSettings.Fallout4EngineDefaults with { EyeAdaptSpeed = 3f };

        var resolved = GpuTonemapSettings.ResolvePerFrameAdaptation(settings, 1f / 60f);

        Assert.InRange(BitConverter.SingleToInt32Bits(resolved.AdaptFactor), 0x3C77A17F, 0x3C77A181);
        Assert.Equal(Fallout4ImageSpaceReference.ResolveAdaptationFactor(3f, 1f / 60f), resolved.AdaptFactor);
        Assert.NotEqual(1f, resolved.AdaptFactor);
        Assert.True(resolved.AdaptFactor < 0.02f);
        Assert.Equal(0f, GpuTonemapSettings.ResolvePerFrameAdaptation(settings, 0f).AdaptFactor);
        Assert.Equal(0f, GpuTonemapSettings.ResolvePerFrameAdaptation(settings, -1f).AdaptFactor);
        Assert.Equal(0f, GpuTonemapSettings.ResolvePerFrameAdaptation(settings, float.NaN).AdaptFactor);
    }

    /// <summary>
    ///     Design review DR-03: the GUI's Hdr state keeps Fallout 4's engine stage without bloom, and the Sdr state is
    ///     LegacyClamp (Fallout 4 has no standalone cinematic effect). The Hdr branch keeps an authored bloom flag, so
    ///     the guarantee is the mode's traits: EngineFallout4 never schedules bloom. Near miss: EngineSkyrim with the
    ///     same flags does.
    /// </summary>
    [Fact]
    public void Fallout4EngineDefaults_FinalizeKeepsTheEngineStageWithoutBloom()
    {
        const ulong historyKey = 0x0F04;
        var defaults = GpuTonemapSettings.Fallout4EngineDefaults;

        var hdr = GpuTonemapSettings.FinalizeViewerPostProcessing(
            defaults, BethesdaGame.Fallout4, GpuTonemapGuiMode.Hdr, true, null, true, historyKey);
        Assert.Equal(GpuTonemapMode.EngineFallout4, hdr.Mode);
        Assert.False(hdr.BloomEnabled);
        Assert.Equal(historyKey, hdr.HistoryKey);

        var sdr = GpuTonemapSettings.FinalizeViewerPostProcessing(
            defaults, BethesdaGame.Fallout4, GpuTonemapGuiMode.Sdr, true, null, true, historyKey);
        Assert.Equal(GpuTonemapMode.LegacyClamp, sdr.Mode);
        Assert.False(sdr.BloomEnabled);

        var authoredBloom = GpuTonemapSettings.FinalizeViewerPostProcessing(
            defaults with { BloomEnabled = true, BrightScale = 1f },
            BethesdaGame.Fallout4, GpuTonemapGuiMode.Hdr, true, null, true, historyKey);
        Assert.True(authoredBloom.BloomEnabled);
        var plan = GpuTonemapExecutionPlan.Create(
            true, authoredBloom.Mode, authoredBloom.BloomEnabled, authoredBloom.BrightScale);
        Assert.True(plan.EngineMode);
        Assert.True(plan.AdaptiveMode);
        Assert.False(plan.BloomActive);
        Assert.True(GpuTonemapExecutionPlan.Create(true, GpuTonemapMode.EngineSkyrim, true, 1f).BloomActive);
    }

    private static void AssertFallout4EngineDefaults(GpuTonemapSettings settings)
    {
        Assert.Equal(GpuTonemapMode.EngineFallout4, settings.Mode);
        Assert.Equal(ImageSpaceModernFamily.Fallout4, settings.ModernFamily);
        Assert.False(settings.BloomEnabled);
        // DefaultImageSpace 0x167 (Fallout4.esm): HNAM 2, 0.02, 0.33, 0.1, 5, 1, 1, 0, 0.18; CNAM 1/1/1; tint amount 0.
        Assert.Equal(2f, settings.EyeAdaptSpeed);
        Assert.Equal(0.02f, settings.TonemapE);
        Assert.Equal(0.33f, settings.BrightClamp);
        Assert.Equal(0.1f, settings.BrightScale);
        Assert.Equal(5f, settings.AutoExposureMax);
        Assert.Equal(1f, settings.AutoExposureMin);
        Assert.Equal(1f, settings.SunlightScale);
        Assert.Equal(0f, settings.SkyScale);
        Assert.Equal(0.18f, settings.MiddleGray);
        Assert.Equal(1f, settings.Saturation);
        Assert.Equal(1f, settings.Brightness);
        Assert.Equal(1f, settings.Contrast);
        Assert.Equal(0f, settings.TintAmount);
        Assert.Null(settings.Fallout4Luts); // 0x167 names no color table: the identity (L10)
    }

    /// <summary>
    ///     FO3-IDENTITY C1-C3: Fallout3.exe 1.7.0.4 runs New Vegas's ADAPT easing (UpdateParams 0xBBD210 = FNV 0xBAE560):
    ///     k = EyeAdaptSpeed^clamp(15 dt, 0, 1) weights the current average, and a dt = 0 frame takes it whole. The two
    ///     games share the family defaults (DefaultImageSpaceInterior/Exterior are byte-identical records, D-2), so the
    ///     same settings resolve the same factor. Near misses: the unclamped exponent and the inverted weight.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResolvePerFrameAdaptation_Fallout3IsNewVegasReadRule(bool interior)
    {
        var fallout3 = GpuTonemapSettings.ForGame(BethesdaGame.Fallout3, interior);
        var newVegas = GpuTonemapSettings.ForGame(BethesdaGame.FalloutNewVegas, interior);

        Assert.Equal(newVegas, fallout3);
        Assert.Equal(GpuTonemapMode.EngineFo3Fnv, fallout3.Mode);
        Assert.Equal(0.9f, fallout3.EyeAdaptSpeed);
        foreach (var deltaSeconds in new[] { 0f, 1f / 120f, 1f / 60f, 1f / 15f, 0.1f, 0.5f })
        {
            var expected = MathF.Pow(0.9f, Math.Clamp(15f * deltaSeconds, 0f, 1f));
            Assert.Equal(expected, GpuTonemapSettings.ResolvePerFrameAdaptation(fallout3, deltaSeconds).AdaptFactor);
            Assert.Equal(expected, GpuTonemapSettings.ResolvePerFrameAdaptation(newVegas, deltaSeconds).AdaptFactor);
        }

        // The snap: a dt = 0 frame gives k = 0.9^0 = 1, the current luminance (C3), in both games.
        Assert.Equal(1f, GpuTonemapSettings.ResolvePerFrameAdaptation(fallout3, 0f).AdaptFactor);
        var half = GpuTonemapSettings.ResolvePerFrameAdaptation(fallout3, 0.5f).AdaptFactor;
        Assert.Equal(0.9f, half);
        Assert.NotEqual(MathF.Pow(0.9f, 15f * 0.5f), half);
        Assert.NotEqual(1f - MathF.Pow(0.9f, 1f), half);
    }

    [Fact]
    public void ResolvePerFrameAdaptation_SkyrimUsesRecoveredSlowAndFastFactors()
    {
        var settings = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with
        {
            Mode = GpuTonemapMode.EngineSkyrim,
            EyeAdaptSpeed = 30f,
            EyeAdaptStrength = 2f
        };
        const float deltaSeconds = 1f / 60f;
        var expected = SkyrimImageSpaceReference.ResolveAdaptationFactors(
            settings.EyeAdaptSpeed,
            settings.EyeAdaptStrength,
            deltaSeconds);

        var actual = GpuTonemapSettings.ResolvePerFrameAdaptation(settings, deltaSeconds);

        Assert.Equal(expected.Slow, actual.AdaptFactor, 6);
        Assert.Equal(expected.Fast, actual.AdaptFactorFast, 6);
    }

    [Fact]
    public void ModernReference_UsesAuthoredExposureClampAndCinematicOnly()
    {
        var settings = GpuTonemapSettings.ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
        {
            AutoExposureMin = 0.5f,
            AutoExposureMax = 2f,
            MiddleGray = 0.25f,
            Saturation = 1f,
            Brightness = 1f,
            Contrast = 1f,
            TintAmount = 0f
        };

        // Independent semantic oracle: clamp(middleGray / adaptedLuma, min, max).
        Assert.Equal(0.5f, ModernImageSpaceReference.ResolveExposure(1f, settings), 6);
        Assert.Equal(2f, ModernImageSpaceReference.ResolveExposure(0.01f, settings), 6);
        var output = ModernImageSpaceReference.Apply(new Vector3(0.1f, 0.2f, 0.3f), 0.125f, settings);
        Assert.Equal(0.2f, output.X, 6);
        Assert.Equal(0.4f, output.Y, 6);
        Assert.Equal(0.6f, output.Z, 6);
    }
}

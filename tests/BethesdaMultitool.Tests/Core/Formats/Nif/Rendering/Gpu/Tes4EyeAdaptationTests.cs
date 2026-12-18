using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins Oblivion's HDR eye adaptation and HDR values read in Oblivion.exe 1.2.0416 (OB-SKYHDR H1-H4, H6-H8, B3;
///     docs/formats/oblivion-sky-hdr-20261028.md). HDR006 computes <c>A = k x history + (1 - k) x average</c> with
///     <c>k = speed^clamp(15 dt, 0, 1)</c> and then clamps the length from above; the shader's ADAPT computes
///     <c>lerp(previous, current, AdaptFactor)</c>, so TES4's AdaptFactor is 1 - k. The series below apply that
///     documented ADAPT (lerp, then the vector-length clamp of tonemap.frag.hlsl) to production's AdaptFactor.
///     <para>
///         In <see cref="ProcessEnvironmentGroup" /> (review D4): <c>ForGame</c> and <c>ApplyOverrides</c> read the
///         process-wide <c>FALLOUT_VIEWER_TONEMAP</c> / <c>_BLOOM</c> / <c>_TES4_BLOOM_PASSES</c> / <c>_EXPOSURE</c>
///         variables that GpuTonemapSettingsTests sets. No test here sets one: a display-operator override is passed as
///         a settings value instead.
///     </para>
/// </summary>
[Collection(ProcessEnvironmentGroup.Name)]
public sealed class Tes4EyeAdaptationTests
{
    // Clear (0x38EEE) HNAM: speed 0.7, upper clamp 1.1, target 1.2.
    private static readonly GpuTonemapSettings Clear = GpuTonemapSettings.EngineTes4Defaults with
    {
        UpperLumClamp = 1.1f
    };

    /// <summary>
    ///     AdaptFactor = 1 - 0.7^clamp(15 dt, 0, 1): 0.085309 at 60 fps, 0.163340 at 30, 0.036472 at 144, 0.3 from 1/15 s
    ///     up, and 0 for a held (dt = 0) frame. Near miss: FO3/FNV's current weighting gives 0.914691 at 60 fps and 1 at
    ///     dt = 0.
    /// </summary>
    [Theory]
    [InlineData(1f / 60f, 0.085309f)]
    [InlineData(1f / 30f, 0.163340f)]
    [InlineData(1f / 144f, 0.036472f)]
    [InlineData(1f / 15f, 0.3f)]
    [InlineData(0.5f, 0.3f)]
    [InlineData(0f, 0f)]
    public void ResolvePerFrameAdaptation_Tes4WeightsHistory(float deltaSeconds, float expected)
    {
        Assert.Equal(ClassicAdaptWeighting.History, GpuTonemapSettings.EngineTes4Defaults.AdaptWeighting);

        var settings = GpuTonemapSettings.ResolvePerFrameAdaptation(Clear, deltaSeconds);

        Assert.InRange(settings.AdaptFactor, expected - 1e-5f, expected + 1e-5f);
        var current = GpuTonemapSettings.ResolvePerFrameAdaptation(
            Clear with { AdaptWeighting = ClassicAdaptWeighting.Current }, deltaSeconds);
        Assert.InRange(current.AdaptFactor, 1f - expected - 1e-5f, 1f - expected + 1e-5f);
        Assert.True(MathF.Abs(current.AdaptFactor - settings.AdaptFactor) > 0.3f);
    }

    /// <summary>
    ///     A 0.1 to 0.5 gray step reaches 90% of the way after 13 / 26 / 62 updates at 30 / 60 / 144 fps, the verifier's
    ///     0.400 / 0.417 / 0.424 s (B3). Near miss: the former current weighting gets there in 2 / 1 / 1.
    /// </summary>
    [Theory]
    [InlineData(30, 13, 2)]
    [InlineData(60, 26, 1)]
    [InlineData(144, 62, 1)]
    public void Tes4StepResponse_TakesEngineTime(int fps, int expectedUpdates, int currentWeightUpdates)
    {
        Assert.Equal(expectedUpdates, UpdatesTo90Percent(Clear, fps));
        Assert.Equal(currentWeightUpdates,
            UpdatesTo90Percent(Clear with { AdaptWeighting = ClassicAdaptWeighting.Current }, fps));
    }

    /// <summary>
    ///     The verifier's bright-half panorama (s31_adapt_model.py: a 90 degree view over a sky that is 1.0 on one half
    ///     and 0.1 on the other, swept through 360 degrees in 10 s at 60 fps): the read rule's series at frames 60, 300,
    ///     450 and 599, the clamp holding frames 60 to 150 at 1.1 / sqrt(3). Each near miss moves at least 200 of the 600
    ///     frames by more than 1e-4 (the verifier's float64 model: current weighting 259, per-second rate 387, no length
    ///     clamp 335; 337, 387 and 412 above 1e-7). This is the input that discriminates (review D5).
    /// </summary>
    [Fact]
    public void Tes4BrightHalfYawSweep_FollowsTheReadRule()
    {
        var read = BrightHalfSeries(Clear, static (settings, dt) =>
            GpuTonemapSettings.ResolvePerFrameAdaptation(settings, dt).AdaptFactor, clampLength: true);

        Assert.Equal(600, read.Length);
        Assert.InRange(read[60], 0.635085f - 1e-4f, 0.635085f + 1e-4f);
        Assert.InRange(read[150], 0.635085f - 1e-4f, 0.635085f + 1e-4f);
        Assert.InRange(read[300], 0.596281f - 1e-4f, 0.596281f + 1e-4f);
        Assert.InRange(read[450], 0.10008f - 1e-4f, 0.10008f + 1e-4f);
        Assert.InRange(read[599], 0.479569f - 1e-4f, 0.479569f + 1e-4f);

        var currentWeight = BrightHalfSeries(Clear with { AdaptWeighting = ClassicAdaptWeighting.Current },
            static (settings, dt) => GpuTonemapSettings.ResolvePerFrameAdaptation(settings, dt).AdaptFactor,
            clampLength: true);
        var perSecond = BrightHalfSeries(Clear, static (settings, dt) =>
            1f - MathF.Pow(settings.EyeAdaptSpeed, dt), clampLength: true);
        var noClamp = BrightHalfSeries(Clear, static (settings, dt) =>
            GpuTonemapSettings.ResolvePerFrameAdaptation(settings, dt).AdaptFactor, clampLength: false);

        Assert.True(Differing(read, currentWeight) >= 200, $"current weighting: {Differing(read, currentWeight)}");
        Assert.True(Differing(read, perSecond) >= 300, $"per-second rate: {Differing(read, perSecond)}");
        Assert.True(Differing(read, noClamp) >= 250, $"no clamp: {Differing(read, noClamp)}");
    }

    /// <summary>
    ///     Invariant, not a discriminator (H-yaw: every candidate rule holds it): a constant 0.4 average stays 0.4 for
    ///     600 updates and the HDR004 gain T / max(sum(A), T) stays 1, at any frame rate.
    /// </summary>
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void Tes4ConstantAverage_HoldsUnderAnyFrameRate(int fps)
    {
        var factor = GpuTonemapSettings.ResolvePerFrameAdaptation(Clear, 1f / fps).AdaptFactor;
        var adapted = 0.4f;
        for (var frame = 0; frame < 600; frame++)
        {
            adapted = Adapt(adapted, 0.4f, factor, Clear.UpperLumClamp, clampLength: true);
        }

        Assert.Equal(0.4f, adapted, 5);
        Assert.Equal(1f, Clear.TargetLum / MathF.Max(3f * adapted, Clear.TargetLum), 5);
    }

    /// <summary>FO3/FNV keep their own form (FO3-IDENTITY C1/C3): EngineExteriorDefaults' 0.9 gives 0.9^0.25.</summary>
    [Fact]
    public void FalloutKeepsCurrentWeighting()
    {
        Assert.Equal(ClassicAdaptWeighting.Current, GpuTonemapSettings.EngineExteriorDefaults.AdaptWeighting);
        Assert.Equal(ClassicAdaptWeighting.Current, GpuTonemapSettings.EngineInteriorDefaults.AdaptWeighting);

        var settings = GpuTonemapSettings.ResolvePerFrameAdaptation(GpuTonemapSettings.EngineExteriorDefaults, 1f / 60f);

        Assert.Equal(MathF.Pow(0.9f, 0.25f), settings.AdaptFactor, 6);
    }

    /// <summary>
    ///     An interior takes the exe's [BlurShaderHDRInterior] set (H7), whatever the weather's HNAM says: speed 0.5,
    ///     upper clamp 1, target 1, bright scale 2.25, bright clamp 0.225, radius 7, passes 1, emissive 1. Near miss: the
    ///     former route used the weather's HNAM speed 0.25 indoors.
    /// </summary>
    [Fact]
    public void ForOblivion_InteriorIgnoresWeatherHnam()
    {
        var hnam = new WeatherHdr { EyeAdaptSpeed = 0.25f, TargetLum = 3f, UpperLumClamp = 2f, BrightScale = 9f };

        var interior = GpuTonemapSettings.ForOblivion(hnam, null, 1f, interior: true, transitionActive: false);

        Assert.Equal(GpuTonemapSettings.EngineTes4InteriorDefaults, interior);
        Assert.Equal(0.5f, interior.EyeAdaptSpeed);
        Assert.Equal(1f, interior.UpperLumClamp);
        Assert.Equal(1f, interior.TargetLum);
        Assert.Equal(2.25f, interior.BrightScale);
        Assert.Equal(0.225f, interior.BrightClamp);
        Assert.Equal(7f, interior.BlurRadius);
        Assert.Equal(1f, interior.BlurPasses);
        Assert.Equal(1f, interior.EmissiveMult);
        Assert.Equal(ClassicAdaptWeighting.History, interior.AdaptWeighting);
        Assert.Equal(GpuTonemapSettings.ApplyOverrides(GpuTonemapSettings.EngineTes4InteriorDefaults),
            GpuTonemapSettings.ForGame(BethesdaGame.Oblivion, interior: true));

        var exterior = GpuTonemapSettings.ForOblivion(hnam, null, 1f, interior: false, transitionActive: false);
        Assert.Equal(0.25f, exterior.EyeAdaptSpeed);
        Assert.NotEqual(exterior.EyeAdaptSpeed, interior.EyeAdaptSpeed);
    }

    /// <summary>
    ///     Through a transition every effective field is outgoing + w x (current - outgoing) (H6): speed 0.5 to 0.7 at
    ///     w 0.25 gives 0.55; LUM ramp no tex 0 (the 1.1 default) to 1.5 gives 1.2; BlurPasses is the current weather's
    ///     (A-4). Near miss: the current weather alone (0.7).
    /// </summary>
    [Fact]
    public void ForOblivion_TransitionLerpsEffectiveFields()
    {
        var outgoing = new WeatherHdr { EyeAdaptSpeed = 0.5f, LumRampNoTex = 0f, BlurPasses = 1f, TargetLum = 1f };
        var current = new WeatherHdr { EyeAdaptSpeed = 0.7f, LumRampNoTex = 1.5f, BlurPasses = 3f, TargetLum = 2f };

        var blended = GpuTonemapSettings.ForOblivion(current, outgoing, 0.25f, interior: false, transitionActive: true);

        Assert.Equal(0.55f, blended.EyeAdaptSpeed, 5);
        Assert.Equal(1.2f, blended.Tes4LumRampNoTex, 5);
        Assert.Equal(1.25f, blended.TargetLum, 5);
        Assert.Equal(3f, blended.BlurPasses);
        var settled = GpuTonemapSettings.ForOblivion(current, outgoing, 0.25f, interior: false, transitionActive: false);
        Assert.Equal(0.7f, settled.EyeAdaptSpeed, 5);
        Assert.Equal(GpuTonemapSettings.ForOblivionWeather(current), settled);

        // An outgoing weather without HNAM lerps from the engine defaults.
        var fromDefaults = GpuTonemapSettings.ForOblivion(current, null, 0.5f, interior: false, transitionActive: true);
        Assert.Equal(0.7f, fromDefaults.EyeAdaptSpeed, 5);
        Assert.Equal(1.3f, fromDefaults.Tes4LumRampNoTex, 5);
    }

    [Fact]
    public void OblivionExteriorGrassUsesTheEffectiveWeatherDimmerBeforeTransition()
    {
        var current = new WeatherHdr { GrassDimmer = 2.5f };
        var outgoing = new WeatherHdr { GrassDimmer = -1f };
        var blended = GpuTonemapSettings.ForOblivion(current, outgoing, 0.25f,
            interior: false, transitionActive: true);
        Assert.Equal(1.6f, blended.GrassScale, 5); // 1.3 + 0.25 * (2.5 - 1.3)
        Assert.Equal(1.6f, GpuTonemapSettings.ResolveSceneGrassScale(blended, BethesdaGame.Oblivion, true, false), 5);
        Assert.Equal(1.3f, GpuTonemapSettings.ForOblivionWeather(null).GrassScale);
        Assert.Equal(2.5f, GpuTonemapSettings.ForOblivionWeather(current).GrassScale);
        Assert.Equal(1f, GpuTonemapSettings.ResolveSceneGrassScale(blended, BethesdaGame.Oblivion, false, false));
        Assert.Equal(1f, GpuTonemapSettings.ResolveSceneGrassScale(blended, BethesdaGame.Oblivion, true, true));
    }

    /// <summary>The LUM ramp no tex substitutes like every HNAM field: authored &gt; 0, else 1.1 (H6).</summary>
    [Fact]
    public void ForOblivionWeather_LumRampNoTexIsEffectiveValue()
    {
        Assert.Equal(1.1f, GpuTonemapSettings.EngineTes4Defaults.Tes4LumRampNoTex);
        Assert.Equal(1.3f, GpuTonemapSettings.ForOblivionWeather(new WeatherHdr { LumRampNoTex = 1.3f }).Tes4LumRampNoTex);
        Assert.Equal(1.1f, GpuTonemapSettings.ForOblivionWeather(new WeatherHdr { LumRampNoTex = -2f }).Tes4LumRampNoTex);
        Assert.Equal(1.1f, GpuTonemapSettings.ForOblivionWeather(new WeatherHdr()).Tes4LumRampNoTex);
    }

    /// <summary>
    ///     Under HDR Oblivion's cloud RGB takes the LUM ramp no tex (stated approximation A-1): (1, 0, 1.3) for a ramp of
    ///     1.3, whatever the display operator (passed as a settings value: the plain clamp); identity with HDR off. The read gate
    ///     (0x7BD6B6..0x7BD6ED) tests the HDR flag alone, so the interior argument changes nothing: an interior that
    ///     behaves like an exterior draws its clouds with the ramp. Near misses: CloudScale 1 under HDR, and identity
    ///     whenever the interior argument is set (BMT's former interior gate).
    /// </summary>
    [Fact]
    public void ResolveSceneSkyColorTransform_Tes4CloudScale()
    {
        var settings = GpuTonemapSettings.ForOblivionWeather(new WeatherHdr { LumRampNoTex = 1.3f });

        var hdr = GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Oblivion, true, false);

        Assert.Equal(new SceneSkyColorTransform(1f, 0f, 1.3f), hdr);
        Assert.NotEqual(1f, hdr.CloudScale);
        Assert.Equal(hdr, GpuTonemapSettings.ResolveSceneSkyColorTransform(
            settings with { Mode = GpuTonemapMode.LegacyClamp }, BethesdaGame.Oblivion, true, false));
        Assert.Equal(SceneSkyColorTransform.Identity,
            GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Oblivion, false, false));
        Assert.Equal(hdr, GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Oblivion, true, true));
        Assert.NotEqual(SceneSkyColorTransform.Identity,
            GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Oblivion, true, true));
        Assert.Equal(SceneSkyColorTransform.Identity,
            GpuTonemapSettings.ResolveSceneSkyColorTransform(settings, BethesdaGame.Oblivion, false, true));
        Assert.Equal(1f, SceneSkyColorTransform.Identity.CloudScale);
        // The transform's atmosphere lane stays neutral for Oblivion.
        Assert.Equal(1f, hdr.Scale);
        Assert.Equal(0f, hdr.Bias);
        // Fallout keeps identity (no modern family), so its clouds are not scaled.
        Assert.Equal(SceneSkyColorTransform.Identity, GpuTonemapSettings.ResolveSceneSkyColorTransform(
            GpuTonemapSettings.EngineExteriorDefaults, BethesdaGame.FalloutNewVegas, true, false));
    }

    private static int UpdatesTo90Percent(GpuTonemapSettings settings, int fps)
    {
        var factor = GpuTonemapSettings.ResolvePerFrameAdaptation(settings, 1f / fps).AdaptFactor;
        var adapted = 0.1f;
        const float threshold = 0.1f + (0.9f * (0.5f - 0.1f));
        for (var update = 1; update <= 10_000; update++)
        {
            adapted = Adapt(adapted, 0.5f, factor, settings.UpperLumClamp, clampLength: true);
            if (adapted >= threshold)
            {
                return update;
            }
        }

        return -1;
    }

    private static float[] BrightHalfSeries(
        GpuTonemapSettings settings, Func<GpuTonemapSettings, float, float> factorFor, bool clampLength)
    {
        const int fps = 60;
        const float seconds = 10f;
        var frames = (int)MathF.Round(seconds * fps);
        var dt = 1f / fps;
        var series = new float[frames];
        var factor = factorFor(settings, dt);
        float? adapted = null;
        for (var frame = 0; frame < frames; frame++)
        {
            var yaw = 360.0 * frame / (fps * (double)seconds);
            var average = (float)PanoramaAverage(yaw);
            // The first frame has no history (the pass's sentinel): the clamped average.
            adapted = adapted is { } previous
                ? Adapt(previous, average, factor, settings.UpperLumClamp, clampLength)
                : Adapt(average, average, 1f, settings.UpperLumClamp, clampLength: true);
            series[frame] = adapted.Value;
        }

        return series;
    }

    // A 90 degree view over a sky of 1.0 on yaw [0, 180) and 0.1 elsewhere, sampled at 1 degree (s31_adapt_model.py).
    private static double PanoramaAverage(double yawDegrees)
    {
        var low = yawDegrees - 45.0;
        var sum = 0.0;
        for (var i = 0; i < 90; i++)
        {
            var yaw = (((low + i + 0.5) % 360.0) + 360.0) % 360.0;
            sum += yaw < 180.0 ? 1.0 : 0.1;
        }

        return sum / 90.0;
    }

    // tonemap.frag.hlsl ApplyAdapt on a gray vector (v, v, v): lerp(previous, current, saturate(factor)), then the
    // vector-length clamp min(max(len, 0.01), U) / max(len, 0.01).
    private static float Adapt(float previous, float current, float factor, float upperClamp, bool clampLength)
    {
        var adapted = previous + ((current - previous) * Math.Clamp(factor, 0f, 1f));
        if (!clampLength)
        {
            return adapted;
        }

        var length = MathF.Sqrt(3f) * MathF.Abs(adapted);
        var safe = MathF.Max(length, 0.01f);
        return adapted * (MathF.Min(safe, upperClamp) / safe);
    }

    private static int Differing(float[] expected, float[] actual)
    {
        var count = 0;
        for (var i = 0; i < expected.Length; i++)
        {
            if (MathF.Abs(expected[i] - actual[i]) > 1e-4f)
            {
                count++;
            }
        }

        return count;
    }
}

using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The world view's sky host and the D3D12 sky renderers are Windows-only and GPU-bound, so these pins hold them to
///     the Oblivion rules the Core tests state (OB-SKYHDR; docs/formats/oblivion-sky-hdr-20261028.md):
///     Tes4SkyCloudRulesTests (the load-time cloud colors and the frame timer), Tes4EyeAdaptationTests (the cloud scale
///     and the HDR values), SkyMoonProfileTests (the additive moons and their shadow).
/// </summary>
public sealed class OblivionSkySourceContractTests
{
    /// <summary>
    ///     Oblivion draws its sky in the Sky Root attach order (Sky ctor 0x5411D0: atmosphere, stars, sun, Moons Root,
    ///     clouds; stated approximation A-11): atmosphere and stars, then the sun, the moon shadows and the moons, then
    ///     the clouds, so a cloud crosses in front of the moon's shadow disc. Near miss: the all-geometry-then-billboards
    ///     route, which painted the opaque shadow disc over every cloud.
    /// </summary>
    [Fact]
    public void Host_DrawsOblivionCelestialsBetweenStarsAndClouds()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var renderSky = SourceContract.Extract(source, "private void RenderSky(", "private void RenderSkyBillboards(");
        var oblivion = SourceContract.Extract(
            renderSky, "else if (exterior && game == BethesdaGame.Oblivion)", "        else\n");

        SourceContract.AssertOrder(
            oblivion,
            "RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);",
            "RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis);",
            "RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);");
        Assert.DoesNotContain("SkyGeometryPass12.All", oblivion, StringComparison.Ordinal);
        Assert.Contains("cloudColorScale: transform.CloudScale", renderSky, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Clouds::Initialize overwrites Oblivion's cloud vertex RGB with (1, 0, 0) at load (0x541790; OB-SKYHDR C8), and a
    ///     Clouds.nif without both root children raises the engine's text (C1), logged under the sky diagnostics.
    /// </summary>
    [Fact]
    public void Host_AppliesOblivionCloudLoadRules()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var layers = SourceContract.Extract(source, "private void AddSkyNifLayers(", "private static void ApplyCloudWeatherTransition(");

        Assert.Contains("type == SkyObjectType.Clouds && _data?.Game == BethesdaGame.Oblivion", layers, StringComparison.Ordinal);
        Assert.Contains("Tes4SkyCloudRules.LoadTimeVertexColors(sm.VertexColors, sm.Positions.Length / 3)", layers,
            StringComparison.Ordinal);
        Assert.Contains("Tes4SkyCloudRules.MissingLayerMessage", layers, StringComparison.Ordinal);
        Assert.Contains("cloudOrdinal < Tes4SkyCloudRules.RequiredCloudLayers", layers, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The HDR values: an Oblivion interior takes [BlurShaderHDRInterior] and a transition lerps both weathers' HNAM
    ///     (H6, H7). Near miss: the former single-weather factory everywhere.
    /// </summary>
    [Fact]
    public void Host_ResolvesOblivionHdrThroughTheInteriorAndTransitionFactory()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");

        SourceContract.AssertOrderIgnoringWhitespace(source,
            "GpuTonemapSettings.ForOblivion(",
            "activeWeather?.Hdr,",
            "weatherTransition.OutgoingWeather?.Hdr,",
            "weatherTransition.CurrentWeatherWeight,",
            "interior,",
            "transitionActive: weatherTransition.OutgoingWeather is not null))");
        Assert.DoesNotContain("GpuTonemapSettings.ForOblivionWeather(", source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The moon shadow reaches the billboard renderer between the moon blend and the pass, colored the sky-upper row
    ///     and capped by the stars' alpha (C22-C24), and the fDaytimeColorExtension GMST reaches the climate timing (C20).
    /// </summary>
    [Fact]
    public void Host_PassesTheMoonShadowAndTheDaytimeColorExtension()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var billboards = SourceContract.Extract(source, "private void RenderSkyBillboards(", "private float? GmstFloat(");

        SourceContract.AssertOrderIgnoringWhitespace(billboards,
            "_skyBillboards.Render(viewProj, camPos, camRight, camUp,",
            "moonProfile.MoonBlend,",
            "moonShadow,",
            "pass);");
        Assert.Contains("new SkyMoonShadowDraw(_moonShadowTexIndex, atmo.SkyTopColor, atmo.StarsDrawAlpha)", billboards,
            StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(_moonShadowTexResolver, _textureResolver12)", billboards, StringComparison.Ordinal);
        Assert.Contains("DaytimeColorExtensionHours = GmstFloat(\"fDaytimeColorExtension\")", source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each visible moon draws its shadow disc through the alpha PSO before its additive disc (C22-C24). Near miss: a
    ///     shadow drawn after the disc, or through the additive PSO (a white disc added to the sky).
    /// </summary>
    [Fact]
    public void BillboardRenderer_DrawsTheShadowBeforeEachMoon()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "SkyBillboardRenderer12.cs");
        var render = SourceContract.Extract(source, "public void Render(", "private void Draw(");
        var shadow = SourceContract.Extract(source, "private void DrawMoonShadow(", "public void Dispose()");

        SourceContract.AssertOrder(render,
            "DrawMoonShadow(moonShadow, viewProj, camPos, camRight, camUp, moonDir, moonHalfSize, moonFade);",
            "Draw(moonPso, viewProj, camPos, camRight, camUp, moonDir,",
            "DrawMoonShadow(moonShadow, viewProj, camPos, camRight, camUp, moon2Dir, moon2HalfSize, moon2Fade);",
            "Draw(moonPso, viewProj, camPos, camRight, camUp, moon2Dir,");
        Assert.Contains("Draw(_psoAlpha, viewProj, camPos, camRight, camUp, dir, halfSize, fade, s.Texture, s.Color, 1f);",
            shadow, StringComparison.Ordinal);
        Assert.Contains("MathF.Min(Math.Clamp(moonFade, 0f, 1f), Math.Clamp(s.StarsAlpha, 0f, 1f))", shadow,
            StringComparison.Ordinal);
        Assert.DoesNotContain("_psoAdditive", shadow, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Oblivion's cloud scroll integrates the engine timer's capped frame time before any layer advances (C16-C18),
    ///     and the cloud color scale multiplies the cloud tint only (A-1).
    /// </summary>
    [Fact]
    public void GeometryRenderer_CapsOblivionCloudTimeAndScalesCloudTint()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "SkyGeometryRenderer12.cs");

        SourceContract.AssertOrder(source,
            "if (game == BethesdaGame.Oblivion)",
            "scrollDeltaSeconds = Tes4SkyCloudRules.CloudFrameSeconds(scrollDeltaSeconds);",
            "state.Offset = WeatherCloudTransitionResolver.AdvanceOffset(");
        SourceContract.AssertOrder(source,
            "var currentTint = SampleTint(layer.CloudColor);",
            "if (float.IsFinite(cloudColorScale) && cloudColorScale > 0f)",
            "tint *= cloudColorScale;",
            "param = cloudOpacity * cloudAlphaFactor * layer.CloudWeatherWeight;");
        Assert.Equal(1, SourceContract.CountOccurrences(source, "tint *= cloudColorScale;"));
    }
}

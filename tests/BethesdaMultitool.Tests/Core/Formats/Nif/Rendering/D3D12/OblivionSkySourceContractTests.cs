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
    ///     BSSM_SKYBASEPRE contains the additive base, moons and clouds. Oblivion's accumulator processes
    ///     BSSM_SKYBASEPOST later, so the additive glare draws over clouds that already crossed the base.
    /// </summary>
    [Fact]
    public void Host_DrawsOblivionBaseAndMoonsBeforeCloudsAndGlareAfterThem()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var renderSky = SourceContract.Extract(source, "private void RenderSky(", "private void RenderSkyBillboards(");
        var oblivion = SourceContract.Extract(
            renderSky, "else if (exterior && (game == BethesdaGame.Oblivion || (game == BethesdaGame.Skyrim && !waterReflection)))", "        else\n");

        SourceContract.AssertOrder(
            oblivion,
            "RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);",
            "billboardBasis, SkyBillboardPass12.AdditiveSunBaseAndMoons);",
            "RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);",
            "if (!waterReflection)",
            "billboardBasis, SkyBillboardPass12.SunGlare);");
        Assert.DoesNotContain("SkyGeometryPass12.All", oblivion, StringComparison.Ordinal);
        foreach (var file in new[] { "WorldView3DControl.Frame.cs", "WorldView3DControl.SceneCapture.cs" })
        {
            var sourceFile = SourceContract.ReadAppSource(file);
            var mirrored = sourceFile.Split("RenderSky(Matrix4x4.CreateScale(1f, 1f, -1f)", StringSplitOptions.None);
            Assert.Equal(3, mirrored.Length);
            foreach (var call in mirrored.Skip(1))
            {
                Assert.Contains("waterReflection: true", call[..call.IndexOf(");", StringComparison.Ordinal)],
                    StringComparison.Ordinal);
            }
        }
        var billboards = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif",
            "Rendering", "D3D12", "SkyBillboardRenderer12.cs");
        SourceContract.AssertOrderIgnoringWhitespace(billboards,
            "var drawAdditiveBase = pass is SkyBillboardPass12.All or SkyBillboardPass12.AdditiveSunBaseAndMoons;",
            "var drawAdditiveGlare = pass is SkyBillboardPass12.All or SkyBillboardPass12.SunGlare;",
            "if (drawAdditiveGlare &&", "Draw(_psoAdditive", "sunGlareHalfSize, sunGlareFade, sunGlareTex",
            "if (drawAdditiveBase &&", "Draw(_psoAdditive", "sunDiscHalfSize, sunFade, sunDiscTex",
            "var renderMoons = pass is SkyBillboardPass12.All or SkyBillboardPass12.SunGlareAndMoons or SkyBillboardPass12.AdditiveSunBaseAndMoons;");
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

    [Fact]
    public void OblivionUsesEachStarShapesOwnTexture()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var layers = SourceContract.Extract(source, "private void AddSkyNifLayers(", "private static void ApplyCloudWeatherTransition(");
        SourceContract.AssertOrder(layers,
            "texIndex = ResolveSkyTexture(sm.DiffuseTexturePath);",
            "if (texIndex == uint.MaxValue && _data?.Game != BethesdaGame.Oblivion)",
            "texIndex = ResolveSkyTexture(ProbeFirstExisting(StarCandidates));",
            "if (texIndex == uint.MaxValue) continue;");
        Assert.Contains("moon.HasMoon && _data?.Game != BethesdaGame.Oblivion ? ProbeFirstExisting(StarCandidates)",
            source, StringComparison.Ordinal);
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
            "pass, moonProfile.TextureAlphaExponent,");
        Assert.Contains("new SkyMoonShadowDraw(_moonShadowTexIndex, atmo.SkyTopColor, atmo.StarsDrawAlpha,", billboards,
            StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(billboards,
            "moonProfile.OblivionShadowFade(false, _gameHour, _gameDay, masserSpeed, masserFadeEnd,",
            "GmstFloat(\"fMasserAngleShadowEarlyFade\")),",
            "moonProfile.OblivionShadowFade(true, _gameHour, _gameDay, secundaSpeed, secundaFadeEnd,",
            "GmstFloat(\"fSecundaAngleShadowEarlyFade\")))");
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
            "DrawMoonShadow(moonShadow, viewProj, camPos, camRight, camUp, moonDir, moonHalfSize, secondary: false);",
            "if (moonFade > 0.001f && moonTex != NoTexture)",
            "Draw(moonPso, viewProj, camPos, camRight, camUp, moonDir,",
            "DrawMoonShadow(moonShadow, viewProj, camPos, camRight, camUp, moon2Dir, moon2HalfSize, secondary: true);",
            "if (moon2Fade > 0.001f && moon2Tex != NoTexture)",
            "Draw(moonPso, viewProj, camPos, camRight, camUp, moon2Dir,");
        Assert.Contains("Draw(_psoAlpha, viewProj, camPos, camRight, camUp, dir, halfSize, fade, s.Texture, s.Color, 1f);",
            shadow, StringComparison.Ordinal);
        Assert.Contains("MathF.Min(secondary ? s.SecondaryFade : s.PrimaryFade, Math.Clamp(s.StarsAlpha, 0f, 1f))", shadow,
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

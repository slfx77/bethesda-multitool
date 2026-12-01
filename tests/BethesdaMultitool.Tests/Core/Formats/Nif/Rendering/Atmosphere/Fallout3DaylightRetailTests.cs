using System.Numerics;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Fallout 3 daylight on the retail masters (FO3-SUN). Fallout3_PC.exe 1.7.0.4 runs New Vegas's Sun::Update
///     (0x6C92D0), Sky::FillColorBlend (0x6C2DD0, four bands, windows widened by fDaytimeColorExtension 0.5) and
///     Lighting30 light negation (0xBDAAB0). The expected values are an independent float32 model of that code reading
///     the master's stored bytes (FO3-SUN measure/m01_fo3_masters.py and m02_fo3_model.py: WastelandClear's NAM0,
///     WastelandClimate's TNAM 30 / 54 / 96 / 120 and the GMSTs 800 / -100 / -100), not the production helpers. The
///     installed Fallout3.esm (<see cref="RealAssetPaths.Masters.Fallout3" />, the same file as the 2026-2-15 Steam
///     build's, SHA-256 d9fb0a33...0d06), the build's five DLC masters and the 2008-8-22 Xbox 360 master are each
///     loaded through <see cref="RealAssetEsmCache" /> and skipped when absent.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class Fallout3DaylightRetailTests
{
    private const uint WastelandClearFormId = 0x00064609;
    private const uint WastelandClimateFormId = 0x00017907;
    private const float ColorTolerance = 1e-5f;
    private const float DirectionTolerance = 1e-5f;

    private static readonly float[] Hours = [5.25f, 6f, 12f, 16.5f, 18f, 19.5f, 20.25f, 2f];

    /// <summary>
    ///     The resolver's ambient (NAM0 type 3), sun color (type 4, unscaled) and light at eight hours against the
    ///     model (HDR off). Near misses on the same data, each BMT's former Fallout 3 rule: the disc as the light at
    ///     12:00 (0.78 away in its largest component), the authored windows' ambient at 18:00 (Unknown's, 5.2/255
    ///     away) and the color times the disc alpha at 19:30 (black, 122.7/255 away).
    /// </summary>
    [Theory]
    [InlineData(5.25f, 0.261438f, 0.394771f, 0.427451f, 0.448366f, 0.354248f, 0.219608f, 0.979687f, 0.141797f,
        0.141797f)]
    [InlineData(6f, 0.244444f, 0.436601f, 0.427451f, 0.724183f, 0.414379f, 0.109804f, 0.984732f, 0.123091f, 0.123091f)]
    [InlineData(12f, 0.254902f, 0.529412f, 0.619608f, 1f, 0.807843f, 0.666667f, 0.399004f, 0.648381f, 0.648381f)]
    [InlineData(16.5f, 0.259259f, 0.498039f, 0.578649f, 0.970370f, 0.722440f, 0.548148f, -0.961130f, 0.195230f,
        0.195230f)]
    [InlineData(18f, 0.272331f, 0.403922f, 0.455773f, 0.881482f, 0.466231f, 0.192593f, -0.978866f, 0.144605f,
        0.144605f)]
    [InlineData(19.5f, 0.276688f, 0.368627f, 0.430937f, 0.481046f, 0.351634f, 0.242266f, -0.981614f, 0.134972f,
        0.134972f)]
    [InlineData(20.25f, 0.277996f, 0.356863f, 0.428322f, 0.249673f, 0.308497f, 0.307625f, -0.974817f, 0.157691f,
        0.157691f)]
    [InlineData(2f, 0.278431f, 0.352941f, 0.427451f, 0.172549f, 0.294118f, 0.329412f, 0.839140f, 0.384606f, 0.384606f)]
    public async Task WastelandClear_MatchesTheEngineModel(float hour, float ambientR, float ambientG,
        float ambientB, float sunR, float sunG, float sunB, float lightX, float lightY, float lightZ)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Fallout3.esm"));
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);

        var resolved = ResolveWastelandClear(result, hour, BethesdaGame.Fallout3);

        VectorAssert.Equal(new Vector3(ambientR, ambientG, ambientB), resolved.AmbientColor, ColorTolerance);
        VectorAssert.Equal(new Vector3(sunR, sunG, sunB), resolved.SunColor, ColorTolerance);
        VectorAssert.Equal(new Vector3(lightX, lightY, lightZ), resolved.SunWorldDirection, DirectionTolerance);

        if (hour.Equals(12f))
        {
            var disc = Vector3.Abs(resolved.SunBillboardDirection - resolved.SunWorldDirection);
            Assert.True(MathF.Max(disc.X, MathF.Max(disc.Y, disc.Z)) > 0.37f, "the light is the disc's direction");
        }

        if (hour.Equals(18f))
        {
            var authoredWindows = ResolveWastelandClear(result, hour, BethesdaGame.Unknown);
            var ambientShift = Vector3.Abs(authoredWindows.AmbientColor - resolved.AmbientColor);
            Assert.True(MathF.Max(ambientShift.X, MathF.Max(ambientShift.Y, ambientShift.Z)) > 2f / 255f,
                "the 0.5 h color-window extension does not move the dusk ambient");
        }

        if (hour.Equals(19.5f))
        {
            Assert.True(Vector3.Distance(resolved.SunColor, resolved.SunColor * resolved.SunIntensity) > 2f / 255f,
                "the sun color still fades with the disc visibility");
        }
    }

    /// <summary>
    ///     The 2008-8-22 Xbox 360 master stores WastelandClear's NAM0 with each color word byte-reversed and the same
    ///     TNAM and sun GMSTs (FO3-SUN m01, Measured), so once read it resolves exactly as the PC master at every hour
    ///     of <see cref="WastelandClear_MatchesTheEngineModel" />. This pins the data, not the Xbox 360 executable,
    ///     which is not read (the rule there is Inferred from Fallout3_PC.exe and New Vegas's Xbox 360 read).
    /// </summary>
    [Fact]
    public async Task WastelandClear_Xbox360MasterResolvesAsThePcMaster()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var pcPath = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(pcPath is null, RealAssetPaths.SkipMessage("Fallout3.esm"));
        var xboxPath = RealAssetPaths.Consoles.Fallout3X360Master();
        Assert.SkipWhen(xboxPath is null, RealAssetPaths.SkipMessage("The Fallout 3 Xbox 360 master"));
        var pc = await RealAssetEsmCache.LoadAsync(pcPath, TestContext.Current.CancellationToken);
        var pcResolved = Hours.Select(hour => ResolveWastelandClear(pc, hour, BethesdaGame.Fallout3)).ToArray();
        var xbox = await RealAssetEsmCache.LoadAsync(xboxPath, TestContext.Current.CancellationToken);

        for (var i = 0; i < Hours.Length; i++)
        {
            var resolved = ResolveWastelandClear(xbox, Hours[i], BethesdaGame.Fallout3);
            Assert.Equal(pcResolved[i].AmbientColor, resolved.AmbientColor);
            Assert.Equal(pcResolved[i].SunColor, resolved.SunColor);
            Assert.Equal(pcResolved[i].SunWorldDirection, resolved.SunWorldDirection);
        }
    }

    /// <summary>
    ///     The six Fallout 3 masters' 45 weathers all store four NAM0 bands (160 bytes: Fallout3.esm 27, Anchorage 4,
    ///     ThePitt 7, BrokenSteel 4, PointLookout 3, Zeta 0; FO3-SUN m01, Measured), so BMT's high-noon pivot, which
    ///     Fallout 3's FillColorBlend lacks, is never reached on retail data. No master authors fDaytimeColorExtension
    ///     or fSunAlphaTransTime, so the executable's 0.5 and 2.0 apply. A failure names the weather or the master.
    /// </summary>
    [Fact]
    public async Task Fallout3Masters_StoreFourBandsAndNoWindowGmsts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var expectedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Fallout3.esm"] = 27,
            ["Anchorage.esm"] = 4,
            ["ThePitt.esm"] = 7,
            ["BrokenSteel.esm"] = 4,
            ["PointLookout.esm"] = 3,
            ["Zeta.esm"] = 0
        };
        var total = 0;
        foreach (var (plugin, expectedCount) in expectedCounts)
        {
            var path = plugin.Equals("Fallout3.esm", StringComparison.OrdinalIgnoreCase)
                ? RealAssetPaths.Masters.Fallout3()
                : RealAssetPaths.Fallout3Builds.Steam2026(plugin);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(plugin));
            var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
            var weathers = loaded.Records.Weather;
            Assert.True(weathers.Count == expectedCount,
                $"{plugin}: {weathers.Count} weathers, expected {expectedCount}");
            foreach (var weather in weathers)
            {
                Assert.True(weather.Colors.Count == 10 &&
                            weather.Colors.All(static color =>
                                color.Bands.HighNoon is null && !color.Bands.HasModernTransitions),
                    $"{plugin} {weather.EditorId} 0x{weather.FormId:X8} does not store exactly four bands");
            }

            var settings = GameSettingRegistry.BuildIndex(loaded.Records.GameSettings);
            Assert.False(settings.ContainsKey("fDaytimeColorExtension"), $"{plugin} authors fDaytimeColorExtension");
            Assert.False(settings.ContainsKey("fSunAlphaTransTime"), $"{plugin} authors fSunAlphaTransTime");
            total += weathers.Count;
        }

        Assert.Equal(45, total);
    }

    private static AtmosphereState.Resolved ResolveWastelandClear(UnifiedAnalysisResult result, float hour,
        BethesdaGame game)
    {
        var weather = Assert.Single(result.Records.Weather, static record => record.FormId == WastelandClearFormId);
        Assert.Equal("WastelandClear", weather.EditorId);
        var climateRecord = Assert.Single(result.Records.Climate,
            static record => record.FormId == WastelandClimateFormId);
        Assert.Equal("WastelandClimate", climateRecord.EditorId);
        var climate = AtmosphereState.ClimateTiming.FromClimateData(climateRecord.Timing);
        var settings = GameSettingRegistry.BuildIndex(result.Records.GameSettings);
        float? Gmst(string editorId) => settings.TryGetValue(editorId, out var setting) ? setting.FloatValue : null;

        return AtmosphereState.Resolve(hour, weather, climate, game: game,
            sunXExtreme: Gmst("fSunXExtreme"), sunYExtreme: Gmst("fSunYExtreme"),
            sunAlphaTransitionHours: Gmst("fSunAlphaTransTime"), sunZExtreme: Gmst("fSunZExtreme"));
    }
}

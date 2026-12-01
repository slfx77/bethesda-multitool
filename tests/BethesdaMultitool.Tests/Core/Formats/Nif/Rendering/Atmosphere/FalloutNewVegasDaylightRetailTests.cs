using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     New Vegas daylight on the retail masters (FNV-DAYLIGHT). The masters come from the staged builds, never an
///     installed copy: the 2022-5-24 Steam build's FalloutNV.esm (the file the verifier read) and its nine DLC and pack
///     masters, and the 2026-2-15 Steam build's Fallout3.esm with its five DLC masters, each loaded through
///     <see cref="RealAssetEsmCache" /> and skipped when its build is not staged.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FalloutNewVegasDaylightRetailTests
{
    private const uint WastelandClearFormId = 0x000FFC88;
    private const uint DefaultClimateFormId = 0x0008809B;
    private const float ColorTolerance = 1e-5f;
    private const float DirectionTolerance = 1e-5f;

    private static readonly string[] NewVegasAddOns =
    [
        "DeadMoney.esm", "HonestHearts.esm", "OldWorldBlues.esm", "LonesomeRoad.esm", "GunRunnersArsenal.esm",
        "CaravanPack.esm", "ClassicPack.esm", "MercenaryPack.esm", "TribalPack.esm"
    ];

    private static readonly string[] Fallout3Masters =
        ["Fallout3.esm", "Anchorage.esm", "ThePitt.esm", "BrokenSteel.esm", "PointLookout.esm", "Zeta.esm"];

    private static readonly string[] SunGmsts = ["fSunXExtreme", "fSunYExtreme", "fSunZExtreme"];

    /// <summary>
    ///     The resolver's constants at five hours against the verifier's float32 engine model
    ///     (verify/three_hours_verify.json: NVWastelandClear under NVDefaultClimate, the ESM's GMSTs, HDR off). Near
    ///     misses on the same data: the former disc direction at 12:00 (more than 0.37 away), the former color x
    ///     visibility at 19:30 and the authored windows' ambient at 19:30 (Unknown, the stand-in profile Fallout 3
    ///     used before FO3-SUN; each more than 2/255 away).
    /// </summary>
    [Theory]
    [InlineData(9f, 0.352941f, 0.426471f, 0.556863f, 1f, 0.890196f, 0.666667f, 0.955330f, 0.208979f, 0.208979f)]
    [InlineData(12f, 0.388235f, 0.470588f, 0.603922f, 1f, 0.890196f, 0.666667f, 0.628539f, 0.549972f, 0.549972f)]
    [InlineData(18f, 0.341176f, 0.411765f, 0.541176f, 1f, 0.890196f, 0.666667f, -0.970714f, 0.169875f, 0.169875f)]
    [InlineData(18.5f, 0.491765f, 0.534118f, 0.704314f, 1f, 0.805490f, 0.530196f, -0.975612f, 0.155211f, 0.155211f)]
    [InlineData(19.5f, 0.709020f, 0.707451f, 0.927843f, 0.930196f, 0.692549f, 0.425098f, -0.982357f, 0.132240f, 0.132240f)]
    public async Task WastelandClear_MatchesTheVerifiedEngineModel(float hour, float ambientR, float ambientG,
        float ambientB, float sunR, float sunG, float sunB, float lightX, float lightY, float lightZ)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.Steam2022();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The 2022-5-24 Steam build's FalloutNV.esm"));
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var weather = Assert.Single(result.Records.Weather, static record => record.FormId == WastelandClearFormId);
        Assert.Equal("NVWastelandClear", weather.EditorId);
        var climateRecord = Assert.Single(result.Records.Climate, static record => record.FormId == DefaultClimateFormId);
        Assert.Equal("NVDefaultClimate", climateRecord.EditorId);
        var climate = AtmosphereState.ClimateTiming.FromClimateData(climateRecord.Timing);
        var settings = GameSettingRegistry.BuildIndex(result.Records.GameSettings);
        float? Gmst(string editorId) => settings.TryGetValue(editorId, out var setting) ? setting.FloatValue : null;

        var resolved = AtmosphereState.Resolve(hour, weather, climate, game: BethesdaGame.FalloutNewVegas,
            sunXExtreme: Gmst("fSunXExtreme"), sunYExtreme: Gmst("fSunYExtreme"),
            sunAlphaTransitionHours: Gmst("fSunAlphaTransTime"), sunZExtreme: Gmst("fSunZExtreme"));

        VectorAssert.Equal(new Vector3(ambientR, ambientG, ambientB), resolved.AmbientColor, ColorTolerance);
        VectorAssert.Equal(new Vector3(sunR, sunG, sunB), resolved.SunColor, ColorTolerance);
        VectorAssert.Equal(new Vector3(lightX, lightY, lightZ), resolved.SunWorldDirection, DirectionTolerance);

        if (hour.Equals(12f))
        {
            var disc = Vector3.Abs(resolved.SunBillboardDirection - resolved.SunWorldDirection);
            Assert.True(MathF.Max(disc.X, MathF.Max(disc.Y, disc.Z)) > 0.37f, "the light is the disc's direction");
        }

        if (hour.Equals(19.5f))
        {
            Assert.True(Vector3.Distance(resolved.SunColor, resolved.SunColor * resolved.SunIntensity) > 2f / 255f,
                "the sun color still fades with the disc visibility");
            var authoredWindows = AtmosphereState.Resolve(hour, weather, climate, game: BethesdaGame.Unknown);
            var ambientShift = Vector3.Abs(authoredWindows.AmbientColor - resolved.AmbientColor);
            Assert.True(MathF.Max(ambientShift.X, MathF.Max(ambientShift.Y, ambientShift.Z)) > 2f / 255f,
                "the 0.5 h color-window extension does not move the dusk ambient");
        }
    }

    /// <summary>
    ///     FalloutNV.esm carries the three sun GMSTs 800 / -100 / -100 (C17), and no DLC or pack master overrides
    ///     them, so the profile fallbacks equal every retail load order's values.
    /// </summary>
    [Fact]
    public async Task NewVegasMasters_CarryTheSunGmstsOnlyInFalloutNv()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.Steam2022();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The 2022-5-24 Steam build's FalloutNV.esm"));
        var master = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var settings = GameSettingRegistry.BuildIndex(master.Records.GameSettings);
        Assert.Equal(800f, settings["fSunXExtreme"].FloatValue);
        Assert.Equal(-100f, settings["fSunYExtreme"].FloatValue);
        Assert.Equal(-100f, settings["fSunZExtreme"].FloatValue);
        var profile = SkySunProfile.ForGame(BethesdaGame.FalloutNewVegas);
        Assert.Equal((800f, -100f, -100f),
            (profile.DefaultSunXExtreme, profile.DefaultSunYExtreme, profile.DefaultSunZExtreme));

        foreach (var addOn in NewVegasAddOns)
        {
            var addOnPath = RealAssetPaths.NewVegasBuilds.Steam2022(addOn);
            Assert.SkipWhen(addOnPath is null, RealAssetPaths.SkipMessage("The 2022-5-24 Steam build's " + addOn));
            var loaded = await RealAssetEsmCache.LoadAsync(addOnPath, TestContext.Current.CancellationToken);
            var overrides = loaded.Records.GameSettings
                .Select(static setting => setting.EditorId)
                .OfType<string>()
                .Where(static editorId => SunGmsts.Contains(editorId, StringComparer.OrdinalIgnoreCase))
                .ToArray();
            Assert.True(overrides.Length == 0, $"{addOn} overrides {string.Join(", ", overrides)}");
        }
    }

    /// <summary>
    ///     The 46 retail climates (FalloutNV.esm 31, DeadMoney 5, HonestHearts 4, LonesomeRoad 5, OldWorldBlues 1, the
    ///     other five masters none) all have strictly ordered windows that AtmosphereState's normalization leaves
    ///     unchanged, so FillColorBlend's data-error branch (C2) is unreachable in retail (approximation A-8). A
    ///     failure names the climate.
    /// </summary>
    [Fact]
    public async Task NewVegasClimates_AreOrderedAndNormalizationInvariant()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var expectedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["FalloutNV.esm"] = 31, ["DeadMoney.esm"] = 5, ["HonestHearts.esm"] = 4, ["OldWorldBlues.esm"] = 1,
            ["LonesomeRoad.esm"] = 5, ["GunRunnersArsenal.esm"] = 0, ["CaravanPack.esm"] = 0, ["ClassicPack.esm"] = 0,
            ["MercenaryPack.esm"] = 0, ["TribalPack.esm"] = 0
        };
        var total = 0;
        foreach (var (plugin, expectedCount) in expectedCounts)
        {
            var path = RealAssetPaths.NewVegasBuilds.Steam2022(plugin);
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The 2022-5-24 Steam build's " + plugin));
            var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
            var climates = loaded.Records.Climate.Where(static climate => climate.Timing is not null).ToArray();
            Assert.True(climates.Length == expectedCount, $"{plugin}: {climates.Length} climates, expected {expectedCount}");
            foreach (var climate in climates)
            {
                var timing = AtmosphereState.ClimateTiming.FromClimateData(climate.Timing);
                var name = $"{plugin} {climate.EditorId} 0x{climate.FormId:X8}";
                Assert.True(timing.SunriseBeginHour < timing.SunriseEndHour &&
                            timing.SunriseEndHour < timing.SunsetBeginHour &&
                            timing.SunsetBeginHour < timing.SunsetEndHour, name + " is not strictly ordered");
                // AtmosphereState.NormalizeWindows' clamps, restated: each bound must already lie inside them.
                Assert.True(timing.SunriseBeginHour is >= 0f and <= 11f, name + " sunrise begin is clamped");
                Assert.True(timing.SunriseEndHour >= timing.SunriseBeginHour + 0.1f && timing.SunriseEndHour <= 11.5f,
                    name + " sunrise end is clamped");
                Assert.True(timing.SunsetEndHour >= timing.SunriseEndHour + 0.2f && timing.SunsetEndHour <= 24f,
                    name + " sunset end is clamped");
                Assert.True(timing.SunsetBeginHour >= timing.SunriseEndHour + 0.1f &&
                            timing.SunsetBeginHour <= timing.SunsetEndHour - 0.1f, name + " sunset begin is clamped");
            }

            total += climates.Length;
        }

        Assert.Equal(46, total);
    }

    /// <summary>
    ///     Fallout3.esm carries the same three GMSTs, 800 / -100 / -100, and no Fallout 3 DLC overrides them (designer
    ///     census D2). Fallout3_PC.exe reads them through the same Sun::Update (FO3-SUN; Fallout3DaylightRetailTests).
    /// </summary>
    [Fact]
    public async Task Fallout3Masters_CarryTheSameSunGmsts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        foreach (var plugin in Fallout3Masters)
        {
            var path = RealAssetPaths.SampleFile($@"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data\{plugin}");
            Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The 2026-2-15 Fallout 3 Steam build's " + plugin));
            var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
            var settings = GameSettingRegistry.BuildIndex(loaded.Records.GameSettings);
            if (plugin == "Fallout3.esm")
            {
                Assert.Equal(800f, settings["fSunXExtreme"].FloatValue);
                Assert.Equal(-100f, settings["fSunYExtreme"].FloatValue);
                Assert.Equal(-100f, settings["fSunZExtreme"].FloatValue);
                continue;
            }

            Assert.True(SunGmsts.All(name => !settings.ContainsKey(name)), $"{plugin} overrides a sun GMST");
        }
    }
}

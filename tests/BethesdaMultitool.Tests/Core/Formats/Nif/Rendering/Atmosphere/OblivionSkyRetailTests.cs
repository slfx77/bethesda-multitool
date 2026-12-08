using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Retail authority for Oblivion's sky (OB-SKYHDR; docs/formats/oblivion-sky-hdr-20261028.md): Clear's cloud layers,
///     speeds and scroll, Clouds.nif's two domes in root-child order with the load-time colors, the widened NAM0 windows
///     and the stars on DefaultClimate, the effective HNAM census, and the moon textures. The master is the installed
///     Oblivion.esm (<see cref="RealAssetPaths.Masters.Oblivion" />; byte-identical to the 2022-6-18 Steam build's, the
///     design review's cmp), the meshes and textures the BSAs beside it.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionSkyRetailTests
{
    private const uint ClearFormId = 0x00038EEE;
    private const uint DefaultClimateFormId = 0x0000015F;

    [Fact]
    public async Task ClearAtmosphereKeepsSeparateHorizonLowerUpperAndFogAtBothPlateaus()
    {
        var records = await LoadRecordsAsync();
        var weather = records.Weather.Single(static record => record.FormId == ClearFormId);
        var timing = DefaultClimateTiming(records);
        AssertRows(12f, new(152, 189, 235), new(152, 197, 241), new(100, 141, 191), new(100, 146, 191));
        AssertRows(0f, new(3, 15, 29), new(5, 16, 31), new(0, 3, 13), new(4, 16, 28));

        void AssertRows(float hour, Vector3 horizon, Vector3 lower, Vector3 upper, Vector3 fog)
        {
            var resolved = AtmosphereState.Resolve(hour, weather, timing, game: BethesdaGame.Oblivion);
            Assert.InRange(Vector3.Distance(horizon / 255f, resolved.SkyHorizonColor), 0f, 1e-5f);
            Assert.InRange(Vector3.Distance(lower / 255f, resolved.SkyLowerColor), 0f, 1e-5f);
            Assert.InRange(Vector3.Distance(upper / 255f, resolved.SkyTopColor), 0f, 1e-5f);
            Assert.InRange(Vector3.Distance(fog / 255f, resolved.FogColor), 0f, 1e-5f);
        }
    }

    [Fact]
    public void FixedAtmosphereUsesTheUntaggedFirstChildAndItsAuthoredCoverage()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Oblivion - Meshes.bsa"));
        using var archive = ArchiveReader.Open(path);
        var bytes = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\atmosphere.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, nif));
        var index = AuthoredSkyArchitecture.OblivionAtmosphereBlock(bytes, nif);
        Assert.Equal(1, index);
        var shape = Assert.Single(model.Submeshes, mesh => mesh.SourceBlockIndex == index);
        Assert.Equal("AtmosphereDome:0", shape.ShapeName);
        Assert.Null(shape.SkyType);
        Assert.Equal(337 * 3, shape.Positions.Length);
        var colors = Assert.IsType<byte[]>(shape.VertexColors);
        var rows = colors.Chunk(4).ToArray();
        Assert.Equal(337, rows.Length);
        Assert.Equal(24, rows.Count(static c => c[3] == 0));
        Assert.Equal(120, rows.Count(static c => c[3] is > 0 and < 255));
        Assert.Equal(193, rows.Count(static c => c[3] == 255));
        Assert.Equal(new byte[] { 255, 32, 0 }, rows[4][..3]);
    }

    /// <summary>
    ///     Clear binds DNAM (Sky\CloudsClear.dds), NAM0 type 9 and DATA byte 2 (19) to layer 0 and CNAM
    ///     (Sky\CloudsClear02.dds), type 2 and byte 1 (42) to layer 1, along V (C1, C3, C4-C7, C16-C18). Near miss: the
    ///     former mapping put CNAM on layer 0.
    /// </summary>
    [Fact]
    public async Task Clear_BindsEngineLayers()
    {
        var clear = await LoadClearAsync();

        Assert.Equal(25, clear.Data!.WindSpeed);
        Assert.Equal(@"Sky\CloudsClear.dds", clear.CloudLayers[0].Texture, ignoreCase: true);
        Assert.Equal(@"Sky\CloudsClear02.dds", clear.CloudLayers[1].Texture, ignoreCase: true);
        Assert.Equal(19f / 255f, clear.CloudLayers[0].SpeedV);
        Assert.Equal(42f / 255f, clear.CloudLayers[1].SpeedV);
        Assert.Equal(0f, clear.CloudLayers[0].SpeedU);
        Assert.Equal(0f, clear.CloudLayers[1].SpeedU);
        Assert.Same(clear.Colors[9], clear.CloudLayers[0].Color);
        Assert.Same(clear.Colors[2], clear.CloudLayers[1].Color);
        Assert.NotEqual(clear.CloudLayers[1].Texture, clear.CloudLayers[0].Texture);
    }

    /// <summary>The climate's Stars.nif supplies four distinct NiTexturingProperty base maps in child order.</summary>
    [Fact]
    public void StarsNif_ExtractsFourAuthoredLayerTextures()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("Oblivion - Meshes.bsa"));
        using var archive = ArchiveReader.Open(archivePath);
        var data = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\stars.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(data, nif));
        Assert.Equal(new[] { "Stars:0", "Stars:1", "Stars:2", "Stars:3" },
            model.Submeshes.Select(static shape => shape.ShapeName));
        string[] textures = [@"textures\sky\SkyStars.dds", @"textures\sky\SkyNebula01.dds",
            @"textures\sky\SkyStars01.dds", @"textures\sky\SkyStars02.dds"];
        Assert.Equal(textures, model.Submeshes.Select(static shape => shape.DiffuseTexturePath),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>After one 60 s step V is 0.0438293 (layer 0) and 0.0968858 (layer 1), U 0 (the verifier's emulation).</summary>
    [Fact]
    public async Task Clear_ScrollAfterSixtySeconds()
    {
        var clear = await LoadClearAsync();

        var upper = WeatherCloudTransitionResolver.OffsetAtTime(
            WeatherCloudMotion.Resolve(clear, clear.CloudLayers[0], 0, BethesdaGame.Oblivion), 60f);
        var lower = WeatherCloudTransitionResolver.OffsetAtTime(
            WeatherCloudMotion.Resolve(clear, clear.CloudLayers[1], 1, BethesdaGame.Oblivion), 60f);

        Assert.InRange(upper.Y, 0.0438293f - 2e-6f, 0.0438293f + 2e-6f);
        Assert.InRange(lower.Y, 0.0968858f - 2e-6f, 0.0968858f + 2e-6f);
        Assert.Equal(0f, upper.X);
        Assert.Equal(0f, lower.X);
    }

    /// <summary>
    ///     Clouds.nif's cloud shapes extract in root-child order, CloudDome:0 (289 vertices) then CloudDome:1 (145),
    ///     which pins the Inferred ordinal binding (B1). After the load-time overwrite (C8) all 434 RGB are (255, 0, 0)
    ///     and every alpha is the stored one. Near-miss counts on the stored bytes (d04): R = 0 on 121 vertices (all on
    ///     CloudDome:1), alpha below 255 on 168 (96 + 72).
    /// </summary>
    [Fact]
    public void CloudsNif_ExtractsDomesInRootChildOrder()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Meshes.bsa");
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("Oblivion - Meshes.bsa"));
        using var archive = ArchiveReader.Open(archivePath);
        var data = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\clouds.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(data, nif));

        var domes = model.Submeshes
            .Where(static shape => shape.ShapeName?.StartsWith("CloudDome", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();

        Assert.Equal(2, domes.Length);
        Assert.Equal("CloudDome:0", domes[0].ShapeName);
        Assert.Equal("CloudDome:1", domes[1].ShapeName);
        Assert.Equal(289, domes[0].Positions.Length / 3);
        Assert.Equal(145, domes[1].Positions.Length / 3);

        var redZero = 0;
        var translucent = 0;
        foreach (var dome in domes)
        {
            var count = dome.Positions.Length / 3;
            var stored = Assert.IsType<byte[]>(dome.VertexColors);
            var loaded = Tes4SkyCloudRules.LoadTimeVertexColors(stored, count);
            for (var v = 0; v < count; v++)
            {
                Assert.Equal(255, loaded[v * 4]);
                Assert.Equal(0, loaded[(v * 4) + 1]);
                Assert.Equal(0, loaded[(v * 4) + 2]);
                Assert.Equal(stored[(v * 4) + 3], loaded[(v * 4) + 3]);
                redZero += stored[v * 4] == 0 ? 1 : 0;
                translucent += stored[(v * 4) + 3] < 255 ? 1 : 0;
            }
        }

        Assert.Equal(121, redZero);
        Assert.Equal(168, translucent);
    }

    /// <summary>
    ///     Oblivion.esm authors fDaytimeColorExtension 1.0 (exe default 0.5) and DefaultClimate's TNAM gives 6/10/16/20 h.
    ///     Clear at 06:00: type 9 (layer 0) (0.4141176, 0.3882353, 0.3686275), type 2 (layer 1) (0.4094118, 0.345098,
    ///     0.3207843), the verifier's emulated Sky::UpdateColors (C20). Over types 0, 2 and 9 at the verifier's 14 hours,
    ///     27 of 42 samples differ from the unwidened windows (d01).
    /// </summary>
    [Fact]
    public async Task Clear_ColorsAtDawnUseAuthoredExtension()
    {
        var records = await LoadRecordsAsync();
        var settings = GameSettingRegistry.BuildIndex(records.GameSettings);
        Assert.Equal(1f, settings["fDaytimeColorExtension"].FloatValue);
        var clear = records.Weather.Single(static weather => weather.FormId == ClearFormId);
        var timing = DefaultClimateTiming(records) with
        {
            DaytimeColorExtensionHours = settings["fDaytimeColorExtension"].FloatValue
        };
        Assert.Equal(6f, timing.SunriseBeginHour);
        Assert.Equal(10f, timing.SunriseEndHour);
        Assert.Equal(16f, timing.SunsetBeginHour);
        Assert.Equal(20f, timing.SunsetEndHour);

        AssertRgb(new Vector3(0.4141176f, 0.3882353f, 0.3686275f),
            AtmosphereState.SampleCloudColor(clear.CloudLayers[0].Color!, 6f, timing, BethesdaGame.Oblivion));
        AssertRgb(new Vector3(0.4094118f, 0.345098f, 0.3207843f),
            AtmosphereState.SampleCloudColor(clear.CloudLayers[1].Color!, 6f, timing, BethesdaGame.Oblivion));

        float[] hours = [2f, 5.5f, 6f, 7f, 8f, 9.5f, 10.5f, 12f, 15.5f, 16.5f, 18f, 19.5f, 20.5f, 21f];
        var differing = 0;
        foreach (var type in new[] { 0, 2, 9 })
        {
            foreach (var hour in hours)
            {
                var widened = AtmosphereState.SampleWeatherColor(clear.Colors[type], hour, timing, BethesdaGame.Oblivion);
                var authored = AtmosphereState.SampleWeatherColor(clear.Colors[type], hour, timing, BethesdaGame.Unknown);
                differing += Vector3.Distance(widened, authored) > 1e-5f ? 1 : 0;
            }
        }

        Assert.Equal(27, differing);
    }

    /// <summary>Stars::Update on DefaultClimate with the authored 1.0 h (C21): the emulated 10-hour schedule (d05).</summary>
    [Fact]
    public async Task Stars_DefaultClimateSchedule()
    {
        var records = await LoadRecordsAsync();
        var settings = GameSettingRegistry.BuildIndex(records.GameSettings);
        var timing = DefaultClimateTiming(records) with
        {
            DaytimeColorExtensionHours = settings["fDaytimeColorExtension"].FloatValue
        };

        (float Hour, float Alpha)[] schedule =
        [
            (5f, 1f), (6f, 0.6f), (7f, 0.2f), (8f, 0f), (12f, 0f), (18f, 0f), (19f, 0.2f), (20f, 0.6f), (21f, 1f),
            (2f, 1f)
        ];
        foreach (var (hour, alpha) in schedule)
        {
            Assert.Equal(alpha, AtmosphereState.ResolveStarVisibility(hour, timing, BethesdaGame.Oblivion), 4);
        }
    }

    /// <summary>
    ///     The 37 retail WTHRs each carry a 56-byte HNAM; after the "&gt; 0, else the exe default" substitution (H6) the
    ///     effective eye-adapt speed, target, upper clamp and LUM ramp no tex take the census values (d02), and no
    ///     effective speed leaves (0, 1), so the unclamped TES4 speed (R6) never meets the FO3/FNV clamp's bounds.
    /// </summary>
    [Fact]
    public async Task Hnam_EffectiveCensus()
    {
        var records = await LoadRecordsAsync();
        var weathers = records.Weather;
        Assert.Equal(37, weathers.Count);
        Assert.All(weathers, static weather => Assert.NotNull(weather.Hdr));

        var effective = weathers.Select(static weather => GpuTonemapSettings.ForOblivionWeather(weather.Hdr)).ToArray();

        Assert.Equal(Census((0.3, 1), (0.5, 8), (0.7, 27), (0.9, 1)), Histogram(effective, static s => s.EyeAdaptSpeed));
        Assert.Equal(Census((0.75, 3), (1.0, 7), (1.15, 1), (1.2, 26)), Histogram(effective, static s => s.TargetLum));
        Assert.Equal(Census((1.0, 23), (1.1, 7), (1.2, 6), (1.3, 1)), Histogram(effective, static s => s.UpperLumClamp));
        Assert.Equal(Census((1.0, 9), (1.1, 16), (1.11, 3), (1.2, 4), (1.3, 2), (1.5, 3)),
            Histogram(effective, static s => s.Tes4LumRampNoTex));
        Assert.All(effective, static s => Assert.InRange(s.EyeAdaptSpeed, 0.01f, 0.999f));
    }

    /// <summary>
    ///     masser_new.dds and secunda_new.dds decode black (8 x 8 DXT1, 56 data bytes zero), so the additive moon adds
    ///     nothing at new moon (C22). MoonShadow.dds is a 512 x 512 DXT3 white disc: 198,379 opaque texels,
    ///     59,665 clear texels and 4,100 partially transparent texels. Every stored 4-bit alpha bin is preserved.
    /// </summary>
    [Fact]
    public void MoonTextures_NewMoonIsBlackAndShadowIsDisc()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archivePath = RealAssetPaths.SteamGameFile("Oblivion", @"Data\Oblivion - Textures - Compressed.bsa");
        Assert.SkipWhen(archivePath is null, RealAssetPaths.SkipMessage("Oblivion - Textures - Compressed.bsa"));
        using var archive = ArchiveReader.Open(archivePath);

        foreach (var path in new[] { @"textures\sky\masser_new.dds", @"textures\sky\secunda_new.dds" })
        {
            var stub = Assert.IsType<DecodedTexture>(DdsTextureDecoder.Decode(
                Assert.IsType<byte[]>(archive.ReadFile(path))));
            for (var i = 0; i < stub.Pixels.Length; i += 4)
            {
                Assert.Equal(0, stub.Pixels[i] | stub.Pixels[i + 1] | stub.Pixels[i + 2]);
            }
        }

        var shadow = Assert.IsType<DecodedTexture>(DdsTextureDecoder.Decode(
            Assert.IsType<byte[]>(archive.ReadFile(@"textures\sky\moonshadow.dds"))));
        Assert.Equal(512, shadow.Width);
        Assert.Equal(512, shadow.Height);
        var alphaCounts = new int[16];
        var white = 0;
        for (var i = 0; i < shadow.Pixels.Length; i += 4)
        {
            var alpha = shadow.Pixels[i + 3];
            Assert.Equal(0, alpha % 17);
            alphaCounts[alpha / 17]++;
            white += shadow.Pixels[i] == 255 && shadow.Pixels[i + 1] == 255 && shadow.Pixels[i + 2] == 255 ? 1 : 0;
        }

        // Independent census of the original DXT3 alpha nibbles, also reproduced by Pillow. The partially
        // transparent texels must survive decoding; counting every non-opaque texel as clear discards them.
        int[] expectedAlphaCounts =
            [59_665, 476, 353, 302, 232, 295, 251, 183, 239, 226, 171, 264, 232, 362, 514, 198_379];
        Assert.Equal(expectedAlphaCounts, alphaCounts);
        Assert.Equal(512 * 512, white);
    }

    private static async Task<WeatherRecord> LoadClearAsync()
    {
        var records = await LoadRecordsAsync();
        return records.Weather.Single(static weather => weather.FormId == ClearFormId);
    }

    private static async Task<RecordCollection> LoadRecordsAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.Masters.Oblivion();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage("Oblivion.esm"));
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        return loaded.Records;
    }

    private static AtmosphereState.ClimateTiming DefaultClimateTiming(RecordCollection records)
    {
        var climate = records.Climate.Single(static climate => climate.FormId == DefaultClimateFormId);
        return AtmosphereState.ClimateTiming.FromClimateData(climate.Timing);
    }

    private static SortedDictionary<double, int> Census(params (double Value, int Count)[] entries)
    {
        return new SortedDictionary<double, int>(entries.ToDictionary(static e => e.Value, static e => e.Count));
    }

    private static SortedDictionary<double, int> Histogram(
        GpuTonemapSettings[] settings, Func<GpuTonemapSettings, float> field)
    {
        var histogram = new SortedDictionary<double, int>();
        foreach (var value in settings.Select(s => Math.Round(field(s), 2)))
        {
            histogram[value] = histogram.GetValueOrDefault(value) + 1;
        }

        return histogram;
    }

    private static void AssertRgb(Vector3 expected, Vector4 actual)
    {
        Assert.True(Vector3.Distance(expected, new Vector3(actual.X, actual.Y, actual.Z)) <= 1e-5f,
            $"Expected {expected}, got {actual}.");
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The Daggerfall exterior sky through Shared's screen background contract (<see cref="DaggerfallSkyBackground" />) and
///     the world source (<see cref="DaggerfallWorldSky" />): which scenes declare one, its clock, Describe and Fill as the
///     renderer computes them, the Inspection line and every reason a sky is declined.
/// </summary>
public sealed class DaggerfallSkyBackgroundTests
{
    private const string CityExterior = "daggerfall/location/17/1/exterior";
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";

    /// <summary>
    ///     The sky has no clock (one moment's still picture, owner call O11): zero frames a second, which Shared refuses a
    ///     tick interval, and first frame 1, the solid clears' and the Redguard sky's, so a Maps pane that shows an exterior
    ///     first seeds its counter where a Redguard sky starts. ⛔ Near miss: the Brotherhood of Steel clear's 0.
    /// </summary>
    [Fact]
    public void Clock_IsNone_AndStartsWhereTheRedguardSkyStarts()
    {
        var background = new DaggerfallSkyBackground(DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231)));

        ScreenBackgroundClock.Validate(background);

        Assert.Equal(0d, background.FramesPerSecond);
        Assert.Equal(1L, background.FirstFrame);
        Assert.Equal(RedguardSkyClock.FirstFrame, background.FirstFrame);
        Assert.Throws<ArgumentException>(() => ScreenBackgroundClock.Interval(background));
    }

    /// <summary>
    ///     ⚑ Test City's exterior (no CLIMATE.PAK, so the presentation default climate 231, class 5) declares FALL.EXE's sky
    ///     at the default moment: SKY16.DAT time step 31, whose proof frame facing north is FALL.EXE's own synthetic noon
    ///     frame (the resource's noon_yaw0 row, index and colors), and every block instance's Inspection shows it on its
    ///     Background line. With CLIMATE.PAK (Test City reads the ocean value 223, class 3) the sky is declined because the
    ///     install holds no SKY24.DAT (⛔ near miss: 223 indexed raw would ask for the desert's SKY08.DAT); without PAL.RAW it
    ///     is declined with that reason. The dungeon keeps its frame clear.
    /// </summary>
    [Fact]
    public async Task ExteriorScene_DeclaresTheSky()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallSkyTestData.PalRaw(), sky: true);
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        var entry = Entry(catalog, CityExterior);

        var scene = await source.LoadExteriorSceneAsync(entry, token);

        Assert.NotNull(scene);
        var background = Assert.IsType<DaggerfallSkyBackground>(scene.Document.ScreenBackground);
        Assert.Same(scene.Sky, background.Renderer);
        Assert.Null(scene.SkyReason);
        var state = background.Renderer.State;
        Assert.Equal(DaggerfallSkyState.Recommended(231), state);
        Assert.Equal((16, 31), (state.SkyFileNumber, state.TimeStep));
        var noon = DaggerfallSkyTestData.GoldenRows().Single(static row => row.Name == "noon_yaw0");
        var frame = background.Renderer.NativeFrame(0, 0);
        Assert.Equal(noon.IndexDigest, DaggerfallSkyTestData.IndexSha256(frame));
        Assert.Equal(noon.RgbDigest, DaggerfallSkyTestData.RgbSha256(frame, background.Renderer.Colors));
        var details = DaggerfallWorldInspection.ScenePresentation(entry, scene)
            .DescribeElement!(DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, 0, 0));
        Assert.NotNull(details);
        Assert.Contains(new KeyValuePair<string, string>(DaggerfallWorldSky.PropertyName, background.Renderer.Summary()),
            details.Properties);

        var dungeon = await source.LoadSceneAsync(Entry(catalog, HoldDungeon), token);
        Assert.NotNull(dungeon);
        Assert.IsType<ClassicSolidScreenBackground>(dungeon.Document.ScreenBackground);

        using var ocean = DaggerfallWorldTestData.CreateInstall(rasters: true, palRaw: DaggerfallSkyTestData.PalRaw(),
            sky: true);
        await using var oceanSource = DaggerfallWorldSource.Open(ocean.Root);
        var oceanCatalog = await oceanSource.LoadCatalogAsync(token);
        var oceanScene = await oceanSource.LoadExteriorSceneAsync(Entry(oceanCatalog, CityExterior), token);
        Assert.NotNull(oceanScene);
        Assert.Equal(223, oceanScene.Level.Climate.Climate);
        Assert.Null(oceanScene.Document.ScreenBackground);
        Assert.Null(oceanScene.Sky);
        Assert.Equal("the install holds no SKY24.DAT", oceanScene.SkyReason);
        Assert.Equal("none, the viewer's clear color: the install holds no SKY24.DAT", DaggerfallWorldSky.Describe(oceanScene));

        using var bare = DaggerfallWorldTestData.CreateInstall(sky: true);
        await using var bareSource = DaggerfallWorldSource.Open(bare.Root);
        var bareCatalog = await bareSource.LoadCatalogAsync(token);
        var bareScene = await bareSource.LoadExteriorSceneAsync(Entry(bareCatalog, CityExterior), token);
        Assert.NotNull(bareScene);
        Assert.Null(bareScene.Document.ScreenBackground);
        Assert.Equal("FALL.EXE shows its sky through PAL.RAW's DAC state, and the install holds no PAL.RAW",
            bareScene.SkyReason);
    }

    /// <summary>
    ///     Describe and Fill are the renderer's at the request's size and camera: 1920 x 1080 facing north (the start pose)
    ///     is A 0, B 0, texel for pixel; looking down 22.5 degrees is A 128; an 8192 x 4320 target gets the capped 4096 x 2160
    ///     image; Fill refuses an image of another key or size and writes nothing then.
    /// </summary>
    [Fact]
    public void DescribeAndFill_AreTheRenderers()
    {
        var renderer = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var background = new DaggerfallSkyBackground(renderer);
        var request = new ScreenBackgroundRequest(1920, 1080, Camera(DaggerfallWorldFrame.MapUp), 1);

        var image = background.Describe(request);

        var expected = renderer.Describe(1920, 1080, 0, 0);
        Assert.Equal((expected.Width, expected.Height, expected.ContentKey), (image.Width, image.Height, image.ContentKey));
        var pixels = new uint[image.Width * image.Height];
        background.Fill(request, image, new ScreenBackgroundPixels(pixels, image.Width, image.Height));
        var own = new uint[image.Width * image.Height];
        renderer.Fill(expected, new ScreenBackgroundPixels(own, image.Width, image.Height));
        Assert.Equal(own, pixels);
        var indices = renderer.Indices(expected);
        Assert.Equal(renderer.Colors[indices[540 * 1920 + 7]], pixels[540 * 1920 + 7]);

        var eighth = MathF.PI / 8;
        var down = background.Describe(new ScreenBackgroundRequest(1920, 1080,
            Camera(new Vector3(0, -MathF.Sin(eighth), -MathF.Cos(eighth))), 1));
        Assert.Equal(renderer.Describe(1920, 1080, 128, 0).ContentKey, down.ContentKey);

        var capped = background.Describe(new ScreenBackgroundRequest(8192, 4320, Camera(DaggerfallWorldFrame.MapUp), 1));
        Assert.Equal((4096, 2160), (capped.Width, capped.Height));

        var untouched = new uint[image.Width * image.Height];
        Assert.Throws<ArgumentException>(() => background.Fill(request,
            new ScreenBackgroundImage(image.Width, image.Height, image.ContentKey ^ 1),
            new ScreenBackgroundPixels(untouched, image.Width, image.Height)));
        Assert.Throws<ArgumentException>(() => background.Fill(request, capped,
            new ScreenBackgroundPixels(untouched, image.Width, image.Height)));
        Assert.All(untouched, static pixel => Assert.Equal(0u, pixel));
    }

    /// <summary>
    ///     ⚑ The world sky declines what the install cannot give, with the reason (review F10): a SKY16.DAT one byte short, a
    ///     NITE02I0.IMG of the wrong length, a NIGHTSKY.COL that is no COL, a missing HAZE.000 in fog; the intact files give
    ///     the day, fog and night renderers (the control).
    /// </summary>
    [Fact]
    public void WorldSky_DeclinesWithTheReason()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallSkyTestData.PalRaw(), sky: true);
        var located = DaggerfallWorldInstall.Locate(install.Root);
        var palRaw = DaggerfallSkyTestData.PalRawPalette();
        var noon = DaggerfallSkyState.Recommended(231);
        var fog = new DaggerfallSkyState(523_440, 231, 3, 0, DaggerfallSkyView.Full, 1);
        var night = new DaggerfallSkyState(523_920, 231, 0, 0, DaggerfallSkyView.Full, 1);

        Assert.NotNull(new DaggerfallWorldSky().Load(located, palRaw, null, noon).Sky);
        Assert.NotNull(new DaggerfallWorldSky().Load(located, palRaw, null, fog).Sky);
        Assert.NotNull(new DaggerfallWorldSky().Load(located, palRaw, null, night).Sky);

        File.WriteAllBytes(Path.Combine(install.Arena2, DaggerfallSkyTestData.SkyName), DaggerfallSkyTestData.Sky()[..^1]);
        var (shortSky, shortReason) = new DaggerfallWorldSky().Load(located, palRaw, null, noon);
        Assert.Null(shortSky);
        Assert.StartsWith("SKY16.DAT does not read: ", shortReason, StringComparison.Ordinal);
        Assert.Contains("got 7758079", shortReason, StringComparison.Ordinal);

        File.WriteAllBytes(Path.Combine(install.Arena2, DaggerfallSkyTestData.NightImageName),
            DaggerfallSkyTestData.NightImage()[..^1]);
        var (shortNight, nightReason) = new DaggerfallWorldSky().Load(located, palRaw, null, night);
        Assert.Null(shortNight);
        Assert.Equal("NITE02I0.IMG is 112127 bytes; FALL.EXE reads 112,128 (512 x 219, no header)", nightReason);

        var badCol = DaggerfallSkyTestData.NightSky();
        badCol[4] = 0;
        File.WriteAllBytes(Path.Combine(install.Arena2, "NIGHTSKY.COL"), badCol);
        var (noCol, colReason) = new DaggerfallWorldSky().Load(located, palRaw, null, night);
        Assert.Null(noCol);
        Assert.StartsWith("NIGHTSKY.COL does not read as a COL palette: ", colReason, StringComparison.Ordinal);

        File.Delete(Path.Combine(install.Arena2, "HAZE.000"));
        var (noHaze, hazeReason) = new DaggerfallWorldSky().Load(located, palRaw, null, fog);
        Assert.Null(noHaze);
        Assert.Equal("the install holds no HAZE.000", hazeReason);

        var (noPalette, paletteReason) = new DaggerfallWorldSky().Load(located, null, "PAL.RAW does not read: test", noon);
        Assert.Null(noPalette);
        Assert.Equal("FALL.EXE shows its sky through PAL.RAW's DAC state, and PAL.RAW does not read: test", paletteReason);
    }

    /// <summary>A camera frame at the origin facing <paramref name="forward" />, world up +Y.</summary>
    private static CameraFrame Camera(Vector3 forward)
    {
        return new CameraFrame(new CameraPose(Vector3.Zero, forward, DaggerfallWorldFrame.WorldUp),
            CameraLens.Perspective(MathF.PI / 3, 1, 1000), 16f / 9f);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}

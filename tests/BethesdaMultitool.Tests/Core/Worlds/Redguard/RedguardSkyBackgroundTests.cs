using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The Redguard sky through Shared's screen background contract (<see cref="RedguardSkyBackground" />): which scenes
///     declare one, its clock, and Describe and Fill as the renderer computes them, in Shared's pixel layout.
/// </summary>
public sealed class RedguardSkyBackgroundTests
{
    /// <summary>The image rows compared: the top, the band's last row, the first background row and the bottom.</summary>
    private static readonly int[] SampledRows = [0, 539, 540, 1079];

    /// <summary>
    ///     TEST under world 1 declares its drifting band (12 frames a second, Assumed; first frame 1), HALL the clear (no
    ///     clock), and an install without SYSTEM.INI no background; every declared source passes Shared's clock check.
    /// </summary>
    [Fact]
    public async Task Scenes_DeclareTheirWorldsBackground()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = RedguardWorldTestData.CreateInstall(sky: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);

        var test = await source.LoadSceneAsync(Entry(catalog, "redguard/map/TEST"), token);
        var hall = await source.LoadSceneAsync(Entry(catalog, "redguard/map/HALL"), token);

        Assert.NotNull(test);
        Assert.NotNull(hall);
        var band = Assert.IsType<RedguardSkyBackground>(test.Document.ScreenBackground);
        Assert.Equal((12d, 1L), (band.FramesPerSecond, band.FirstFrame));
        Assert.True(band.Renderer.IsBand);
        var clear = Assert.IsType<RedguardSkyBackground>(hall.Document.ScreenBackground);
        Assert.Equal(0d, clear.FramesPerSecond);
        ScreenBackgroundClock.Validate(band);
        ScreenBackgroundClock.Validate(clear);

        using var bare = RedguardWorldTestData.CreateInstall();
        await using var bareSource = RedguardWorldSource.Open(bare.Root);
        var bareCatalog = await bareSource.LoadCatalogAsync(token);
        var none = await bareSource.LoadSceneAsync(Entry(bareCatalog, "redguard/map/TEST"), token);
        Assert.NotNull(none);
        Assert.Null(none.Document.ScreenBackground);
    }

    /// <summary>
    ///     Describe and Fill are the renderer's at the request's size, camera and frame: 1920 x 1080 facing the map's top
    ///     at frame 7 is A 0, B 0, n 7, texel for pixel; a 8192 x 4320 target gets the capped 4096 x 2160 image.
    /// </summary>
    [Fact]
    public void DescribeAndFill_AreTheRenderers()
    {
        var renderer = RedguardSkyRenderer.Band(Settings(), RedguardSkyTestData.Tables(41, 512));
        var background = new RedguardSkyBackground(renderer);
        var camera = new CameraFrame(new CameraPose(Vector3.Zero, RedguardWorldFrame.MapUp, RedguardWorldFrame.WorldUp),
            CameraLens.Perspective(MathF.PI / 3, 1, 1000), 16f / 9f);
        var request = new ScreenBackgroundRequest(1920, 1080, camera, 7);

        var image = background.Describe(request);

        var expected = renderer.Describe(1920, 1080, 0, 0, 7);
        Assert.Equal((expected.Width, expected.Height, expected.ContentKey), (image.Width, image.Height, image.ContentKey));
        var pixels = new uint[image.Width * image.Height];
        background.Fill(request, image, new ScreenBackgroundPixels(pixels, image.Width, image.Height));
        var row = new uint[image.Width];
        foreach (var y in SampledRows)
        {
            renderer.Fill(expected, y, row);
            Assert.Equal(row, pixels.AsSpan(y * image.Width, image.Width).ToArray());
        }

        var capped = background.Describe(new ScreenBackgroundRequest(8192, 4320, camera, 7));
        Assert.Equal((4096, 2160), (capped.Width, capped.Height));
    }

    /// <summary>The sky packs a pixel as Shared's rows hold it: red, green, blue, then an opaque alpha.</summary>
    [Fact]
    public void PixelLayout_IsShareds()
    {
        Assert.Equal(ScreenBackgroundPixels.Pack(1, 2, 3), RedguardSkyTables.Pack(1, 2, 3));
        Assert.Equal(ScreenBackgroundPixels.Pack(255, 0, 128), RedguardSkyTables.Pack(255, 0, 128));
    }

    private static RedguardSkySettings Settings()
    {
        return new RedguardSkySettings
        {
            WorldIndex = 1,
            Resolution = 2,
            ScreenMode = RedguardScreenMode.Mode320x400,
            ScreenScale = 256,
            SkyDisable = 0,
            SkyMove = 1,
            XRotate = 3,
            YRotate = 40,
            XRotateSource = RedguardSkyRotateSource.SystemIni,
            YRotateSource = RedguardSkyRotateSource.SystemIni,
            SkyPath = "system\\sky61.GXA",
            PalettePath = "3DART\\island.COL",
            HazeNumber = 1,
            Background = 2
        };
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}

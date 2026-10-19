using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The world sky at a viewport (<see cref="RedguardSkyRenderer" />): the adaptive image size and magnification, the
///     content key, the colors, the proof frame, the clear's stripes and the renderer's immutability across threads.
/// </summary>
public sealed class RedguardSkyRendererTests
{
    /// <summary>
    ///     The image is the viewport's size up to 4,096 a side; a larger viewport keeps its proportion with the longer side
    ///     at 4,096, rounded down and at least 1; a side outside 1 to 16,384 is refused.
    /// </summary>
    [Fact]
    public void ImageSize_IsTheViewportUpTo4096()
    {
        Assert.Equal((1920, 1080), RedguardSkyRenderer.ImageSize(1920, 1080));
        Assert.Equal((4096, 4096), RedguardSkyRenderer.ImageSize(4096, 4096));
        Assert.Equal((4096, 2160), RedguardSkyRenderer.ImageSize(8192, 4320));
        Assert.Equal((4096, 81), RedguardSkyRenderer.ImageSize(5000, 100));
        Assert.Equal((1, 4096), RedguardSkyRenderer.ImageSize(1, 16_384));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyRenderer.ImageSize(0, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyRenderer.ImageSize(100, 16_385));
    }

    /// <summary>
    ///     At 1920 x 1080 the 320 x 400 band is evaluated at the viewport's own size with fx = 9/2 and fy = 27/10 (the
    ///     verdict's default presentation); at 8192 x 4320 the 4096 x 2160 image takes that size's fx = 9 and fy = 27/5. fy
    ///     is the image height over the 3D view's height H at the screen scale (the verdict's item 4), not over the screen's:
    ///     at screen_scale 204 the view is 318 rows, so 1920 x 1080 takes fy = 180/53 and fx = 300/53 (27/10 and 9/2 would be
    ///     the screen's 400 rows).
    /// </summary>
    [Fact]
    public void Describe_IsAdaptiveAtTheViewportResolution()
    {
        var sky = Band(RedguardScreenMode.Mode320x400);
        var image = sky.Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((1920, 1080), (image.Width, image.Height));
        Assert.Equal((9L, 2L, 27L, 10L), Terms(image.Presentation));

        var capped = sky.Describe(8192, 4320, 0, 0, 1);
        Assert.Equal((4096, 2160, 8192, 4320), (capped.Width, capped.Height, capped.ViewportWidth, capped.ViewportHeight));
        Assert.Equal((9L, 1L, 27L, 5L), Terms(capped.Presentation));

        var reduced = Band(RedguardScreenMode.Mode320x400, scale: 204).Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((318, 1920, 1080), (reduced.Constants.Height, reduced.Width, reduced.Height));
        Assert.Equal((300L, 53L, 180L, 53L), Terms(reduced.Presentation));
    }

    /// <summary>
    ///     The key follows the pixels: A + 2 with n - 2 (320 modes) is the same V0 and so the same key and image, while a
    ///     yaw step, a pitch step, a drift step or a new size changes it; the clear's key ignores the camera and the counter.
    ///     The striped clear is one row whatever the height, but its stripes follow fx, which the height decides: 1920 x 1080
    ///     (fx 9/2) and 1920 x 540 (fx 9/4) give rows that differ in 719 of 1,920 pixels, so their keys differ too; the black
    ///     clear's single pixel keeps one key.
    /// </summary>
    [Fact]
    public void ContentKey_ChangesExactlyWithThePixels()
    {
        var sky = Band(RedguardScreenMode.Mode320x400);
        var origin = sky.Describe(400, 300, 100, 512, 1000);
        var same = sky.Describe(400, 300, 102, 512, 998);
        Assert.Equal(origin.ContentKey, same.ContentKey);
        Assert.Equal(sky.Indices(origin), sky.Indices(same));
        Assert.NotEqual(origin.ContentKey, sky.Describe(400, 300, 100, 513, 1000).ContentKey);
        Assert.NotEqual(origin.ContentKey, sky.Describe(400, 300, 102, 512, 1000).ContentKey);
        Assert.NotEqual(origin.ContentKey, sky.Describe(400, 300, 100, 512, 1002).ContentKey);
        Assert.NotEqual(origin.ContentKey, sky.Describe(401, 300, 100, 512, 1000).ContentKey);

        var clear = Clear(RedguardScreenMode.Mode320x400, 0xAB);
        Assert.Equal(clear.Describe(400, 300, 0, 0, 1).ContentKey, clear.Describe(400, 300, 900, 77, 12_345).ContentKey);
        var tall = clear.Describe(1920, 1080, 0, 0, 1);
        var low = clear.Describe(1920, 540, 0, 0, 1);
        Assert.Equal((1920, 1, 1920, 1), (tall.Width, tall.Height, low.Width, low.Height));
        var tallRow = clear.Indices(tall);
        var lowRow = clear.Indices(low);
        Assert.Equal(719, Enumerable.Range(0, 1920).Count(x => tallRow[x] != lowRow[x]));
        Assert.NotEqual(tall.ContentKey, low.ContentKey);

        var black = Clear(RedguardScreenMode.Mode320x400, 0);
        Assert.Equal(black.Describe(1920, 1080, 0, 0, 1).ContentKey, black.Describe(1920, 540, 0, 0, 1).ContentKey);
    }

    /// <summary>A band drifts only with sky_move 1, and a clear never does.</summary>
    [Fact]
    public void IsAnimated_FollowsSkyMove()
    {
        Assert.True(Band(RedguardScreenMode.Mode320x400).IsAnimated);
        Assert.False(Band(RedguardScreenMode.Mode320x400, skyMove: 2).IsAnimated);
        Assert.False(Clear(RedguardScreenMode.Mode320x400, 0).IsAnimated);
    }

    /// <summary>
    ///     The colors are the world palette of the indices, pixel for pixel, and the proof frame is the band at the pixel
    ///     grid, W x H; another mode re-lays the same sky, and its 640 x 480 proof frame hashes to RG.EXE's own frame of
    ///     that state (0xA2237 emulated on the same xorshift32 image and HAZE table;
    ///     TestOutput/redguard-sky-digests-20261019, digests.json "renderer").
    /// </summary>
    [Fact]
    public void Fill_IsThePaletteOfTheIndices_AndNativeFrameIsThePixelGrid()
    {
        var sky = Band(RedguardScreenMode.Mode320x400);
        var image = sky.Describe(333, 250, 37, 2000, 99);
        var indices = sky.Indices(image);
        var palette = RedguardSkyTestData.DistinctRgb();
        var row = new uint[image.Width];
        for (var y = 0; y < image.Height; y++)
        {
            sky.Fill(image, y, row);
            for (var x = 0; x < image.Width; x++)
            {
                var index = indices[y * image.Width + x];
                Assert.Equal(RedguardSkyTables.Pack(palette[3 * index], palette[3 * index + 1], palette[3 * index + 2]),
                    row[x]);
            }
        }

        var constants = RedguardSkyConstants.Of(new RedguardSkyFrame
        {
            Mode = RedguardScreenMode.Mode640x480,
            ScreenScale = 256,
            Pitch = 37,
            Yaw = 2000,
            Counter = 99,
            SkyMove = 1,
            XRotate = 3,
            YRotate = 40,
            TextureSize = 512
        });
        var wide = sky.WithScreenMode(RedguardScreenMode.Mode640x480);
        var native = wide.NativeFrame(37, 2000, 99);
        Assert.Equal(RedguardSkyBand.RenderIndices(constants, RedguardSkyPresentation.PixelGrid, sky.Tables!, 2, 640,
            480), native);
        Assert.Equal("88e0d64961fe6cc3ffd2bd430dbb8a46efa932922940872a5ae1fe49f3f43142",
            RedguardSkyTestData.IndexSha256(native));
    }

    /// <summary>
    ///     A world without a sky: background 0 is one pixel of palette entry 0; a non-zero background draws 0x3433F9's
    ///     stripes, the first 32 bytes of a screen row reading ab ab ab ab ab ab 00 00 ab ab 00 00 ab ab 00 00 twice (the
    ///     2026-10-15 investigator's emulated clear), every row equal; at screen_scale 204 the 254-wide view starts at
    ///     screen column 33. Both proof frames hash to the 3D view of RG.EXE's own clear: 0x3433F9 emulated as MainLoop
    ///     calls it (ebx the background byte, edi the frame buffer, 0x69B3A..0x69B48;
    ///     TestOutput/redguard-sky-digests-20261019, digests.json group "clear").
    /// </summary>
    [Fact]
    public void Clear_DrawsTheEnginesStripes()
    {
        var black = Clear(RedguardScreenMode.Mode320x400, 0);
        var single = black.Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((1, 1), (single.Width, single.Height));
        var pixel = new uint[1];
        black.Fill(single, 0, pixel);
        Assert.Equal(RedguardSkyTables.Pack(0, 255, 0), pixel[0]);

        var striped = Clear(RedguardScreenMode.Mode320x400, 0xAB);
        var frame = striped.NativeFrame(0, 0, 1);
        Assert.Equal(320 * 400, frame.Length);
        byte[] block = [0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0xAB, 0, 0, 0xAB, 0xAB, 0, 0, 0xAB, 0xAB, 0, 0];
        Assert.Equal(block.Concat(block).ToArray(), frame.AsSpan(0, 32).ToArray());
        Assert.Equal(frame.AsSpan(0, 320).ToArray(), frame.AsSpan(399 * 320, 320).ToArray());
        Assert.Equal("2225ed100b69c97db767710385c41c2db398713222496e1aeaa767ec9837ca8e",
            RedguardSkyTestData.IndexSha256(frame));

        var scaled = Clear(RedguardScreenMode.Mode320x400, 0xAB, scale: 204).NativeFrame(0, 0, 1);
        Assert.Equal(254 * 2 * 159, scaled.Length);
        for (var x = 0; x < 254; x++)
        {
            Assert.Equal(RedguardSkyClear.ShowsBackground(33 + x) ? 0xAB : 0, scaled[x]);
        }

        Assert.Equal("da746000b26c3dbad8938ee078dec99e7c4a75491175a8edc6507f5119fbfa06",
            RedguardSkyTestData.IndexSha256(scaled));

        var image = striped.Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((1920, 1), (image.Width, image.Height));
    }

    /// <summary>
    ///     A world without a sky draws its clear whatever its rotates, which RG.EXE's clear never reads: with SYSTEM.INI
    ///     sky_yrotate=200 (outside the band's domain) and sky_xrotate=2147483648 (int.MinValue through atoi's 32-bit wrap,
    ///     which has no magnitude) the clear still describes, fills and gives its native frame (the 3D view of RG.EXE's own
    ///     clear of background 171, emulated: digests.json group "clear"), while a world that opens a sky under the same
    ///     SYSTEM.INI is declined with the reason, never failing with an exception.
    /// </summary>
    [Fact]
    public void Clear_DrawsWhateverTheRotates()
    {
        var systemIni = Encoding.ASCII.GetBytes("[screen]\r\nresolution=2\r\n[xngine]\r\nscreen_scale=256\r\n" +
                                                "sky_xrotate=2147483648\r\nsky_yrotate=200\r\n");
        var registry = RedguardWorldIni.Parse("[world]\r\nworld_palette[1]=3DART\\island.COL\r\n" +
                                              "world_sky[1]=system\\sky61.GXA\r\nworld_palette[2]=3DART\\catacomb.COL\r\n" +
                                              "world_background[2]=171\r\n");

        var settings = RedguardSkySettings.TryRead(registry.Worlds.Single(world => world.Index == 2), systemIni,
            out var reason);

        Assert.True(settings is not null, reason);
        Assert.Equal((int.MinValue, 200, false), (settings.XRotate, settings.YRotate, settings.DrawsBand));
        var clear = RedguardSkyRenderer.Clear(settings, RedguardSkyTestData.DistinctPalette());
        var image = clear.Describe(1920, 1080, 0, 0, 1);
        Assert.Equal((1920, 1), (image.Width, image.Height));
        var row = new uint[image.Width];
        clear.Fill(image, 0, row);
        var indices = clear.Indices(image);
        var palette = RedguardSkyTestData.DistinctRgb();
        for (var x = 0; x < image.Width; x++)
        {
            Assert.Equal(RedguardSkyTables.Pack(palette[3 * indices[x]], palette[3 * indices[x] + 1],
                palette[3 * indices[x] + 2]), row[x]);
        }

        Assert.Contains((byte)171, indices);
        var native = clear.NativeFrame(0, 0, 1);
        Assert.Equal(320 * 400, native.Length);
        Assert.Equal("2225ed100b69c97db767710385c41c2db398713222496e1aeaa767ec9837ca8e",
            RedguardSkyTestData.IndexSha256(native));

        Assert.Null(RedguardSkySettings.TryRead(registry.Worlds.Single(world => world.Index == 1), systemIni,
            out reason));
        Assert.Contains("-2147483648", reason, StringComparison.Ordinal);
        Assert.Contains("200", reason, StringComparison.Ordinal);
    }

    /// <summary>One renderer used by two threads at once gives the single-thread pixels (it holds immutable state only).</summary>
    [Fact]
    public async Task TwoThreads_GiveTheSingleThreadPixels()
    {
        var sky = Band(RedguardScreenMode.Mode320x400);
        var expected = Render(sky, 120);
        var token = TestContext.Current.CancellationToken;
        var results = await Task.WhenAll(Task.Run(() => Render(sky, 120), token), Task.Run(() => Render(sky, 120), token));
        Assert.All(results, result => Assert.Equal(expected, result));
    }

    /// <summary>The Inspection summaries say what is drawn and from which inputs.</summary>
    [Fact]
    public void Summary_SaysWhatIsDrawn()
    {
        var band = Band(RedguardScreenMode.Mode320x400).Summary();
        Assert.Contains("drawn as RG.EXE draws it", band, StringComparison.Ordinal);
        Assert.Contains("320 x 400 (SYSTEM.INI resolution 2)", band, StringComparison.Ordinal);
        Assert.Contains("Assumed 12 frames a second", band, StringComparison.Ordinal);
        Assert.Contains("RG.EXE's clear", Clear(RedguardScreenMode.Mode320x400, 0).Summary(), StringComparison.Ordinal);
    }

    private static uint[] Render(RedguardSkyRenderer sky, int frames)
    {
        var last = Array.Empty<uint>();
        for (var counter = 1u; counter <= frames; counter++)
        {
            var image = sky.Describe(64, 48, (int)counter * 3, (int)counter * 7, counter);
            var pixels = new uint[image.Width * image.Height];
            for (var y = 0; y < image.Height; y++)
            {
                sky.Fill(image, y, pixels.AsSpan(y * image.Width, image.Width));
            }

            last = pixels;
        }

        return last;
    }

    private static (long, long, long, long) Terms(RedguardSkyPresentation presentation)
    {
        return (presentation.Nx, presentation.Dx, presentation.Ny, presentation.Dy);
    }

    private static RedguardSkySettings Settings(RedguardScreenMode mode, bool sky, byte background, int skyMove = 1,
        int scale = 256)
    {
        return new RedguardSkySettings
        {
            WorldIndex = 1,
            Resolution = mode == RedguardScreenMode.Mode320x400 ? 2 : 1,
            ScreenMode = mode,
            ScreenScale = scale,
            SkyDisable = 0,
            SkyMove = skyMove,
            XRotate = 3,
            YRotate = 40,
            XRotateSource = RedguardSkyRotateSource.SystemIni,
            YRotateSource = RedguardSkyRotateSource.SystemIni,
            SkyPath = sky ? "system\\sky61.GXA" : null,
            PalettePath = "3DART\\island.COL",
            HazeNumber = 1,
            Background = background
        };
    }

    private static RedguardSkyRenderer Band(RedguardScreenMode mode, int skyMove = 1, int scale = 256)
    {
        return RedguardSkyRenderer.Band(Settings(mode, true, 2, skyMove, scale), RedguardSkyTestData.Tables(21, 512));
    }

    private static RedguardSkyRenderer Clear(RedguardScreenMode mode, byte background, int scale = 256)
    {
        return RedguardSkyRenderer.Clear(Settings(mode, false, background, scale: scale),
            RedguardSkyTestData.DistinctPalette());
    }
}

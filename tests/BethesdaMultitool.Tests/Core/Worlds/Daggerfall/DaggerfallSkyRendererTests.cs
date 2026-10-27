using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     The exterior sky at the pixel grid and at a viewport (<see cref="DaggerfallSkyRenderer" />) over the synthetic ARENA2
///     (<see cref="DaggerfallSkyTestData" />), against FALL.EXE's own frames of the same files (the resource's 35 synthetic
///     rows) and against the review's independent transcription of the viewport map (review F01).
/// </summary>
/// <remarks>
///     <para>
///         The 35 synthetic states were chosen to reach the branches and boundaries the design listed (not every boundary:
///         none lies at t 700 to 719, review F07), and each of the verifier's 18 near misses fails at least one of them
///         (FALL.EXE's frames against the near miss's, the design's D5, design/out/d_goldens.txt):
///         pinhole 3, rotated depth 2, entry 255 inclusive 2, fog tested first 1, variant = day mod 3 2, column 511 shown 23,
///         the quarter wrapped mod 4 1, the fill from column 0 19, the night 0xDF whatever h 1, the sun always in quarter
///         0 14, the yaw anchored at the screen center 26, the override used by day 1, a strict steep test 2, a linear ramp
///         2, the whole frame palette 23, the override ignored 2, image rows off by one 19, n = h + 74 19. The review added
///         (review/design/out/r_nearmiss_check.txt): the sun's quarter switching at t &lt;= 720 fails 10, stars placed y
///         first 5, a star color drawn for every try 5, star seed 0 5, inclusive day bounds 2, a steep fog view from the
///         loaded table 1; a switch at 700 fails none, which <c>DaggerfallSkyRulesTests.SunQuarter_SwitchesAtNoon</c> pins.
///     </para>
///     <para>
///         The viewport pins (review F01) are full-image index digests computed by the reviewer's second, independent
///         transcription of the design's sections 4.1 and 4.2 (review/design/scripts/r_adaptive_check.py and
///         r_adaptive_synth.py), at magnifications that are not integers, where the two likeliest implementation errors
///         show: C#'s truncating division in X(x) (the numerator is negative left of native column 0) changes 116,871 pixels
///         of the noon image at 1920 x 1080, and sampling at the pixel's left edge 187,172.
///     </para>
/// </remarks>
public sealed class DaggerfallSkyRendererTests
{
    /// <summary>The default moment's clock (12:00, day 363) and the dawn of the same day (06:40, time step 10).</summary>
    private const uint Noon = 523_440;

    private const uint Dawn = 523_120;

    /// <summary>
    ///     The synthetic files are the design's generator, byte for byte, before any test uses them: the SHA-256 the
    ///     design pinned (DESIGN.md 9.1) and the review regenerated from the prose (review/design/out/r_misc_checks.txt).
    /// </summary>
    [Fact]
    public void SyntheticFiles_AreTheDesignsGenerator()
    {
        Assert.Equal(DaggerfallSkyTestData.PalRawSha256, DaggerfallSkyTestData.IndexSha256(DaggerfallSkyTestData.PalRaw()));
        Assert.Equal(DaggerfallSkyTestData.Haze000Sha256,
            DaggerfallSkyTestData.IndexSha256(DaggerfallSkyTestData.Haze000()));
        Assert.Equal(DaggerfallSkyTestData.NightSkySha256,
            DaggerfallSkyTestData.IndexSha256(DaggerfallSkyTestData.NightSky()));
        Assert.Equal(DaggerfallSkyTestData.NightImageSha256,
            DaggerfallSkyTestData.IndexSha256(DaggerfallSkyTestData.NightImage()));
        Assert.Equal(DaggerfallSkyTestData.SkySha256, DaggerfallSkyTestData.IndexSha256(DaggerfallSkyTestData.Sky()));
        Assert.Equal(7_758_080, DaggerfallSkyTestData.Sky().Length);
    }

    /// <summary>
    ///     ⚑ The proof frame is FALL.EXE's frame on every synthetic state (see the remarks): for the resource's 35
    ///     synthetic rows, the index digest of <see cref="DaggerfallSkyRenderer.NativeFrame" /> and the digest of its pixels
    ///     through <see cref="DaggerfallSkyRenderer.Colors" /> equal FALL.EXE's, and so does the anchor.
    /// </summary>
    [Fact]
    public void NativeFrame_EqualsFallExe_OnTheSyntheticStates()
    {
        var rows = DaggerfallSkyTestData.GoldenRows().Where(static row => row.Set == "synthetic").ToList();
        Assert.Equal(35, rows.Count);

        foreach (var row in rows)
        {
            var sky = DaggerfallSkyTestData.Renderer(DaggerfallSkyTestData.State(row));
            var frame = sky.NativeFrame(row.Pitch, row.Yaw);

            Assert.Equal(DaggerfallSkyViews.Rows(row.View) * 320, frame.Length);
            Assert.Equal((row.Name, row.Anchor), (row.Name, DaggerfallSkyRules.Anchor(row.Pitch, row.View)));
            Assert.Equal((row.Name, row.IndexDigest), (row.Name, DaggerfallSkyTestData.IndexSha256(frame)));
            Assert.Equal((row.Name, row.RgbDigest), (row.Name, DaggerfallSkyTestData.RgbSha256(frame, sky.Colors)));
        }
    }

    /// <summary>
    ///     ⚑ At magnifications that are not integers the image is the reviewer's independent transcription, every pixel:
    ///     noon at yaw 0 at 1920 x 1080 (native columns -54 to 373), the dawn yaw-457 view at 1920 x 1080, noon at 2560 x
    ///     1080 and the whole 1920 x 1200 image (columns -32 to 351). ⛔ Near misses these pins kill: X(x) by C#'s truncating
    ///     division (X(0) is -54 at 1920 x 1080, truncation gives -53; 116,871 pixels of the noon image change), and
    ///     sampling at the pixel's left edge (X(1) is -53, the edge gives -54; Y(5) is 1, the edge gives 0; 187,172 pixels).
    /// </summary>
    [Fact]
    public void Adaptive_AtNonIntegerMagnifications_IsTheTranscribedImage()
    {
        var noon = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var dawn = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(Dawn, 231, 0, 0, DaggerfallSkyView.Full, 1));

        Assert.Equal("1b061c8a6434f6c2d0dbed6b0baaef79b1ac28b7882002da07fe212013e1fa0b", Digest(noon, 1920, 1080, 0));
        Assert.Equal("f94c5c921b86c387ccd460bd89618d5db73954a0451bdaf0b05c34d1fcd04df9", Digest(dawn, 1920, 1080, 457));
        Assert.Equal("f9d3751bf073de9d3ceec083de9c3f63859eb772b7eb6644573a6dde7050387d", Digest(noon, 2560, 1080, 0));
        Assert.Equal("a5cc877a2f7781ce01e6f9d4c1d8fb6757f4e1660af3987a96a59d07a8d8ec08", Digest(noon, 1920, 1200, 0));

        Assert.Equal((-54, -53, 373), (DaggerfallSkyRenderer.NativeColumn(0, 1920, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeColumn(1, 1920, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeColumn(1919, 1920, 1080, DaggerfallSkyView.Full)));
        Assert.Equal((-32, 351), (DaggerfallSkyRenderer.NativeColumn(0, 1920, 1200, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeColumn(1919, 1920, 1200, DaggerfallSkyView.Full)));
        Assert.Equal((-125, 444), (DaggerfallSkyRenderer.NativeColumn(0, 2560, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeColumn(2559, 2560, 1080, DaggerfallSkyView.Full)));
        Assert.Equal((0, 1, 199), (DaggerfallSkyRenderer.NativeRow(4, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeRow(5, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeRow(1079, 1080, DaggerfallSkyView.Full)));
    }

    /// <summary>
    ///     ⚑ At an integer magnification the image is FALL.EXE's frame in blocks: at 1920 x 1200 (fy 6, fx 5) the central
    ///     1,600 x 1,194 pixels are the noon proof frame in 5 x 6 blocks (the design's D4). ⛔ Near miss: fx = fy (6 x 6
    ///     blocks about native column 160) agrees on 953,658 of the 1,910,400 central pixels. (Sampling at the pixel edge
    ///     cannot be seen here: at 1920 x 1200 it maps every column and row as the center does, review F01; the non-integer
    ///     pins see it.)
    /// </summary>
    [Fact]
    public void Adaptive_AtAnIntegerMagnification_IsTheNativeFrameInBlocks()
    {
        var sky = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var native = sky.NativeFrame(0, 0);
        var image = sky.Describe(1920, 1200, 0, 0);
        var indices = sky.Indices(image);

        Assert.Equal((1920, 1200, DaggerfallSkyImageKind.Band), (image.Width, image.Height, image.Kind));
        var blocks = 0;
        var square = 0;
        for (var y = 0; y < 199 * 6; y++)
        {
            for (var x = 160; x < 1760; x++)
            {
                var shown = indices[y * 1920 + x];
                blocks += shown == native[y / 6 * 320 + (x - 160) / 5] ? 1 : 0;
                square += shown == native[y / 6 * 320 + (int)Math.Floor((x - 960) / 6.0) + 160] ? 1 : 0;
            }
        }

        Assert.Equal(1600 * 1194, blocks);
        Assert.Equal(953_658, square);
    }

    /// <summary>
    ///     ⚑ Beyond the game's 320 columns the quarter numbering continues without wrapping, as FALL.EXE compares q + 1
    ///     (Assumed, the design's 4.3): at dawn (the sun's quarter 0) facing yaw 457 (q 3, u0 264) native column 247 is
    ///     quarter 4, so image column 1,351 at 1920 x 1080 (the first that shows native column 247, row 0) shows image A
    ///     there, not image B. ⛔ Near miss: k wrapped mod 4 reads quarter 0, the sun's, and shows image B (the bytes differ
    ///     at that pixel); the digest pin above holds the whole image.
    /// </summary>
    [Fact]
    public void Adaptive_ContinuesTheQuarterNumberingWithoutWrapping()
    {
        var state = new DaggerfallSkyState(Dawn, 231, 0, 0, DaggerfallSkyView.Full, 1);
        var sky = DaggerfallSkyTestData.Renderer(state);
        using var stream = new MemoryStream(DaggerfallSkyTestData.Sky(), false);
        var frame = DaggerfallSkyFile.ReadFrame(stream, state.TimeStep, DaggerfallSkyTestData.SkyName);
        var image = sky.Describe(1920, 1080, 0, 457);
        var indices = sky.Indices(image);

        Assert.Equal((10, 0, 27), (state.TimeStep, state.SunQuarter, image.Anchor));
        Assert.Equal((246, 247), (DaggerfallSkyRenderer.NativeColumn(1350, 1920, 1080, DaggerfallSkyView.Full),
            DaggerfallSkyRenderer.NativeColumn(1351, 1920, 1080, DaggerfallSkyView.Full)));
        var at = (139 - 27) * 512 + 0;
        Assert.NotEqual(frame.ImageA.Span[at], frame.ImageB.Span[at]);
        Assert.Equal(frame.ImageA.Span[at], indices[1351]);
        Assert.Equal(frame.ImageA.Span[at], sky.NativeIndex(0, 457, 247, 0));
        Assert.Equal(frame.ImageA.Span[(139 - 27) * 512 + 510], sky.NativeIndex(0, 457, 246, 0));
    }

    /// <summary>
    ///     A uniform picture is one texel of its index: a steep day view the loaded table's byte 0, fog 0x77, a steep fog
    ///     view HAZE.000's byte 0, a night view above cloudy 0xDF, a steep night view 0x0F (even in rain); their keys all
    ///     differ, and Fill writes the index's color.
    /// </summary>
    [Fact]
    public void UniformPictures_AreOneTexel()
    {
        var day = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var fog = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(Noon, 231, 3, 0, DaggerfallSkyView.Full, 1));
        var night = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(523_920, 231, 4, 0, DaggerfallSkyView.Full, 1));
        DaggerfallSkyImage[] images =
        [
            day.Describe(1920, 1080, 200, 0), fog.Describe(1920, 1080, 0, 0), fog.Describe(1920, 1080, 200, 0),
            night.Describe(1920, 1080, 0, 0), night.Describe(1920, 1080, 200, 0)
        ];

        Assert.All(images, static image => Assert.Equal((1, 1), (image.Width, image.Height)));
        Assert.Equal([DaggerfallSkyImageKind.Steep, DaggerfallSkyImageKind.Fog, DaggerfallSkyImageKind.Steep,
            DaggerfallSkyImageKind.NightOvercast, DaggerfallSkyImageKind.NightSteep], images.Select(static i => i.Kind));
        Assert.Equal([day.SteepIndex, (byte)0x77, DaggerfallSkyTestData.Haze000()[0], (byte)0xDF, (byte)0x0F],
            images.Select(static i => i.UniformIndex));
        Assert.Equal(images.Length, images.Select(static i => i.ContentKey).Distinct().Count());
        var renderers = new[] { day, fog, fog, night, night };
        for (var k = 0; k < images.Length; k++)
        {
            var pixel = new uint[1];
            renderers[k].Fill(images[k], new ScreenBackgroundPixels(pixel, 1, 1));
            Assert.Equal(renderers[k].Colors[images[k].UniformIndex], pixel[0]);
        }
    }

    /// <summary>
    ///     The key follows the pixels: pitch words 2 and 3 share the anchor 25 and give one key and the same image; a yaw
    ///     step, a pitch with another anchor, or a new size changes it; two steep pitches share the uniform key; the
    ///     background ignores the frame counter (the sky has no clock).
    /// </summary>
    [Fact]
    public void ContentKey_FollowsYawAndAnchor_NotTheFrameCounter()
    {
        var sky = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var origin = sky.Describe(400, 300, 2, 0);
        var same = sky.Describe(400, 300, 3, 0);

        Assert.Equal((25, 25), (origin.Anchor, same.Anchor));
        Assert.Equal(origin.ContentKey, same.ContentKey);
        Assert.Equal(sky.Indices(origin), sky.Indices(same));
        Assert.NotEqual(origin.ContentKey, sky.Describe(400, 300, 2, 1).ContentKey);
        Assert.NotEqual(origin.ContentKey, sky.Describe(400, 300, 1, 0).ContentKey);
        Assert.NotEqual(origin.ContentKey, sky.Describe(401, 300, 2, 0).ContentKey);
        Assert.Equal(sky.Describe(400, 300, 200, 0).ContentKey, sky.Describe(400, 300, 250, 9).ContentKey);

        var background = new DaggerfallSkyBackground(sky);
        var camera = new CameraFrame(new CameraPose(Vector3.Zero, DaggerfallWorldFrame.MapUp,
            DaggerfallWorldFrame.WorldUp), CameraLens.Perspective(MathF.PI / 3, 1, 1000), 16f / 9f);
        Assert.Equal(background.Describe(new ScreenBackgroundRequest(1920, 1080, camera, 1)),
            background.Describe(new ScreenBackgroundRequest(1920, 1080, camera, 99)));
    }

    /// <summary>
    ///     The image is the viewport's size up to 4,096 a side; a larger viewport keeps its proportion with the longer side
    ///     at 4,096, rounded down and at least 1; a side outside 1 to 16,384 is refused (Redguard's rule, shared).
    /// </summary>
    [Fact]
    public void ImageSize_IsCappedAt4096()
    {
        Assert.Equal((1920, 1080), DaggerfallSkyRenderer.ImageSize(1920, 1080));
        Assert.Equal((4096, 2160), DaggerfallSkyRenderer.ImageSize(8192, 4320));
        Assert.Equal((4096, 81), DaggerfallSkyRenderer.ImageSize(5000, 100));
        Assert.Equal((1, 4096), DaggerfallSkyRenderer.ImageSize(1, 16_384));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRenderer.ImageSize(0, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallSkyRenderer.ImageSize(100, 16_385));
        var capped = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231)).Describe(8192, 4320, 0, 0);
        Assert.Equal((4096, 2160, 8192, 4320), (capped.Width, capped.Height, capped.ViewportWidth,
            capped.ViewportHeight));
    }

    /// <summary>
    ///     The full view's row 199, which FALL.EXE's sky leaves untouched, continues the rule (Assumed, stated): at level it
    ///     is the fill below the band (n = 102), and looking up 256 (h 146, n 221) the band's image row 199, image B in the
    ///     sun's quarter; the last image row at 1080 shows it. Row 200 of the full view and row 154 of the reduced are
    ///     outside the view and refused.
    /// </summary>
    [Fact]
    public void FullView_Row199_ContinuesTheRule()
    {
        var sky = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        using var stream = new MemoryStream(DaggerfallSkyTestData.Sky(), false);
        var frame = DaggerfallSkyFile.ReadFrame(stream, 31, DaggerfallSkyTestData.SkyName);

        Assert.Equal(frame.FillIndex, sky.NativeIndex(0, 0, 100, 199));
        Assert.Equal(frame.ImageB.Span[199 * 512 + 329], sky.NativeIndex(1792, 0, 10, 199));
        Assert.Equal(199, DaggerfallSkyRenderer.NativeRow(1079, 1080, DaggerfallSkyView.Full));
        var image = sky.Describe(1920, 1080, 0, 0);
        Assert.Equal(frame.FillIndex, sky.Indices(image)[1079 * 1920 + 960]);
        Assert.Throws<ArgumentOutOfRangeException>(() => sky.NativeIndex(0, 0, 0, 200));
        var reduced = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(Noon, 231, 0, 0, DaggerfallSkyView.Reduced, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => reduced.NativeIndex(0, 0, 0, 154));
        Assert.Equal(154 * 320, reduced.NativeFrame(0, 0).Length);
    }

    /// <summary>
    ///     ⚑ The colors are FALL.EXE's DAC state: entries 1 to 31 the frame palette's stored bytes shifted right 2 and
    ///     promoted, entry 255 the time table's (22, 38, 44) promoted to (89, 154, 178) at noon, every other entry PAL.RAW's;
    ///     by night entries 1 to 31 are NIGHTSKY.COL's, so the night fill 0x0F shows NIGHTSKY.COL's entry 15 (review F04)
    ///     and 0xDF PAL.RAW's; in fog nothing loads, so entries 1 to 31 stay PAL.RAW's. ⛔ Near misses: entry 1 through
    ///     PAL.RAW, and entry 32 from the whole frame palette (the whole_palette near miss), both differ.
    /// </summary>
    [Fact]
    public void Colors_AreFallExesDacState()
    {
        var day = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var night = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(523_920, 231, 0, 0, DaggerfallSkyView.Full, 1));
        var fog = DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(Noon, 231, 3, 0, DaggerfallSkyView.Full, 1));
        var palRaw = DaggerfallSkyTestData.PalRawPalette();
        using var stream = new MemoryStream(DaggerfallSkyTestData.Sky(), false);
        var frame = DaggerfallSkyFile.ReadFrame(stream, 31, DaggerfallSkyTestData.SkyName);
        var nightSky = Palette.LoadDaggerfallCol(DaggerfallSkyTestData.NightSky());

        var noonEntry255 = ScreenBackgroundPixels.Pack(89, 154, 178);
        var nightEntry255 = ScreenBackgroundPixels.Pack(255, 182, 56);
        for (var entry = 0; entry < 255; entry++)
        {
            var fromSky = entry is >= 1 and <= 31;
            Assert.Equal(fromSky ? Shifted(frame.Palette, entry) : Stored(palRaw, entry), day.Colors[entry]);
            Assert.Equal(fromSky ? Shifted(nightSky, entry) : Stored(palRaw, entry), night.Colors[entry]);
            Assert.Equal(Stored(palRaw, entry), fog.Colors[entry]);
        }

        Assert.Equal((noonEntry255, nightEntry255, noonEntry255), (day.Colors[255], night.Colors[255], fog.Colors[255]));

        Assert.NotEqual(Stored(palRaw, 1), day.Colors[1]);
        Assert.NotEqual(Shifted(frame.Palette, 32), day.Colors[32]);
        Assert.Equal(Shifted(nightSky, 0x0F), night.Colors[DaggerfallSkyRules.NightFillIndex]);
        Assert.NotEqual(Stored(palRaw, 0x0F), night.Colors[DaggerfallSkyRules.NightFillIndex]);
    }

    /// <summary>The Inspection summary says what is drawn, from which moment, and what is not drawn.</summary>
    [Fact]
    public void Summary_SaysWhatIsDrawn()
    {
        var summary = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231)).Summary();

        Assert.StartsWith("FALL.EXE's exterior sky (sub_3478D, its frame clear), the steady state at 12:00, 4 Morning Star " +
                          "3E405", summary, StringComparison.Ordinal);
        Assert.Contains("owner decision O1, 2026-10-26", summary, StringComparison.Ordinal);
        Assert.Contains("SKY16.DAT time step 31 (variant 0 of day 363)", summary, StringComparison.Ordinal);
        Assert.Contains("the full view (199 rows, eye offset 450)", summary, StringComparison.Ordinal);
        Assert.Contains("not drawn: the moons, the rain and snow overlays, the dawn quirk (V1)", summary,
            StringComparison.Ordinal);
        Assert.Contains("NITE02I0.IMG with 300 star tries from seed 1",
            DaggerfallSkyTestData.Renderer(new DaggerfallSkyState(523_920, 231, 0, 0, DaggerfallSkyView.Full, 1))
                .Summary(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each factory refuses a state it does not draw: the band in fog or by night, or from another time step or set; fog
    ///     in clear weather; the night by day or from a night image of the wrong length.
    /// </summary>
    [Fact]
    public void Factories_RefuseAnotherState()
    {
        var palRaw = DaggerfallSkyTestData.PalRawPalette();
        using var stream = new MemoryStream(DaggerfallSkyTestData.Sky(), false);
        var step31 = DaggerfallSkyFile.ReadFrame(stream, 31, DaggerfallSkyTestData.SkyName);
        var step30 = DaggerfallSkyFile.ReadFrame(stream, 30, DaggerfallSkyTestData.SkyName);
        var noon = DaggerfallSkyState.Recommended(231);
        var fogState = new DaggerfallSkyState(Noon, 231, 3, 0, DaggerfallSkyView.Full, 1);
        var nightState = new DaggerfallSkyState(523_920, 231, 0, 0, DaggerfallSkyView.Full, 1);
        var nightSky = Palette.LoadDaggerfallCol(DaggerfallSkyTestData.NightSky());

        Assert.Throws<ArgumentException>(() => DaggerfallSkyRenderer.Day(noon, step30, palRaw));
        Assert.Throws<ArgumentException>(() => DaggerfallSkyRenderer.Day(noon, step31 with { Name = "SKY17.DAT" }, palRaw));
        Assert.Throws<ArgumentException>(() => DaggerfallSkyRenderer.Day(fogState, step31, palRaw));
        Assert.Throws<ArgumentException>(() => DaggerfallSkyRenderer.Day(nightState, step31, palRaw));
        Assert.Throws<ArgumentException>(() => DaggerfallSkyRenderer.Fog(noon, 0, palRaw));
        Assert.Throws<ArgumentException>(() =>
            DaggerfallSkyRenderer.Night(noon, DaggerfallSkyTestData.NightImage(), nightSky, palRaw));
        Assert.Throws<ArgumentException>(() =>
            DaggerfallSkyRenderer.Night(nightState, DaggerfallSkyTestData.NightImage()[..^1], nightSky, palRaw));
        Assert.Equal(DaggerfallSkyImageKind.Band, DaggerfallSkyRenderer.Day(noon, step31, palRaw).Describe(64, 48, 0, 0).Kind);
    }

    /// <summary>
    ///     One renderer used by two threads at once gives the single-thread pixels (it holds immutable state only).
    /// </summary>
    [Fact]
    public async Task TwoThreads_GiveTheSingleThreadPixels()
    {
        var sky = DaggerfallSkyTestData.Renderer(DaggerfallSkyState.Recommended(231));
        var expected = Render(sky);
        var token = TestContext.Current.CancellationToken;

        var results = await Task.WhenAll(Task.Run(() => Render(sky), token), Task.Run(() => Render(sky), token));

        Assert.All(results, result => Assert.Equal(expected, result));
    }

    /// <summary>The index digest of the image a renderer describes for a viewport at pitch 0.</summary>
    private static string Digest(DaggerfallSkyRenderer sky, int width, int height, int yaw)
    {
        var image = sky.Describe(width, height, 0, yaw);
        Assert.Equal((width, height), (image.Width, image.Height));
        return DaggerfallSkyTestData.IndexSha256(sky.Indices(image));
    }

    /// <summary>A stored palette entry shifted right 2 and promoted, packed.</summary>
    private static uint Shifted(Palette stored, int entry)
    {
        var (red, green, blue, _) = stored.GetEntry(entry);
        return ScreenBackgroundPixels.Pack(Promote(red >> 2), Promote(green >> 2), Promote(blue >> 2));
    }

    /// <summary>A promoted palette's entry as stored, packed.</summary>
    private static uint Stored(Palette palette, int entry)
    {
        var (red, green, blue, _) = palette.GetEntry(entry);
        return ScreenBackgroundPixels.Pack(red, green, blue);
    }

    /// <summary>(v &lt;&lt; 2) | (v &gt;&gt; 4).</summary>
    private static byte Promote(int value)
    {
        return (byte)((value << 2) | (value >> 4));
    }

    /// <summary>Forty frames of a turning camera at 64 x 48, the last frame's pixels.</summary>
    private static uint[] Render(DaggerfallSkyRenderer sky)
    {
        var last = Array.Empty<uint>();
        for (var k = 0; k < 40; k++)
        {
            var image = sky.Describe(64, 48, k * 7 - 140, k * 53);
            var pixels = new uint[image.Width * image.Height];
            sky.Fill(image, new ScreenBackgroundPixels(pixels, image.Width, image.Height));
            last = pixels;
        }

        return last;
    }
}

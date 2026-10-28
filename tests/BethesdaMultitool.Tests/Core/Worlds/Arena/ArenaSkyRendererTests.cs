using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena exterior background (<see cref="ArenaSkyRenderer" />) over the synthetic files and tables
///     (<see cref="ArenaSkyTestData" />): ACD.EXE's own frame at the pixel grid on every synthetic golden state, the
///     adaptive image at the viewport, the pitch shift, the colors, the content key and the stated rules beyond the game's
///     view.
/// </summary>
public sealed class ArenaSkyRendererTests
{
    /// <summary>
    ///     The synthetic files and the planted sine table are the design's, byte for byte (their SHA-256 from the design's
    ///     manifest), so the golden digests ACD.EXE produced over them apply. ⛔ A slip in any generator fails here first.
    /// </summary>
    [Fact]
    public void SyntheticFiles_AreTheDesignsFiles()
    {
        Assert.Equal(ArenaSkyTestData.FileSha256.Count, ArenaSkyTestData.Files.Count);
        foreach (var (name, digest) in ArenaSkyTestData.FileSha256)
        {
            Assert.Equal(digest, ArenaSkyTestData.Sha256(ArenaSkyTestData.Files[name]));
        }

        var sine = ArenaSkyTestData.Tables.Sine.SelectMany(static word => BitConverter.GetBytes(word)).ToArray();
        Assert.Equal(ArenaSkyTestData.SineSha256, ArenaSkyTestData.Sha256(sine));
    }

    /// <summary>
    ///     ⚑ The native frame equals ACD.EXE v1.07's own frame on all 30 synthetic golden states (rows 0 to 145, index and
    ///     colors): noon at four latitudes and headings, morning, afternoon, dawn, dusk and sunset with their light rows,
    ///     night with the stars and moon 1, the desert and temperate families, both volcanoes (one at night), seed 0 on two
    ///     dates, both page limits, overcast, snow, fog by day and an overcast night.
    /// </summary>
    /// <remarks>
    ///     Near misses (design D3, synthetic states failed of 30, each at least 1): moon 2 drawn 3; negative-x moons drawn
    ///     2; moon 1's frame + 14 9; the star carry respected 1; the dark test on the pixel's own entry 1; stars without the
    ///     dark test 9; the fill top-aligned 29; the sun centred 6; horizon images with their top on the horizon 19; clouds
    ///     placed like horizon images 22; clouds without the date 25; no page limit 2; the volcano's bottom on row 72 3; the
    ///     volcano remapped at night 1; the lists not remapped 11; the water not remapped 11; the ramp one step late 3; the
    ///     water one row off 30; the heading reversed 18; the sky objects after the hook 6; VOLCANO3 always transparent 2.
    /// </remarks>
    [Fact]
    public void NativeFrame_EqualsAcdExe_OnTheSyntheticStates()
    {
        var rows = ArenaSkyTestData.GoldenRows().Where(static row => row.Set == "synthetic").ToList();
        Assert.Equal(30, rows.Count);
        foreach (var row in rows)
        {
            var state = ArenaSkyTestData.State(row);
            Assert.Equal((row.Ccfe, row.Date), (state.Ccfe, state.Date));
            var renderer = ArenaSkyTestData.Renderer(state);
            Assert.Equal(row.LightRow, renderer.LightRow);

            var frame = renderer.NativeFrame(row.Heading);

            Assert.Equal(ArenaSkyRules.ViewWidth * ArenaSkyRules.ViewRows, frame.Length);
            Assert.True(row.IndexDigest == ArenaSkyTestData.IndexSha256(frame), row.Name + ": index");
            Assert.True(row.RgbDigest == ArenaSkyTestData.RgbSha256(frame.AsSpan(0, ArenaSkyTestData.GoldenBytes),
                renderer.Colors), row.Name + ": colors");
        }
    }

    /// <summary>
    ///     Row 146, which nothing in the game's background writes (its floor covers it), continues the water with frame row
    ///     73. ⛔ Near miss: the row left unwritten (0; every synthetic water byte is 1 to 255).
    /// </summary>
    [Fact]
    public void NativeFrame_Row146_ContinuesTheWater()
    {
        var renderer = ArenaSkyTestData.Renderer(new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 0, false, 0, 1, 0, 40,
            40, 0x6A09E667));

        var frame = renderer.NativeFrame(0);

        var water = ArenaSkyTestData.Files[ArenaSkyRules.WaterFileName].AsSpan(73 * 320, 320).ToArray();
        Assert.Equal(water, frame.AsSpan(146 * 320, 320).ToArray());
        Assert.DoesNotContain((byte)0, frame.AsSpan(146 * 320, 320).ToArray());
    }

    /// <summary>
    ///     At 1,600 x 882 (fy 6, fx 5) every image pixel shows native (x / 5, y / 6): the native frame in 5 x 6 blocks.
    ///     ⛔ Near misses: fx = fy (square native pixels) puts 1,570 of the 1,600 columns elsewhere, and edge sampling (y x 147
    ///     / Hi instead of the pixel centre) moves 72 of 1,080 rows at 1,080.
    /// </summary>
    [Fact]
    public void Adaptive_AtFiveBySix_IsTheNativeFrameInBlocks()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var image = renderer.Describe(1600, 882, 0x100, 0);

        var indices = renderer.Indices(image);
        var frame = renderer.NativeFrame(0x100);

        Assert.Equal((1600, 882), (image.Width, image.Height));
        var mismatches = 0;
        for (var y = 0; y < 882; y++)
        {
            for (var x = 0; x < 1600; x++)
            {
                mismatches += frame[y / 6 * 320 + x / 5] == indices[y * 1600 + x] ? 0 : 1;
            }
        }

        Assert.Equal(0, mismatches);

        Assert.Equal(1570, Enumerable.Range(0, 1600)
            .Count(static x => ((2 * x + 1 - 1600) * 147 + 320 * 882) / (2 * 882) != x / 5));
        Assert.Equal(72, Enumerable.Range(0, 1080)
            .Count(static y => y * 147 / 1080 != ArenaSkyRenderer.NativeRow(y, 1080, 0)));
    }

    /// <summary>
    ///     The adaptive digests at non-integer magnifications (design D4, reproduced at staging by the mirror): the synthetic
    ///     noon at latitude 87 facing north at 1,920 x 1,080 (native columns 3 to 316, rows 0 to 146), at 2,560 x 1,080
    ///     (columns -49 to 368, past the play view on both sides) and pitched 15 degrees up (S 251, rows -35 to 112).
    ///     ⛔ Near misses: C#'s truncating division gives X(0) -48 at 2,560 x 1,080 and Y(0) -34 at S 251 where the floor gives
    ///     -49 and -35, and a wrapped (not mirrored) water extension changes the 2,560-wide digest.
    /// </summary>
    [Fact]
    public void Adaptive_Digests()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());

        Assert.Equal((3, 316), (ArenaSkyRenderer.NativeColumn(0, 1920, 1080), ArenaSkyRenderer.NativeColumn(1919, 1920, 1080)));
        Assert.Equal(-49, ArenaSkyRenderer.NativeColumn(0, 2560, 1080));
        Assert.Equal(-48, (int)((1L - 2560) * 882 + 1_600L * 1080) / (10 * 1080));
        Assert.Equal((0, 146), (ArenaSkyRenderer.NativeRow(0, 1080, 0), ArenaSkyRenderer.NativeRow(1079, 1080, 0)));
        Assert.Equal(-35, ArenaSkyRenderer.NativeRow(0, 1080, 251));
        Assert.Equal("b8e646f8d830c68327e3aa26bfc4e07bcca9a7436138adc7da070f59c4f4e371",
            ArenaSkyTestData.Sha256(renderer.Indices(renderer.Describe(1920, 1080, 0x100, 0))));
        Assert.Equal("08daa024961a8423d0a5250f10b355de5bd4a344e71e8203897190a81cdf53fa",
            ArenaSkyTestData.Sha256(renderer.Indices(renderer.Describe(2560, 1080, 0x100, 0))));
        Assert.Equal("9dc35fa2cde89f7520e08ff332ca5a618ab465f4e751c41c1db68b4399fabaec",
            ArenaSkyTestData.Sha256(renderer.Indices(renderer.Describe(1920, 1080, 0x100, 251))));
    }

    /// <summary>
    ///     Pitched 15 degrees up with a 60-degree lens at 1,080 rows, the band shifts S = 251 rows (owner call O2, recorded
    ///     as recommended: the horizon stays on the lens's horizon line), so the image equals the unpitched one moved down
    ///     251 rows on every row both define (829 of 829), and the camera's heading word is north (0x100). ⛔ Near miss: the
    ///     game's no-pitch rule (the (heading, S = 0) overload) keeps the band at the centre and matches no row.
    /// </summary>
    [Fact]
    public void Pitch_KeepsTheBandOnTheLensHorizon()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var angle = 15 * Math.PI / 180;
        var pose = new CameraPose(Vector3.Zero, new Vector3(0, (float)Math.Sin(angle), (float)-Math.Cos(angle)),
            Vector3.UnitY);
        var camera = new CameraFrame(pose, CameraLens.Perspective((float)(Math.PI / 3), 1, 10_000), 1920f / 1080f);

        var pitched = renderer.Describe(1920, 1080, camera);

        Assert.Equal(251, ArenaSkyCamera.Shift(camera, 1080));
        Assert.Equal((0x100, 251), (pitched.Heading, pitched.Shift));
        var shifted = renderer.Indices(pitched);
        var level = renderer.Indices(renderer.Describe(1920, 1080, 0x100, 0));
        var equal = Enumerable.Range(251, 1080 - 251).Count(y =>
            shifted.AsSpan(y * 1920, 1920).SequenceEqual(level.AsSpan((y - 251) * 1920, 1920)));
        Assert.Equal(829, equal);
        Assert.Equal(0, Enumerable.Range(0, 1080).Count(y =>
            shifted.AsSpan(y * 1920, 1920).SequenceEqual(level.AsSpan(y * 1920, 1920))));
    }

    /// <summary>
    ///     Fog by day draws the band as one index, 0x64, and the water below whatever the heading, so its key ignores the
    ///     heading. ⛔ Near miss: the heading kept in the fog key (a clear sky's keys differ at those headings).
    /// </summary>
    [Fact]
    public void UniformFog_KeyIgnoresTheHeading()
    {
        var fog = ArenaSkyTestData.Renderer(new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 1, true, 0, 1, 0, 40, 40,
            0x6A09E667));
        var clear = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());

        var frame = fog.NativeFrame(0);

        Assert.All(frame.AsSpan(0, 73 * 320).ToArray(), static index => Assert.Equal(ArenaSkyRules.FogIndex, index));
        Assert.Equal(frame, fog.NativeFrame(0x123));
        Assert.Equal(fog.Describe(1920, 1080, 0, 0).ContentKey, fog.Describe(1920, 1080, 0x123, 0).ContentKey);
        Assert.NotEqual(clear.Describe(1920, 1080, 0, 0).ContentKey, clear.Describe(1920, 1080, 0x123, 0).ContentKey);
        Assert.Empty(fog.Horizon);
        Assert.Empty(fog.Clouds);
    }

    /// <summary>
    ///     The key changes with the heading, the shift and the size, and not with the background's frame counter (the sky
    ///     has no clock). ⛔ Near miss: the frame counter in the key would refill the image every tick.
    /// </summary>
    [Fact]
    public void ContentKey_FollowsHeadingAndShift_NotTheFrame()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var key = renderer.Describe(1920, 1080, 0x100, 0).ContentKey;

        Assert.Equal(key, renderer.Describe(1920, 1080, 0x100 + 512, 0).ContentKey);
        Assert.NotEqual(key, renderer.Describe(1920, 1080, 0x101, 0).ContentKey);
        Assert.NotEqual(key, renderer.Describe(1920, 1080, 0x100, 1).ContentKey);
        Assert.NotEqual(key, renderer.Describe(1920, 1081, 0x100, 0).ContentKey);
        Assert.NotEqual(key, renderer.Describe(1921, 1080, 0x100, 0).ContentKey);
        var background = new ArenaSkyBackground(renderer);
        var camera = new CameraFrame(new CameraPose(Vector3.Zero, -Vector3.UnitZ, Vector3.UnitY),
            CameraLens.Perspective((float)(Math.PI / 3), 1, 10_000), 1920f / 1080f);
        Assert.Equal(background.Describe(new ScreenBackgroundRequest(1920, 1080, camera, 1)),
            background.Describe(new ScreenBackgroundRequest(1920, 1080, camera, 99)));
        Assert.Throws<ArgumentOutOfRangeException>(() => renderer.Describe(1920, 1080, 0, 2048));
    }

    /// <summary>
    ///     The image is the viewport's size up to 4,096 a side; a larger viewport gets a capped image with its proportion,
    ///     which Shared stretches. ⛔ Near miss: a capped image keeping the viewport's size (8,192 wide), which Shared
    ///     refuses.
    /// </summary>
    [Fact]
    public void ImageSize_IsCappedAt4096()
    {
        var renderer = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());

        var image = renderer.Describe(8192, 4320, 0x100, 0);

        Assert.Equal((4096, 2160), (image.Width, image.Height));
        Assert.Equal((8192, 4320), (image.ViewportWidth, image.ViewportHeight));
        Assert.Equal((1920, 1080), ArenaSkyRenderer.ImageSize(1920, 1080));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ScreenBackgroundImage(8192, 4320, 0));
    }

    /// <summary>
    ///     Review R-5: a star whose dark test reads an earlier star's pixel tests strip entry k + that color, which can pass
    ///     the strip's 264 entries; there the game reads heap memory, and BMT's stated rule counts the entry as not dark. At
    ///     17:55 of the new game's day (CCFE 0x2FC, k 254), heading 0x58, star 4's test at (129, 22) reads entry 254 + 0x40 =
    ///     318, so the pixel keeps the earlier star's 0x40 (frame digest from the staging mirror). ⛔ Near miss: the entry
    ///     treated as dark draws star 4 there, 0x42 (one pixel differs).
    /// </summary>
    [Fact]
    public void StarPastTheStrip_IsNotDrawn()
    {
        var state = new ArenaSkyState(ArenaSkyRules.NewGameMinutes + 355, 0, false, 0, 1, 0, 40, 40, 0x6A09E667);
        var renderer = ArenaSkyTestData.Renderer(state);

        var frame = renderer.NativeFrame(0x58);

        Assert.Equal((0x2FC, 254), (state.Ccfe, state.Window));
        Assert.Equal(0x40, frame[22 * 320 + 129]);
        Assert.Equal("1fe30bd533804577c0577e76bbcbc9c328209243d3aec07fc19bc3ea62f7506f", ArenaSkyTestData.IndexSha256(frame));
    }

    /// <summary>
    ///     The colors: PAL.COL as stored, entries 1 to 8 the strip's stored entries k to k + 7 (noon: DAYTIME.COL 128 to
    ///     135), and 0x71 the window color promoted by bit replication: black by a clear noon, (255, 166, 0) at night.
    ///     ⛔ Near misses: the strip's entries through PAL.COL, and the plain shift (252, 164, 0) the light doc once quoted
    ///     (review R-24).
    /// </summary>
    [Fact]
    public void Colors_AreTheStoredStripWindowAndThePromotedWindowColor()
    {
        var noon = ArenaSkyTestData.Renderer(ArenaSkyTestData.NoonLatitude87());
        var night = ArenaSkyTestData.Renderer(new ArenaSkyState(ArenaSkyRules.NewGameMinutes + 630, 0, false, 0, 1, 0, 40,
            40, 0x6A09E667));
        var daytime = Palette.LoadArenaCol(ArenaSkyTestData.Files[ArenaSkyRules.DaytimeFileName]);
        var palCol = Palette.LoadArenaCol(ArenaSkyTestData.Files["PAL.COL"]);

        for (var i = 0; i < ArenaSkyRules.SkyEntries; i++)
        {
            Assert.Equal(Pack(daytime, 128 + i), noon.Colors[ArenaSkyRules.FirstSkyEntry + i]);
            Assert.Equal(Pack(daytime, i), night.Colors[ArenaSkyRules.FirstSkyEntry + i]);
        }

        Assert.NotEqual(Pack(palCol, 1), noon.Colors[1]);
        Assert.Equal(Pack(palCol, 0x40), noon.Colors[0x40]);
        Assert.Equal(ScreenBackgroundPixels.Pack(0, 0, 0), noon.Colors[ArenaSkyRules.WindowColorIndex]);
        Assert.Equal(ScreenBackgroundPixels.Pack(255, 166, 0), night.Colors[ArenaSkyRules.WindowColorIndex]);
        Assert.Equal(ArenaSkyRules.NightLightRow, night.LightRow);
        Assert.Null(noon.LightRow);
    }

    /// <summary>
    ///     The summary names the moment with its provenance, what is drawn and what is not. ⛔ Near miss: a summary without
    ///     the moon 2 defect or the not-drawn list would let a capture receipt pass for an engine-complete sky.
    /// </summary>
    [Fact]
    public void Summary_NamesTheMomentAndWhatIsNotDrawn()
    {
        var state = new ArenaSkyState(ArenaSkyRules.NewGameMinutes, 0, false, 76, 4, 2, 112, 8, 0x01200030)
        {
            Provenance = ArenaSkyState.RecommendedProvenance
        };
        var summary = ArenaSkyTestData.Renderer(state).Summary();

        Assert.Contains("12:00 on Tirdas, 1st of Hearthfire in the year 3E 389 (minute 346,320", summary,
            StringComparison.Ordinal);
        Assert.Contains("owner decision O1, 2026-10-27", summary, StringComparison.Ordinal);
        Assert.Contains("latitude word 76 (noon sun 27.4 degrees up, north)", summary, StringComparison.Ordinal);
        Assert.Contains("DAYTIME.COL window 128, DITHER2.IMG", summary, StringComparison.Ordinal);
        Assert.Contains("moon 2 is never drawn", summary, StringComparison.Ordinal);
        Assert.Contains("not drawn: rain, snow, lightning", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("tables from", summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The renderer refuses assets read for another state, and rows of another size. ⛔ Near miss: a Create that ignored
    ///     the assets' state would draw another moment's sky under this state's summary.
    /// </summary>
    [Fact]
    public void Create_AndFill_RefuseMismatches()
    {
        var state = ArenaSkyTestData.NoonLatitude87();
        var other = new ArenaSkyState(ArenaSkyRules.NewGameMinutes + 630, 0, false, 87, 1, 0, 40, 40, 0x6A09E667);
        var assets = ArenaSkyAssets.Read(other, ArenaSkyTestData.Tables, ArenaSkyTestData.ReadFile);

        Assert.Throws<ArgumentException>(() => ArenaSkyRenderer.Create(state, ArenaSkyTestData.Tables, assets));
        var renderer = ArenaSkyTestData.Renderer(state);
        var image = renderer.Describe(64, 32, 0, 0);
        var pixels = new uint[64 * 31];
        Assert.Throws<ArgumentException>(() => renderer.Fill(image, new ScreenBackgroundPixels(pixels, 64, 31)));
    }

    private static uint Pack(Palette palette, int entry)
    {
        var (red, green, blue, _) = palette.GetEntry(entry);
        return ScreenBackgroundPixels.Pack(red, green, blue);
    }
}

using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Daggerfall exterior sky on the retail Steam install (DF\DAGGER\ARENA2)
///     against FALL.EXE 1.07's own frames, emulated under unicorn by the 2026-10-26 verifier's rig and pinned as digests
///     (Resources/Daggerfall/df-sky-golden-v1.tsv), since TestOutput is not durable.
/// </summary>
/// <remarks>
///     <para>
///         <b>Golden states.</b> The resource's 48 retail rows: the investigator's 31 states (every climate class, clear to
///         thunder, fog and rain with fog, dawn and dusk with the sun's quarter, both views, looking up and down, the night
///         sky and its 0xDF fill), re-run under the verifier's protocol, whose index digests equal the investigator's on 31
///         of 31; and the design's 17 states (the default moment, the new-game clock, dawn, dusk, the save's 22:03, fog,
///         steep, looking up 256, the reduced view and every climate class at noon). Each pins the index frame and the
///         displayed colors (PAL.RAW with both frames' DAC writes, promoted by bit replication).
///     </para>
///     <para>
///         <b>Viewport pins</b> (review F01): the reviewer's independent transcription's full-image index digests at
///         1920 x 1080 (review/design/out/r_adaptive_check.txt): the default (columns -54 to 373) and the dawn yaw-457 view.
///         C#'s truncating division changes 44,675 pixels of the default and sampling at the pixel edge 79,807.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallSkyRetailTests
{
    private const string DaggerfallExterior = "daggerfall/location/17/1231/exterior";

    /// <summary>
    ///     ⚑ BMT's proof frame is FALL.EXE's frame on all 48 retail golden states: the index digest of the native frame and
    ///     the digest of its pixels through the renderer's colors, over the install's own SKYnn.DAT, HAZE.000, NIGHTSKY.COL,
    ///     NITEnnI0.IMG and PAL.RAW read through the world sky's loader; the default moment among them (index 69359456...,
    ///     colors 574c29f7...), and the new-game clock 13:30 draws the same frame.
    /// </summary>
    [Fact]
    public void GoldenStates_MatchFallExe()
    {
        var install = DaggerfallWorldInstall.Locate(Arena2());
        var palRaw = DaggerfallPalRaw.Parse(File.ReadAllBytes(install.FindFile(DaggerfallPalRaw.FileName)!));
        var rows = DaggerfallSkyTestData.GoldenRows().Where(static row => row.Set == "retail").ToList();
        Assert.Equal(48, rows.Count);
        var loader = new DaggerfallWorldSky();

        foreach (var row in rows)
        {
            var (sky, reason) = loader.Load(install, palRaw, null, DaggerfallSkyTestData.State(row));
            Assert.True(sky is not null, row.Name + ": " + reason);
            var frame = sky.NativeFrame(row.Pitch, row.Yaw);

            Assert.Equal((row.Name, row.Anchor), (row.Name, DaggerfallSkyRules.Anchor(row.Pitch, row.View)));
            Assert.Equal((row.Name, row.IndexDigest), (row.Name, DaggerfallSkyTestData.IndexSha256(frame)));
            Assert.Equal((row.Name, row.RgbDigest), (row.Name, DaggerfallSkyTestData.RgbSha256(frame, sky.Colors)));
        }

        var noon = rows.Single(static row => row.Name == "design_default_noon_yaw0");
        var newGame = rows.Single(static row => row.Name == "design_newgame_1330_yaw0");
        Assert.Equal("693594566299e98fcb9818c96101235ae648314fd4137ca592564b7e70e42b2d", noon.IndexDigest);
        Assert.Equal("574c29f79ee7d8621320746931ee52786af352eecc5bcb66604a1f1cc5ff20af", noon.RgbDigest);
        Assert.Equal((noon.IndexDigest, noon.RgbDigest), (newGame.IndexDigest, newGame.RgbDigest));
        Assert.Equal(DaggerfallSkyRules.RecommendedClock, noon.Clock);
    }

    /// <summary>
    ///     ⚑ The reviewer's viewport pins on retail data (review F01): the default at 1920 x 1080 and the dawn view facing
    ///     yaw 457 (the quarter numbering continued without wrapping past native column 246).
    /// </summary>
    [Fact]
    public void Adaptive_IsTheTranscribedImage()
    {
        var install = DaggerfallWorldInstall.Locate(Arena2());
        var palRaw = DaggerfallPalRaw.Parse(File.ReadAllBytes(install.FindFile(DaggerfallPalRaw.FileName)!));
        var loader = new DaggerfallWorldSky();
        var (noon, noonReason) = loader.Load(install, palRaw, null, DaggerfallSkyState.Recommended(231));
        var (dawn, dawnReason) = loader.Load(install, palRaw, null,
            new DaggerfallSkyState(523_120, 231, 0, 0, DaggerfallSkyView.Full, 1));
        Assert.True(noon is not null, noonReason);
        Assert.True(dawn is not null, dawnReason);

        var noonImage = noon.Describe(1920, 1080, 0, 0);
        var dawnImage = dawn.Describe(1920, 1080, 0, 457);

        Assert.Equal("1d24e506863e7cca080c6f9a1c45d1d19f1054958621ff8eb4b7d02b6deb4197",
            DaggerfallSkyTestData.IndexSha256(noon.Indices(noonImage)));
        Assert.Equal("353ab815e3717c6213d9d5bb7c90b2c13b9dc60fe257b556a15348736e3521c4",
            DaggerfallSkyTestData.IndexSha256(dawn.Indices(dawnImage)));
    }

    /// <summary>
    ///     ⚑ Through the world viewer's own loading (the world source, as Explore &gt; Maps opens a document): Daggerfall city
    ///     (climate 231 from CLIMATE.PAK, class 5) declares the sky over SKY16.DAT time step 31 (day 363, variant 0), and its
    ///     proof frame facing north (the start pose) is FALL.EXE's default frame; the Inspection's Background line is its
    ///     summary, naming owner decision O1.
    /// </summary>
    [Fact]
    public async Task DaggerfallCity_DefaultSky()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = DaggerfallWorldSource.Open(Arena2());
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(DaggerfallExterior, out var entry));

        var scene = await source.LoadExteriorSceneAsync(entry, token);

        Assert.NotNull(scene);
        Assert.Equal(231, scene.Level.Climate.Climate);
        var background = Assert.IsType<DaggerfallSkyBackground>(scene.Document.ScreenBackground);
        var sky = background.Renderer;
        Assert.Equal(((int?)16, 31, 0, 2), (sky.State.SkyFileNumber, sky.State.TimeStep, sky.State.Variant,
            sky.State.SunQuarter));
        var frame = sky.NativeFrame(0, 0);
        Assert.Equal("693594566299e98fcb9818c96101235ae648314fd4137ca592564b7e70e42b2d",
            DaggerfallSkyTestData.IndexSha256(frame));
        Assert.Equal("574c29f79ee7d8621320746931ee52786af352eecc5bcb66604a1f1cc5ff20af",
            DaggerfallSkyTestData.RgbSha256(frame, sky.Colors));
        Assert.Contains("owner decision O1, 2026-10-26", DaggerfallWorldSky.Describe(scene), StringComparison.Ordinal);
        Assert.Contains("SKY16.DAT time step 31", DaggerfallWorldSky.Describe(scene), StringComparison.Ordinal);
    }

    private static string Arena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "MAPS.BSA")), RealAssetPaths.SkipMessage("MAPS.BSA"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "SKY16.DAT")), RealAssetPaths.SkipMessage("SKY16.DAT"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, DaggerfallPalRaw.FileName)),
            RealAssetPaths.SkipMessage(DaggerfallPalRaw.FileName));
        return arena2;
    }
}

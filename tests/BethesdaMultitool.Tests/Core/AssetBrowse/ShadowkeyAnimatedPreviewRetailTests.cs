using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using ImageMagick;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in check that Shadowkey's animated models show in Explore > Assets (<c>RUN_BUCKET_B=1</c>). Every creature
///     and every merchant of the game is one of them, and the preview used to refuse a record with more than one frame.
/// </summary>
/// <remarks>
///     The table was read from models.huge by a script of its own that shares no code with BMT
///     (TestOutput/matrix-plan-20261116/SK-ANIMATED-PREVIEW/oracle/animated.py). Positions: every frame in order, each
///     face's corners in the order 0, 2, 1, the vertex shown at (0 - x, y, z). Pixels: every skin in order as RGBA, a
///     texel shown as the word after it, 0x0F0F transparent.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyAnimatedPreviewRetailTests
{
    /// <summary>Slot, file, frames, skins, faces, and 16 digits of each SHA-256 (positions, pixels).</summary>
    private const string Table = """
        18|rat.bin|57|4|246|8afb51c7f98cba8e|80f08eeb40c80253
        20|female_long_tunic.bin|144|8|228|c9f3298ab6c0f753|08cd515f2a77cbaa
        21|female_short_tunic.bin|144|16|224|d011dc552c148bad|1da9d1c76aaf3c99
        22|male_long_tunic.bin|144|19|220|0c1a91aebc99c711|d05849f817248f4b
        23|male_short_tunic.bin|144|13|220|3efbaf21b69aaa2c|2d14bfa3b97d7865
        25|dagger.bin|144|1|22|172494743f3f4a0f|a6903e3803bc80c6
        53|delfran.bin|144|4|252|4d3b2e8cb5bc29dd|02fa5a16a6644060
        55|spider.bin|63|3|242|156b3d33a7f144f3|9b3b317df3e6f1de
        56|wormmouth.bin|64|3|222|ea89225a815c0919|ac38465aa379fcd0
        58|spiderqueen.bin|97|1|242|a3b04142c8149309|94d8616679555bc5
        59|argonian.bin|157|2|238|94b894dd57572c6f|a0f888b95cc1714b
        60|ghost.bin|73|4|234|f1c91c102cb7c01f|1e436f4a8eb69233
        61|goblin.bin|100|3|252|ffed6efd8b79b9bc|a794d6714d7dc035
        62|hunger.bin|128|3|263|f77170b2b2520b98|58d03d66c8e78aa2
        63|orc_ice_warrior.bin|127|7|217|882e76b861319f9a|b0c24a4afd325515
        64|jelly.bin|110|4|208|ee4fcd6cfd14f0bc|e5a951b1487fc33c
        65|kagouti.bin|64|3|228|313974cbfab4a9bd|afff8ad2af23a6a2
        66|snowray.bin|110|3|200|94d76765ed2b7acd|e6acad62834c06a3
        67|umbra.bin|157|1|346|5f0cc2073dfd9159|9a65c24ef3c10795
        68|wolf.bin|70|4|244|e263718cd67c06ef|f3ac547c7fdb36c5
        69|zombie.bin|157|6|238|826fdb2ac3d4a086|c86afc67e1c593d4
        70|portcullis.bin|11|1|12|393f575e4ff6a13b|fb8712045770ee38
        78|sarcophagus.bin|5|1|42|f5dfe028e1f9c281|37edd53097766807
        102|desk.bin|5|1|64|ef974c4d42df2282|a8ad1c457753499d
        140|fortifyingcrystal.bin|14|1|100|be83371cfd710985|c775b23b11e1dacf
        142|spiketrap.bin|6|1|16|8ce21621b09d3ff8|e8ccd6d44a123fb8
        222|sword.bin|144|1|22|6c89c2ee690aa67c|a6903e3803bc80c6
        223|mace.bin|144|1|22|a8dfdede3120d9ca|a6903e3803bc80c6
        224|dagger.bin|144|1|22|172494743f3f4a0f|a6903e3803bc80c6
        225|bow.bin|144|1|44|30f2784a771a0c73|a6903e3803bc80c6
        226|ax.bin|144|1|24|7bee5a60a00a5222|a6903e3803bc80c6
        230|Pergan02.bin|200|3|288|e379b4668a1ae2b0|f36d1e47cf1dc09f
        233|azra.bin|22|1|258|18c45c807548cab6|2fc8b16430c758aa
        """;

    private sealed record Row(int Slot, string File, int Frames, int Skins, int Faces, string Positions, string Pixels);

    private static Row[] Rows =>
    [
        .. Table.Split('\n').Select(static line => line.Trim().Split('|')).Select(static f =>
            new Row(Number(f[0]), f[1], Number(f[2]), Number(f[3]), Number(f[4]), f[5], f[6]))
    ];

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static string Root()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        return root;
    }

    /// <summary>
    ///     All 3,381 frames and 126 skins of the 33 animated records, each shown alone. Control: frame 0 shown for
    ///     every frame has another digest on every record, so a preview that ignored the chosen frame fails.
    /// </summary>
    [Fact]
    public void EveryFrameAndSkinOfAnAnimatedRecordIsTheRecordsOwn()
    {
        var root = Root();
        var pack = ShadowkeyModelPack.Parse(File.ReadAllBytes(Path.Combine(root, "models.idx")),
            File.ReadAllBytes(Path.Combine(root, "models.huge")), File.ReadAllText(Path.Combine(root, "models.txt")),
            "models.huge");
        Assert.Equal(Rows.Select(static row => row.Slot), pack.Entries
            .Where(entry => pack.GetMesh(entry.Index) is { FrameCount: > 1 }).Select(static entry => entry.Index));
        Assert.Equal(3_381, Rows.Sum(static row => row.Frames));
        Assert.Equal(126, Rows.Sum(static row => row.Skins));

        foreach (var row in Rows)
        {
            var mesh = pack.GetMesh(row.Slot)!;
            Assert.Equal(row.File, pack.Entries[row.Slot].FileName);
            Assert.Equal((row.Frames, row.Skins), (mesh.FrameCount, mesh.Textures.Skins.Count));

            using var positions = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var firstFrame = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var first = PositionBytes(Show(mesh, 0, 0), row.Faces);
            for (var frame = 0; frame < row.Frames; frame++)
            {
                positions.AppendData(PositionBytes(Show(mesh, frame, 0), row.Faces));
                firstFrame.AppendData(first);
            }

            using var pixels = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (var skin = 0; skin < row.Skins; skin++)
            {
                pixels.AppendData(PixelBytes(Show(mesh, row.Frames - 1, skin)));
            }

            Assert.Equal((row.File, row.Positions, row.Pixels), (row.File, Digits(positions), Digits(pixels)));
            Assert.NotEqual(row.Positions, Digits(firstFrame));
        }
    }

    /// <summary>
    ///     The preview pane's own route over the installed game: entities.txt names 176 creatures and 9 merchants.
    ///     Their 23 models all show at the last frame in the last skin, and so does every record of the pack.
    ///     A timed rat clip also reaches the same original pose and skin as its still-frame preview.
    /// </summary>
    [Fact]
    public async Task EveryCreatureAndMerchantShowsInThePreview()
    {
        var root = Root();
        var token = TestContext.Current.CancellationToken;
        var session = AssetBrowseSession.TryOpenGameRoot(root, cancellationToken: token);
        Assert.NotNull(session);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), token);
        var node = Assert.Single(Leaves(session.Root), ShadowkeyPackPreviewSource.IsCandidate);
        var catalog = await ShadowkeyPackPreviewSource.OpenAsync(browser.Current!, node, token);

        var entities = (await File.ReadAllLinesAsync(Path.Combine(root, "entities.txt"), token))
            .Select(static line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(static fields => fields.Length == 4 && fields[2] is "2" or "7")
            .Select(static fields => (Model: Number(fields[1]), Kind: fields[2])).ToList();
        Assert.Equal(176, entities.Count(static row => row.Kind == "2"));
        Assert.Equal(9, entities.Count(static row => row.Kind == "7"));
        var models = entities.Select(static row => row.Model).Distinct().ToList();
        Assert.Equal(23, models.Count);
        var rows = Rows.ToDictionary(static row => row.Slot);
        Assert.All(models, model => Assert.Contains(model, rows));

        var shown = 0;
        foreach (var entry in catalog.Entries.Where(static entry => !entry.IsEmpty))
        {
            var (frames, skins) = rows.TryGetValue(entry.Index, out var row) ? (row.Frames, row.Skins) : (1, 1);
            var preview = catalog.Prepare(catalog.CreateSelection(entry.Index, frames - 1, skins - 1), token);
            Assert.Null(preview.UnsupportedReason);
            Assert.NotNull(preview.Scene);
            Assert.Empty(preview.Scene.Animations);
            Assert.Equal(frames, preview.FrameCount);
            Assert.True(preview.SkinCount >= skins);
            shown++;
        }

        Assert.Equal(226, shown);

        var playback = catalog.Prepare(catalog.CreateSelection(18, skin: 3, playClips: true), token);
        Assert.True(playback.CanPlayClips, playback.PlaybackIssue);
        var clipScene = Assert.IsType<ModelDocument>(playback.Scene);
        Assert.All(clipScene.Animations, clip =>
        {
            var keys = Assert.Single(clip.MorphTracks).Times;
            Assert.True(keys[^1] > 0);
            Assert.Equal(keys[^1], clip.DurationSeconds);
        });
        var clipIndex = Enumerable.Range(0, clipScene.Animations.Count)
            .First(index => clipScene.Animations[index].MorphTracks[0].Times.Count > 2);
        var track = Assert.Single(clipScene.Animations[clipIndex].MorphTracks);
        var key = track.Times.Count - 2;
        Assert.True(key > 0);
        var frameTargets = track.Weights.Skip(key * track.TargetCount).Take(track.TargetCount).ToList();
        var frame = frameTargets.IndexOf(1) + 1;
        Assert.True(frame > 0);
        var still = Assert.IsType<ModelDocument>(catalog.Prepare(catalog.CreateSelection(18, frame, 3), token).Scene);
        Assert.Equal(PixelBytes(still), PixelBytes(clipScene));

        var evaluator = new ScenePoseEvaluator(clipScene, token);
        var pose = evaluator.CreateWorkspace(clipScene.DefaultSceneIndex, 128L * 1024 * 1024, token);
        evaluator.EvaluateClip(pose, clipIndex, track.Times[key], token);
        var stillEvaluator = new ScenePoseEvaluator(still, token);
        var stillPose = stillEvaluator.CreateWorkspace(still.DefaultSceneIndex, 128L * 1024 * 1024, token);
        stillEvaluator.EvaluateRest(stillPose, token);
        var expected = new ScenePresentationWorkspace(still, still.DefaultSceneIndex, token).MeasureBounds(stillPose, token);
        var actual = new ScenePresentationWorkspace(clipScene, clipScene.DefaultSceneIndex, token).MeasureBounds(pose, token);
        Assert.NotNull(expected);
        Assert.NotNull(actual);
        Assert.Equal(expected.Minimum, actual.Minimum);
        Assert.Equal(expected.Maximum, actual.Maximum);
    }

    private static ModelDocument Show(ShadowkeyMesh mesh, int frame, int skin)
    {
        Assert.True(ShadowkeyNeutralSceneAdapter.TryAdapt(mesh, frame, skin, out var scene, out var reason,
            TestContext.Current.CancellationToken), reason);
        Assert.Empty(scene.Animations);
        return scene;
    }

    private static byte[] PositionBytes(ModelDocument scene, int faces)
    {
        var vertices = Assert.Single(Assert.Single(scene.Meshes).Primitives).Vertices;
        Assert.Equal(3 * faces, vertices.Count);
        float[] values = [.. vertices.SelectMany(static v => new[] { v.Position.X, v.Position.Y, v.Position.Z })];
        return MemoryMarshal.AsBytes<float>(values).ToArray();
    }

    /// <summary>The skin as RGBA; a transparent pixel keeps no color, since the game writes none.</summary>
    private static byte[] PixelBytes(ModelDocument scene)
    {
        using var image = new MagickImage(Assert.Single(scene.Images).CopyContent());
        using var view = image.GetPixels();
        var rgba = view.ToByteArray(PixelMapping.RGBA);
        Assert.NotNull(rgba);
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] == 0)
            {
                rgba.AsSpan(at, 4).Clear();
            }
        }

        return rgba;
    }

    private static string Digits(IncrementalHash hash) => Convert.ToHexStringLower(hash.GetHashAndReset())[..16];

    private static IEnumerable<AssetNode> Leaves(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Leaves);
}

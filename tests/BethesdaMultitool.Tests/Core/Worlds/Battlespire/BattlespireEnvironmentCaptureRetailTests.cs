using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that the Windows build's <c>render
///     classic-world</c>, which composes and draws a scene as Explore &gt; Maps does, draws a Battlespire line's
///     environment as BMT's CPU renderer evaluates it, behind the level's geometry, and that the receipt describes it.
/// </summary>
/// <remarks>
///     <para>
///         No capture of the environment exists from before this package, so the region-on-an-accepted-capture form of the
///         frame-clear capture test (<see cref="ClassicFrameClearCaptureRetailTests" />) cannot be followed (design review
///         R-3). These checks need no accepted capture: each compares the capture with the renderer's own prediction for
///         the camera its receipt records (eye, forward, right, up, lens, aspect and background frame), the renderer built
///         by the world source from the same install. The renderer itself is pinned to GAME.EXE's rules by
///         <see cref="BattlespireEnvironmentRetailTests" /> (the Python references), so these tests close the remaining
///         step: what the presenter's background pass puts on screen.
///     </para>
///     <para>
///         <b>Sky</b>: L8 (line 7) from 10,000,000 document units above the origin (39,062.5 world units above y 0),
///         looking up at +80 degrees: every ray of the view rises at 50 degrees or more, so no geometry is in it, and the sky
///         sheet, which GAME.EXE anchors to the eye, covers every pixel (the quad's +-175,000 reach far beyond the 443 units
///         its lowest ray needs). At least 99% of the pixels must lie within 2 of the prediction on every channel (the
///         background pass's sRGB round trip moved the frame clear by 1, <see cref="ClassicFrameClearCaptureRetailTests" />);
///         the control is the prediction itself: at least 90% of it is not the clear (123, 123, 123) and it holds at least 8
///         colors, so a view that drew only the clear, or the presenter's gray, fails.
///     </para>
///     <para>
///         <b>Behind the scene</b>: L5 (line 5) from its start pose looking down at -80 degrees: the floor the start stands
///         on covers the center, while the prediction there is the water plane at y 91, tinted and hazed
///         ((8, 8, 115) at the center pixel). At least 90% of the center 64 x 64 block's predicted pixels are the water, not
///         the clear, and at least 90% of the captured block differs from them by more than 8 on some channel: a background
///         drawn over the geometry would match them.
///     </para>
///     <para>
///         The thresholds are stated, not measured on an earlier capture; the first run's counts go into the failure text
///         and, with the receipts, into the review record.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class BattlespireEnvironmentCaptureRetailTests
{
    private const int Width = 1920;

    private const int Height = 1080;

    private const string CaptureSize = "1920x1080";

    /// <summary>The block at the view's center the L5 control reads, 64 pixels a side.</summary>
    private const int Block = 64;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ L8 seen from far above its geometry draws the renderer's sky: at least 99% of the pixels within 2 of the
    ///     prediction, which is at least 90% sky (not the clear (123, 123, 123)) in at least 8 colors; the receipt names
    ///     <see cref="BattlespireEnvironmentBackground" /> at frame 1, 20 frames a second, animated, with the renderer's
    ///     summary. ⛔ Near misses: the solid clear (the scene before this package), 0% within 2 of a sky prediction that is
    ///     90% not the clear; a background drawn flipped or offset, which moves the texels off their prediction.
    /// </summary>
    [Fact]
    public async Task L8_FromAboveItsGeometry_DrawsTheRenderersSky()
    {
        var (gameData, root, executable) = Require();
        var token = TestContext.Current.CancellationToken;
        var renderer = await RendererAsync(gameData, "battlespire/level/L8", token);

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "battlespire-l8-sky.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", root, "-e", "battlespire/level/L8", "-o", png, "--size", CaptureSize,
                "--pose", "0", "10000000", "0", "0", "80"],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());
        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        CheckReceipt(receipt.RootElement, "battlespire/level/L8", renderer);

        var predicted = Predict(renderer, receipt.RootElement);
        var (close, notClear, colors) = CompareWhole(image, predicted, renderer.Settings.ClearWord);
        var total = Width * Height;
        var counts = string.Create(CultureInfo.InvariantCulture,
            $"{close} of {total} within 2; prediction {notClear} not the clear, {colors} colors");
        Assert.True(notClear * 10L >= total * 9L, counts);
        Assert.True(colors >= 8, counts);
        Assert.True(close * 100L >= total * 99L, counts);
    }

    /// <summary>
    ///     ⚑ L5 from its start, looking down, draws its floor over the background: the center block's prediction is the
    ///     water (at least 90% not the clear) and the capture differs from it by more than 8 on some channel on at least
    ///     90% of the block; the receipt names the environment. ⛔ Near miss: a background drawn over the scene, which
    ///     would put the water's (8, 8, 115) at the center.
    /// </summary>
    [Fact]
    public async Task L5_DrawsItsGeometryOverTheWater()
    {
        var (gameData, root, executable) = Require();
        var token = TestContext.Current.CancellationToken;
        var (renderer, start) = await StartAsync(gameData, "battlespire/level/L5", token);

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "battlespire-l5-floor.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", root, "-e", "battlespire/level/L5", "-o", png, "--size", CaptureSize,
                "--pose", Number(start.X), Number(start.Y), Number(start.Z), "0", "-80"],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());
        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        CheckReceipt(receipt.RootElement, "battlespire/level/L5", renderer);

        var predicted = Predict(renderer, receipt.RootElement);
        var (water, differs) = CompareCenter(image, predicted, renderer.Settings.ClearWord);
        var total = Block * Block;
        var counts = string.Create(CultureInfo.InvariantCulture,
            $"center block: prediction {water} of {total} the water, capture {differs} of {total} off it by more than 8");
        Assert.True(water * 10 >= total * 9, counts);
        Assert.True(differs * 10 >= total * 9, counts);
    }

    private static (string GameData, string Root, string Executable) Require()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(gameData, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + gameData);
        return (gameData, detected.Value.Root, executable);
    }

    /// <summary>The environment renderer the world source builds for an entry, from the same install.</summary>
    private static async Task<BattlespireEnvironmentRenderer> RendererAsync(string gameData, string entryId,
        CancellationToken token)
    {
        var (renderer, _) = await StartAsync(gameData, entryId, token);
        return renderer;
    }

    /// <summary>An entry's environment renderer and its scene's start eye, in document units.</summary>
    private static async Task<(BattlespireEnvironmentRenderer Renderer, Vector3 Start)> StartAsync(string gameData,
        string entryId, CancellationToken token)
    {
        await using var source = BattlespireWorldSource.Open(gameData);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(scene);
        var environment = Assert.IsType<BattlespireEnvironmentBackground>(scene.Document.ScreenBackground);
        var pose = scene.Document.StartPose;
        Assert.NotNull(pose);
        return (environment.Renderer, pose.Position);
    }

    /// <summary>The receipt names the environment, its clock and the renderer's summary.</summary>
    private static void CheckReceipt(JsonElement root, string entryId, BattlespireEnvironmentRenderer renderer)
    {
        var checks = new ClassicCaptureReceiptChecks(root);
        checks.ExpectString("entry.id", entryId);
        checks.ExpectString("camera.framing", "explicit");
        checks.ExpectString("appearance.screenBackground.source", nameof(BattlespireEnvironmentBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 20);
        checks.ExpectBoolean("appearance.screenBackground.isAnimated", true);
        checks.ExpectString("appearance.screenBackground.description", renderer.Summary());
        Assert.Empty(checks.Mismatches);
    }

    /// <summary>The renderer's x555 words for the camera and background frame the receipt records.</summary>
    private static ushort[] Predict(BattlespireEnvironmentRenderer renderer, JsonElement root)
    {
        var pose = CameraPose.FromBasis(Vector(root, "camera.eye"), Vector(root, "camera.forward"),
            Vector(root, "camera.right"), Vector(root, "camera.up"));
        var lens = CameraLens.Perspective(Single(root, "camera.lens.verticalExtent"), Single(root, "camera.lens.near"),
            Single(root, "camera.lens.far"));
        var camera = new CameraFrame(pose, lens, Single(root, "request.aspectRatio"));
        var frame = Element(root, "appearance.screenBackground.frame").GetInt64();
        var image = renderer.Describe(Width, Height, camera, frame);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        return renderer.Words(image, BattlespireEnvironmentPath.Automatic);
    }

    /// <summary>
    ///     Over the whole image: pixels within 2 of the prediction on every channel, predicted pixels that are not the
    ///     clear, and the prediction's distinct colors.
    /// </summary>
    private static (int Close, int NotClear, int Colors) CompareWhole(ClassicCaptureImage image, ushort[] predicted,
        ushort clear)
    {
        var rgba = image.Rgba;
        int close = 0, notClear = 0;
        var colors = new HashSet<ushort>();
        for (var i = 0; i < predicted.Length; i++)
        {
            var word = predicted[i];
            colors.Add(word);
            if (word != clear)
            {
                notClear++;
            }

            if (Distance(rgba, i, word) <= 2)
            {
                close++;
            }
        }

        return (close, notClear, colors.Count);
    }

    /// <summary>Over the center block: predicted pixels that are not the clear, and captured pixels more than 8 off them.</summary>
    private static (int Water, int Differs) CompareCenter(ClassicCaptureImage image, ushort[] predicted, ushort clear)
    {
        var rgba = image.Rgba;
        int water = 0, differs = 0;
        var left = (Width - Block) / 2;
        var top = (Height - Block) / 2;
        for (var y = top; y < top + Block; y++)
        {
            for (var x = left; x < left + Block; x++)
            {
                var i = y * Width + x;
                if (predicted[i] != clear)
                {
                    water++;
                }

                if (Distance(rgba, i, predicted[i]) > 8)
                {
                    differs++;
                }
            }
        }

        return (water, differs);
    }

    /// <summary>The largest channel difference between a captured pixel and a predicted word, widened as BMT widens it.</summary>
    private static int Distance(ReadOnlySpan<byte> rgba, int pixel, ushort word)
    {
        var (red, green, blue) = BsiDisplayPalette.ExpandX555(word);
        var at = pixel * 4;
        return Math.Max(Math.Abs(rgba[at] - red), Math.Max(Math.Abs(rgba[at + 1] - green), Math.Abs(rgba[at + 2] - blue)));
    }

    private static JsonElement Element(JsonElement root, string path)
    {
        var found = ClassicCaptureReceiptChecks.Find(root, path);
        Assert.True(found.HasValue, "the receipt holds " + path);
        return found.Value;
    }

    private static float Single(JsonElement root, string path)
    {
        return Element(root, path).GetSingle();
    }

    private static Vector3 Vector(JsonElement root, string path)
    {
        var array = Element(root, path);
        Assert.Equal(JsonValueKind.Array, array.ValueKind);
        return new Vector3(array[0].GetSingle(), array[1].GetSingle(), array[2].GetSingle());
    }

    private static string Number(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }
}

using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that Holham's wilderness, captured at 1920 x 1080
///     by the Windows build's <c>render classic-world</c>, composes every instance (the ground, 16 scenery chunks and its
///     35 city blocks) and draws FALL.EXE's sky behind it, from its start pose and from a pose looking at the plateau's
///     west edge (the second capture is for the owner's review: no pixel is pinned there).
/// </summary>
/// <remarks>
///     <para>
///         No accepted capture of a Daggerfall wilderness exists, so these tests keep to what can be derived without one
///         (the sky capture test's rule, <see cref="DaggerfallSkyCaptureRetailTests" />): the receipt's entry, instance
///         and placement counts and its screen background (source, frames, the summary naming owner decision O1), and no
///         pixel of the presenter's gray (56, 56, 56) in rows 0 to 199, where the sky's band shows above the terrain from
///         the start pose. A lit texture whose shade lands exactly on that gray in those rows would also count; none is
///         expected, and the first run says.
///     </para>
///     <para>
///         The review pose stands at map column 6, row 66 (eight vertices west of the plateau's west edge, column 14, at its
///         middle row), 400 block units above the terrain, facing east (yaw 90) and 15 degrees down: map point (1,536,
///         16,896), where FALL.EXE's height query gives 640 block units on Holham's arrival (package receipt
///         <c>package-work/scripts2/c04_review_pose.py</c>, the port of sub_14B45B on the d06 state, whose heights digest
///         is the golden row's), and 680, the plateau's level, at the edge's first quad. The pose in the document frame is
///         (393,216, 266,240, 4,325,376), yaw 90, pitch -15.
///     </para>
///     <para>
///         The capture is a child process (this project targets net10.0 only, <see cref="WindowsCaptureExe" />) and skips
///         with its reason when the Windows build is absent or stale.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class DaggerfallWildernessCaptureRetailTests
{
    private const string EntryId = "daggerfall/location/17/684/wilderness";

    /// <summary>The ground, 16 scenery chunks and Holham's 35 city blocks.</summary>
    private const int Instances = 1 + DaggerfallWildernessScenery.ChunkCount + 35;

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ Holham's wilderness from its start pose: every instance composed and loaded, no presenter gray in its top 200
    ///     rows, and the receipt names the sky (SKY16.DAT, the clear set of climate 231 at owner decision O1's moment).
    ///     ⛔ Near miss: a wilderness without its sky (the presenter's gray above the horizon), or one whose scenery chunks or
    ///     blocks failed to load (missing models).
    /// </summary>
    [Fact]
    public async Task Holham_DrawsItsWildernessUnderTheSky()
    {
        var (executable, root) = Prerequisites();
        var token = TestContext.Current.CancellationToken;

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "holham-wilderness.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", root, "-e", EntryId, "-o", png, "--size", "1920x1080"],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((1920, 1080), (image.Width, image.Height));
        Assert.Equal(0, GrayInTopRows(image, 200));

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = Receipt(receipt.RootElement);
        Assert.Empty(checks.Mismatches);
        var description = ClassicCaptureReceiptChecks.Find(receipt.RootElement, "appearance.screenBackground.description");
        Assert.NotNull(description);
        var text = description.Value.GetString() ?? string.Empty;
        Assert.Contains("owner decision O1, 2026-10-26", text, StringComparison.Ordinal);
        Assert.Contains("SKY16.DAT time step 31", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The review capture: the pose west of the plateau (see the type remarks) computed from the world source's own
    ///     terrain (640 block units there, 680 at the edge, as FALL.EXE's height query gives them), then captured with
    ///     <c>--pose</c>; the receipt records the pose and every instance composed. No pixel pin (no accepted capture).
    ///     ⚠ Near miss: a terrain whose plateau edge is one quad off reads 640 or less at the edge's first quad.
    /// </summary>
    [Fact]
    public async Task Holham_PlateauWestEdge_ForReview()
    {
        var (executable, root) = Prerequisites();
        var token = TestContext.Current.CancellationToken;
        var arena2 = RealAssetPaths.Classics.Daggerfall()!;
        double x, y, z;
        await using (var source = DaggerfallWorldSource.Open(arena2))
        {
            var catalog = await source.LoadCatalogAsync(token);
            var scene = await source.LoadWildernessSceneAsync(
                Assert.Single(catalog.Entries, static entry => entry.Id == EntryId), token);
            Assert.NotNull(scene);
            var level = scene.Level;
            var plateau = Assert.IsType<DaggerfallTerrainPlateau>(level.Plateau);
            const int mapX = 256 * 6;
            var mapY = 256 * (plateau.MapRow + plateau.Height / 2);
            Assert.Equal((14, 30, 104, 72, 16_896), (plateau.MapColumn, plateau.MapRow, plateau.Width, plateau.Height, mapY));
            var feet = level.HeightAt(level.X0 + mapX, level.Ztop0 - mapY);
            Assert.Equal(640, feet);
            Assert.Equal(680, level.HeightAt(level.X0 + 256 * plateau.MapColumn + 128, level.Ztop0 - mapY));
            (x, y, z) = (256.0 * mapX, 256.0 * (feet + 400), 256.0 * mapY);
        }

        Assert.Equal((393_216d, 266_240d, 4_325_376d), (x, y, z));
        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "holham-plateau-west-edge.png");
        var pose = string.Create(CultureInfo.InvariantCulture, $"{x},{y},{z},90,-15");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", root, "-e", EntryId, "-o", png, "--size", "1920x1080", "--pose", pose],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((1920, 1080), (image.Width, image.Height));
        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = Receipt(receipt.RootElement);
        checks.ExpectDouble("camera.explicitPose.x", x);
        checks.ExpectDouble("camera.explicitPose.y", y);
        checks.ExpectDouble("camera.explicitPose.z", z);
        checks.ExpectDouble("camera.explicitPose.yawDegrees", 90);
        checks.ExpectDouble("camera.explicitPose.pitchDegrees", -15);
        Assert.Empty(checks.Mismatches);
    }

    /// <summary>The Windows build and the install root, or a skip with the reason.</summary>
    private static (string Executable, string Root) Prerequisites()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        Assert.SkipWhen(!File.Exists(Path.Combine(arena2, "WOODS.WLD")), RealAssetPaths.SkipMessage("WOODS.WLD"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(arena2, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + arena2);
        return (executable, detected.Value.Root);
    }

    /// <summary>The receipt checks both captures share: the entry, every instance composed and loaded, and the sky.</summary>
    private static ClassicCaptureReceiptChecks Receipt(JsonElement root)
    {
        var checks = new ClassicCaptureReceiptChecks(root);
        checks.ExpectString("entry.id", EntryId);
        checks.ExpectString("entry.kind", "Wilderness");
        checks.ExpectInteger("document.instances", Instances);
        checks.ExpectInteger("composition.plannedPlacements", Instances);
        checks.ExpectInteger("composition.composedPlacements", Instances);
        checks.ExpectInteger("composition.missingModels", 0);
        checks.ExpectString("appearance.screenBackground.source", nameof(DaggerfallSkyBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        return checks;
    }

    /// <summary>The pixels of the top rows that are exactly the presenter's gray.</summary>
    private static int GrayInTopRows(ClassicCaptureImage image, int rows)
    {
        var rgba = image.Rgba;
        var gray = 0;
        for (var at = 0; at < rows * image.Width * 4; at += 4)
        {
            if (rgba[at] == PresenterGray && rgba[at + 1] == PresenterGray && rgba[at + 2] == PresenterGray)
            {
                gray++;
            }
        }

        return gray;
    }
}

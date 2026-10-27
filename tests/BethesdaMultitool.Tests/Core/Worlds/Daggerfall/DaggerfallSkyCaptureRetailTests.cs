using System.Text.Json;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that Daggerfall city's 3D view, captured at 1920 x
///     1080 by the Windows build's <c>render classic-world</c> from its start pose, draws FALL.EXE's sky where the
///     presenter's gray showed before the sky landed, and that the receipt describes it.
/// </summary>
/// <remarks>
///     Review F02: no accepted capture of a Daggerfall exterior exists (the capture gate's Daggerfall entry is Privateer's
///     Hold, a dungeon), so this test keeps to what can be derived without one: the receipt's screen background (source,
///     frames, clock, the summary naming owner decision O1) and no pixel of the presenter's gray (56, 56, 56) in rows 0 to
///     199, where the sky's band shows above the city (no color of the default sky is within 1 of that gray: 0 pixels in
///     the design's sky-only preview and FALL.EXE's emulated frames, review/design/out/r_misc_checks.txt). A lit texture
///     whose shade lands exactly on (56, 56, 56) in those rows would also count; none is expected, and the first run says.
///     A share of pixels matching the renderer is left to a separate, recorded second step on the first accepted capture.
///     ⛔ Before the sky, those rows held the gray wherever no building covered them, and the receipt held no screen
///     background.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class DaggerfallSkyCaptureRetailTests
{
    private const string EntryId = "daggerfall/location/17/1231/exterior";

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>⚑ Daggerfall city's capture shows no presenter gray in its top 200 rows and its receipt names the sky.</summary>
    [Fact]
    public async Task DaggerfallCity_DrawsTheSkyBehindTheScene()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(arena2, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + arena2);
        var token = TestContext.Current.CancellationToken;

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "daggerfall-city.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", detected.Value.Root, "-e", EntryId, "-o", png, "--size", "1920x1080"],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((1920, 1080), (image.Width, image.Height));
        Assert.Equal(0, GrayInTopRows(image, 200));

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = new ClassicCaptureReceiptChecks(receipt.RootElement);
        checks.ExpectString("entry.id", EntryId);
        checks.ExpectString("appearance.screenBackground.source", nameof(DaggerfallSkyBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        Assert.Empty(checks.Mismatches);
        var description = ClassicCaptureReceiptChecks.Find(receipt.RootElement, "appearance.screenBackground.description");
        Assert.NotNull(description);
        var text = description.Value.GetString() ?? string.Empty;
        Assert.Contains("owner decision O1, 2026-10-26", text, StringComparison.Ordinal);
        Assert.Contains("SKY16.DAT time step 31", text, StringComparison.Ordinal);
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

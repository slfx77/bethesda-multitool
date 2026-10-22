using System.Text.Json;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     Opt-in check (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that a classic world's 3D view draws its frame clear
///     where nothing covers it: Battlespire L1 (LEVELS.TXT line 1, haze 555, so (8, 8, 8)) from the start GAME.EXE's
///     LoadMap rule gives, captured at 1920 x 1080 by the Windows build's <c>render classic-world</c>, which composes and
///     draws the scene as Explore &gt; Maps does (the capture gate's battlespire-l1 request).
/// </summary>
/// <remarks>
///     <para>
///         The regions were measured on the gate's accepted capture of that request, made before the frame clears
///         (<c>TestOutput/bmt-cycle25-20261019/gate-compare-sky/battlespire-l1.png</c>; the census:
///         <c>TestOutput/classic-frame-clears-20261022/receipts/out/bs_capture_regions.txt</c> and
///         <c>gate_void_census.txt</c>): the view's two bottom corners show the void, the presenter's gray (56, 56, 56) on
///         1,451 pixels of x 7..69, y 911..1016 and on 994 pixels of x 1896..1919, y 913..983, the image's only two
///         components of that color larger than 5 pixels; no pixel there was within 1 of (8, 8, 8) but 3 in the left
///         rectangle. The waterfall at x 920..1050, y 40..400 holds no pixel darker than 16 on every channel (its darkest
///         pixel's largest channel is 135), the control that the clear is drawn behind the scene.
///     </para>
///     <para>
///         The capture is multisampled (4x), so the void's edge pixels are coverage blends of the clear and the geometry
///         beside it: with the clear at (8, 8, 8) a few of them also fall within 1 of (8, 8, 8) (a review's blend model
///         predicts 0 on the left and 3 on the right, <c>review/void_blend_predict.py</c> in the package), so the counts
///         are lower bounds, never exact.
///     </para>
///     <para>
///         Daggerfall's Privateer's Hold and Shadowkey's azra show the void only through seams (482 and 1 pixels of
///         (56, 56, 56) in their accepted captures, in components of at most 11 pixels), so no stable region is checked for
///         them; the gate's re-baseline covers them.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class ClassicFrameClearCaptureRetailTests
{
    private const string CaptureSize = "1920x1080";

    private const string EntryId = "battlespire/level/L1";

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    /// <summary>L1's frame clear, 0x0421 widened by bit replication.</summary>
    private const byte Clear = 8;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ Battlespire L1's void corners draw its frame clear: no pixel of the two rectangles is the presenter's gray, and
    ///     at least 1,451 pixels of the left one and at least 994 of the right one (their void pixels) are within 1 of
    ///     (8, 8, 8) on every channel (within 1 allows the sRGB round trip of the background pass; more may be, the edge
    ///     blends and the left one's 3 geometry pixels already in that band); the waterfall stays lit; the receipt names
    ///     the source at its first frame 1 with no clock. ⛔ Near misses: before the frame clear the rectangles held 1,451
    ///     and 994 gray pixels and only 3 and 0 near (8, 8, 8), and the receipt held no screen background; a clear of
    ///     another color fails the lower bounds; a background drawn over the scene would darken the waterfall.
    /// </summary>
    [Fact]
    public async Task BattlespireL1_DrawsItsFrameClearInTheVoid()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(gameData, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + gameData);
        var token = TestContext.Current.CancellationToken;

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "battlespire-l1.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", detected.Value.Root, "-e", EntryId, "-o", png, "--size", CaptureSize],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((1920, 1080), (image.Width, image.Height));
        var left = Count(image, 7, 69, 911, 1016);
        var right = Count(image, 1896, 1919, 913, 983);
        Assert.Equal(0, left.Gray);
        Assert.Equal(0, right.Gray);
        Assert.True(left.Clear >= 1_451, "left void near (8, 8, 8): " + left.Clear);
        Assert.True(right.Clear >= 994, "right void near (8, 8, 8): " + right.Clear);
        Assert.Equal(0, Count(image, 920, 1050, 40, 400).Dark);

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = new ClassicCaptureReceiptChecks(receipt.RootElement);
        checks.ExpectString("entry.id", EntryId);
        checks.ExpectString("appearance.screenBackground.source", nameof(ClassicSolidScreenBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        Assert.Empty(checks.Mismatches);
    }

    /// <summary>
    ///     An inclusive rectangle's pixels that are exactly the presenter's gray, within 1 of the clear on every channel,
    ///     and darker than 16 on every channel.
    /// </summary>
    private static (int Gray, int Clear, int Dark) Count(ClassicCaptureImage image, int left, int right, int top,
        int bottom)
    {
        var rgba = image.Rgba;
        int gray = 0, clear = 0, dark = 0;
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var at = (y * image.Width + x) * 4;
                var (red, green, blue) = (rgba[at], rgba[at + 1], rgba[at + 2]);
                if (red == PresenterGray && green == PresenterGray && blue == PresenterGray)
                {
                    gray++;
                }

                if (Math.Abs(red - Clear) <= 1 && Math.Abs(green - Clear) <= 1 && Math.Abs(blue - Clear) <= 1)
                {
                    clear++;
                }

                if (red < 16 && green < 16 && blue < 16)
                {
                    dark++;
                }
            }
        }

        return (gray, clear, dark);
    }
}

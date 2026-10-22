using System.Text.Json;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that a Brotherhood of Steel level's 3D view clears
///     to black as both consoles do (<see cref="BosLevelClearBackground" />): BAR from its default Player1 start, captured
///     at 1920 x 1080 by the Windows build's <c>render classic-world</c>, which composes and draws the scene as
///     Explore &gt; Maps does, on each console's build tree.
/// </summary>
/// <remarks>
///     <para>
///         The regions were measured on the captures BMT made before the frame clear, from one start pose with the eye at
///         (-8.55, -596.41, 49.5): PS2 <c>TestOutput/bmt-cycle20-20261019/gui/bar-capture</c> and
///         <c>TestOutput/world-role-lowering-20261015/capture-1</c>, Xbox the latter and
///         <c>TestOutput/bmt-cycle17-20261015/bos-budget/after-xbox</c> (the census:
///         <c>TestOutput/bos-black-clear-20261021/receipts/measure_bar.out.txt</c>). x 20..799, y 20..299 shows nothing
///         but the void: the presenter's gray (56, 56, 56) on 218,400 of 218,400 pixels on both consoles, inside an
///         all-void block reaching x 838 and y 340. The floor at x 100..499, y 880..1059 holds no void pixel, and its
///         darkest pixel has a channel of 36 or more on both consoles; the floor at the bottom center would be a poor
///         control, since 143 to 221 of its pixels are darker than 16 on every channel.
///     </para>
///     <para>
///         The capture is a child process (this project targets net10.0 only, <see cref="WindowsCaptureExe" />) and skips
///         with its reason when the Windows build is absent or stale.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class BosLevelWorldCaptureRetailTests
{
    private const string CaptureSize = "1920x1080";

    private const int CaptureWidth = 1920;

    private const int CaptureHeight = 1080;

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    /// <summary>A floor pixel counts as dark when every channel is below this.</summary>
    private const byte DarkChannel = 16;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ The void past BAR's edge is black: (0, 0, 0) on all 218,400 pixels of x 20..799, y 20..299 and the
    ///     presenter's gray on none, while every floor pixel of x 100..499, y 880..1059 keeps a channel of at least 16;
    ///     the receipt names the source that painted behind the scene, drawn at its first frame 0 with no clock.
    ///     ⛔ Near misses: before the frame clear the region read (56, 56, 56) on all 218,400 pixels and the receipt held no
    ///     screen background; a background drawn over the scene would blacken the floor as well.
    /// </summary>
    /// <param name="console">ps2 or xbox.</param>
    [Theory]
    [InlineData("ps2")]
    [InlineData("xbox")]
    public async Task Bar_ClearsTheVoidToBlack(string console)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var (root, entryId) = console switch
        {
            "ps2" => (RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(), "bos/level/data/c1/bar"),
            "xbox" => (RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(), "bos/level/resx/c1/bar"),
            _ => throw new ArgumentOutOfRangeException(nameof(console), console, "Not a console.")
        };
        Assert.SkipWhen(root is null,
            RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel " + console + " build"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var token = TestContext.Current.CancellationToken;

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "bar-" + console + ".png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", root, "-e", entryId, "-o", png, "--size", CaptureSize], CaptureTimeout,
            directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((CaptureWidth, CaptureHeight), (image.Width, image.Height));
        var (black, gray) = CountVoid(image, 20, 799, 20, 299);
        Assert.Equal(218_400, black);
        Assert.Equal(0, gray);
        Assert.Equal(0, CountDark(image, 100, 499, 880, 1059));

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = new ClassicCaptureReceiptChecks(receipt.RootElement);
        checks.ExpectString("entry.id", entryId);
        checks.ExpectString("appearance.screenBackground.source", nameof(BosLevelClearBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 0);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 0);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        Assert.Empty(checks.Mismatches);
    }

    /// <summary>Counts an inclusive rectangle's pixels that are exactly black and exactly the presenter's gray.</summary>
    private static (int Black, int Gray) CountVoid(ClassicCaptureImage image, int left, int right, int top, int bottom)
    {
        var rgba = image.Rgba;
        var black = 0;
        var gray = 0;
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var at = (y * image.Width + x) * 4;
                var (red, green, blue) = (rgba[at], rgba[at + 1], rgba[at + 2]);
                if (red == 0 && green == 0 && blue == 0)
                {
                    black++;
                }
                else if (red == PresenterGray && green == PresenterGray && blue == PresenterGray)
                {
                    gray++;
                }
            }
        }

        return (black, gray);
    }

    /// <summary>Counts an inclusive rectangle's pixels whose every channel is below <see cref="DarkChannel" />.</summary>
    private static int CountDark(ClassicCaptureImage image, int left, int right, int top, int bottom)
    {
        var rgba = image.Rgba;
        var dark = 0;
        for (var y = top; y <= bottom; y++)
        {
            for (var x = left; x <= right; x++)
            {
                var at = (y * image.Width + x) * 4;
                if (rgba[at] < DarkChannel && rgba[at + 1] < DarkChannel && rgba[at + 2] < DarkChannel)
                {
                    dark++;
                }
            }
        }

        return dark;
    }
}

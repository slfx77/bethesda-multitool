using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     Opt-in check (<c>RUN_GPU_TESTS=1</c>; synthetic data, no game) that a Daggerfall exterior's 3D view draws FALL.EXE's
///     sky behind the scene: Test City of the synthetic install (<see cref="DaggerfallWorldTestData" /> with PAL.RAW and the
///     sky's synthetic files), captured at 1920 x 1080 by the Windows build's <c>render classic-world</c>, which composes and
///     draws the scene as Explore &gt; Maps does (review F02).
/// </summary>
/// <remarks>
///     <para>
///         <b>Why rows 0 to 539.</b> The start pose is level (facing north, the eye 64 block units, 16,384 document units,
///         above the ground plane), so the horizon is the image's middle line, 539.5 at 1080 rows, and every point below the
///         eye draws below it. The fixture's geometry is the 5090 square, flat at its model's y = 0, placed by the RMB reader
///         at heights within a few units of the ground plane, and the ground itself (the test checks every block model's node
///         heights first). The band covers rows 0 to 550 at this size (its last row 11 rows under the horizon, where the
///         grid's ground may show), so every pixel of rows 0 to 539 is the sky alone, under the 4x multisampling too.
///     </para>
///     <para>
///         <b>Criteria, derivable at staging</b> (review F02, so no first capture sets them): every pixel of rows 0 to 539 is
///         within 1 on every channel of the in-process <see cref="DaggerfallSkyRenderer" />'s pixel at that position (the
///         image is the viewport's size, drawn texel for pixel; within 1 allows the sRGB round trip of the background pass),
///         and none is the presenter's gray (56, 56, 56): no color of this sky is within 1 of it (the automap PAL.RAW, the
///         synthetic SKY16.DAT palette's entries 1 to 31 shifted, and entry 255; measured at staging). The receipt names the
///         source, its frames, its clock and the renderer's summary. ⛔ Before the sky, those rows held the gray and the
///         receipt no screen background.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.Gpu)]
public sealed class DaggerfallSkyCaptureTests
{
    private const string CityExterior = "daggerfall/location/17/1/exterior";
    private const int Width = 1920;
    private const int Height = 1080;

    /// <summary>The last row whose pixel centers lie above the level camera's horizon (539.5).</summary>
    private const int LastSkyRow = 539;

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ Test City's view draws the sky above the horizon exactly as the renderer computes it, with no presenter gray,
    ///     and the receipt describes it (see the remarks).
    /// </summary>
    [Fact]
    public async Task TestCity_DrawsTheSkyAboveTheHorizon()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var token = TestContext.Current.CancellationToken;
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallWorldTestData.PalRaw(), sky: true);

        DaggerfallSkyRenderer sky;
        await using (var source = DaggerfallWorldSource.Open(install.Root))
        {
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry(CityExterior, out var entry));
            var scene = await source.LoadExteriorSceneAsync(entry, token);
            Assert.NotNull(scene);
            sky = Assert.IsType<DaggerfallSkyBackground>(scene.Document.ScreenBackground).Renderer;
            var pose = scene.Document.StartPose;
            Assert.NotNull(pose);
            Assert.Equal(-Vector3.UnitZ, pose.Forward);
            Assert.Equal(16_384f, pose.Position.Y);
            foreach (var instance in scene.Document.Instances)
            {
                var model = await scene.Document.Content!.LoadModelAsync(instance.ModelKey, token);
                Assert.NotNull(model);
                foreach (var node in model.Nodes)
                {
                    var height = Vector3.Transform(node.LocalTransform.Translation, instance.Transform).Y;
                    Assert.True(height < pose.Position.Y / 2, $"{instance.ModelKey} {node.Name} lies at y {height}");
                }
            }
        }

        var expected = Expected(sky);

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "daggerfall-test-city.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", install.Root, "--profile", "Daggerfall", "-e", CityExterior, "-o", png, "--size",
                "1920x1080"], CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        var (different, gray, first) = Compare(image, expected);
        Assert.True(different == 0,
            $"{different} pixels of rows 0 to {LastSkyRow} differ from the sky by more than 1; first {first}");
        Assert.Equal(0, gray);

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = new ClassicCaptureReceiptChecks(receipt.RootElement);
        checks.ExpectString("entry.id", CityExterior);
        checks.ExpectString("appearance.screenBackground.source", nameof(DaggerfallSkyBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        checks.ExpectString("appearance.screenBackground.description", sky.Summary());
        Assert.Empty(checks.Mismatches);
    }

    /// <summary>The renderer's own 1920 x 1080 image facing north (A 0, B 0), packed as Shared's rows hold it.</summary>
    private static uint[] Expected(DaggerfallSkyRenderer sky)
    {
        var image = sky.Describe(Width, Height, 0, 0);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        var pixels = new uint[Width * Height];
        sky.Fill(image, new ScreenBackgroundPixels(pixels, Width, Height));
        return pixels;
    }

    /// <summary>
    ///     Rows 0 to <see cref="LastSkyRow" />: the pixels farther than 1 on any channel from the expected sky, the pixels
    ///     that are exactly the presenter's gray, and the first differing pixel.
    /// </summary>
    private static (int Different, int Gray, string First) Compare(ClassicCaptureImage image, uint[] expected)
    {
        var rgba = image.Rgba;
        int different = 0, gray = 0;
        var first = "none";
        for (var y = 0; y <= LastSkyRow; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var at = (y * Width + x) * 4;
                var (red, green, blue) = (rgba[at], rgba[at + 1], rgba[at + 2]);
                var want = expected[y * Width + x];
                if (Math.Abs(red - (int)(want & 0xFF)) > 1 || Math.Abs(green - (int)((want >> 8) & 0xFF)) > 1 ||
                    Math.Abs(blue - (int)((want >> 16) & 0xFF)) > 1)
                {
                    if (different == 0)
                    {
                        first = $"({x}, {y}) ({red}, {green}, {blue}) against 0x{want:X8}";
                    }

                    different++;
                }

                if (red == PresenterGray && green == PresenterGray && blue == PresenterGray)
                {
                    gray++;
                }
            }
        }

        return (different, gray, first);
    }
}

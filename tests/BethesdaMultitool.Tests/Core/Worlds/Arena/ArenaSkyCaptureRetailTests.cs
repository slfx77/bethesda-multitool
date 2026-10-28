using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c>) that Solitude's 3D view (<c>arena/location/2:0</c>
///     on the retail Steam install), captured at 1920 x 1080 by the Windows build's <c>render classic-world</c>, which
///     composes and draws the scene as Explore &gt; Maps does, draws ACD.EXE's exterior background behind the scene.
/// </summary>
/// <remarks>
///     <para>
///         <b>From the start pose</b> (the design's test 10): no pixel of rows 0 to 99 is the presenter's gray (56, 56, 56).
///         The start pose is level, so those rows lie above 25 degrees at the 60 degree lens and show the band's native rows
///         0 to 13; no PAL.COL entry lies within 3 of that gray (the closest is entry 255, (52, 52, 52), review R-11) and at
///         noon all eight window entries are one day blue, so no default sky color can be it. A scene texel shaded exactly
///         onto the gray in those rows would also count; none is expected, and the first run says. The receipt names the
///         source, its first frame 1, no clock, and the in-process renderer's own summary.
///     </para>
///     <para>
///         <b>From an explicit pose</b> (review R-11: a sky with the heading reversed, the shift's sign flipped, the rows
///         inverted or another moment's picture passes the gray check): the eye 2,048 units (16 voxels) above the scene's
///         bounds over the start point, facing north, pitched 15 degrees up. Every point of the level lies below the eye, its
///         tallest flat included (the bounds are the walk collision's, which a flat may rise above: NOAK2.IMG at x4 stands 592
///         units), so it draws below the lens's horizon line, near image row 790 at this size. The band's shift is 251 rows
///         (round(M22 tan(15 degrees) 1,080 / 2), M22 = 1 / tan(30 degrees) in float32), so rows 0 to 699 show the band's
///         native rows -35 to 61, the sky alone, and in it the noon sun (Solitude's latitude word 76 puts it due north,
///         27.4 degrees up; Solitude is one of the census's five). Every pixel there is within 1 on every channel (the sRGB
///         round trip of the background pass) of the in-process renderer's pixel for the receipt's own camera, rebuilt
///         exactly from the receipt; and the capture is farther than 1 from each near miss on some pixel there (the heading
///         reversed, the shift negated, no shift, the rows inverted, 09:00 of the same day: each changes 186,216 to 1,273,866
///         of those 1,344,000 pixels' colors, measured at staging through the line-for-line mirror of the renderer).
///     </para>
///     ⛔ Before the package those rows held the gray wherever no building covered them, and the receipt held no screen
///     background.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Gpu)]
public sealed class ArenaSkyCaptureRetailTests
{
    private const string EntryId = "arena/location/2:0";
    private const string CaptureSize = "1920x1080";
    private const int Width = 1920;
    private const int Height = 1080;

    /// <summary>The presenter's clear color as the capture stores it: linear 0.04, sRGB 56.</summary>
    private const byte PresenterGray = 56;

    /// <summary>The explicit pose's pitch, degrees up.</summary>
    private const int PitchDegrees = 15;

    /// <summary>How far the explicit eye stands above the scene's bounds, in native units.</summary>
    private const float Clearance = 2_048;

    /// <summary>The explicit pose's shift (see the remarks).</summary>
    private const int PitchedShift = 251;

    /// <summary>The last image row the explicit pose's comparison covers.</summary>
    private const int LastSkyRow = 699;

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    /// <summary>
    ///     ⚑ Solitude's capture from its start pose shows no presenter gray in its top 100 rows, and its receipt names the
    ///     sky with the renderer's summary of the default moment (see the remarks).
    /// </summary>
    [Fact]
    public async Task Solitude_DrawsTheSkyBehindTheScene()
    {
        var (root, executable, captureRoot) = Require();
        var token = TestContext.Current.CancellationToken;
        var sky = (await LoadSolitudeAsync(root, token)).Sky;

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "arena-solitude.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", captureRoot, "-e", EntryId, "-o", png, "--size", CaptureSize], CaptureTimeout,
            directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        Assert.Equal(0, Compare(image, null, 99).Gray);

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = ScreenBackgroundChecks(receipt.RootElement, sky);
        checks.ExpectString("camera.framing", "startPose");
        Assert.Empty(checks.Mismatches);
        Assert.Contains("minute 346,320", sky.Summary(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ From the explicit pose, rows 0 to 699 are the renderer's sky for the receipt's camera, pixel for pixel within 1,
    ///     with no presenter gray, and differ from every near miss (see the remarks).
    /// </summary>
    [Fact]
    public async Task Solitude_PitchedUp_DrawsTheRenderersSky()
    {
        var (root, executable, captureRoot) = Require();
        var token = TestContext.Current.CancellationToken;
        var (sky, background, document) = await LoadSolitudeAsync(root, token);
        var start = document.StartPose;
        Assert.NotNull(start);
        var up = ArenaWorldFrame.WorldUp;
        var front = WorldSceneCameraPlan.ResolveFront(document, up);
        var right = Vector3.Normalize(Vector3.Cross(front, up));
        var north = ArenaWorldFrame.HeadingForward(ArenaWorldFrame.NorthHeading);
        var yaw = (int)Math.Round(Math.Atan2(Vector3.Dot(north, right), Vector3.Dot(north, front)) * 180 / Math.PI);
        var eyeHeight = document.Bounds.Maximum.Y + Clearance;
        var culture = CultureInfo.InvariantCulture;
        var pose = string.Create(culture,
            $"{(double)start.Position.X:R},{(double)eyeHeight:R},{(double)start.Position.Z:R},{yaw},{PitchDegrees}");

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, "arena-solitude-pitched.png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", captureRoot, "-e", EntryId, "-o", png, "--size", CaptureSize, "--pose", pose],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = ScreenBackgroundChecks(receipt.RootElement, sky);
        checks.ExpectString("camera.framing", "explicit");
        checks.ExpectBoolean("camera.lens.perspective", true);
        checks.ExpectSingle("request.aspectRatio", Width / (float)Height);
        Assert.Empty(checks.Mismatches);

        var camera = Camera(receipt.RootElement);
        Assert.True(camera.Pose.Position.Y >= document.Bounds.Maximum.Y + Clearance,
            "the eye stands above the scene's bounds");
        var heading = ArenaSkyCamera.Heading(camera.Pose.Forward);
        var shift = ArenaSkyCamera.Shift(camera, Height);
        Assert.Equal((ArenaWorldFrame.NorthHeading, PitchedShift), (heading, shift));
        Assert.Equal((-35, 61), (ArenaSkyRenderer.NativeRow(0, Height, shift),
            ArenaSkyRenderer.NativeRow(LastSkyRow, Height, shift)));
        Assert.True(HorizonRow(camera) > LastSkyRow + 1, "the lens's horizon lies below the compared rows");

        var expected = Pixels(background, camera);
        var (different, gray, first) = Compare(image, expected, LastSkyRow);
        Assert.True(different == 0,
            $"{different} pixels of rows 0 to {LastSkyRow} differ from the sky by more than 1; first {first}");
        Assert.Equal(0, gray);

        var nearMisses = new List<(string Name, uint[] Pixels)>
        {
            ("heading reversed", Pixels(sky, (heading + 0x100) & 0x1FF, shift)),
            ("shift negated", Pixels(sky, heading, -shift)),
            ("no shift (O2's alternative)", Pixels(sky, heading, 0)),
            ("rows inverted", Inverted(expected)),
            ("09:00 of the same day", Pixels(Morning(root, sky.State), heading, shift))
        };
        foreach (var (name, pixels) in nearMisses)
        {
            Assert.True(Compare(image, pixels, LastSkyRow).Different > 0, "the capture also matches the near miss: " + name);
        }
    }

    private static (string Root, string Executable, string CaptureRoot) Require()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(root, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + root);
        return (root, executable, detected.Value.Root);
    }

    /// <summary>Solitude's scene through the world source, in process: its renderer, background and document.</summary>
    private static async Task<(ArenaSkyRenderer Sky, ArenaSkyBackground Background, WorldSceneDocument Document)>
        LoadSolitudeAsync(string root, CancellationToken token)
    {
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.True(catalog.TryGetEntry(EntryId, out var entry));
        var scene = await source.LoadSceneResultAsync(entry, token);
        Assert.NotNull(scene);
        var background = Assert.IsType<ArenaSkyBackground>(scene.Document.ScreenBackground);
        return (background.Renderer, background, scene.Document);
    }

    /// <summary>The receipt's screen background: the source, its first frame, no clock and the renderer's summary.</summary>
    private static ClassicCaptureReceiptChecks ScreenBackgroundChecks(JsonElement root, ArenaSkyRenderer sky)
    {
        var checks = new ClassicCaptureReceiptChecks(root);
        checks.ExpectString("entry.id", EntryId);
        checks.ExpectString("appearance.screenBackground.source", nameof(ArenaSkyBackground));
        checks.ExpectInteger("appearance.screenBackground.frame", 1);
        checks.ExpectInteger("appearance.screenBackground.firstFrame", 1);
        checks.ExpectDouble("appearance.screenBackground.framesPerSecond", 0);
        checks.ExpectString("appearance.screenBackground.description", sky.Summary());
        return checks;
    }

    /// <summary>The capture's camera frame, rebuilt exactly from the receipt (the basis and lens as stored).</summary>
    private static CameraFrame Camera(JsonElement root)
    {
        var pose = CameraPose.FromBasis(Vector(root, "camera.eye"), Vector(root, "camera.forward"),
            Vector(root, "camera.right"), Vector(root, "camera.up"));
        var lens = CameraLens.Perspective(Single(root, "camera.lens.verticalExtent"), Single(root, "camera.lens.near"),
            Single(root, "camera.lens.far"));
        return new CameraFrame(pose, lens, Width / (float)Height);
    }

    private static Vector3 Vector(JsonElement root, string path)
    {
        return new Vector3(Single(root, path + "[0]"), Single(root, path + "[1]"), Single(root, path + "[2]"));
    }

    private static float Single(JsonElement root, string path)
    {
        var value = ClassicCaptureReceiptChecks.Find(root, path);
        Assert.True(value is { ValueKind: JsonValueKind.Number }, "the receipt holds no number at " + path);
        return value.Value.GetSingle();
    }

    /// <summary>The image row of the lens's horizon line: a level point far ahead of the eye, projected.</summary>
    private static double HorizonRow(CameraFrame camera)
    {
        var forward = camera.Pose.Forward;
        var level = Vector3.Normalize(new Vector3(forward.X, 0, forward.Z));
        var point = Vector4.Transform(new Vector4(camera.Pose.Position + level * 100_000, 1), camera.ViewProjection);
        return (1 - point.Y / point.W) / 2 * Height;
    }

    /// <summary>The background's own 1920 x 1080 image for a camera, packed as Shared's rows hold it.</summary>
    private static uint[] Pixels(ArenaSkyBackground background, CameraFrame camera)
    {
        var request = new ScreenBackgroundRequest(Width, Height, camera, 1);
        var image = background.Describe(request);
        Assert.Equal((Width, Height), (image.Width, image.Height));
        var pixels = new uint[Width * Height];
        background.Fill(request, image, new ScreenBackgroundPixels(pixels, Width, Height));
        return pixels;
    }

    /// <summary>A renderer's 1920 x 1080 image at a heading and shift.</summary>
    private static uint[] Pixels(ArenaSkyRenderer sky, int heading, int shift)
    {
        var image = sky.Describe(Width, Height, heading, shift);
        var pixels = new uint[Width * Height];
        sky.Fill(image, new ScreenBackgroundPixels(pixels, Width, Height));
        return pixels;
    }

    private static uint[] Inverted(uint[] pixels)
    {
        var inverted = new uint[pixels.Length];
        for (var y = 0; y < Height; y++)
        {
            pixels.AsSpan((Height - 1 - y) * Width, Width).CopyTo(inverted.AsSpan(y * Width, Width));
        }

        return inverted;
    }

    /// <summary>The same location at 09:00 of the same day, through the world sky's loader over the install.</summary>
    private static ArenaSkyRenderer Morning(string root, ArenaSkyState noon)
    {
        using var generator = ArenaWorldGenerator.Open(ArchiveReader.Opener, root);
        Assert.NotNull(generator.SkyTables);
        var state = new ArenaSkyState(noon.Minutes - 180, noon.Weather, noon.Fog, noon.SkyWord, noon.Climate,
            noon.Province, noon.LocalX, noon.LocalY, noon.Seed);
        var (renderer, reason) = new ArenaWorldSky().Load(generator.Library, generator.SkyTables, null, state);
        Assert.True(renderer is not null, reason);
        return renderer;
    }

    /// <summary>
    ///     Rows 0 to <paramref name="lastRow" />: the pixels farther than 1 on any channel from the expected pixels (none
    ///     counted without them), the pixels that are exactly the presenter's gray, and the first differing pixel.
    /// </summary>
    private static (int Different, int Gray, string First) Compare(ClassicCaptureImage image, uint[]? expected,
        int lastRow)
    {
        var rgba = image.Rgba;
        int different = 0, gray = 0;
        var first = "none";
        for (var y = 0; y <= lastRow; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var at = (y * Width + x) * 4;
                var (red, green, blue) = (rgba[at], rgba[at + 1], rgba[at + 2]);
                if (red == PresenterGray && green == PresenterGray && blue == PresenterGray)
                {
                    gray++;
                }

                if (expected is null)
                {
                    continue;
                }

                var want = expected[y * Width + x];
                if (Math.Abs(red - (int)(want & 0xFF)) > 1 || Math.Abs(green - (int)((want >> 8) & 0xFF)) > 1 ||
                    Math.Abs(blue - (int)((want >> 16) & 0xFF)) > 1)
                {
                    if (different == 0)
                    {
                        first = string.Create(CultureInfo.InvariantCulture,
                            $"({x}, {y}) ({red}, {green}, {blue}) against 0x{want:X8}");
                    }

                    different++;
                }
            }
        }

        return (different, gray, first);
    }
}

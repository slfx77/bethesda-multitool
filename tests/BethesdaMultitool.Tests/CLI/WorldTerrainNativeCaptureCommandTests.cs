// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using System.Numerics;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using ImageMagick;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Portable admission, source/context selection, native camera math and complete PNG publication.</summary>
public sealed class WorldTerrainNativeCaptureCommandTests
{
    /// <summary>A native capture cannot invent its world, cell origin or destination.</summary>
    [Theory]
    [InlineData("--worldspace")]
    [InlineData("--output")]
    [InlineData("--x")]
    [InlineData("--y")]
    public void WorldRegionAndDestinationMustBeExplicit(string omitted)
    {
        var arguments = Arguments("source.esm", "preview.png").ToList();
        arguments.RemoveRange(arguments.IndexOf(omitted), 2);
        Assert.NotEmpty(WorldTerrainNativeCaptureCommand.Create().Parse(arguments.ToArray()).Errors);
    }

    /// <summary>The render family retains existing routes and separates cell extent from pixel resolution.</summary>
    [Fact]
    public void RegistrationPreservesExistingRoutesAndUsesBoundedDefaults()
    {
        var render = RenderCommand.Create();
        Assert.Contains(render.Subcommands, command => command.Name == "npc");
        Assert.Contains(render.Subcommands, command => command.Name == "classic-world");
        var capture = Assert.Single(render.Subcommands, command => command.Name == "world-terrain");
        var parsed = capture.Parse(Arguments("source.esm", "preview.png"));
        Assert.Empty(parsed.Errors);
        var cells = Assert.IsType<Option<int>>(capture.Options.Single(option => option.Name == "--cells"));
        var pixels = Assert.IsType<Option<int>>(capture.Options.Single(option => option.Name == "--size"));
        Assert.Equal(4, parsed.GetValue(cells));
        Assert.Equal(1024, parsed.GetValue(pixels));
        var imageSpace = Assert.IsType<Option<string>>(capture.Options.Single(option => option.Name == "--imagespace"));
        Assert.Equal("none", parsed.GetValue(imageSpace));
        var water = Assert.IsType<Option<bool>>(capture.Options.Single(option => option.Name == "--water"));
        Assert.False(parsed.GetValue(water));
        var wet = capture.Parse([.. Arguments("source.esm", "preview.png"), "--water"]);
        Assert.Empty(wet.Errors);
        Assert.True(wet.GetValue(water));
        // --hour and --weather are absent by default, so the neutral capture's options are unchanged.
        var hour = Assert.IsType<Option<float?>>(capture.Options.Single(option => option.Name == "--hour"));
        var weather = Assert.IsType<Option<string?>>(capture.Options.Single(option => option.Name == "--weather"));
        Assert.Null(parsed.GetValue(hour));
        Assert.Null(parsed.GetValue(weather));
        var lit = capture.Parse([.. Arguments("source.esm", "preview.png"), "--hour", "19.5", "--weather", "NVWastelandClear"]);
        Assert.Empty(lit.Errors);
        Assert.Equal(19.5f, lit.GetValue(hour));
        Assert.Equal("NVWastelandClear", lit.GetValue(weather));
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", int.MinValue + 2, int.MaxValue - 2,
            1, 64, "preview.PNG");
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", 0, 0, 1, 64, "preview.png",
            hour: 0f, weather: "NVWastelandClear");
        WorldTerrainNativeCaptureCommand.ValidateOptions("TestWorld", 0, 0, 1, 64, "preview.png", hour: 23.99f);
    }

    /// <summary>
    ///     --weather needs --hour, and the hour must be a finite game hour in [0, 24); each refuses with exit 1
    ///     before any source or destination is touched, on every platform (the checks run before the Windows-only
    ///     capture). Near miss: hour 0 and 23.99 are admitted (RegistrationPreservesExistingRoutesAndUsesBoundedDefaults).
    /// </summary>
    [Theory]
    [InlineData("--weather", "NVWastelandClear")]
    [InlineData("--hour", "24")]
    [InlineData("--hour", "1e9")]
    public async Task LightingRequestsRefuseBeforeCreatingOutput(string option, string value)
    {
        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat([option, value]).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Hours outside [0, 24), non-finite hours and a blank weather selector are refused by admission.</summary>
    [Theory]
    [InlineData(24f, null)]
    [InlineData(-1f, null)]
    [InlineData(float.NaN, null)]
    [InlineData(float.PositiveInfinity, null)]
    [InlineData(12f, " ")]
    [InlineData(null, "NVWastelandClear")]
    public void InvalidLightingRequestIsRejected(float? hour, string? weather)
    {
        Assert.ThrowsAny<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateOptions(
            "TestWorld", 0, 0, 1, 1024, "preview.png", hour: hour, weather: weather));
    }

    /// <summary>
    ///     Only a plugin-qualified --weather FormID goes through the load order's resolver, as --imagespace does;
    ///     a bare FormID and an EditorID stay as written, and without a load order nothing is translated.
    /// </summary>
    [Fact]
    public void WeatherSelectorTranslatesOnlyPluginQualifiedFormIds()
    {
        var calls = new List<string>();
        uint Resolve(string selector)
        {
            calls.Add(selector);
            return 0x0100FFC8;
        }

        Assert.Equal("0x0100FFC8", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("DeadMoney.esm:0000FFC8", Resolve));
        Assert.Equal("0x000FFC88", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("0x000FFC88", Resolve));
        Assert.Equal("NVWastelandClear", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("NVWastelandClear", Resolve));
        Assert.Null(WorldTerrainNativeCaptureCommand.TranslateWeatherSelector(null, Resolve));
        Assert.Equal(["DeadMoney.esm:0000FFC8"], calls);
        // Near miss: with no load order a plugin-qualified selector is passed through unchanged (and then matches no WTHR).
        Assert.Equal("DeadMoney.esm:0000FFC8", WorldTerrainNativeCaptureCommand.TranslateWeatherSelector("DeadMoney.esm:0000FFC8", null));
    }

    /// <summary>Requested geometry and the texture halo must fit before any filesystem or decoder access.</summary>
    [Theory]
    [InlineData(0, 0, 0, 1024)]
    [InlineData(0, 0, 33, 1024)]
    [InlineData(0, 0, 1, 63)]
    [InlineData(0, 0, 1, 4097)]
    [InlineData(int.MinValue + 1, 0, 1, 1024)]
    [InlineData(0, int.MinValue + 1, 1, 1024)]
    [InlineData(int.MaxValue - 1, 0, 1, 1024)]
    [InlineData(0, int.MaxValue - 1, 1, 1024)]
    public async Task InvalidExtentsRefuseBeforeCreatingOutput(int x, int y, int cells, int pixels)
    {
        var root = UncreatedDirectory();
        var arguments = new[] { Path.Combine(root, "missing.esm"), "--worldspace", "TestWorld",
            "--output", Path.Combine(root, "output", "preview.png"), "--x", x.ToString(), "--y", y.ToString(),
            "--cells", cells.ToString(), "--size", pixels.ToString() };
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Syntax admission rejects missing source policy and a non-PNG destination without probing paths.</summary>
    [Theory]
    [InlineData("", "preview.png", false)]
    [InlineData("TestWorld", "preview.jpg", false)]
    [InlineData("TestWorld", "preview.png", true)]
    public void InvalidSelectionOrOutputPolicyIsRejected(string selector, string output, bool allowMissing)
    {
        Assert.ThrowsAny<ArgumentException>(() => WorldTerrainNativeCaptureCommand.ValidateOptions(
            selector, 0, 0, 1, 1024, output, allowMissing: allowMissing));
    }

    /// <summary>Valid portable syntax returns unsupported without even probing missing sources or texture archives.</summary>
    [Theory]
    [InlineData("none")]
    [InlineData("automatic")]
    [InlineData("0x00000200")]
    public async Task PortableExecutionReportsUnavailableWithoutOpeningInputsOrCreatingOutputs(string imageSpace)
    {
        var root = UncreatedDirectory();
        var arguments = Arguments(Path.Combine(root, "missing.esm"), Path.Combine(root, "output", "preview.png"))
            .Concat(["--textures-archive", Path.Combine(root, "missing.bsa"), "--imagespace", imageSpace]).ToArray();
        var parsed = WorldTerrainNativeCaptureCommand.Create().Parse(arguments);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Neighbor metadata is retained without decoding heights or changing the unpadded selection.</summary>
    [Fact]
    public void RegionSelectionKeepsOneCellHaloWithoutDecodingOrExpandingRequestedSquare()
    {
        var requested = Cell(1, 4, -2);
        var west = Cell(2, 3, -2);
        var east = Cell(3, 5, -2);
        var south = Cell(4, 4, -3);
        var north = Cell(5, 4, -1);
        var corner = Cell(6, 3, -3);
        var world = new WorldspaceRecord { FormId = 0x100, Cells = [requested, west, east, south, north, corner,
            Cell(7, 6, -2), Cell(8, 4, -2) with { Flags = 1 }, Cell(9, 4, -2) with { GridX = null }] };
        var plain = WorldPreviewCommand.SelectRegion(world, 4, -2, 1, TestContext.Current.CancellationToken);
        var context = WorldPreviewCommand.SelectRegion(world, 4, -2, 1, TestContext.Current.CancellationToken, padding: 1);
        Assert.Same(requested, Assert.Single(plain).Value);
        Assert.Equal(new uint[] { 1, 2, 3, 4, 5, 6 }, context.Values.Select(cell => cell.FormId).Order().ToArray());
        Assert.Same(west, context[(3, -2)]);
        Assert.Same(requested, context[(4, -2)]);
    }

    /// <summary>Conflicting halo records cannot silently select an arbitrary texture neighbor.</summary>
    [Fact]
    public void DuplicateHaloCoordinatesAreRejectedOnlyWhenSelected()
    {
        var world = new WorldspaceRecord { FormId = 0x100, Cells = [Cell(1, 0, 0), Cell(2, -1, 0), Cell(3, -1, 0)] };
        Assert.Single(WorldPreviewCommand.SelectRegion(world, 0, 0, 1, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => WorldPreviewCommand.SelectRegion(world, 0, 0, 1,
            TestContext.Current.CancellationToken, padding: 1));
    }

    /// <summary>Cancellation wins before source discovery, context traversal or pixel publication.</summary>
    [Fact]
    public async Task CancellationStopsBeforeAnySourceOrDestinationAccess()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var root = UncreatedDirectory();
        Assert.Throws<OperationCanceledException>(() => WorldPreviewCommand.SelectRegion(new WorldspaceRecord(),
            0, 0, 1, cancellation.Token, padding: 1));
        Assert.Throws<OperationCanceledException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(
            Path.Combine(root, "missing.esm"), null, [Path.Combine(root, "missing.bsa")], cancellation.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => WorldPreviewCommand.SaveRgbaAsync(
            [1, 2, 3, 255], 1, 1, Path.Combine(root, "preview.png"), cancellation.Token));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Explicit archives keep declared order and exclude unrelated discovered content.</summary>
    [Fact]
    public async Task ExplicitTextureArchivesKeepTheirOrderAndDoNotRunDiscovery()
    {
        var root = Directory.CreateTempSubdirectory("bmt-terrain-plan-").FullName;
        try
        {
            var first = Path.Combine(root, "later-name.bsa");
            var second = Path.Combine(root, "earlier-name.bsa");
            await File.WriteAllTextAsync(first, "synthetic first mount", TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(second, "synthetic second mount", TestContext.Current.CancellationToken);
            var plan = WorldTerrainNativeCaptureCommand.ResolveTexturePlan(Path.Combine(root, "absent", "source.esm"),
                [Path.Combine(root, "absent", "master.esm")], [first, second, first], TestContext.Current.CancellationToken);
            Assert.Equal(new[] { first, second }, plan.Mounts.Select(mount => mount.Path).ToArray());
            Assert.All(plan.Mounts, mount =>
            {
                Assert.Equal(AssetMountKind.Archive, mount.Kind);
                Assert.Equal("explicit", mount.Role);
                Assert.NotNull(mount.SourceLength);
            });
            Assert.Equal(AssetSourcePlan.DeclaredOrderPolicy, plan.Policy);
            Assert.False(plan.EnginePriorityVerified);
            Assert.Throws<FileNotFoundException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(first,
                null, [root], TestContext.Current.CancellationToken));
            Assert.Throws<FileNotFoundException>(() => WorldTerrainNativeCaptureCommand.ResolveTexturePlan(first,
                null, [Path.Combine(root, "missing.bsa")], TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Native RGBA output keeps channel order and dimensions; repeat publication preserves the first image.</summary>
    [Fact]
    public async Task RgbaPublicationRoundTripsAsymmetricPixelsWithoutOverwriting()
    {
        var root = Directory.CreateTempSubdirectory("bmt-terrain-png-").FullName;
        try
        {
            byte[] rgba = [10, 20, 30, 255, 200, 100, 50, 255];
            var output = Path.Combine(root, "capture.png");
            await WorldPreviewCommand.SaveRgbaAsync(rgba, 2, 1, output, TestContext.Current.CancellationToken);
            var original = await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken);
            using (var image = new MagickImage(original))
            using (var pixels = image.GetPixels())
            {
                Assert.Equal((2u, 1u), (image.Width, image.Height));
                Assert.Equal(rgba, pixels.ToByteArray(PixelMapping.RGBA));
            }
            await Assert.ThrowsAsync<IOException>(() => WorldPreviewCommand.SaveRgbaAsync(rgba, 2, 1,
                output, TestContext.Current.CancellationToken));
            Assert.Equal(original, await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken));
            Assert.Equal([output], Directory.GetFiles(root));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Bad pixel dimensions or incomplete buffers cannot create output directories or temporary files.</summary>
    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(2, 1, 4)]
    [InlineData(int.MaxValue, 2, 0)]
    public async Task InvalidRgbaIsRejectedBeforeFilesystemMutation(int width, int height, int length)
    {
        var root = UncreatedDirectory();
        var error = await Record.ExceptionAsync(() => WorldPreviewCommand.SaveRgbaAsync(new byte[length], width,
            height, Path.Combine(root, "preview.png"), TestContext.Current.CancellationToken));
        Assert.True(error is ArgumentException or OverflowException);
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Flat, tall and translated bounds fit a square, while the native reversed-depth target sees nearer points first.</summary>
    [Theory]
    [InlineData(0, 0, 0, 4096, 4096, 0)]
    [InlineData(-8192, 4096, -200, 4096, 8192, 20000)]
    [InlineData(32768, -131072, 500, 49152, -122880, 3000)]
    public void CameraEnclosesEveryCornerWithSquareFitAndReversedDepth(float minX, float minY, float minZ,
        float maxX, float maxY, float maxZ)
    {
        var minimum = new Vector3(minX, minY, minZ);
        var maximum = new Vector3(maxX, maxY, maxZ);
        var camera = WorldTerrainCaptureCamera.Create(minimum, maximum);
        Assert.Equal(maximum - minimum, camera.Size);
        Assert.True(camera.Eye.X > camera.Center.X && camera.Eye.Y < camera.Center.Y && camera.Eye.Z > camera.Center.Z);
        var extent = 0f;
        for (var corner = 0; corner < 8; corner++)
        {
            var point = new Vector3((corner & 1) == 0 ? minX : maxX, (corner & 2) == 0 ? minY : maxY,
                (corner & 4) == 0 ? minZ : maxZ);
            var projected = Project(point, camera.ViewProjection);
            Assert.InRange(projected.X, -1f, 1f);
            Assert.InRange(projected.Y, -1f, 1f);
            Assert.InRange(projected.Z, 0f, 1f);
            extent = MathF.Max(extent, MathF.Max(MathF.Abs(projected.X), MathF.Abs(projected.Y)));
        }
        Assert.InRange(extent, 0.90f, 0.92f); // The limiting axis fills 1/1.1 of the half-width, retaining the fit margin.
        var towardEye = Vector3.Normalize(camera.Eye - camera.Center);
        var distance = camera.Size.Length() * 0.1f;
        Assert.True(Project(camera.Center + towardEye * distance, camera.ViewProjection).Z >
            Project(camera.Center - towardEye * distance, camera.ViewProjection).Z);
        var right = Vector3.Normalize(Vector3.Cross(-towardEye, Vector3.UnitZ));
        var up = Vector3.Normalize(Vector3.Cross(right, -towardEye));
        var center = Project(camera.Center, camera.ViewProjection);
        var horizontal = Project(camera.Center + right * distance, camera.ViewProjection) - center;
        var vertical = Project(camera.Center + up * distance, camera.ViewProjection) - center;
        Assert.InRange(MathF.Abs(MathF.Abs(horizontal.X) - MathF.Abs(vertical.Y)), 0, 0.0001f);
    }

    /// <summary>Nonfinite, zero-area, inverted and overflow-sized bounds refuse a misleading native projection.</summary>
    [Theory]
    [InlineData(float.NaN, 0, 0, 1, 1, 1)]
    [InlineData(0, 0, 0, 0, 1, 1)]
    [InlineData(0, 0, 1, 1, 1, 0)]
    [InlineData(-float.MaxValue, 0, 0, float.MaxValue, 1, 1)]
    public void CameraRejectsMalformedOrNumericallyUnrepresentableBounds(float minX, float minY, float minZ,
        float maxX, float maxY, float maxZ)
    {
        Assert.Throws<ArgumentException>(() => WorldTerrainCaptureCamera.Create(new(minX, minY, minZ), new(maxX, maxY, maxZ)));
    }

    private static string[] Arguments(string input, string output) =>
        [input, "--worldspace", "TestWorld", "--output", output, "--x", "0", "--y", "0"];

    private static string UncreatedDirectory() => Path.Combine(Path.GetTempPath(), "bmt-terrain-" + Guid.NewGuid().ToString("N"));

    private static Vector3 Project(Vector3 point, Matrix4x4 matrix)
    {
        var projected = Vector4.Transform(new Vector4(point, 1), matrix);
        Assert.True(float.IsFinite(projected.X) && float.IsFinite(projected.Y) && float.IsFinite(projected.Z) &&
            float.IsFinite(projected.W) && projected.W != 0);
        return new Vector3(projected.X, projected.Y, projected.Z) / projected.W;
    }

    private static CellRecord Cell(uint id, int x, int y) => new()
    {
        FormId = id, GridX = x, GridY = y, WorldspaceFormId = 0x100,
        Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeightsProvider = () =>
            throw new InvalidOperationException("Metadata selection must not decode terrain.") }
    };
}

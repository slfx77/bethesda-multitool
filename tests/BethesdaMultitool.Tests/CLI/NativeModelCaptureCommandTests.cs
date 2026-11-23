// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exact model identity, bounded syntax and portable refusal for the native gallery capture route.</summary>
public sealed class NativeModelCaptureCommandTests
{
    /// <summary>Nonfinite or negative samples and clip selection without a family animation remain invalid.</summary>
    [Theory]
    [InlineData(null, -1f, 0)]
    [InlineData(null, float.NaN, 0)]
    [InlineData(null, float.PositiveInfinity, 0)]
    [InlineData(null, float.NegativeInfinity, 0)]
    [InlineData("idle.kf", -1f, 0)]
    [InlineData("idle.kf", float.NaN, 0)]
    [InlineData("idle.kf", float.PositiveInfinity, 0)]
    [InlineData("idle.kf", 0f, -1)]
    [InlineData(null, 0f, 1)]
    public void InvalidAnimationClockOrSequenceIsRejected(string? animation, float time, int clip) =>
        Assert.ThrowsAny<ArgumentException>(() => NativeModelCaptureCommand.ValidateAnimationOptions(animation, time, clip));

    /// <summary>UV sampling admits the exact finite product boundary and rejects either overflowing axis.</summary>
    [Fact]
    public void MaterialClockRejectsUvOverflowAtTheRepresentableBoundary()
    {
        var scene = MaterialClockScene(out var submesh);
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, float.MaxValue);
        submesh.UvScrollVelocity = new Vector2(2, -2);
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0);
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0.25f);
        var boundary = float.MaxValue / 2f;
        Assert.Equal(float.MaxValue, 2f * boundary);
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, boundary);
        var overflow = MathF.BitIncrement(boundary);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, overflow));
        submesh.UvScrollVelocity = new Vector2(0, 2);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, overflow));
    }

    /// <summary>Both alpha-clock stages refuse overflow instead of silently accepting an endpoint fallback.</summary>
    [Fact]
    public void MaterialClockRejectsSequenceAndControllerAlphaOverflow()
    {
        var scene = MaterialClockScene(out var submesh);
        var identity = new NifAlphaControllerClock(1, 0, 0, 0, NifCycleType.Loop);
        var doubled = identity with { Frequency = 2 };
        var alpha = new NifMaterialAlphaController(0, "alpha", NifKeyInterpolation.Linear, [], 1, doubled, identity);
        submesh.MaterialAlphaController = alpha;
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0.25f);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, float.MaxValue));
        submesh.MaterialAlphaController = alpha with { SequenceClock = identity, ControllerClock = doubled };
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0.25f);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, float.MaxValue));
    }

    /// <summary>Flipbook product and phase overflow are refused while time-zero poster behavior stays intact.</summary>
    [Fact]
    public void MaterialClockRejectsFlipbookProductAndPhaseOverflow()
    {
        var scene = MaterialClockScene(out var submesh);
        var playback = new NifFlipControllerPlayback(8, 2, 0, 0, 1, NifKeyInterpolation.Linear, [], 0, 1);
        submesh.Flipbook = new NifFlipbook(["frame.dds"], playback);
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0.25f);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, float.MaxValue));
        submesh.Flipbook = submesh.Flipbook with { Playback = playback with { Frequency = 1, Phase = float.MaxValue } };
        NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, 0);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateMaterialClockForScene(scene, float.MaxValue));
    }

    /// <summary>Builds one portable material-bearing mesh part without allocating native graphics.</summary>
    private static BethesdaViewerScene MaterialClockScene(out RenderableSubmesh submesh)
    {
        var scene = new BethesdaViewerScene("material clock", BethesdaViewerScenePurpose.RawNif);
        submesh = new RenderableSubmesh { Positions = [], Triangles = [] };
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "material", Submesh = submesh });
        return scene;
    }

    /// <summary>Material sampling does not require a companion KF or select a skeletal sequence.</summary>
    [Theory]
    [InlineData(0f)]
    [InlineData(0.25f)]
    [InlineData(3f)]
    public void MaterialClockParsesWithoutFamilyAnimation(float time)
    {
        var command = NativeModelCaptureCommand.Create();
        var parsed = command.Parse(["source.bsa", "--asset", "meshes/i/in_lava_1024.nif", "-o", "sample.png",
            "--time", time.ToString(System.Globalization.CultureInfo.InvariantCulture)]);
        Assert.Empty(parsed.Errors);
        Assert.Null(parsed.GetValue((Option<string?>)command.Options.Single(o => o.Name == "--animation")));
        Assert.Equal(time, parsed.GetValue((Option<float>)command.Options.Single(o => o.Name == "--time")));
        NativeModelCaptureCommand.ValidateAnimationOptions(null, time);
    }

    /// <summary>Explicit family samples still admit the exact clip endpoint and reject later times.</summary>
    [Fact]
    public void ExplicitAnimationDurationRemainsInclusiveAndBounded()
    {
        NativeModelCaptureCommand.ValidateAnimationTimeWithinClip(0, 1);
        NativeModelCaptureCommand.ValidateAnimationTimeWithinClip(1, 1);
        Assert.Throws<ArgumentException>(() => NativeModelCaptureCommand.ValidateAnimationTimeWithinClip(1.01f, 1));
    }

    [Fact]
    public void ExplicitAnimationSampleParsesAlongsideStaticDefaults()
    {
        var command = NativeModelCaptureCommand.Create();
        var parsed = command.Parse(["source.bsa", "--asset", "bear.nif", "-o", "pose.png",
            "--animation", "walk/idle.kf", "--time", "0.25", "--clip", "1"]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(0.25f, parsed.GetValue((Option<float>)command.Options.Single(o => o.Name == "--time")));
        Assert.Equal(1, parsed.GetValue((Option<int>)command.Options.Single(o => o.Name == "--clip")));
        NativeModelCaptureCommand.ValidateAnimationOptions("walk/idle.kf", 0.25f, 1);
    }

    /// <summary>The native route is explicit and leaves the legacy renderer and actor/world routes registered.</summary>
    [Fact]
    public void RenderFamilyParsesNativeModelWithoutChangingExistingRoutes()
    {
        var render = RenderCommand.Create();
        foreach (var name in new[] { "npc", "world", "classic-world", "model" })
            Assert.Single(render.Subcommands, command => command.Name == name);
        var parsed = render.Parse(["model", "source.bsa", "--asset", "meshes/barrel.nif", "--output", "capture.png"]);
        Assert.Empty(parsed.Errors);
        var model = render.Subcommands.Single(command => command.Name == "model");
        var size = Assert.IsType<Option<int>>(model.Options.Single(option => option.Name == "--size"));
        Assert.Equal(512, parsed.GetValue(size));
    }

    /// <summary>Required exact asset selection and destination cannot be inferred from a browse source.</summary>
    [Theory]
    [InlineData("--asset")]
    [InlineData("--output")]
    public void AssetAndDestinationAreRequired(string omitted)
    {
        var args = new List<string> { "source.bsa", "--asset", "meshes/barrel.nif", "--output", "capture.png" };
        args.RemoveRange(args.IndexOf(omitted), 2);
        Assert.NotEmpty(NativeModelCaptureCommand.Create().Parse(args.ToArray()).Errors);
    }

    /// <summary>Host-specific roots, traversal and unsupported extensions are refused before filesystem access.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/meshes/barrel.nif")]
    [InlineData("C:\\meshes\\barrel.nif")]
    [InlineData("../barrel.nif")]
    [InlineData("meshes/./barrel.nif")]
    [InlineData("meshes//barrel.nif")]
    [InlineData("meshes/barrel.dds")]
    [InlineData("geometries/../part.mesh")]
    public void InvalidAssetSelectorsAreRejected(string selector)
    {
        Assert.ThrowsAny<ArgumentException>(() => NativeModelCaptureCommand.ValidateOptions(selector, "capture.png", 512));
    }

    /// <summary>Incorrect resolution or format produces failure without creating the destination directory.</summary>
    [Theory]
    [InlineData(63, "capture.png")]
    [InlineData(4097, "capture.png")]
    [InlineData(512, "capture.jpg")]
    public async Task InvalidOutputDoesNotTouchFiles(int size, string filename)
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-model-cli-" + Guid.NewGuid().ToString("N"));
        var parsed = NativeModelCaptureCommand.Create().Parse([Path.Combine(root, "source.bsa"), "--asset", "barrel.nif",
            "--output", Path.Combine(root, filename), "--size", size.ToString()]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>Portable builds accept the syntax but do not probe missing sources or create output.</summary>
    [Theory]
    [InlineData("barrel.nif")]
    [InlineData("geometries/part.mesh")]
    public async Task PortableExecutionReturnsUnsupportedWithoutFileAccess(string asset)
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-model-cli-" + Guid.NewGuid().ToString("N"));
        var parsed = NativeModelCaptureCommand.Create().Parse([Path.Combine(root, "missing.bsa"), "--asset", asset,
            "--output", Path.Combine(root, "output", "capture.png")]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void StaticStarfieldCaptureRequiresARecognizedGeometryLeaf()
    {
        const string selector = "GEOMETRIES/Part.MESH";
        var args = new[] { "model", "source.ba2", "--asset", selector, "--output", "capture.png" };
        Assert.Empty(RenderCommand.Create().Parse(args).Errors);
        NativeModelCaptureCommand.ValidateOptions(selector, "capture.png", 96);
        NativeModelCaptureCommand.ValidateAnimationOptions(null, 0, modelPath: selector);

        var root = new AssetNode("root", "", AssetNodeKind.Folder, 0);
        var geometries = new AssetNode("geometries", "geometries", AssetNodeKind.Folder, 0);
        root.AddChild(geometries);
        var part = new AssetNode("part.mesh", @"geometries\part.mesh", AssetNodeKind.Model, 64);
        geometries.AddChild(part);
        geometries.AddChild(new AssetNode("unknown.mesh", @"geometries\unknown.mesh", AssetNodeKind.Raw, 64));
        var token = TestContext.Current.CancellationToken;
        Assert.Same(part, NativeModelCaptureCommand.SelectAsset(root, selector, token));
        Assert.Throws<InvalidDataException>(() => NativeModelCaptureCommand.SelectAsset(root, "geometries/unknown.mesh", token));
    }

    [Theory]
    [InlineData("idle.kf", 0f, 0)]
    [InlineData(null, 0.5f, 0)]
    [InlineData(null, 0f, 1)]
    public void StandaloneStarfieldGeometryRejectsAnimationSampling(string? animation, float time, int clip) =>
        Assert.Throws<ArgumentException>(() =>
            NativeModelCaptureCommand.ValidateAnimationOptions(animation, time, clip, "geometries/part.MESH"));

    /// <summary>Case and separator normalization preserve the full path; a matching leaf elsewhere cannot win.</summary>
    [Fact]
    public void SelectionUsesExactRelativeIdentity()
    {
        var root = new AssetNode("root", "", AssetNodeKind.Folder, 0);
        var first = new AssetNode("first", "first", AssetNodeKind.Folder, 0);
        var second = new AssetNode("second", "second", AssetNodeKind.Folder, 0);
        root.AddChild(first);
        root.AddChild(second);
        var wanted = new AssetNode("barrel.nif", "first\\barrel.nif", AssetNodeKind.Model, 1);
        first.AddChild(wanted);
        second.AddChild(new AssetNode("barrel.nif", "second\\barrel.nif", AssetNodeKind.Model, 1));
        var token = TestContext.Current.CancellationToken;
        Assert.Same(wanted, NativeModelCaptureCommand.SelectAsset(root, "FIRST/barrel.NIF", token));
        Assert.Throws<InvalidDataException>(() => NativeModelCaptureCommand.SelectAsset(root, "barrel.nif", token));
        Assert.Throws<InvalidDataException>(() => NativeModelCaptureCommand.SelectAsset(root, "missing/barrel.nif", token));
        first.AddChild(new AssetNode("BARREL.NIF", "first\\BARREL.NIF", AssetNodeKind.Model, 1));
        Assert.Throws<InvalidDataException>(() => NativeModelCaptureCommand.SelectAsset(root, "first/barrel.nif", token));
    }

    /// <summary>Cancellation stops tree selection before returning even an otherwise matching source node.</summary>
    [Fact]
    public void CancelledSelectionDoesNotTraverse()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => NativeModelCaptureCommand.SelectAsset(
            new AssetNode("root", "", AssetNodeKind.Folder, 0), "barrel.nif", cancellation.Token));
    }
}

// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exact model identity, bounded syntax and portable refusal for the native gallery capture route.</summary>
public sealed class NativeModelCaptureCommandTests
{
    [Theory]
    [InlineData(null, 1f, 0)]
    [InlineData("idle.kf", -1f, 0)]
    [InlineData("idle.kf", float.NaN, 0)]
    [InlineData("idle.kf", float.PositiveInfinity, 0)]
    [InlineData("idle.kf", 0f, -1)]
    [InlineData(null, 0f, 1)]
    public void InvalidAnimationClockOrSequenceIsRejected(string? animation, float time, int clip) =>
        Assert.ThrowsAny<ArgumentException>(() => NativeModelCaptureCommand.ValidateAnimationOptions(animation, time, clip));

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

    /// <summary>Host-specific roots, traversal and non-NIF inputs are refused before filesystem access.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/meshes/barrel.nif")]
    [InlineData("C:\\meshes\\barrel.nif")]
    [InlineData("../barrel.nif")]
    [InlineData("meshes/./barrel.nif")]
    [InlineData("meshes//barrel.nif")]
    [InlineData("meshes/barrel.dds")]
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
    [Fact]
    public async Task PortableExecutionReturnsUnsupportedWithoutFileAccess()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-model-cli-" + Guid.NewGuid().ToString("N"));
        var parsed = NativeModelCaptureCommand.Create().Parse([Path.Combine(root, "missing.bsa"), "--asset", "barrel.nif",
            "--output", Path.Combine(root, "output", "capture.png")]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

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

// SPDX-License-Identifier: 0BSD
using System.Globalization;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     CLASSIC-MESH-TILES (design CLASSIC-PREVIEWS 6.A): `render classic-model` syntax, selectors validated before any
///     file access, the portable refusal, and selection of classic meshes only.
/// </summary>
public sealed class ClassicModelCaptureCommandTests
{
    /// <summary>The asset and the destination cannot be inferred from a browse source.</summary>
    [Theory]
    [InlineData("--asset")]
    [InlineData("--output")]
    public void AssetAndDestinationAreRequired(string omitted)
    {
        var args = new List<string> { "ARCH3D.BSA", "--asset", "44005", "--output", "capture.png" };
        args.RemoveRange(args.IndexOf(omitted), 2);
        Assert.NotEmpty(ClassicModelCaptureCommand.Create().Parse(args.ToArray()).Errors);
    }

    /// <summary>The command is registered under render beside render model, which keeps its own name.</summary>
    [Fact]
    public void RenderRegistersClassicModel()
    {
        var render = RenderCommand.Create();
        Assert.Single(render.Subcommands, command => command.Name == "classic-model");
        Assert.Single(render.Subcommands, command => command.Name == "model");
        Assert.Empty(render.Parse(["classic-model", "ARCH3D.BSA", "--asset", "44005", "-o", "capture.png"]).Errors);
    }

    /// <summary>Roots, traversal and empty parts are refused before any file access.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("/x.3D")]
    [InlineData("C:\\x.3D")]
    [InlineData("../x.3D")]
    [InlineData("a/./x.3D")]
    [InlineData("a//x.3D")]
    public void InvalidAssetSelectorsAreRejected(string selector)
    {
        Assert.ThrowsAny<ArgumentException>(() => ClassicModelCaptureCommand.ValidateOptions(selector, "capture.png",
            512));
    }

    /// <summary>
    ///     An ARCH3D object id and a nested .3DC name pass. Near miss: reusing render model's selector, which requires
    ///     a .nif extension and refuses every classic mesh.
    /// </summary>
    [Theory]
    [InlineData("44005")]
    [InlineData("3dart/BWAGA001.3DC")]
    public void ValidSelectorsPass(string selector)
    {
        ClassicModelCaptureCommand.ValidateOptions(selector, "capture.png", 512);
    }

    /// <summary>A size out of bounds or a non-PNG output fails without creating the destination directory.</summary>
    [Theory]
    [InlineData(63, "capture.png")]
    [InlineData(4097, "capture.png")]
    [InlineData(512, "x.jpg")]
    public async Task InvalidOutputDoesNotTouchFiles(int size, string filename)
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-classic-model-cli-" + Guid.NewGuid().ToString("N"));
        var parsed = ClassicModelCaptureCommand.Create().Parse([Path.Combine(root, "ARCH3D.BSA"), "--asset", "44005",
            "--output", Path.Combine(root, filename), "--size", size.ToString(CultureInfo.InvariantCulture)]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(1, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>The portable build accepts the syntax but opens no source and creates no output.</summary>
    [Fact]
    public async Task PortableExecutionReturnsUnsupportedWithoutFileAccess()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-classic-model-cli-" + Guid.NewGuid().ToString("N"));
        var parsed = ClassicModelCaptureCommand.Create().Parse([Path.Combine(root, "ARCH3D.BSA"), "--asset", "44005",
            "--output", Path.Combine(root, "output", "capture.png")]);
        Assert.Empty(parsed.Errors);
        Assert.Equal(2, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(root));
    }

    /// <summary>
    ///     A numbered model selects; a NIF and a numbered entry that is not a model (Raw) do not. Near miss: reusing
    ///     render model's SelectAsset, which admits the NIF and refuses the classic mesh.
    /// </summary>
    [Fact]
    public void SelectionTakesClassicMeshesOnly()
    {
        var root = new AssetNode("root", "", AssetNodeKind.Folder, 0);
        var mesh = new AssetNode("44005", "44005", AssetNodeKind.Model, 1);
        root.AddChild(mesh);
        root.AddChild(new AssetNode("barrel.nif", "barrel.nif", AssetNodeKind.Model, 1));
        root.AddChild(new AssetNode("44006", "44006", AssetNodeKind.Raw, 1));
        var token = TestContext.Current.CancellationToken;

        Assert.Same(mesh, ClassicModelCaptureCommand.SelectAsset(root, "44005", token));
        Assert.Throws<InvalidDataException>(() => ClassicModelCaptureCommand.SelectAsset(root, "barrel.nif", token));
        Assert.Throws<InvalidDataException>(() => ClassicModelCaptureCommand.SelectAsset(root, "44006", token));
    }
}

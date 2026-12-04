// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Nif.Conversion.NifSkyrimXboxGeometryProfilesTests;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class SkyrimXboxPackedDiagnosticsTests
{
    [Fact]
    public void AssetsAndModelToolsKeepADrawableTriangleAndTheRepairedUvWarning()
    {
        // PncUt: 24-byte rows, two big-endian half UV components at 16/18. Only vertex 0's U is NaN.
        var payload = Fixture.Payload(0x276, "PncUt", 3);
        const int stride = 24;
        var rows = payload.AsSpan(payload.Length - 8 - stride * 3, stride * 3);
        BinaryPrimitives.WriteUInt16BigEndian(rows[16..], 0x7E00);
        // Vary X and Y on the other two vertices to make a nondegenerate triangle.
        BinaryPrimitives.WriteUInt16BigEndian(rows[stride..], 0x4000);
        BinaryPrimitives.WriteUInt16BigEndian(rows[(stride * 2 + 2)..], 0);
        var bytes = Fixture.StaticFile("NiTriShape", payload: payload, lighting: true);
        const string name = "partial.nif";
        using var directory = CliExeRunner.CreateTempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName;
        File.WriteAllBytes(Path.Combine(root, name), bytes);

        using var session = AssetBrowseSession.OpenFolder(root);
        var node = Assert.Single(session.Root.Children, node => node.Name == name);
        var token = TestContext.Current.CancellationToken;
        var shown = AssetNifPreviewSource.Load(session, node, token);
        Assert.Null(shown.Refusal);
        var mesh = Assert.Single(Assert.IsType<BethesdaViewerScene>(shown.Scene).MeshParts).Submesh;
        var uvs = Assert.IsType<float[]>(mesh.UVs);
        Assert.Equal(6, uvs.Length);
        Assert.All(uvs, value => Assert.True(float.IsFinite(value)));
        Assert.Equal(0f, uvs[0]);
        Assert.Contains("UV", shown.ConversionWarning, StringComparison.Ordinal);
        Assert.Contains("1 nonfinite", shown.ConversionWarning, StringComparison.OrdinalIgnoreCase);

        using var browser = NifBrowserService.CreateFromDirectory(root, []);
        var exported = browser.BuildExportGlbWithDiagnostics(bytes, name, token);
        var glb = Assert.IsType<byte[]>(exported.GlbBytes);
        Assert.True(glb.AsSpan().StartsWith("glTF"u8));
        Assert.True(exported.ExternalGeometry.IsComplete);
        Assert.Equal(shown.ConversionWarning, exported.ConversionWarning);
        Assert.Null(exported.Refusal);
        Assert.Equal(shown.ConversionWarning, browser.BuildGlbWithDiagnostics(bytes, name).ConversionWarning);
    }

    [Fact]
    public void GlobalCornerOutsidePartitionRefusesViewerAssetsAndGlb()
    {
        const string name = "bad-corner.nif";
        using var directory = CliExeRunner.CreateTempDirectory();
        var root = Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName;
        var bytes = Fixture.GlobalSkinFile(firstCorner: 3);
        File.WriteAllBytes(Path.Combine(root, name), bytes);
        using var browser = NifBrowserService.CreateFromDirectory(root, []);
        var token = TestContext.Current.CancellationToken;
        var viewer = browser.BuildViewerSceneWithDiagnostics(bytes, name);
        Assert.Null(viewer.Scene);
        Assert.Null(viewer.ConversionWarning);
        Assert.Contains("outside its partition", viewer.Refusal, StringComparison.Ordinal);

        var glb = browser.BuildExportGlbWithDiagnostics(bytes, name, token);
        Assert.Null(glb.GlbBytes);
        Assert.Equal(viewer.Refusal, glb.Refusal);
        Assert.Null(glb.ConversionWarning);

        using var session = AssetBrowseSession.OpenFolder(root);
        var node = Assert.Single(session.Root.Children, item => item.Name == name);
        var error = Assert.Throws<InvalidDataException>(() => AssetNifPreviewSource.Load(session, node, token));
        Assert.Equal(viewer.Refusal, error.Message);
    }
}

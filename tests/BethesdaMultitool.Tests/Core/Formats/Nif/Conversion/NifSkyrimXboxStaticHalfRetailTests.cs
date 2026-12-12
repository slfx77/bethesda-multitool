// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>Original Skyrim Xbox half-precision static geometry, compared with the same authored PC shapes.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxStaticHalfRetailTests
{
    private const string XboxData = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
    private const string PcData = "Builds/The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)/Game/Data";

    /// <summary>The two packed layouts preserve all five vector streams, winding, and the optional color stream.</summary>
    [Theory]
    [InlineData("meshes/weapons/iron/ironmace.nif", "BloodFX", 116, 120)]
    [InlineData("meshes/weapons/imperial/imperialsword.nif", "ImperialSwordBlood", 80, 96)]
    [InlineData("meshes/sky/cloudshape02_o.nif", "CloudShape02_O:0", 43, 59)]
    public void ConvertsStaticGeometryAgainstPcTwin(string path, string shapeName, int vertices, int triangles)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var reference = Extract(ReadMember(PcData, path), shapeName);
        var result = NifConverter.Convert(ReadMember(XboxData, path));
        Assert.True(result.Success, result.ErrorMessage);
        var decoded = Extract(Assert.IsType<byte[]>(result.OutputData), shapeName);

        Assert.Equal(vertices, decoded.VertexCount);
        Assert.Equal(triangles, decoded.TriangleCount);
        Assert.Equal(reference.Triangles, decoded.Triangles);
        AssertHalfStream(reference.Positions, decoded.Positions);
        AssertHalfStream(reference.Normals, decoded.Normals);
        AssertHalfStream(reference.Tangents, decoded.Tangents);
        AssertHalfStream(reference.Bitangents, decoded.Bitangents);
        AssertHalfStream(reference.UVs, decoded.UVs);
        if (shapeName == "BloodFX")
        {
            Assert.Null(decoded.VertexColors);
        }
        else
        {
            var colors = Assert.IsType<byte[]>(decoded.VertexColors);
            Assert.Equal(vertices * 4, colors.Length);
            if (shapeName == "CloudShape02_O:0")
            {
                Assert.Equal(new byte[] { 190, 193, 196, 172 }, colors[8..12]);
            }
            else
            {
                Assert.All(colors, static c => Assert.Equal(byte.MaxValue, c));
            }
        }
    }

    /// <summary>The wide strip has authored UVs even when its nominal tangent and bitangent slots are unused.</summary>
    [Fact]
    public void WardEffectPreservesStripUvsWithoutReadingAnUnwrittenTangentBasis()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string path = "meshes/magic/wardfxhand01.nif";
        var reference = Extract(ReadMember(PcData, path), "GlowRings");
        var result = NifConverter.Convert(ReadMember(XboxData, path));
        Assert.True(result.Success, result.ErrorMessage);
        var decoded = Extract(Assert.IsType<byte[]>(result.OutputData), "GlowRings");
        Assert.Equal(297, decoded.VertexCount);
        Assert.NotEmpty(decoded.Triangles);
        Assert.Equal(reference.Triangles, decoded.Triangles);
        AssertHalfStream(reference.UVs, decoded.UVs);
        Assert.Null(decoded.Tangents);
        Assert.Null(decoded.Bitangents);
    }

    /// <summary>The original Ward effect faces the camera in the viewer on both editions.</summary>
    [Theory]
    [InlineData(PcData)]
    [InlineData(XboxData)]
    public void WardBillboardFacesCameraInPreviewAndKeepsAuthoredExport(string folder)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string path = "meshes/magic/wardfxhand01.nif";
        var bytes = ReadMember(folder, path);
        using var browser = NifBrowserService.CreateFromDirectory(RealAssetPaths.SampleDirectory(folder)!);
        var preview = Assert.IsType<BethesdaViewerScene>(browser.BuildViewerSceneWithDiagnostics(bytes, path).Scene);
        var export = Assert.IsType<BethesdaViewerScene>(browser.BuildExportSceneWithDiagnostics(bytes, path).Scene);

        Assert.Equal(3, preview.MeshParts.Count);
        Assert.All(preview.MeshParts, part =>
        {
            Assert.True(part.Submesh.IsBillboard);
            Assert.Equal(NifBillboardMode.RigidFaceCamera, part.Submesh.BillboardMode);
        });
        Assert.Equal(preview.MeshParts.Select(part => part.Submesh.ShapeName),
            export.MeshParts.Select(part => part.Submesh.ShapeName));
        Assert.All(export.MeshParts, part => Assert.False(part.Submesh.IsBillboard));
    }

    private static byte[] ReadMember(string folder, string member)
    {
        var root = RealAssetPaths.SampleDirectory(folder);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
        using var files = GameFileSystem.OpenDataFolder(root!);
        return Assert.IsType<byte[]>(files.TryReadAllBytes(member));
    }

    private static RenderableSubmesh Extract(byte[] bytes, string name)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var shape = Assert.Single(info.Blocks, b => (b.TypeName is "NiTriShape" or "NiTriStrips") &&
            NifObjectBlockReader.ReadBlockName(bytes, b, info) == name);
        // Weapon blood overlays are authored hidden until activated. Inspect that exact shape on both editions.
        var scene = NifExportExtractor.Extract(bytes, info, filterShapeName: name,
            sourceShapeVisibilityOverrides: new Dictionary<int, bool> { [shape.Index] = true });
        var part = Assert.Single(scene.MeshParts, p => p.Submesh.ShapeName == name);
        Assert.Null(part.Skin);
        return part.Submesh;
    }

    private static void AssertHalfStream(float[]? source, float[]? actual)
    {
        var values = Assert.IsType<float[]>(source);
        var decoded = Assert.IsType<float[]>(actual);
        Assert.Equal(values.Length, decoded.Length);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal((float)(Half)values[i], decoded[i]);
        }
    }
}

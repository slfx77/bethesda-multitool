// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>Exercises the native browser preparation used by Assets and windowless model capture.</summary>
public sealed class NifBrowserSkyrimSePartitionTests
{
    private static readonly ushort[] _expectedTriangles = [0, 1, 2, 1, 3, 2];
    private static readonly float[] _expectedPositions = [0, 0, 0, 2, 0, 0, 0, 3, 0, 2, 3, 0];

    /// <summary>Both SSE partition shape kinds reach the viewer with geometry, source skin and material references intact.</summary>
    /// <param name="dynamic">Whether positions come from the dynamic shape's separate Vector4 array.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PartitionGeometryReachesNativeViewerWithSourceSkin(bool dynamic)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []);
        var bytes = dynamic ? NifK5SkyrimSeFixtures.DynamicScene(0x0ACD) :
            NifK5SkyrimSeFixtures.SkinnedScene(alphaFlags: 0x0ACD);
        var original = bytes.ToArray();

        var result = service.BuildViewerSceneWithDiagnostics(bytes, "partition.nif");
        var scene = Assert.IsType<BethesdaViewerScene>(result.Scene);
        var part = Assert.Single(scene.MeshParts);
        Assert.True(result.ExternalGeometry.IsComplete);
        Assert.Equal(2, part.Submesh.SourceBlockIndex);
        Assert.Equal(4, part.Submesh.VertexCount);
        Assert.Equal(_expectedPositions, part.Submesh.Positions);
        Assert.Equal(_expectedTriangles, part.Submesh.Triangles);
        var skin = Assert.IsType<BethesdaViewerSkinBinding>(part.Skin);
        Assert.Single(skin.JointNodeIndices);
        Assert.Equal(-1f, Assert.Single(skin.InverseBindMatrices).M43);
        Assert.Equal(4, skin.PerVertexInfluences.Length);
        Assert.All(skin.PerVertexInfluences, row => Assert.Equal((0, 1f), Assert.Single(row)));
        Assert.Equal(NifK4SkyrimFixtures.BasePath, part.Submesh.DiffuseTexturePath);
        Assert.Equal(NifK4SkyrimFixtures.NormalPath, part.Submesh.NormalMapTexturePath);
        Assert.NotNull(part.Submesh.ShaderMetadata);
        Assert.True(part.Submesh.HasAlphaBlend);
        Assert.True(part.Submesh.HasAlphaTest);
        Assert.Equal((byte)77, part.Submesh.AlphaTestThreshold);
        Assert.Equal((byte)2, part.Submesh.AlphaTestFunction);
        Assert.Equal((byte)6, part.Submesh.DstBlendMode);
        Assert.Null(part.Submesh.OriginalSkyrimSkin);
        Assert.Equal(original, bytes);
    }

    /// <summary>Inline static SSE and Fallout 4 geometry retain the existing rigid modern route.</summary>
    /// <param name="fallout4">Whether the source uses the independent BS130 profile instead of BS100.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InlineStaticGeometryKeepsExistingRoute(bool fallout4)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []);
        var bytes = fallout4 ? NifK6Fallout4Fixtures.Scene() : NifK5SkyrimSeFixtures.Scene();

        var result = service.BuildViewerSceneWithDiagnostics(bytes, "static.nif");
        var scene = Assert.IsType<BethesdaViewerScene>(result.Scene);
        var part = Assert.Single(scene.MeshParts);
        Assert.Equal(3, part.Submesh.VertexCount);
        Assert.Null(part.Skin);
    }

    /// <summary>A malformed partition remains an explicit failure instead of becoming an empty or rigid preview.</summary>
    [Fact]
    public void ContradictoryPartitionTrianglesPropagateWithoutFallback()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []);
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var partition = info.Blocks[5];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(partition.DataOffset + partition.Size - 6), 0);

        Assert.Throws<InvalidDataException>(() => service.BuildViewerSceneWithDiagnostics(bytes, "invalid.nif"));
    }
}

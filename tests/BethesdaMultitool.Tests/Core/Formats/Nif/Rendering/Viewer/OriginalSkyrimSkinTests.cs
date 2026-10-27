using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class OriginalSkyrimSkinTests
{
    [Fact]
    public void QuantizedTintOverlayUsesLiteralChannelOrderAndScale()
    {
        // T=0 squares, T=.5 preserves d, T=1 gives 2d-d^2 before the source RGB scale.
        var actual = BethesdaViewerOriginalSkyrimSkin12.Overlay(
            new Vector3(.25f, .5f, .75f), new Vector3(0f, .5f, 1f));
        AssertClose(new Vector3(.063232421875f, .498046875f, .948486328125f), actual);
    }

    [Theory]
    [InlineData(-.25f, .5f, 2f / 27f)]
    [InlineData(.5f, .5f, 13f / 54f)]
    [InlineData(1f, .5f, 0f)]
    [InlineData(.5f, 0f, 0f)]
    public void SoftLightingIsAnAddedSmoothstepDifference(float signedDot, float rolloff, float expected)
    {
        Assert.InRange(BethesdaViewerOriginalSkyrimSkin12.SoftLightingFactor(signedDot, rolloff),
            expected - .000001f, expected + .000001f);
    }

    [Fact]
    public void ExplicitMaterialCarriesOriginalSlotsWithoutRequiringUvTangentsOrFo4Specular()
    {
        var source = Triangle();
        source.OriginalSkyrimSkin = Material();
        var cloned = RenderableSubmeshCloner.DeepClone(source);
        var decoded = ReferenceSubmeshDecoder12.Decode(cloned,
            new ReferenceSubmeshDecodeOptions12("wrong-generic-d", "wrong-generic-n"));
        Assert.Same(source.OriginalSkyrimSkin, cloned.OriginalSkyrimSkin);
        Assert.Same(source.OriginalSkyrimSkin, decoded.OriginalSkyrimSkin);
        Assert.Equal("skin-d", decoded.DiffuseTexturePath);
        Assert.Equal("skin-msn", decoded.NormalMapTexturePath);
        Assert.True(decoded.HasBump);
        Assert.Null(decoded.SpecularMapTexturePath);

        source.OriginalSkyrimSkin = null;
        var ordinary = ReferenceSubmeshDecoder12.Decode(source,
            new ReferenceSubmeshDecodeOptions12("ordinary-d", "ordinary-n"));
        Assert.Null(ordinary.OriginalSkyrimSkin);
        Assert.False(ordinary.HasBump);
        Assert.Equal("ordinary-d", ordinary.DiffuseTexturePath);
    }

    [Fact]
    public void RigidMaterializationRotatesAndScalesModelAxesWithoutUvTangentInterpretation()
    {
        var scene = Scene();
        var world = Matrix4x4.CreateScale(2f, 3f, 4f) * Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var node = scene.AddNode("rigid", 0, world, world, BethesdaViewerNodeRole.Attachment);
        var source = Triangle();
        source.OriginalSkyrimSkin = Material();
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "skin", NodeIndex = node, Submesh = source });
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.Empty(posed.UnsupportedMeshParts);
        var vertex = posed.Mesh.Submeshes[0].Vertices[0];
        // The source XZY decode gives (.5,1,.25); scale+rotation gives (-3,1,1).
        AssertClose(Vector3.Normalize(new Vector3(-3f, 1f, 1f)),
            BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(new Vector3(.75f, .625f, 1f), vertex));
        AssertClose(new Vector3(0f, 2f, 0f), vertex.Tangent);
        AssertClose(new Vector3(-3f, 0f, 0f), vertex.Bitangent);
        AssertClose(new Vector3(0f, 0f, 4f), vertex.Normal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaticAndLiveSkinningKeepTheCompleteModelBasisUntilFinalNormalDecode(bool linearFallback)
    {
        var scene = Scene();
        var first = linearFallback ? Matrix4x4.CreateScale(2f, 1f, 1f) : Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var second = Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var firstNode = scene.AddNode("first", 0, first, first, BethesdaViewerNodeRole.Skeleton);
        var secondNode = scene.AddNode("second", 0, second, second, BethesdaViewerNodeRole.Skeleton);
        var source = Triangle();
        source.OriginalSkyrimSkin = Material();
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "skin", Submesh = source,
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [firstNode, secondNode],
                InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity],
                PerVertexInfluences = [[(0, .25f), (1, .75f)], [(0, .25f), (1, .75f)], [(0, .25f), (1, .75f)]]
            }
        });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var live = (GpuMeshUploader.GpuVertex[])decoded.MeshParts[0].Submesh.Vertices.Clone();
        BethesdaViewerOriginalSkyrimSkin12.SetModelBasis(live);
        var scratch = new BethesdaViewerSkinPose12(decoded.MeshParts[0].Skin!, live, decoded.Nodes.Count, decoded.Game);
        var worlds = decoded.Nodes.Select(item => item.WorldTransform).ToArray();
        scratch.Pose(worlds, live, modelBasis: true);
        var expected = linearFallback ? new Vector3(-.5f, .625f, .25f) : new Vector3(-1f, .5f, .25f);
        var sample = new Vector3(.75f, .625f, 1f);
        AssertClose(Vector3.Normalize(expected), BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(sample, live[0]));
        AssertClose(Vector3.Normalize(expected), BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(
            sample, posed.Mesh.Submeshes[0].Vertices[0]));
        if (linearFallback)
        {
            // Column-normalising here changes the sampled normal, despite producing unit axes.
            AssertClose(new Vector3(.5f, .75f, 0f), live[0].Tangent);
            AssertClose(new Vector3(-.75f, .25f, 0f), live[0].Bitangent);
        }
    }

    [Theory]
    [InlineData(83u, 100, true)]
    [InlineData(83u, 95, false)]
    [InlineData(100u, 100, false)]
    public void InlineLightingUsesTheOriginalBs83LayoutAndNeverDefaultsATruncatedTail(uint version, int propertySize, bool supported)
    {
        // Literal BS83 property offsets from nif.xml, not offsets obtained from the implementation.
        var bytes = new byte[160];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), -1); // Controller after Name/ExtraData count.
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(40), 1); // Texture set.
        WriteFloat(72, 48f); // Glossiness.
        WriteFloat(76, .25f);
        WriteFloat(80, .5f);
        WriteFloat(84, .75f);
        WriteFloat(88, 2f); // Specular Strength.
        WriteFloat(92, .375f); // Lighting Effect 1.
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(128), 1); // One inline sized texture string.
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(132), 6);
        "skin-d"u8.CopyTo(bytes.AsSpan(136));
        var nif = new NifInfo { BinaryVersion = 0x14020007, BsVersion = version, IsBigEndian = false };
        nif.Blocks.Add(new BlockInfo { Index = 0, TypeName = "BSLightingShaderProperty", DataOffset = 0, Size = propertySize });
        nif.Blocks.Add(new BlockInfo { Index = 1, TypeName = "BSShaderTextureSet", DataOffset = 128, Size = 14 });
        var metadata = NifShaderTexturePropertyReader.ReadShaderMetadata(bytes, nif, [0]);
        Assert.NotNull(metadata);
        if (supported)
        {
            var lighting = Assert.IsType<OriginalSkyrimLightingParameters>(metadata.OriginalSkyrimLighting);
            Assert.Equal(48f, lighting.Glossiness);
            Assert.Equal(new Vector3(.25f, .5f, .75f), lighting.SpecularColor);
            Assert.Equal(2f, lighting.SpecularStrength);
            Assert.Equal(.375f, lighting.LightingEffect1);
        }
        else
        {
            Assert.Null(metadata.OriginalSkyrimLighting);
        }

        void WriteFloat(int offset, float value) =>
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), value);
    }

    [Fact]
    public void SelectedTrianglesOwnTheirIndicesAndPreserveTheExplicitMaterial()
    {
        var source = Triangle();
        source.OriginalSkyrimSkin = Material();
        ushort[] selected = [2, 1, 0];
        var clone = RenderableSubmeshCloner.DeepCloneWithTriangles(source, selected);
        selected[0] = 0;
        Assert.Equal((ushort)2, clone.Triangles[0]);
        Assert.Equal((ushort)0, source.Triangles[0]);
        Assert.NotSame(source.Positions, clone.Positions);
        Assert.Same(source.OriginalSkyrimSkin, clone.OriginalSkyrimSkin);
    }

    private static OriginalSkyrimSkinMaterial Material() =>
        new("skin-d", "skin-msn", "skin-sk", "skin-s", new Vector3(.25f, .5f, .75f), true);

    private static BethesdaViewerScene Scene() =>
        new("skin", BethesdaViewerScenePurpose.NpcAppearance, null);

    private static RenderableSubmesh Triangle() => new()
    {
        Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
        Triangles = [0, 1, 2],
        Normals = [1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f],
        UVs = [0f, 0f, 1f, 0f, 0f, 1f],
        DiffuseTexturePath = "old-d", NormalMapTexturePath = "old-n"
    };

    private static void AssertClose(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .00001f, $"Expected {expected}, got {actual}.");
}

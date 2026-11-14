// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Qualifies standalone BS100 model-normal routing and direction math without admitting original-game skin semantics.</summary>
public sealed class SkyrimSeModelSpaceNormalTests
{
    /// <summary>Only the exact SSE lighting profile interprets bit12 as this scene-only source fact.</summary>
    /// <param name="version">Counterfactual binary version presented to the property reader.</param>
    /// <param name="user">Counterfactual user version.</param>
    /// <param name="bs">Counterfactual Bethesda stream version.</param>
    /// <param name="bigEndian">Whether the profile claims big-endian storage.</param>
    /// <param name="modelNormal">Whether the source stores bit12.</param>
    /// <param name="expected">Whether the exact source fact may be published.</param>
    [Theory]
    [InlineData(0x14020007u, 12u, 100u, false, true, true)]
    [InlineData(0x14020007u, 12u, 100u, false, false, false)]
    [InlineData(0x14020007u, 12u, 83u, false, true, false)]
    [InlineData(0x14020007u, 12u, 130u, false, true, false)]
    [InlineData(0x14020007u, 11u, 100u, false, true, false)]
    [InlineData(0x14020006u, 12u, 100u, false, true, false)]
    [InlineData(0x14020007u, 12u, 100u, true, true, false)]
    public void ModelNormalFactRequiresExactSourceProfile(uint version, uint user, uint bs,
        bool bigEndian, bool modelNormal, bool expected)
    {
        var bytes = NifK5SkyrimSeFixtures.Scene(shader: new NifK4Lighting
        {
            Flags1 = modelNormal ? 1u << 12 : 0u
        });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        info.BinaryVersion = version;
        info.UserVersion = user;
        info.BsVersion = bs;
        info.IsBigEndian = bigEndian;
        var metadata = NifTextureResolver.ReadShaderMetadata(bytes, info, [NifK5SkyrimSeFixtures.ShaderBlock]);
        Assert.Equal(expected, metadata?.UsesSkyrimSeModelSpaceNormals == true);
        if (metadata is not null)
        {
            Assert.Equal(expected, metadata.WithTextureSlots(metadata.TextureSlots).UsesSkyrimSeModelSpaceNormals);
        }
    }

    /// <summary>An effect property's same-numbered flag never admits the lighting normal-space route.</summary>
    [Fact]
    public void EffectPropertyDoesNotOptIntoModelNormalLighting()
    {
        var bytes = NifK5SkyrimSeFixtures.EffectScene(new NifK4Effect { Flags1 = 1u << 12 });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var metadata = Assert.IsType<NifShaderTextureMetadata>(
            NifTextureResolver.ReadShaderMetadata(bytes, info, [NifK5SkyrimSeFixtures.ShaderBlock]));
        Assert.False(metadata.UsesSkyrimSeModelSpaceNormals);
    }

    /// <summary>Partition-backed browser scenes retain the normal map without inventing normals, tangents or skin material.</summary>
    /// <param name="dynamic">Whether xyz comes from a separate dynamic Vector4 stream.</param>
    /// <param name="modelNormal">Whether the normal texture uses model space instead of requiring a UV frame.</param>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void BrowserSceneConsumesModelNormalWithoutUvTangents(bool dynamic, bool modelNormal)
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        using var service = NifBrowserService.CreateFromDirectory(
            Directory.CreateDirectory(Path.Combine(directory.Path, "meshes")).FullName, []);
        var attributes = NifK5SkyrimSeFixtures.UvBit | NifK5SkyrimSeFixtures.SkinnedBit |
                         NifK5SkyrimSeFixtures.FullPrecisionBit |
                         (dynamic ? 0 : NifK5SkyrimSeFixtures.VertexBit);
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(
            shader: new NifK4Lighting { Flags1 = modelNormal ? 1u << 12 : 0u },
            attributes: attributes, shapeType: dynamic ? "BSDynamicTriShape" : "BSTriShape");
        var original = bytes.ToArray();
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerSceneWithDiagnostics(bytes, "normal.nif").Scene);
        var native = Assert.Single(scene.MeshParts).Submesh;
        Assert.Null(native.Normals);
        Assert.Null(native.Tangents);
        Assert.Null(native.Bitangents);
        Assert.Null(native.OriginalSkyrimSkin);
        Assert.Null(native.ShaderMetadata!.OriginalSkyrimLighting);
        Assert.Equal(BethesdaGame.Unknown, scene.Game);
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var part = Assert.Single(decoded.MeshParts).Submesh;
        Assert.Equal(modelNormal, part.UsesModelSpaceNormals);
        Assert.Equal(modelNormal, part.HasBump);
        Assert.Equal(modelNormal ? NifK4SkyrimFixtures.NormalPath : null, part.NormalMapTexturePath);
        Assert.Null(part.OriginalSkyrimSkin);
        Assert.Null(part.OriginalSkyrimHairTint);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        if (modelNormal)
        {
            var vertex = Assert.Single(posed.Mesh.Submeshes).Vertices[0];
            AssertClose(Vector3.UnitX, vertex.Tangent);
            AssertClose(Vector3.UnitY, vertex.Bitangent);
            AssertClose(Vector3.UnitZ, vertex.Normal);
        }
        // The shared decoder's ordinary/world caller does not opt into a nonpersisted material route.
        var ordinary = ReferenceSubmeshDecoder12.Decode(native,
            new ReferenceSubmeshDecodeOptions12(native.DiffuseTexturePath, native.NormalMapTexturePath));
        Assert.False(ordinary.UsesModelSpaceNormals);
        Assert.False(ordinary.HasBump);
        Assert.Equal(original, bytes);
        Assert.Null(native.Normals);
    }

    /// <summary>RBG model directions use the complete rigid axes, independently of skin tint and UV tangents.</summary>
    [Fact]
    public void RigidAxesRetainNonuniformScaleUntilSampleCombination()
    {
        var scene = new BethesdaViewerScene("model-normal", BethesdaViewerScenePurpose.RawNif);
        var world = Matrix4x4.CreateScale(2f, 3f, 4f) * Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var node = scene.AddNode("rigid", 0, world, world, BethesdaViewerNodeRole.Attachment);
        var source = Triangle();
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "rigid", NodeIndex = node, Submesh = source });
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.Empty(posed.UnsupportedMeshParts);
        var vertex = Assert.Single(posed.Mesh.Submeshes).Vertices[0];
        AssertClose(new Vector3(0f, 2f, 0f), vertex.Tangent);
        AssertClose(new Vector3(-3f, 0f, 0f), vertex.Bitangent);
        AssertClose(new Vector3(0f, 0f, 4f), vertex.Normal);
        // RBG(.75,.625,1) becomes (.5,1,.25); scale and rotation give (-3,1,1).
        AssertClose(Vector3.Normalize(new Vector3(-3f, 1f, 1f)),
            BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(new Vector3(.75f, .625f, 1f), vertex));
        Assert.Null(source.Normals);
        Assert.Null(source.OriginalSkyrimSkin);
    }

    /// <summary>Static and live normal-axis transforms agree for the existing DQ and linear-fallback pose policies.</summary>
    /// <param name="linearFallback">Whether a nonuniform scale requires the existing linear fallback.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StaticAndLivePosesPreserveWeightedModelAxes(bool linearFallback)
    {
        var scene = new BethesdaViewerScene("model-normal", BethesdaViewerScenePurpose.RawNif);
        var first = linearFallback ? Matrix4x4.CreateScale(2f, 1f, 1f) : Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var second = Matrix4x4.CreateRotationZ(MathF.PI / 2f);
        var firstNode = scene.AddNode("first", 0, first, first, BethesdaViewerNodeRole.Skeleton);
        var secondNode = scene.AddNode("second", 0, second, second, BethesdaViewerNodeRole.Skeleton);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "weighted",
            Submesh = Triangle(),
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [firstNode, secondNode],
                InverseBindMatrices = [Matrix4x4.Identity, Matrix4x4.Identity],
                PerVertexInfluences = [[(0, .25f), (1, .75f)], [(0, .25f), (1, .75f)], [(0, .25f), (1, .75f)]]
            }
        });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var part = Assert.Single(decoded.MeshParts);
        Assert.True(part.Submesh.UsesModelSpaceNormals);
        Assert.Null(part.Submesh.OriginalSkyrimSkin);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var live = (GpuMeshUploader.GpuVertex[])part.Submesh.Vertices.Clone();
        BethesdaViewerOriginalSkyrimSkin12.SetModelBasis(live);
        var scratch = new BethesdaViewerSkinPose12(part.Skin!, live, decoded.Nodes.Count, decoded.Game);
        var worlds = decoded.Nodes.Select(item => item.WorldTransform).ToArray();
        scratch.Pose(worlds, live, modelBasis: part.Submesh.UsesModelSpaceNormals);
        var expected = linearFallback ? new Vector3(-.5f, .625f, .25f) : new Vector3(-1f, .5f, .25f);
        var sample = new Vector3(.75f, .625f, 1f);
        AssertClose(Vector3.Normalize(expected), BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(sample, live[0]));
        AssertClose(Vector3.Normalize(expected), BethesdaViewerOriginalSkyrimSkin12.DecodeModelNormal(
            sample, Assert.Single(posed.Mesh.Submeshes).Vertices[0]));
        Assert.Equal(Vector3.Zero, part.Submesh.Vertices[0].Normal);
        if (linearFallback)
        {
            AssertClose(new Vector3(.5f, .75f, 0f), live[0].Tangent);
            AssertClose(new Vector3(-.75f, .25f, 0f), live[0].Bitangent);
        }
    }

    /// <summary>The existing original-skin model basis remains independent of whether its normal path is populated.</summary>
    [Fact]
    public void OriginalSkinKeepsItsModelBasisWhenNormalPathIsEmpty()
    {
        var source = Triangle(modelNormal: false);
        source.OriginalSkyrimSkin = new OriginalSkyrimSkinMaterial("skin-d", "", null, null, Vector3.One, true);
        var scene = new BethesdaViewerScene("original-skin-control", BethesdaViewerScenePurpose.RawNif);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "skin", Submesh = source });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var part = Assert.Single(decoded.MeshParts).Submesh;
        Assert.Same(source.OriginalSkyrimSkin, part.OriginalSkyrimSkin);
        Assert.False(part.HasBump);
        Assert.False(part.UsesModelSpaceNormals);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.Empty(posed.UnsupportedMeshParts);
        var vertex = Assert.Single(posed.Mesh.Submeshes).Vertices[0];
        AssertClose(Vector3.UnitX, vertex.Tangent);
        AssertClose(Vector3.UnitY, vertex.Bitangent);
        AssertClose(Vector3.UnitZ, vertex.Normal);
    }

    /// <summary>The shared shader selects normal space without activating original skin, specular slots or bump scaling.</summary>
    [Fact]
    public void ShaderNormalSpaceIsIndependentOfSkinMaterialUnion()
    {
        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains("bool modelSpaceNormal = (MaterialTextureFlags(input.vTextureState.z) & (1u << 21u)) != 0u;",
            shader, StringComparison.Ordinal);
        SourceContract.AssertOrder(shader, "if (modelSpaceNormal)", "mapN = normalSample.xzy * 2.0 - 1.0;",
            "if (originalSkyrimSkin)", "specMask = SampleMaterialTexture(");
        Assert.Contains("if (!originalSkyrimSkin && !modelSpaceNormal && !fallout4Lighting)", shader, StringComparison.Ordinal);
        Assert.Contains("normal = normalize(mapN.x * input.vTangent + mapN.y * input.vBitangent +", shader, StringComparison.Ordinal);
        var cache = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "D3D12", "CachedSubmesh12.cs");
        Assert.Contains("(UsesModelSpaceNormals ? (float)(1u << 21) : 0f) +", cache, StringComparison.Ordinal);
    }

    /// <summary>Creates an owned tangentless triangle with the already-qualified source fact for math tests.</summary>
    /// <param name="modelNormal">Whether to include the independent SSE normal-space marker.</param>
    /// <returns>A fresh mesh whose source normal stream is absent.</returns>
    private static RenderableSubmesh Triangle(bool modelNormal = true) => new()
    {
        Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
        Triangles = [0, 1, 2],
        UVs = [0f, 0f, 1f, 0f, 0f, 1f],
        DiffuseTexturePath = "source-d",
        NormalMapTexturePath = "source-msn",
        ShaderMetadata = modelNormal ? new NifShaderTextureMetadata { UsesSkyrimSeModelSpaceNormals = true } : null
    };

    /// <summary>Compares independently calculated direction vectors at the existing pose-test precision.</summary>
    /// <param name="expected">Literal or independently transformed expected vector.</param>
    /// <param name="actual">Direction produced by the retained native math.</param>
    private static void AssertClose(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < .00001f, $"Expected {expected}, got {actual}.");
}

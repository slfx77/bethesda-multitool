// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Skinning;

/// <summary>Checks native extraction of original SSE body, head and FaceGen meshes pinned by the independent K5 oracle.</summary>
/// <remarks>This qualifies geometry, skin and source material-reference preservation, not shader equations, animation, actor assembly or visual fidelity.</remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimSePartitionMeshRetailTests
{
    /// <summary>Requires explicit real-asset opt-in before opening an installed archive.</summary>
    public SkyrimSePartitionMeshRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Original partition meshes retain their K5 positions, skin bindings, shader flags and texture paths.</summary>
    /// <param name="member">The original archive member pinned by the independent K5 oracle.</param>
    /// <param name="shapeType">The source shape type expected for each mesh in that member.</param>
    [Theory]
    [InlineData("meshes/actors/character/character assets/femalebody_0.nif", "BSTriShape")]
    [InlineData("meshes/actors/character/character assets/malehead.nif", "BSDynamicTriShape")]
    [InlineData("meshes/actors/character/facegendata/facegeom/dragonborn.esm/0001773a.nif", "BSDynamicTriShape")]
    public void OriginalSseMeshReachesNativeExtractionAndSceneBinding(string member, string shapeType)
    {
        var token = TestContext.Current.CancellationToken;
        token.ThrowIfCancellationRequested();
        var record = Cut2NifK5Expectations.Require(member);
        var archive = RealAssetPaths.SteamGameFile("Skyrim Special Edition",
            Path.Combine("Data", record["archive"]!.GetValue<string>()));
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Skyrim Special Edition mesh archive"));
        using var extractor = new BsaExtractor(archive!);
        var entry = extractor.Archive.FindFile(member);
        Assert.NotNull(entry);
        var bytes = extractor.ExtractFile(entry);
        token.ThrowIfCancellationRequested();
        Assert.Equal(record["sha256"]!.GetValue<string>(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Equal(record["bytes"]!.GetValue<int>(), bytes.Length);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Equal(100u, info.BsVersion);
        var extracted = NifExportExtractor.Extract(bytes, info);
        var expected = record["geometry"]!.AsArray();
        Assert.Equal(expected.Count, extracted.MeshParts.Count);
        foreach (var item in expected)
        {
            var shape = item!.AsObject();
            var part = Assert.Single(extracted.MeshParts,
                candidate => candidate.Submesh.SourceBlockIndex == shape["geometry"]!.GetValue<int>());
            Assert.Equal(shapeType, info.Blocks[part.Submesh.SourceBlockIndex].TypeName);
            Assert.Equal(shape["vertices"]!.GetValue<int>(), part.Submesh.VertexCount);
            var first = shape["firstVertex"]!["position"]!.AsArray();
            for (var component = 0; component < 3; component++)
            {
                Assert.Equal(first[component]!.GetValue<float>(), part.Submesh.Positions[component]);
            }
            var metadata = Assert.IsType<NifShaderTextureMetadata>(part.Submesh.ShaderMetadata);
            Assert.Equal(shape["shaderType"]!.GetValue<string>(), metadata.PropertyType);
            Assert.Equal(shape["shader"]!["sf1"]!.GetValue<uint>(), metadata.ShaderFlags);
            Assert.Equal(shape["shader"]!["sf2"]!.GetValue<uint>(), metadata.ShaderFlags2);
            Assert.Equal((shape["shader"]!["sf1"]!.GetValue<uint>() & (1u << 12)) != 0,
                metadata.UsesSkyrimSeModelSpaceNormals);
            var slots = shape["slots"]!.AsArray();
            Assert.Equal(8, metadata.TextureSlots.Count);
            for (var slot = 0; slot < metadata.TextureSlots.Count; slot++)
            {
                Assert.Equal(slots[slot]!.GetValue<string>(), metadata.GetTextureSlot(slot) ?? "", ignoreCase: true);
            }
            Assert.Equal(slots[0]!.GetValue<string>(), part.Submesh.DiffuseTexturePath, ignoreCase: true);
            Assert.Equal(slots[1]!.GetValue<string>(), part.Submesh.NormalMapTexturePath, ignoreCase: true);
            if (shape["material"]!["alpha"] is { } alpha)
            {
                var flags = alpha["flags"]!.GetValue<ushort>();
                Assert.Equal((flags & 1) != 0, part.Submesh.HasAlphaBlend);
                Assert.Equal((flags & (1 << 9)) != 0, part.Submesh.HasAlphaTest);
                Assert.Equal(alpha["threshold"]!.GetValue<byte>(), part.Submesh.AlphaTestThreshold);
            }
            else
            {
                Assert.False(part.Submesh.HasAlphaBlend);
                Assert.False(part.Submesh.HasAlphaTest);
            }
            var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(part.Skin);
            Assert.Equal(shape["partitionBlock"]!.GetValue<int>(), skin.SourcePartitionBlockIndex);
            Assert.NotEmpty(skin.BoneBlockIndices);
            Assert.Equal(skin.BoneBlockIndices.Length, skin.InverseBindMatrices.Length);
            Assert.All(skin.InverseBindMatrices, bind => Assert.True(SceneAffineTransform.IsFiniteAffine(bind)));
            Assert.Equal(part.Submesh.VertexCount, skin.PerVertexInfluences.Length);
            Assert.NotNull(skin.SourcePartitions);
            if (shape["skin"]!.GetValue<string>() == "BSDismemberSkinInstance")
            {
                Assert.NotNull(skin.SourceBodyParts);
                Assert.Equal(skin.SourcePartitions.Count, skin.SourceBodyParts.Count);
            }
            else
            {
                Assert.Null(skin.SourceBodyParts);
            }
        }
        token.ThrowIfCancellationRequested();
        var scene = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(bytes, info, member));
        Assert.Equal(expected.Count, scene.MeshParts.Count);
        Assert.All(scene.MeshParts, part => Assert.NotNull(part.Skin));
        var native = BethesdaViewerSceneGlbAdapter.FromGlbScene(scene, member, BethesdaViewerScenePurpose.RawNif);
        var decoded = BethesdaViewerSceneDecoder12.Decode(native);
        foreach (var part in decoded.MeshParts)
        {
            var shape = Assert.Single(expected, item =>
                item!["geometry"]!.GetValue<int>() == part.Submesh.SourceBlockIndex)!;
            var modelNormal = (shape["shader"]!["sf1"]!.GetValue<uint>() & (1u << 12)) != 0;
            Assert.Equal(modelNormal, part.Submesh.UsesModelSpaceNormals);
            Assert.Null(part.Submesh.OriginalSkyrimSkin);
            if (modelNormal)
            {
                Assert.True(part.Submesh.HasBump);
                Assert.Equal(shape["slots"]![1]!.GetValue<string>(), part.Submesh.NormalMapTexturePath, ignoreCase: true);
                Assert.Null(Assert.Single(native.MeshParts,
                    candidate => candidate.Submesh.SourceBlockIndex == part.Submesh.SourceBlockIndex).Submesh.Normals);
            }
        }
    }
}

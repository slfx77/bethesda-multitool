// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>Skyrim Xbox FaceGen uses shape-wide geometry and partition-local bone slots in the same owner.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxGlobalFaceGenRetailTests
{
    /// <summary>Global row order and shape triangles are retained while raw bone slot 3 resolves to joint 5.</summary>
    [Fact]
    public void ConvertsHairWithTwoGlobalVertexBufferPartitionsAndANonidentityBonePalette()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string data = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        const string path = "meshes/actors/character/facegendata/facegeom/skyrim.esm/000551b1.nif";
        var root = RealAssetPaths.SampleDirectory(data);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(data));
        using var files = GameFileSystem.OpenDataFolder(root!);
        var original = Assert.IsType<byte[]>(files.TryReadAllBytes(path));
        Assert.Equal("906a0c1e4e6d2f0b34f6ecb29bc350da9df28a59971b98fae0f61ef13c991348",
            Convert.ToHexStringLower(SHA256.HashData(original)));

        var conversion = NifConverter.Convert(original);
        Assert.True(conversion.Success, conversion.ErrorMessage);
        var bytes = Assert.IsType<byte[]>(conversion.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        // The Xbox FaceGen hair uses dismember slots 131 and 141. Use the same extraction mode as actor assembly.
        var scene = NifExportExtractor.Extract(bytes, info, preserveDismemberPartitions: true);
        var hair = Assert.Single(scene.MeshParts, part => part.Submesh.ShapeName == "HairMaleNord16");
        Assert.Equal(1071, hair.Submesh.VertexCount);
        Assert.Equal(1086, hair.Submesh.TriangleCount);
        // The second partition opens with local (1,4,5), corresponding to shape vertices (376,379,380).
        Assert.Equal(new ushort[] { 376, 379, 380 }, hair.Submesh.Triangles.AsSpan(3 * 1054, 3).ToArray());
        Assert.Equal(new[] { .0043182373046875f, -5.93359375f, 2.7734375f },
            hair.Submesh.Positions.AsSpan(376 * 3, 3).ToArray());

        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(hair.Skin);
        Assert.Equal("NPC Neck [Neck]", skin.BoneNames[5]);
        var neck = Assert.Single(skin.PerVertexInfluences[113], influence => influence.BoneIdx == 5);
        Assert.Equal(.0552978515625f, neck.Weight);
    }
}

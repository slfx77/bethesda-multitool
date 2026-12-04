// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>Original Skyrim Xbox wolf body and fur, both with the 0x677 color and four-influence profile.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxColoredSkinRetailTests
{
    /// <summary>Both owners recover their partition topology, distinct bone palettes, UVs and authored fur opacity.</summary>
    [Fact]
    public void ConvertsWolfBodyAndTranslucentFurWithTheirOwnSkinBindings()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string source = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var folder = RealAssetPaths.SampleDirectory(source);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(source));
        using var files = GameFileSystem.OpenDataFolder(folder!);
        var original = Assert.IsType<byte[]>(files.TryReadAllBytes("meshes/actors/canine/character assets wolf/wolfblack.nif"));
        Assert.Equal("e46a754a39858124fa8d29c6e311e86606394999aac05e283ac9ed09b3c3fe2c",
            Convert.ToHexStringLower(SHA256.HashData(original)));

        var result = NifConverter.Convert(original);
        Assert.True(result.Success, result.ErrorMessage);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var scene = NifExportExtractor.Extract(bytes, nif);
        var body = Assert.Single(scene.MeshParts, part => part.Submesh.ShapeName == "WolfBLACK");
        var fur = Assert.Single(scene.MeshParts, part => part.Submesh.ShapeName == "BlackFur");

        Assert.Equal(3154, body.Submesh.VertexCount);
        Assert.Equal(5058, body.Submesh.TriangleCount);
        var bodySkin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(body.Skin);
        Assert.Equal(40, bodySkin.BoneNames.Length);
        Assert.Equal(3154, bodySkin.PerVertexInfluences.Length);
        Assert.Equal(2, bodySkin.PerVertexInfluences[0].Length);
        AssertInfluence(bodySkin, 0, "Canine_Head", .73828125f);
        AssertInfluence(bodySkin, 0, "Canine_JawBone", .26171875f);

        Assert.Equal(628, fur.Submesh.VertexCount);
        Assert.Equal(720, fur.Submesh.TriangleCount);
        var furSkin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(fur.Skin);
        Assert.Equal(19, furSkin.BoneNames.Length);
        Assert.Equal(628, furSkin.PerVertexInfluences.Length);
        Assert.Equal(4, furSkin.PerVertexInfluences[0].Length);
        AssertInfluence(furSkin, 0, "Canine_Neck2", .38330078125f);
        AssertInfluence(furSkin, 0, "Canine_Neck1", .34521484375f);
        AssertInfluence(furSkin, 0, "Canine_Head", .172119140625f);
        AssertInfluence(furSkin, 0, "Canine_Spine3", .09930419921875f);
        var colors = Assert.IsType<byte[]>(fur.Submesh.VertexColors);
        Assert.Equal(628 * 4, colors.Length);
        Assert.Equal(new byte[] { 255, 255, 255, 30 }, colors[..4]);
        Assert.Equal(596, Enumerable.Range(0, 628).Count(v => colors[4 * v + 3] < 255));
        var uv = Assert.IsType<float[]>(fur.Submesh.UVs);
        Assert.Equal([.1444091796875f, .1446533203125f], uv[..2]);
    }

    private static void AssertInfluence(NifExportExtractor.ExtractedSkinBinding skin, int vertex,
        string boneName, float weight)
    {
        var influence = Assert.Single(skin.PerVertexInfluences[vertex], x => skin.BoneNames[x.BoneIdx] == boneName);
        Assert.Equal(weight, influence.Weight);
    }
}

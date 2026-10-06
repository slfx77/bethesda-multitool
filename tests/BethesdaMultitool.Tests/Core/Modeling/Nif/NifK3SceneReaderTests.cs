using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Complete production-reader controls against independently written legacy fields and literal expected values.</summary>
public sealed class NifK3SceneReaderTests
{
    /// <summary>Every admitted key types geometry/materials, with authored fields and occurrence-specific tangent bindings.</summary>
    [Theory]
    [InlineData(0x14000004u, 10u)]
    [InlineData(0x14000004u, 11u)]
    [InlineData(0x14000005u, 11u)]
    public void LegacyScenesUseFullPipelineWithoutSharingShapeTangents(uint version, uint user)
    {
        var bytes = NifK3SceneFixtures.Build(version, user);
        Assert.Equal(ModelProbeKind.Supported, Probe(bytes).Kind);
        var result = Read(bytes);
        var document = result.Document;
        Assert.Equal(new[] { "Root", "First", "Second" }, document.Nodes.Select(static node => node.Name));
        Assert.Equal(2, document.Meshes.Count);
        var first = Assert.Single(document.Meshes[0].Primitives);
        var second = Assert.Single(document.Meshes[1].Primitives);
        Assert.Equal(new[] { 0, 1, 2 }, first.Indices);
        Assert.Equal(new Vector3(2, 0, 0), first.Vertices[1].Position);
        Assert.Equal(Vector3.UnitZ, first.Vertices[1].Normal);
        Assert.Equal(0, first.MaterialIndex);
        Assert.Equal(0, second.MaterialIndex);
        var source = Assert.Single(document.Materials).Source!;
        Assert.Equal(new Vector4(0.6f, 0.7f, 0.8f, 1), source.BaseColor);
        Assert.Equal(new Vector3(0.2f, 0.3f, 0.4f), source.AmbientColor);
        Assert.Equal(17f, source.Glossiness);
        Assert.Equal(1, Assert.Single(source.Layers).Binding.TextureCoordinateSet);
        if (user == 11)
        {
            Assert.Equal(new Vector4(2, 0, 0, -1), first.Tangents!.Values[0]);
            Assert.Equal(new Vector4(-3, 0, 0, 1), second.Tangents!.Values[0]);
            Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:7").Kind);
        }
        else
        {
            Assert.Null(first.Tangents);
            Assert.Null(second.Tangents);
            Assert.Contains(document.Diagnostics, static diagnostic =>
                diagnostic.Code == NifModelBinaryTangentReader.NativeOnlyDiagnostic);
        }

        Assert.DoesNotContain(document.Diagnostics, static diagnostic =>
            diagnostic.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic);
        Assert.Equal(0, result.Coverage.DroppedCount);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>Wrong names and duplicate direct attachments cannot silently select a plausible tangent stream.</summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void AttachmentIdentityAndUniquenessAreRequired(bool duplicate, bool wrongName)
    {
        var document = Read(NifK3SceneFixtures.Build(duplicateAttachment: duplicate, wrongName: wrongName)).Document;
        Assert.Null(Assert.Single(document.Meshes[0].Primitives).Tangents);
        Assert.Equal(new Vector4(-3, 0, 0, 1), Assert.Single(document.Meshes[1].Primitives).Tangents!.Values[0]);
    }

    /// <summary>The same normal occurrence supplies both layers only with positive ordinary RGBA evidence.</summary>
    [Theory]
    [InlineData("DXT5", "Ordinary", true)]
    [InlineData("DXT1", "Ordinary", false)]
    [InlineData("ATI2", "Ordinary", false)]
    [InlineData("DXT5", "skin", false)]
    public void CompanionBindingKeepsUvSamplerOriginAndConditionalAlpha(string format, string name, bool specular)
    {
        var normalBytes = SyntheticDds.FourCc(format, 4, 4, new byte[format == "DXT1" ? 8 : 16]);
        var document = ReadTextures(NifK3SceneFixtures.Build(materialName: name),
            ("textures/a_n.dds", normalBytes));
        var material = Assert.Single(document.Materials).Source!;
        var baseLayer = Assert.Single(material.Layers, static layer => layer.Role == SceneTextureLayerRole.BaseColor);
        var normal = Assert.Single(material.Layers, static layer => layer.Role == SceneTextureLayerRole.Normal);
        Assert.Equal(baseLayer.Binding.SamplerIndex, normal.Binding.SamplerIndex);
        Assert.Equal(1, normal.Binding.TextureCoordinateSet);
        Assert.Equal(baseLayer.Binding.Transform, normal.Binding.Transform);
        var image = document.Images[normal.Binding.ImageIndex].Source!;
        Assert.Equal(SceneImageOrigin.PlatformCompanion, image.Origin);
        Assert.Equal(normalBytes, image.Original!.CopyContent());
        Assert.Equal(specular, material.Layers.Any(static layer => layer.Role == SceneTextureLayerRole.Specular));
        Assert.Contains("engine convention", document.NativeStates.Single(row =>
            row.Kind == NifModelMaterialReader.MaterialKind).PayloadJson, StringComparison.Ordinal);
        SceneValidation.ValidateStructure(document);
    }

    /// <summary>Equal diffuse contents must not alias differently named normal siblings.</summary>
    [Fact]
    public void DiffuseContentDedupDoesNotChangeTheAuthoredCompanionPath()
    {
        var diffuse = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var firstNormal = SyntheticDds.FourCc("DXT5", 4, 4, new byte[16]);
        var secondBlock = new byte[16];
        secondBlock[0] = 127;
        var secondNormal = SyntheticDds.FourCc("DXT5", 4, 4, secondBlock);
        var document = ReadTextures(NifK3SceneFixtures.Build(twoTextures: true),
            ("textures/a.dds", diffuse), ("textures/b.dds", diffuse),
            ("textures/a_n.dds", firstNormal), ("textures/b_n.dds", secondNormal));
        Assert.Equal(3, document.Images.Count);
        var first = document.Materials[0].Source!.Layers;
        var second = document.Materials[1].Source!.Layers;
        Assert.Equal(first[0].Binding.ImageIndex, second[0].Binding.ImageIndex);
        var firstBinding = Assert.Single(first, static layer => layer.Role == SceneTextureLayerRole.Normal).Binding;
        var secondBinding = Assert.Single(second, static layer => layer.Role == SceneTextureLayerRole.Normal).Binding;
        Assert.NotEqual(firstBinding.ImageIndex, secondBinding.ImageIndex);
        Assert.Equal(firstNormal, document.Images[firstBinding.ImageIndex].Source!.Original!.CopyContent());
        Assert.Equal(secondNormal, document.Images[secondBinding.ImageIndex].Source!.Original!.CopyContent());
    }

    /// <summary>A missing companion adds no fake image; an explicit Fallout game suppresses the Oblivion convention.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoCompanionBindingWithoutEligibleResolution(bool explicitFallout)
    {
        var files = explicitFallout
            ? new[] { ("textures/a_n.dds", SyntheticDds.FourCc("DXT5", 4, 4, new byte[16])) }
            : Array.Empty<(string, byte[])>();
        var companions = Companions(files);
        try
        {
            var options = explicitFallout
                ? new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" }
                : null;
            var document = ReadWith(NifK3SceneFixtures.Build(), companions.ResolveAsync, options: options).Document;
            Assert.Single(document.Images);
            Assert.Equal(SceneTextureLayerRole.BaseColor, Assert.Single(Assert.Single(document.Materials).Source!.Layers).Role);
        }
        finally
        {
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static ModelDocument ReadTextures(byte[] bytes, params (string Path, byte[] Bytes)[] files)
    {
        return NifModelTextureSourceTests.ReadTextures(bytes, ModelReadPurpose.Inspection, null, files).Document;
    }
}

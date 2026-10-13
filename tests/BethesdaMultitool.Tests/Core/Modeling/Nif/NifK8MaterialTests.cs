using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K8 materials at the NetImmerse 4.0.0.2 key (Morrowind): the NiMaterialProperty and
///     NiTexturingProperty of a 4.0.0.2 shape, the .dds spelling of an authored .tga name, the depth function 4.0.0.2 does
///     not store, specular under NiSpecularProperty, the alpha and vertex-color properties. Expected values are the
///     fixture's literal fields (<see cref="NifK8MorrowindFixtures" />).
/// </summary>
public sealed class NifK8MaterialTests
{
    /// <summary>The block index of the first optional property in <see cref="NifK8MorrowindFixtures.Scene" />.</summary>
    private const int FirstOptionalBlock = 6;

    /// <summary>
    ///     The NiMaterialProperty's colors and glossiness and the texturing property's base map: the authored name, the
    ///     sampler from Clamp Mode 3 (WRAP_S_WRAP_T) and Filter Mode 2 (FILTER_TRILERP), UV set 0. Control: a Dark map on
    ///     UV set 1 binds set 1 as a Dark layer, so the set is read per map.
    /// </summary>
    [Fact]
    public void MaterialAndBaseMapReadFromTheLegacyProperties()
    {
        var document = Read(NifK8MorrowindFixtures.Scene()).Document;
        SceneValidation.ValidateStructure(document);
        var material = MaterialOf(document);
        var source = material.Source!;
        Assert.Equal(new Vector4(0.6f, 0.7f, 0.8f, 1f), source.BaseColor);
        Assert.Equal(new Vector3(0.2f, 0.3f, 0.4f), source.AmbientColor);
        Assert.Equal(17f, source.Glossiness);
        var baseLayer = Assert.Single(source.Layers);
        Assert.Equal(SceneTextureLayerRole.BaseColor, baseLayer.Role);
        Assert.Equal(0, baseLayer.Binding.TextureCoordinateSet);
        Assert.Equal(NifK8MorrowindFixtures.BaseTextureName, ImageOf(document, baseLayer).Name);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
            SceneTextureFilter.LinearMipmapLinear, SceneTextureFilter.Linear), document.Samplers[baseLayer.Binding.SamplerIndex]);

        var dark = MaterialOf(Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { UvSets = 2, DarkMap = true }))
            .Document).Source!.Layers;
        Assert.Equal(2, dark.Count);
        Assert.Equal(SceneTextureLayerRole.Dark, dark[1].Role);
        Assert.Equal(1, dark[1].Binding.TextureCoordinateSet);
    }

    /// <summary>
    ///     A stored .tga name with no such texture resolves to the .dds the archives hold, keeps its authored name and
    ///     records the spelling (Assumed, BMT's renderer rule). Control: with no texture at all the image is missing and
    ///     its reason names the .dds spelling that was tried.
    /// </summary>
    [Fact]
    public void AuthoredTgaNameResolvesThroughItsDdsSpelling()
    {
        var dds = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var resolved = NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene(),
            (@"textures\tx_k8_base.dds", dds)).Document;
        var image = Assert.Single(resolved.Images);
        Assert.Equal(NifK8MorrowindFixtures.BaseTextureName, image.Name);
        Assert.Null(image.Source!.MissingReason);
        Assert.Equal("textures/tx_k8_base.dds", image.Source.Location!.AssetReference!.Path);
        Assert.Contains("\"ddsSpelling\":\"Tx_k8_base.dds\"", Rows(resolved, NifModelTextureSource.TextureKind)
            .Single().PayloadJson, StringComparison.Ordinal);

        var missing = Assert.Single(NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene()).Document
            .Images);
        Assert.Contains(".dds spelling 'Tx_k8_base.dds'", missing.Source!.MissingReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Before 4.1.0.12 an NiZBufferProperty stores Flags alone: test and write come from bits 0 and 1 and the function,
    ///     which the stream does not carry, is LessEqual (Assumed). Control: the same block read as a later version would
    ///     be, its function taken from Flags bits 2-4, gives ALWAYS (0).
    /// </summary>
    [Fact]
    public void ZBufferFunctionIsNotStoredBefore41012()
    {
        var bytes = NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { ZBufferFlags = 3 });
        var depth = MaterialOf(Read(bytes).Document).RenderState!.Depth!;
        Assert.True(depth.Test);
        Assert.True(depth.Write);
        Assert.Equal(SceneCompareFunction.LessEqual, depth.Compare);

        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var block = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes)
            .Decode(FirstOptionalBlock, NifDecodeMode.Strict);
        Assert.Equal("NiZBufferProperty", block.Type);
        var legacy = NifZBufferPropertyView.Read(block, info.BinaryVersion);
        Assert.False(legacy.IsFunctionStored);
        Assert.Equal(NifZBufferPropertyView.DefaultFunction, legacy.TestFunction);
        Assert.Equal(0, NifZBufferPropertyView.Read(block).TestFunction);
    }

    /// <summary>
    ///     A 4.0.0.2 shape with no NiSpecularProperty draws no highlight although its material stores a Specular color:
    ///     the specular factor is 0 (Assumed). Control: an NiSpecularProperty with Flags bit 0 set leaves the factor
    ///     undeclared, and one with the bit clear gives 0 again.
    /// </summary>
    [Theory]
    [InlineData(null, 0f)]
    [InlineData((ushort)1, null)]
    [InlineData((ushort)0, 0f)]
    public void SpecularNeedsAnEnabledSpecularProperty(ushort? flags, float? factor)
    {
        var source = MaterialOf(Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { SpecularFlags = flags }))
            .Document).Source!;
        Assert.Equal(new Vector3(0.5f, 0.5f, 0.5f), source.SpecularColor);
        Assert.Equal(factor, source.SpecularFactor);
    }

    /// <summary>
    ///     NiAlphaProperty Flags 4845 (blend SrcAlpha/InvSrcAlpha, test GREATER) and Threshold 128 give the blend and the
    ///     test against 128/255, as at the later keys. Control: without the property neither is declared.
    /// </summary>
    [Fact]
    public void AlphaPropertyGivesBlendAndTest()
    {
        var state = MaterialOf(Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            AlphaFlags = 4845, AlphaThreshold = 128
        })).Document).RenderState!;
        Assert.NotNull(state.Blend);
        var test = state.AlphaTest!;
        Assert.Equal(SceneCompareFunction.Greater, test.Compare);
        Assert.Equal(128 / 255.0, test.Reference);
        Assert.True(test.Enabled);

        var control = MaterialOf(Read(NifK8MorrowindFixtures.Scene()).Document).RenderState;
        Assert.Null(control?.Blend);
        Assert.Null(control?.AlphaTest);
    }

    /// <summary>
    ///     A 4.0.0.2 NiVertexColorProperty stores Vertex Mode and Lighting Mode as fields, not Flags bits: mode 2 feeds
    ///     ambient and diffuse with lighting E_A_D. Control: Vertex Mode 1 feeds emission, though the Flags are 0 in both.
    /// </summary>
    [Theory]
    [InlineData(2u, SceneVertexColorSource.AmbientDiffuse)]
    [InlineData(1u, SceneVertexColorSource.Emissive)]
    public void VertexColorModesAreFields(uint vertexMode, SceneVertexColorSource expected)
    {
        var use = MaterialOf(Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            VertexColor = (0, vertexMode, 1)
        })).Document).RenderState!.VertexColorUse!;
        Assert.Equal(expected, use.Source);
        Assert.Equal(SceneVertexLightingMode.EmissiveAmbientDiffuse, use.Lighting);
    }
}

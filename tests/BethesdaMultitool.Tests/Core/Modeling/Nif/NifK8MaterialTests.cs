using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K8 materials at the NetImmerse 4.0.0.2 key (Morrowind), with the rules MW-K8 read from Morrowind.exe:
///     the NiMaterialProperty and NiTexturingProperty of a 4.0.0.2 shape, the .dds spelling of an authored .tga name
///     (tried first, .tga and .bmp only), the depth function 4.0.0.2 does not store and the Flags bits that decide the
///     compare and the write, specular never enabled, the alpha property, and the vertex-color routes (with the world
///     root's when the file has none). Expected values are the fixture's literal fields
///     (<see cref="NifK8MorrowindFixtures" />) and the engine rules of docs/formats/morrowind-fixed-function-20261028.md.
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
    ///     A stored .tga name resolves to the .dds the archives hold, keeps its authored name and records the spelling
    ///     (MW-K8 R4). Control: with no texture at all the image is missing and its reason names the .dds spelling that
    ///     was tried.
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
    ///     Before 4.1.0.12 an NiZBufferProperty stores Flags alone and the function, which the stream does not carry, is
    ///     the creator's TestFunc 3, LessEqual (Read, MW-K8 R1). Control: the same block read as a later version would be,
    ///     its function taken from Flags bits 2-4, gives ALWAYS (0).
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
    ///     MW-K8 R1: Flags bit 1 is the write and bit 0 selects the compare, LessEqual while set and Always while clear;
    ///     the depth test itself is never switched off by the property (ZENABLE never comes from it). Near misses: "bit 0
    ///     enables the test" would give Test false for Flags 0 and 2, and the compare is never Less.
    /// </summary>
    [Theory]
    [InlineData((ushort)0, false, SceneCompareFunction.Always)]
    [InlineData((ushort)1, false, SceneCompareFunction.LessEqual)]
    [InlineData((ushort)2, true, SceneCompareFunction.Always)]
    [InlineData((ushort)3, true, SceneCompareFunction.LessEqual)]
    public void ZBufferFlagsGiveWriteAndCompare(ushort flags, bool write, SceneCompareFunction compare)
    {
        var document = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { ZBufferFlags = flags })).Document;
        var material = MaterialOf(document);
        var depth = material.RenderState!.Depth!;
        Assert.True(depth.Test);
        Assert.Equal(write, depth.Write);
        Assert.Equal(compare, depth.Compare);
        Assert.NotEqual(SceneCompareFunction.Less, depth.Compare);
        var rules = Rules(MaterialRow(material, document));
        Assert.Contains(NifZBufferPropertyView.UnstoredFunctionRule, rules);
        Assert.Equal((flags & 1) == 0, rules.Contains(NifZBufferPropertyView.Tes3TestOffRule));
    }

    /// <summary>
    ///     MW-K8 R3: no 4.0.0.2 shape draws specular, whatever NiSpecularProperty says; the stored Specular color is kept
    ///     with a factor of 0, and an NiSpecularProperty stays typed with its flags and specularEnabled false. Near miss:
    ///     the cut-2 K8 rule enabled specular under Flags 1 and left the factor undeclared; here Flags 1 gives 0 too.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData((ushort)1)]
    [InlineData((ushort)0)]
    public void SpecularIsNeverEnabled(ushort? flags)
    {
        var document = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { SpecularFlags = flags })).Document;
        var material = MaterialOf(document);
        Assert.Equal(new Vector3(0.5f, 0.5f, 0.5f), material.Source!.SpecularColor);
        Assert.Equal(0f, material.Source.SpecularFactor);
        var row = MaterialRow(material, document);
        Assert.Contains(NifModelMaterialReader.MorrowindSpecularRule, Rules(row));
        if (flags is { } stored)
        {
            var specular = row["specular"]!.AsObject();
            Assert.Equal((ulong)stored, specular["flags"]!.GetValue<ulong>());
            Assert.False(specular["specularEnabled"]!.GetValue<bool>());
        }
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
    ///     A 4.0.0.2 NiVertexColorProperty stores Vertex Mode and Lighting Mode as fields, not Flags bits (the Flags are
    ///     0 in every row), and each retail pair routes as Morrowind.exe's apply does (MW-K8 R2): (0, 1) ignores the
    ///     vertex colors and their alpha, (1, 0) is emissive and unlit with the alpha as opacity, (2, 1) feeds ambient and
    ///     diffuse, lit, with the alpha. Near miss: the cut-2 K8 mapping left (1, 0)'s alpha out of the opacity.
    /// </summary>
    [Theory]
    [InlineData(0u, 1u, SceneVertexColorSource.Ignore, SceneVertexLightingMode.EmissiveAmbientDiffuse, false)]
    [InlineData(1u, 0u, SceneVertexColorSource.Emissive, SceneVertexLightingMode.Emissive, true)]
    [InlineData(2u, 1u, SceneVertexColorSource.AmbientDiffuse, SceneVertexLightingMode.EmissiveAmbientDiffuse, true)]
    [InlineData(1u, 1u, SceneVertexColorSource.Emissive, SceneVertexLightingMode.EmissiveAmbientDiffuse, false)]
    public void VertexColorModesAreFields(uint vertexMode, uint lightingMode, SceneVertexColorSource source,
        SceneVertexLightingMode lighting, bool alpha)
    {
        var document = Read(NifK8MorrowindFixtures.Scene(new NifK8SceneOptions
        {
            VertexColor = (0, vertexMode, lightingMode)
        })).Document;
        var material = MaterialOf(document);
        var use = material.RenderState!.VertexColorUse!;
        Assert.Equal(source, use.Source);
        Assert.Equal(lighting, use.Lighting);
        Assert.Equal(alpha, use.UseAlphaForOpacity);
        var retail = (vertexMode, lightingMode) is (0, 1) or (1, 0) or (2, 1);
        Assert.Contains(retail
                ? NifModelMaterialReader.MorrowindVertexColorRule
                : NifModelMaterialReader.MorrowindUnexercisedVertexColorRule,
            Rules(MaterialRow(material, document)));
    }

    /// <summary>
    ///     Without an NiVertexColorProperty a 4.0.0.2 shape takes the game's world-root property (Vertex Mode 2, Lighting
    ///     Mode 1; design D-1, Inferred), declared explicitly, with the assumption naming 0x417880. Near miss: the
    ///     NiPropertyState default (0, 1) would ignore the vertex colors (Ignore), which is not what is declared.
    /// </summary>
    [Fact]
    public void NoVertexColorPropertyInheritsTheWorldRoot()
    {
        var document = Read(NifK8MorrowindFixtures.Scene()).Document;
        var material = MaterialOf(document);
        var use = material.RenderState!.VertexColorUse!;
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, use.Source);
        Assert.NotEqual(SceneVertexColorSource.Ignore, use.Source);
        Assert.Equal(SceneVertexLightingMode.EmissiveAmbientDiffuse, use.Lighting);
        Assert.True(use.UseAlphaForOpacity);
        Assert.Contains(NifModelMaterialReader.MorrowindWorldVertexColorRule, Rules(MaterialRow(material, document)));
        Assert.Contains("0x417880", NifModelMaterialReader.MorrowindWorldVertexColorRule, StringComparison.Ordinal);
    }

    /// <summary>
    ///     MW-K8 R4: a .tga name is looked up by its .dds spelling first. With both textures\tx_k8_base.tga and
    ///     textures\tx_k8_base.dds present the .dds resolves; the stored-first near miss would bind the .tga. Control:
    ///     with only the .tga present the stored name still resolves after the .dds miss.
    /// </summary>
    [Fact]
    public void DdsSpellingIsTriedFirst()
    {
        var dds = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var tga = SyntheticDds.Dxt1Single(SyntheticDds.TransparentDxt1Block);
        var both = Assert.Single(NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene(),
            (@"textures\tx_k8_base.tga", tga), (@"textures\tx_k8_base.dds", dds)).Document.Images);
        Assert.Equal("textures/tx_k8_base.dds", both.Source!.Location!.AssetReference!.Path);

        var stored = Assert.Single(NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene(),
            (@"textures\tx_k8_base.tga", tga)).Document.Images);
        Assert.Null(stored.Source!.MissingReason);
        Assert.Equal("textures/tx_k8_base.tga", stored.Source.Location!.AssetReference!.Path);
    }

    /// <summary>
    ///     MW-K8 R4: only .tga and .bmp names take the .dds spelling. A texture named Tx_Crystal_02.nif (eight retail
    ///     names have a .nif extension) with textures\tx_crystal_02.dds present stays missing, its reason naming the rule;
    ///     the cut-2 K8 any-extension rule resolved it (the near miss: that rule's swap of the name is asserted true).
    ///     Control: Tx_Crystal_02.BMP resolves through the same .dds.
    /// </summary>
    [Fact]
    public void OnlyTgaAndBmpSwap()
    {
        var dds = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var missing = Assert.Single(NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene(
            new NifK8SceneOptions { TextureName = "Tx_Crystal_02.nif" }), (@"textures\tx_crystal_02.dds", dds))
            .Document.Images);
        Assert.NotNull(missing.Source!.MissingReason);
        Assert.Contains("Morrowind swaps .tga and .bmp", missing.Source.MissingReason, StringComparison.Ordinal);
        Assert.True(NifTexturePathUtility.TrySwapToDdsExtension("Tx_Crystal_02.nif", out _));

        var bmp = Assert.Single(NifModelTextureSourceTests.ReadTextures(NifK8MorrowindFixtures.Scene(
            new NifK8SceneOptions { TextureName = "Tx_Crystal_02.BMP" }), (@"textures\tx_crystal_02.dds", dds))
            .Document.Images);
        Assert.Null(bmp.Source!.MissingReason);
        Assert.Equal("textures/tx_crystal_02.dds", bmp.Source.Location!.AssetReference!.Path);
    }

    /// <summary>The material's bmt.nif.material row payload.</summary>
    private static JsonObject MaterialRow(SceneMaterial material, ModelDocument document)
    {
        var index = document.Materials.ToList().IndexOf(material);
        var row = Assert.Single(Rows(document, NifModelMaterialReader.MaterialKind),
            candidate => candidate.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }

    /// <summary>The row's assumptions and reverse-engineered rules, as stored.</summary>
    private static List<string> Rules(JsonObject row)
    {
        var rules = new List<string>();
        foreach (var name in new[] { "assumptions", "reverseEngineered" })
        {
            if (row[name] is JsonArray array)
            {
                rules.AddRange(array.Select(static value => value!.GetValue<string>()));
            }
        }

        return rules;
    }
}

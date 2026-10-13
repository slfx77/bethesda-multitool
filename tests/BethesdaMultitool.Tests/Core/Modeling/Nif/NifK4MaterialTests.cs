using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K4 through the real reader: the Skyrim LE geometry's Shader Property and Alpha Property links become
///     its material, BSLightingShaderProperty and BSEffectShaderProperty are typed by the shader-type and flag rules of
///     <see cref="NifSkyrimShaderMaterial" />, and every stored feature without a Shared carrier is a reported row, never
///     dropped. Fixtures are hand-laid from nif.xml (<see cref="NifK4SkyrimFixtures" />); every test names its control.
/// </summary>
public sealed class NifK4MaterialTests
{
    private const uint ModelSpaceNormals = 1u << 12;
    private const uint Refraction = 1u << 15;
    private const uint VertexAlpha = 1u << 3;
    private const uint ZBufferWrite = 1u << 0;
    private const uint DoubleSided = 1u << 4;
    private const uint VertexColors = 1u << 5;
    private const uint RimLighting = 1u << 26;
    private const uint PaletteColor = 1u << 4;
    private const uint SoftEffect = 1u << 30;
    private const uint EffectLighting = 1u << 30;
    private const uint HairTintFlag = 1u << 18;
    private const uint MultiLayerParallaxFlag = 1u << 24;

    /// <summary>
    ///     The default lighting shader binds slot 0 as base color, slot 1 as the green-down normal map and, with SLSF1
    ///     Specular, the normal map's alpha as specular; it declares the stored Specular Color and Strength, Glossiness,
    ///     Emissive Color and Multiple (Own_Emit) and depth from the flags. Control: with Specular clear there is no
    ///     specular layer and no specular color, factor or glossiness (cut-2 package K4b: TESV.exe reads Glossiness
    ///     only under the Spc technique bit).
    /// </summary>
    [Fact]
    public void DefaultLightingShaderBindsBaseNormalAndGloss()
    {
        var document = Read(NifK4SkyrimFixtures.Scene()).Document;
        var material = MaterialOf(document);
        var source = material.Source!;
        Assert.Equal([SceneTextureLayerRole.BaseColor, SceneTextureLayerRole.Normal, SceneTextureLayerRole.Specular],
            material.Layers.Select(layer => layer.Role));
        Assert.Equal(NifK4SkyrimFixtures.BasePath, ImageOf(document, material.Layers[0]).Name);
        Assert.Equal(NifK4SkyrimFixtures.NormalPath, ImageOf(document, material.Layers[1]).Name);
        Assert.Equal(material.Layers[1].Binding, material.Layers[2].Binding);
        Assert.Equal(Vector4.One, source.BaseColor);
        Assert.Equal(new Vector3(0.5f, 0.25f, 1f), source.SpecularColor);
        Assert.Equal(2.5f, source.SpecularFactor);
        Assert.Equal(40f, source.Glossiness);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.5f), source.EmissiveColor);
        Assert.Equal(1.5f, source.EmissiveMultiplier);
        Assert.Equal(SceneNormalGreen.Down, source.NormalGreen!.Green);
        Assert.False(source.Unlit);
        var depth = material.RenderState!.Depth!;
        Assert.True(depth.Test);
        Assert.True(depth.Write);
        Assert.Equal(SceneCompareFunction.LessEqual, depth.Compare);
        Assert.Null(material.RenderState.Cull);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { Flags1 = 0x8040_0000 })).Document);
        Assert.Equal([SceneTextureLayerRole.BaseColor, SceneTextureLayerRole.Normal],
            control.Layers.Select(layer => layer.Role));
        Assert.Null(control.Source!.SpecularColor);
        Assert.Null(control.Source.SpecularFactor);
        Assert.Null(control.Source.Glossiness);
    }

    /// <summary>
    ///     Slots 2 to 7 bind only under their shader type and the technique the flags select; every other filled slot is
    ///     an omitted layer with its reason. The rows pair each binding with controls that differ in the type alone or the
    ///     flag alone, so a mapping by slot number or by flag alone fails a row. The type-16 rows are an unskinned eye:
    ///     TESV.exe's MakeValidForRendering clears Eye_Environment_Mapping on a geometry with no skin instance, so neither
    ///     slot is sampled (cut-2 package K4b; the skinned eye binds both, see
    ///     <see cref="NifK4bShaderSemanticsTests.EyeEnvironmentNeedsASkinnedGeometry" />).
    /// </summary>
    [Theory]
    [InlineData(2u, 0x8040_0001u, 0x41u, 0f, 0, 2, "Glow")]
    [InlineData(0u, 0x8040_0001u, 0x41u, 0f, 0, 2, "")]
    [InlineData(2u, 0x8040_0001u, 0x01u, 0f, 0, 2, "")]
    [InlineData(3u, 0x8040_0801u, 0x01u, 0f, 0, 3, "Parallax")]
    [InlineData(0u, 0x8040_0801u, 0x01u, 0f, 0, 3, "")]
    [InlineData(7u, 0x9040_0001u, 0x01u, 4f, 2, 3, "")]
    [InlineData(1u, 0x8040_0081u, 0x01u, 0.625f, 1, 4, "Environment")]
    [InlineData(1u, 0x8040_0081u, 0x01u, 0.625f, 1, 5, "EnvironmentMask")]
    [InlineData(1u, 0x8040_0001u, 0x01u, 0.625f, 1, 4, "")]
    [InlineData(0u, 0x8040_0081u, 0x01u, 0f, 0, 4, "")]
    [InlineData(16u, 0x8042_0001u, 0x01u, 1.25f, 7, 4, "")]
    [InlineData(16u, 0x8042_0001u, 0x01u, 1.25f, 7, 5, "")]
    [InlineData(4u, 0x8040_0401u, 0x01u, 0f, 0, 2, "")]
    [InlineData(4u, 0x8040_0401u, 0x01u, 0f, 0, 6, "")]
    [InlineData(11u, 0x8040_0001u, 0x01u, 5f, 5, 6, "")]
    [InlineData(0u, 0x8040_0001u, 0x0800_0001u, 0f, 0, 7, "")]
    public void ShaderTypeAndFlagsDecideTheSlotRole(uint shaderType, uint flags1, uint flags2, float firstTypeField,
        int typeFieldCount, int slot, string role)
    {
        var path = $@"textures\k4\slot{slot}.dds";
        var slots = new NifK4Lighting().Slots.ToArray();
        slots[slot] = path;
        var typeFields = new float[typeFieldCount];
        if (typeFieldCount > 0)
        {
            typeFields[0] = firstTypeField;
        }

        var result = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = shaderType, Flags1 = flags1, Flags2 = flags2, TypeFields = typeFields, Slots = slots
        }));
        SceneValidation.ValidateStructure(result.Document);
        var material = MaterialOf(result.Document);
        var bound = material.Layers.Where(layer => ImageOf(result.Document, layer).Name == path).ToList();
        var omitted = MaterialPayload(result.Document, material)["omittedLayers"]!.AsArray()
            .Select(row => row!["source"]!.GetValue<string>()).ToList();
        if (role.Length == 0)
        {
            Assert.Empty(bound);
            Assert.Contains($"texture set slot {slot}", omitted);
            return;
        }

        var layer = Assert.Single(bound);
        Assert.Equal(Enum.Parse<SceneTextureLayerRole>(role), layer.Role);
        Assert.DoesNotContain($"texture set slot {slot}", omitted);
        if (layer.Role == SceneTextureLayerRole.Environment)
        {
            Assert.Equal(new Vector4(firstTypeField), layer.Constant);
        }
    }

    /// <summary>
    ///     SLSF1 bit 12 Model_Space_Normals makes slot 1 a model-space map, which Shared cannot declare, so it is omitted
    ///     with its reason, and slot 7 becomes the specular map read through its red channel. Control: the same texture set
    ///     without the flag binds slot 1 as the tangent-space normal map with its alpha as specular, and slot 7 is omitted.
    /// </summary>
    [Fact]
    public void ModelSpaceNormalsOmitTheNormalAndBindSlotSevenAsSpecular()
    {
        const string modelSpace = @"textures\k4\base_msn.dds";
        const string specular = @"textures\k4\base_s.dds";
        string[] slots = [NifK4SkyrimFixtures.BasePath, modelSpace, "", "", "", "", "", specular, ""];
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | ModelSpaceNormals, Slots = slots
        })).Document;
        var material = MaterialOf(document);
        Assert.Equal([SceneTextureLayerRole.BaseColor, SceneTextureLayerRole.Specular],
            material.Layers.Select(layer => layer.Role));
        Assert.Equal(specular, ImageOf(document, material.Layers[1]).Name);
        Assert.Equal(new SceneTextureSwizzle(SceneTextureChannel.Red, SceneTextureChannel.Green, SceneTextureChannel.Blue,
            SceneTextureChannel.Red), material.Layers[1].Swizzle);
        Assert.Null(material.Source!.NormalGreen);
        var omitted = Assert.Single(MaterialPayload(document, material)["omittedLayers"]!.AsArray());
        Assert.Equal("texture set slot 1", omitted!["source"]!.GetValue<string>());
        Assert.Contains("model-space", omitted["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var tangent = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { Slots = slots })).Document;
        var control = MaterialOf(tangent);
        Assert.Equal([SceneTextureLayerRole.BaseColor, SceneTextureLayerRole.Normal, SceneTextureLayerRole.Specular],
            control.Layers.Select(layer => layer.Role));
        Assert.Equal(modelSpace, ImageOf(tangent, control.Layers[2]).Name);
        Assert.Equal(SceneTextureSwizzle.Identity, control.Layers[2].Swizzle);
        Assert.Contains(MaterialPayload(tangent, control)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 7");
    }

    /// <summary>
    ///     UV Offset and UV Scale become one texture transform on every layer (uv * scale + offset). Control: the identity
    ///     pair declares no transform.
    /// </summary>
    [Fact]
    public void UvOffsetAndScaleBecomeOneTransform()
    {
        var material = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            UvOffset = (0.25f, -0.5f), UvScale = (2f, 4f)
        })).Document);
        var expected = new SceneTextureTransform(new Vector2(0.25f, -0.5f), new Vector2(2f, 4f));
        Assert.All(material.Layers, layer => Assert.Equal(expected, layer.Binding.Transform));
        Assert.NotEmpty(material.Layers);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene()).Document);
        Assert.All(control.Layers, layer => Assert.Null(layer.Binding.Transform));
    }

    /// <summary>
    ///     SLSF2 bit 4 Double_Sided declares that no face is culled; SLSF2 bit 5 routes vertex colors to ambient and diffuse
    ///     and makes vertex alpha opacity (cut-2 package K4b: SLSF1 bit 3 is never read; see
    ///     <see cref="NifK4bShaderSemanticsTests" />). Control: with the bits clear, culling stays undeclared, colors are
    ///     ignored and vertex alpha is not opacity.
    /// </summary>
    [Fact]
    public void FlagsDeclareCullingAndVertexColors()
    {
        var material = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | VertexAlpha,
            Flags2 = ZBufferWrite | DoubleSided | VertexColors
        }, colors: true)).Document);
        Assert.Equal(SceneCullMode.None, material.RenderState!.Cull);
        Assert.True(material.DoubleSided);
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, material.RenderState.VertexColorUse!.Source);
        Assert.True(material.RenderState.VertexColorUse.UseAlphaForOpacity);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(colors: true)).Document);
        Assert.Null(control.RenderState!.Cull);
        Assert.False(control.DoubleSided);
        Assert.Equal(SceneVertexColorSource.Ignore, control.RenderState.VertexColorUse!.Source);
        Assert.False(control.RenderState.VertexColorUse.UseAlphaForOpacity);
    }

    /// <summary>
    ///     The geometry's Alpha Property link is its alpha slot: blending and the alpha test come from it, and the block is
    ///     Typed. Control: a geometry with a null Alpha Property link declares neither.
    /// </summary>
    [Fact]
    public void AlphaPropertyLinkTypesBlendAndTest()
    {
        var flags = NifTestBlockLayouts.AlphaFlags(true, 6, 7, true, 4);
        var result = Read(NifK4SkyrimFixtures.Scene(alphaFlags: flags, threshold: 100));
        var material = MaterialOf(result.Document);
        Assert.True(material.RenderState!.Blend!.Enabled);
        Assert.Equal(SceneCompareFunction.Greater, material.RenderState.AlphaTest!.Compare);
        Assert.Equal(100UL, material.RenderState.AlphaTest.RawReference);
        var properties = MaterialPayload(result.Document, material)["properties"]!.AsArray();
        Assert.Contains(properties, row => row!["slot"]!.GetValue<string>() == "alpha" &&
                                           row["block"]!.GetValue<int>() == NifK4SkyrimFixtures.AlphaBlock &&
                                           row["owner"]!.GetValue<int>() == NifK4SkyrimFixtures.ShapeBlock);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK4SkyrimFixtures.AlphaBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK4SkyrimFixtures.ShaderBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK4SkyrimFixtures.TextureSetBlock));

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene()).Document);
        Assert.Null(control.RenderState!.Blend);
        Assert.Null(control.RenderState.AlphaTest);
    }

    /// <summary>
    ///     A Hair Tint shader (type 6) drawn by the Hair technique (SLSF1 18 Hair_Tint) tints its base texture by the stored
    ///     Hair Tint Color, with the stored Alpha (exact without vertex colors: VC.g is then 1). Control: the same values
    ///     under Shader Type 0 keep a white base color with that alpha.
    /// </summary>
    [Fact]
    public void HairTintBecomesTheBaseColor()
    {
        var hair = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 6, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | HairTintFlag, Alpha = 0.75f,
            TypeFields = [0.5f, 0.375f, 0.25f]
        })).Document);
        Assert.Equal(new Vector4(0.5f, 0.375f, 0.25f, 0.75f), hair.Source!.BaseColor);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { Alpha = 0.75f })).Document);
        Assert.Equal(new Vector4(1f, 1f, 1f, 0.75f), control.Source!.BaseColor);
    }

    /// <summary>
    ///     SLSF1 bit 22 Own_Emit gates the stored Emissive Color: without it TESV.exe keeps the constructor's black, so the
    ///     material declares black emission with the stored multiple (cut-2 package K4b). Control: the default fixture
    ///     sets it and declares the stored Emissive Color and Multiple.
    /// </summary>
    [Fact]
    public void OwnEmitGatesEmission()
    {
        var clear = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { Flags1 = 0x8000_0001 })).Document);
        Assert.Equal(Vector3.Zero, clear.Source!.EmissiveColor);
        Assert.Equal(1.5f, clear.Source.EmissiveMultiplier);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene()).Document);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.5f), control.Source!.EmissiveColor);
    }

    /// <summary>
    ///     A multilayer-parallax shader (the MultiLayerParallax technique, SLSF2 24) with refraction and rim lighting
    ///     reports each uncarried feature with its stored value (rim lighting with Lighting Effect 2, its pow exponent),
    ///     binds slot 4 as its environment with the Parallax Envmap Strength, omits its inner layer with the reason, and
    ///     raises one diagnostic for the shader block (cut-2 package K4b). Control: a shader without emission reports
    ///     nothing and raises no such diagnostic.
    /// </summary>
    [Fact]
    public void UncarriedFeaturesAreReportedNeverDropped()
    {
        string[] slots =
            [NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", @"textures\k4\inner_e.dds", "",
                @"textures\k4\inner.dds", "", ""];
        var result = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 11, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | Refraction,
            Flags2 = ZBufferWrite | RimLighting | MultiLayerParallaxFlag, TypeFields = [7f, 0.5f, 2f, 3f, 0.75f],
            Slots = slots
        }));
        var material = MaterialOf(result.Document);
        var payload = MaterialPayload(result.Document, material);
        var rows = payload["uncarried"]!.AsArray().ToDictionary(row => row!["field"]!.GetValue<string>(),
            row => row!["value"]);
        Assert.Equal(0.375f, rows["SLSF1 Refraction"]!.GetValue<float>());
        Assert.Equal(2f, rows["SLSF2 Rim_Lighting"]!.GetValue<float>());
        Assert.Equal(7f, rows["Parallax Inner Layer Thickness"]!.GetValue<float>());
        Assert.DoesNotContain("Parallax Envmap Strength", rows.Keys);
        var environment = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Environment);
        Assert.Equal(new Vector4(0.75f), environment.Constant);
        Assert.Equal(@"textures\k4\inner_e.dds", ImageOf(result.Document, environment).Name);
        Assert.Contains(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 6" &&
                   row["reason"]!.GetValue<string>().Contains("inner layer", StringComparison.Ordinal));

        var diagnostic = Assert.Single(result.Document.Diagnostics,
            row => row.Code == NifSkyrimShaderMaterial.UncarriedDiagnostic);
        Assert.StartsWith($"Block {NifK4SkyrimFixtures.ShaderBlock} (BSLightingShaderProperty)", DiagnosticText(diagnostic),
            StringComparison.Ordinal);

        var control = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { EmissiveColor = (0f, 0f, 0f) }));
        var controlPayload = MaterialPayload(control.Document, MaterialOf(control.Document));
        Assert.Empty(controlPayload["uncarried"]!.AsArray());
        Assert.Empty(controlPayload["approximated"]!.AsArray());
        Assert.DoesNotContain(control.Document.Diagnostics, row => row.Code == NifSkyrimShaderMaterial.UncarriedDiagnostic);
    }

    /// <summary>
    ///     The effect shader is unlit unless Effect_Lighting is set, its base color is Base Color RGB times Base Color Scale
    ///     with the stored alpha, its Source Texture is the base layer and its falloff a view-angle ramp active with
    ///     Use_Falloff. Controls: scale 1 keeps the stored color; Use_Falloff clear keeps the ramp inactive; Effect_Lighting
    ///     makes it lit, and a lighting influence below 255 is then reported.
    /// </summary>
    [Fact]
    public void EffectShaderScalesTheBaseColorAndRampsByFalloff()
    {
        var document = Read(NifK4SkyrimFixtures.EffectScene()).Document;
        var material = MaterialOf(document);
        Assert.True(material.Source!.Unlit);
        Assert.Equal(new Vector4(1f, 0.5f, 2f, 0.75f), material.Source.BaseColor);
        var layer = Assert.Single(material.Layers);
        Assert.Equal(SceneTextureLayerRole.BaseColor, layer.Role);
        Assert.Equal(NifK4Effect.SourcePath, ImageOf(document, layer).Name);
        var ramp = material.RenderState!.ViewAngleOpacity!;
        Assert.True(ramp.Enabled);
        Assert.Equal(0.875, ramp.StartCosine);
        Assert.Equal(0.25, ramp.StopCosine);
        Assert.Equal(1.0, ramp.StartOpacity);
        Assert.Equal(0.0, ramp.StopOpacity);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, ramp.Provenance);
        Assert.False(material.RenderState.Depth!.Write);
        Assert.Empty(MaterialPayload(document, material)["uncarried"]!.AsArray());

        var unscaled = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { BaseColorScale = 1f })).Document);
        Assert.Equal(new Vector4(0.5f, 0.25f, 1f, 0.75f), unscaled.Source!.BaseColor);
        var inactive = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { Flags1 = 0x8000_0000 }))
            .Document);
        Assert.False(inactive.RenderState!.ViewAngleOpacity!.Enabled);
        var litDocument = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags2 = EffectLighting, MiscParams = 0x0000_7F03
        })).Document;
        var lit = MaterialOf(litDocument);
        Assert.False(lit.Source!.Unlit);
        Assert.Contains(MaterialPayload(litDocument, lit)["uncarried"]!.AsArray(),
            row => row!["field"]!.GetValue<string>() == "Lighting Influence" && row["value"]!.GetValue<uint>() == 127);
    }

    /// <summary>
    ///     A greyscale palette (SLSF1 Greyscale_To_PaletteColor) and a soft effect are uncarried: the palette is an
    ///     omitted layer and both are reported, the soft row with its Soft Falloff Depth. Control: without the flags and
    ///     the palette path neither is reported.
    /// </summary>
    [Fact]
    public void EffectPaletteAndSoftDepthAreReported()
    {
        var document = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags1 = 0x8000_0040 | PaletteColor | SoftEffect, GreyscaleTexture = @"textures\k4\palette.dds"
        })).Document;
        var material = MaterialOf(document);
        var payload = MaterialPayload(document, material);
        Assert.Contains(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "effect Greyscale Texture");
        var fields = payload["uncarried"]!.AsArray().Select(row => row!["field"]!.GetValue<string>()).ToList();
        Assert.Contains("Greyscale_To_PaletteColor", fields);
        var soft = Assert.Single(payload["uncarried"]!.AsArray(),
            row => row!["field"]!.GetValue<string>() == "SLSF1 Soft_Effect");
        Assert.Equal(100f, soft!["value"]!.GetValue<float>());
        Assert.Equal(NifK4Effect.SourcePath, ImageOf(document, Assert.Single(material.Layers)).Name);

        var control = Read(NifK4SkyrimFixtures.EffectScene()).Document;
        var controlPayload = MaterialPayload(control, MaterialOf(control));
        Assert.Empty(controlPayload["omittedLayers"]!.AsArray());
        Assert.Empty(controlPayload["uncarried"]!.AsArray());
    }

    /// <summary>The coverage kind of one block.</summary>
    private static ModelSourceCoverageKind Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}").Kind;
    }

    /// <summary>The parsed <c>bmt.nif.material</c> row of one material.</summary>
    private static JsonObject MaterialPayload(ModelDocument document, SceneMaterial material)
    {
        var index = document.Materials.ToList().IndexOf(material);
        var row = Assert.Single(Rows(document, NifModelMaterialReader.MaterialKind), row => row.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

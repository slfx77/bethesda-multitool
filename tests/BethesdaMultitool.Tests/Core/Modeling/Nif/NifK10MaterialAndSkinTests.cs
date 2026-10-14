using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Core.Modeling.Starfield;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifK10SceneReaderTests;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K10 Starfield materials and skins. A shape's shader names a CE2 layered material that only the
///     compiled material database holds; the reader does not compose it, so every shape binds a neutral placeholder
///     keyed by the shader's Name, and the shader and NiAlphaProperty stay NativeOnly with the Name recorded. A
///     BSSkin::Instance binds its palette by name to a skeleton outside the file, so the skin stays NativeOnly and the
///     geometry is placed unskinned, its weights kept as the <c>.mesh</c> reader's attribute streams.
/// </summary>
public sealed class NifK10MaterialAndSkinTests
{
    /// <summary>
    ///     The shape binds one placeholder named by the shader's .mat Name: white, opaque, single-sided, lit,
    ///     metallic-roughness with metallic 0 and roughness 1, no texture or layer (the lone .mesh reader's surface).
    ///     The shader is NativeOnly with the material reason, and the material row records the Name, its form, the
    ///     database it would resolve in and the lookup key. Control: the lone .mesh reader binds the same surface under
    ///     its own placeholder name, so only the name and the native row say which material the shape names.
    /// </summary>
    [Fact]
    public void ShapeBindsANeutralPlaceholderNamedByTheShader()
    {
        var result = ReadQuad(NifK10StarfieldFixtures.Scene());
        var document = result.Document;
        var material = Assert.Single(document.Materials);
        Assert.Equal(NifK10StarfieldFixtures.MaterialName, material.Name);
        Assert.Equal(Vector4.One, material.BaseColor);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        Assert.False(material.DoubleSided);
        Assert.False(material.Unlit);
        Assert.Equal(SceneLightingModel.MetallicRoughness, material.LightingModel);
        Assert.Equal(0f, material.MetallicFactor);
        Assert.Equal(1f, material.RoughnessFactor);
        Assert.Null(material.Texture);
        Assert.Empty(material.Layers);
        Assert.Equal(0, PrimitiveOf(document, "Shape").MaterialIndex);
        AssertNative(result, NifK10StarfieldFixtures.ShaderBlock, NifStarfieldShaderMaterial.ShaderReason);
        Assert.Contains(document.Diagnostics, row => row.Code == NifStarfieldShaderMaterial.PlaceholderDiagnostic);

        var starfield = MaterialRow(document, 0)["starfield"]!.AsObject();
        Assert.Equal(NifK10StarfieldFixtures.MaterialName, starfield["name"]!.GetValue<string>());
        Assert.Equal("material path (.mat)", starfield["nameForm"]!.GetValue<string>());
        Assert.Equal(@"materials\k10\quad.mat", starfield["lookupKey"]!.GetValue<string>());
        Assert.Equal(NifStarfieldShaderMaterial.MaterialDatabasePath, starfield["materialDatabase"]!.GetValue<string>());
        Assert.False(starfield["composed"]!.GetValue<bool>());
        Assert.False(starfield["shaderPropertyData"]!.GetValue<bool>());

        var lone = Assert.Single(StarfieldMeshModelTestSupport.Read(NifK10StarfieldFixtures.Quad()).Document.Materials);
        Assert.Equal(StarfieldMeshModelMaterials.PlaceholderName, lone.Name);
        Assert.NotEqual(lone.Name, material.Name);
        Assert.Equal(lone.BaseColor, material.BaseColor);
        Assert.Equal(lone.RoughnessFactor, material.RoughnessFactor);
    }

    /// <summary>
    ///     Shapes whose shaders store the same Name share one placeholder even though they link different shader
    ///     blocks, and every one of those blocks is NativeOnly (the first shape's alone would leave the second
    ///     unclassified). A shader with an empty Name stores its Shader Property Data and keys its own placeholder by
    ///     block, named material1.
    /// </summary>
    [Fact]
    public void SameNameSharesOnePlaceholder()
    {
        var result = ReadQuad(NifK10StarfieldFixtures.SharedMaterialScene());
        var document = result.Document;
        Assert.Equal(2, document.Materials.Count);
        var a = PrimitiveOf(document, "A").MaterialIndex;
        Assert.Equal(a, PrimitiveOf(document, "B").MaterialIndex);
        Assert.NotEqual(a, PrimitiveOf(document, "C").MaterialIndex);
        Assert.Equal("material1", document.Materials[1].Name);
        foreach (var block in new[] { 2, 4, 6 })
        {
            AssertNative(result, block, NifStarfieldShaderMaterial.ShaderReason);
        }

        var empty = MaterialRow(document, 1);
        Assert.Equal("starfield|block=6", empty["key"]!.GetValue<string>());
        Assert.Equal("empty", empty["starfield"]!["nameForm"]!.GetValue<string>());
        Assert.True(empty["starfield"]!["shaderPropertyData"]!.GetValue<bool>());
        Assert.False(empty["starfield"]!.AsObject().ContainsKey("lookupKey"));
        Assert.Equal(2, MaterialRow(document, 0)["placements"]!["count"]!.GetValue<int>());
    }

    /// <summary>
    ///     A shader with no Name string stores its data and its placeholder is named material0; a Fallout 4 .bgsm Name
    ///     (1,679 retail shapes; no Starfield archive holds one) is named by its text with no database lookup key.
    ///     Control: the .mat Name of <see cref="ShapeBindsANeutralPlaceholderNamedByTheShader" /> carries the key.
    /// </summary>
    [Fact]
    public void OtherNameFormsTakeThePlaceholder()
    {
        var none = ReadQuad(NifK10StarfieldFixtures.Scene(shaderName: null)).Document;
        Assert.Equal("material0", Assert.Single(none.Materials).Name);
        Assert.Equal("none", MaterialRow(none, 0)["starfield"]!["nameForm"]!.GetValue<string>());
        Assert.True(MaterialRow(none, 0)["starfield"]!["shaderPropertyData"]!.GetValue<bool>());

        const string bgsm = @"Materials\K10\Quad.bgsm";
        var fallout4 = ReadQuad(NifK10StarfieldFixtures.Scene(shaderName: bgsm)).Document;
        Assert.Equal(bgsm, Assert.Single(fallout4.Materials).Name);
        var starfield = MaterialRow(fallout4, 0)["starfield"]!.AsObject();
        Assert.StartsWith("Fallout 4 material path", starfield["nameForm"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(starfield.ContainsKey("lookupKey"));
    }

    /// <summary>
    ///     A linked NiAlphaProperty is NativeOnly with the alpha reason and is not applied: the placeholder stays
    ///     opaque. Control: a shape with no alpha link records no alpha in its material row.
    /// </summary>
    [Fact]
    public void AlphaPropertyStaysNative()
    {
        var result = ReadQuad(NifK10StarfieldFixtures.Scene(alpha: true));
        AssertNative(result, NifK10StarfieldFixtures.AlphaBlock, NifStarfieldShaderMaterial.AlphaReason);
        Assert.Equal(SceneAlphaMode.Opaque, Assert.Single(result.Document.Materials).AlphaMode);
        Assert.Equal(NifK10StarfieldFixtures.AlphaBlock,
            MaterialRow(result.Document, 0)["alpha"]!["block"]!.GetValue<int>());

        Assert.False(MaterialRow(ReadQuad(NifK10StarfieldFixtures.Scene()).Document, 0).ContainsKey("alpha"));
    }

    /// <summary>
    ///     A skinned shape whose bone links are all null (20,716 of 23,209 retail instances) is placed unskinned: no
    ///     skin and no influences, the BSSkin::Instance and BoneData NativeOnly with the Starfield skin reason, and the
    ///     .mesh's two weight slots kept as the lone reader's bone and weight streams. Control: linked bones (2,403
    ///     retail instances) take the same rule (the palette binds by name, not by link), recorded with no null bones.
    /// </summary>
    [Theory]
    [InlineData(-1, 2)]
    [InlineData(0, 0)]
    public void SkinStaysNativeAndTheWeightsAreStreams(int bone, int nullBones)
    {
        var mesh = NifK10StarfieldFixtures.Quad(true);
        var result = ReadWithMeshes(NifK10StarfieldFixtures.SkinnedScene([bone, bone]),
            (NifK10StarfieldFixtures.MeshVirtualPath, mesh));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var primitive = PrimitiveOf(document, "Body");
        Assert.Null(primitive.SkinInfluences);
        Assert.Empty(document.Skins);
        AssertNative(result, NifK10StarfieldFixtures.SkinInstanceBlock, NifModelSkinReader.StarfieldSkinReason);
        AssertNative(result, NifK10StarfieldFixtures.BoneDataBlock, NifModelSkinReader.StarfieldSkinReason);
        Assert.Contains(document.Diagnostics, row => row.Code == NifModelSkinReader.NotTypedDiagnostic);

        var lone = StarfieldMeshModelTestSupport.Primary(StarfieldMeshModelTestSupport.Read(mesh).Document);
        foreach (var name in new[] { "starfield.bone.0", "starfield.weight.0", "starfield.bone.1", "starfield.weight.1" })
        {
            Assert.Equal(StarfieldMeshModelTestSupport.Stream(lone, name).CopyContent(),
                StarfieldMeshModelTestSupport.Stream(primitive, name).CopyContent());
        }

        var skin = PayloadOf(document, primitive)["skin"]!.AsObject();
        Assert.False(skin["typed"]!.GetValue<bool>());
        Assert.Equal(2, skin["starfield"]!["bones"]!.GetValue<int>());
        Assert.Equal(nullBones, skin["starfield"]!["nullBones"]!.GetValue<int>());
    }

    /// <summary>Reads a fixture with the quad (with UV1, colors and weights) at the fixtures' mesh path.</summary>
    private static ModelReadResult ReadQuad(byte[] bytes)
    {
        return ReadWithMeshes(bytes, (NifK10StarfieldFixtures.MeshVirtualPath, NifK10StarfieldFixtures.Quad(true)));
    }

    private static JsonObject MaterialRow(ModelDocument document, int index)
    {
        var row = Assert.Single(Rows(document, NifModelMaterialReader.MaterialKind), r => r.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

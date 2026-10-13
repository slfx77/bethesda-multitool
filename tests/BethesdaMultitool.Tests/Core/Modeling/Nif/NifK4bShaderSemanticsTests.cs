using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K4b through the real reader: the Skyrim shader semantics read from TESV.exe and verified
///     (TestOutput/skyrim-shader-re-20261012/REPORT.md, TestOutput/skyrim-shader-re-verify-20261012/REPORT.md). Every test
///     pins a value the K4 reading (nif.xml alone) gets wrong, and names its control. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK4SkyrimFixtures" />); the default lighting fixture sets SLSF1 Specular, Own_Emit and ZBuffer_Test
///     and SLSF2 ZBuffer_Write.
/// </summary>
public sealed class NifK4bShaderSemanticsTests
{
    private const uint VertexAlpha = 1u << 3;
    private const uint PaletteColor = 1u << 4;
    private const uint PaletteAlpha = 1u << 5;
    private const uint UseFalloff = 1u << 6;
    private const uint EnvironmentMapping = 1u << 7;
    private const uint ModelSpaceNormals = 1u << 12;
    private const uint Landscape = 1u << 14;
    private const uint EyeEnvironmentMapping = 1u << 17;
    private const uint HairTint = 1u << 18;
    private const uint SkinTint = 1u << 21;
    private const uint OwnEmit = 1u << 22;
    private const uint Decal = 1u << 26;
    private const uint ParallaxOcclusion = 1u << 28;
    private const uint ZBufferTest = 1u << 31;
    private const uint ZBufferWrite = 1u << 0;
    private const uint LodObjects = 1u << 2;
    private const uint DoubleSided = 1u << 4;
    private const uint VertexColors = 1u << 5;
    private const uint GlowMap = 1u << 6;
    private const uint NoLodLandBlend = 1u << 14;
    private const uint WeaponBlood = 1u << 17;
    private const uint NoTransparencyMultisampling = 1u << 22;
    private const uint MultiLayerParallax = 1u << 24;
    private const uint SoftLighting = 1u << 25;
    private const uint RimLighting = 1u << 26;
    private const uint BackLighting = 1u << 27;
    private const uint TreeAnim = 1u << 29;
    private const uint EffectLighting = 1u << 30;
    private const uint HdLodObjects = 1u << 31;

    private static readonly SceneTextureSwizzle AlphaEverywhere = new(SceneTextureChannel.Alpha,
        SceneTextureChannel.Alpha, SceneTextureChannel.Alpha, SceneTextureChannel.Alpha);

    private static readonly SceneTextureSwizzle RedEverywhere = new(SceneTextureChannel.Red, SceneTextureChannel.Red,
        SceneTextureChannel.Red, SceneTextureChannel.Red);

    /// <summary>
    ///     Change 1: vertex alpha is opacity whenever SLSF2 5 Vertex_Colors is set, except when the LOADED technique's
    ///     unique feature is Tree, LODObj, LODObjHD or MTLand; SLSF1 3 Vertex_Alpha is never read. The rows are the plain
    ///     technique without Vertex_Alpha (K4: no opacity), each of the four exceptions with Vertex_Alpha (K4: opacity),
    ///     the MTLandLODBlend technique Landscape plus No_LOD_Land_Blend selects (opacity), a Tree shader with model-space
    ///     normals, for which no Tree package ships so FindLoadedTechniqueID strips the unique feature (opacity), and a
    ///     Tree_Anim shader without Vertex_Colors, which MakeValidForRendering clears (no vertex colors at all).
    /// </summary>
    [Theory]
    [InlineData(0u, VertexColors, true, "None")]
    [InlineData(VertexAlpha, VertexColors | TreeAnim, false, "Tree")]
    [InlineData(VertexAlpha, VertexColors | LodObjects, false, "LODObj")]
    [InlineData(VertexAlpha, VertexColors | HdLodObjects, false, "LODObjHD")]
    [InlineData(VertexAlpha | Landscape, VertexColors, false, "MTLand")]
    [InlineData(VertexAlpha | Landscape, VertexColors | NoLodLandBlend, true, "MTLandLODBlend")]
    [InlineData(VertexAlpha | ModelSpaceNormals, VertexColors | TreeAnim, true, "None")]
    [InlineData(VertexAlpha, TreeAnim, false, "None")]
    public void VertexAlphaFollowsTheLoadedTechnique(uint flags1, uint flags2, bool opacity, string unique)
    {
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | flags1, Flags2 = ZBufferWrite | flags2
        }, colors: true)).Document;
        var material = MaterialOf(document);
        var use = material.RenderState!.VertexColorUse!;
        Assert.Equal(opacity, use.UseAlphaForOpacity);
        Assert.Equal((flags2 & VertexColors) != 0 ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            use.Source);
        Assert.Equal(unique, Technique(document, material)["uniqueFeature"]!.GetValue<string>());
    }

    /// <summary>
    ///     Specular, read under the Spc technique bit after MakeValidForRendering: a Glossiness at or below 0 becomes 1.0
    ///     when SLSF1 Specular is set (K4: 0), and Specular is cleared when Specular Color x Specular Strength is black, so
    ///     nothing specular is declared (K4: a black specular color, its strength, the glossiness and the normal-alpha
    ///     layer). Control: with Specular clear the stored Glossiness is not declared either (K4: always declared).
    /// </summary>
    [Fact]
    public void SpecularFollowsTheSpcTechniqueBit()
    {
        var clamped = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { Glossiness = 0f })).Document);
        Assert.Equal(1f, clamped.Source!.Glossiness);
        Assert.Equal(new Vector3(0.5f, 0.25f, 1f), clamped.Source.SpecularColor);

        var blackDocument = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { SpecularColor = (0f, 0f, 0f) })).Document;
        var black = MaterialOf(blackDocument);
        Assert.Null(black.Source!.SpecularColor);
        Assert.Null(black.Source.SpecularFactor);
        Assert.Null(black.Source.Glossiness);
        Assert.DoesNotContain(black.Layers, layer => layer.Role == SceneTextureLayerRole.Specular);
        Assert.Contains(Technique(blackDocument, black)["adjustments"]!.AsArray(),
            row => row!.GetValue<string>().Contains("black", StringComparison.Ordinal));

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = ZBufferTest | OwnEmit, Glossiness = 0f
        })).Document);
        Assert.Null(control.Source!.Glossiness);
    }

    /// <summary>
    ///     Change 2: TESV.exe adds EmitColor (Emissive Color x Emissive Multiple) to the light sum that multiplies the
    ///     diffuse and the vertex color; Shared's emission is additive, so the exact factors are declared and the
    ///     combination is an 'approximated' row, which under the Glowmap technique names the glow texel (K4: no row).
    ///     Control: a black Emissive Color is exact and raises no row.
    /// </summary>
    [Fact]
    public void EmissionIsApproximatedAsAdditive()
    {
        var document = Read(NifK4SkyrimFixtures.Scene()).Document;
        var material = MaterialOf(document);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.5f), material.Source!.EmissiveColor);
        Assert.Equal(1.5f, material.Source.EmissiveMultiplier);
        var emission = Assert.Single(FidelityRows(document, material, "approximated"),
            row => row!["field"]!.GetValue<string>() == "Emission");
        Assert.Contains("light sum", emission!["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("glow texel", emission["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var slots = new NifK4Lighting().Slots.ToArray();
        slots[2] = @"textures\k4\base_g.dds";
        var glowDocument = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 2, Flags2 = ZBufferWrite | GlowMap, Slots = slots
        })).Document;
        var glow = Assert.Single(FidelityRows(glowDocument, MaterialOf(glowDocument), "approximated"),
            row => row!["field"]!.GetValue<string>() == "Emission");
        Assert.Contains("glow texel", glow!["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var control = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting { EmissiveColor = (0f, 0f, 0f) })).Document;
        Assert.Empty(FidelityRows(control, MaterialOf(control), "approximated"));
    }

    /// <summary>
    ///     Change 3, hair: the Hair technique (SLSF1 18 on a type-6 material) draws lit diffuse x lerp(1, tint, VC.g) and
    ///     never multiplies the vertex RGB, so the tint is the base color, the vertex RGB is ignored and, with vertex
    ///     colors, the tint is an 'approximated' row with that formula (K4: vertex RGB to ambient and diffuse, no row).
    ///     Control: a type-6 material without Hair_Tint is not drawn by the Hair technique, so its tint is unused and the
    ///     base color stays white (K4: the tint).
    /// </summary>
    [Fact]
    public void HairTintWeightsByVertexGreen()
    {
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 6, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | HairTint, Flags2 = ZBufferWrite | VertexColors,
            TypeFields = [0.5f, 0.375f, 0.25f]
        }, colors: true)).Document;
        var material = MaterialOf(document);
        Assert.Equal(new Vector4(0.5f, 0.375f, 0.25f, 1f), material.Source!.BaseColor);
        Assert.Equal(SceneVertexColorSource.Ignore, material.RenderState!.VertexColorUse!.Source);
        Assert.True(material.RenderState.VertexColorUse.UseAlphaForOpacity);
        var row = Assert.Single(FidelityRows(document, material, "approximated"),
            candidate => candidate!["field"]!.GetValue<string>() == "Hair Tint Color");
        Assert.Contains("lerp(1, Hair Tint Color, VC.g)", row!["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 6, TypeFields = [0.5f, 0.375f, 0.25f]
        })).Document);
        Assert.Equal(Vector4.One, control.Source!.BaseColor);
    }

    /// <summary>
    ///     Change 3, skin: the FacegenRGBTint technique (SLSF1 21 on a type-5 material) overlays the tint, per channel
    ///     d^2 + 2 d T (1 - d) times (1.01171875, 0.99609375, 1.01171875), which no factor expresses, so the base color
    ///     stays white and the tint is an 'uncarried' row with the formula (K4: the tint as the base color). Control: the
    ///     same material without Skin_Tint reports no skin row.
    /// </summary>
    [Fact]
    public void SkinTintIsAnUncarriedOverlay()
    {
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 5, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | SkinTint, TypeFields = [0.75f, 0.5f, 0.25f]
        })).Document;
        var material = MaterialOf(document);
        Assert.Equal(Vector4.One, material.Source!.BaseColor);
        var row = Assert.Single(FidelityRows(document, material, "uncarried"),
            candidate => candidate!["field"]!.GetValue<string>() == "Skin Tint Color");
        var reason = row!["reason"]!.GetValue<string>();
        Assert.Contains("d^2 + 2 d T (1 - d)", reason, StringComparison.Ordinal);
        Assert.Contains("1.01171875", reason, StringComparison.Ordinal);

        var control = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 5, TypeFields = [0.75f, 0.5f, 0.25f]
        })).Document;
        Assert.DoesNotContain(FidelityRows(control, MaterialOf(control), "uncarried"),
            candidate => candidate!["field"]!.GetValue<string>() == "Skin Tint Color");
    }

    /// <summary>
    ///     Change 4: under the Envmap technique an empty slot 5 binds the default normal map, so the environment mask is the
    ///     normal map's alpha: a mask layer on the slot-1 image through its alpha (K4: no mask), and the environment term,
    ///     lit and untinted, is an 'uncarried' row. Control: a filled slot 5 is the mask, read through its red channel.
    /// </summary>
    [Fact]
    public void EmptySlotFiveMakesTheNormalAlphaTheMask()
    {
        string[] slots =
            [NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", @"textures\k4\cube_e.dds", "", "", "", ""];
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 1, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | EnvironmentMapping, TypeFields = [0.625f],
            Slots = slots
        })).Document;
        var material = MaterialOf(document);
        var mask = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.EnvironmentMask);
        Assert.Equal(NifK4SkyrimFixtures.NormalPath, ImageOf(document, mask).Name);
        Assert.Equal(AlphaEverywhere, mask.Swizzle);
        Assert.Contains(MaterialPayload(document, material)["layers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == NifSkyrimShaderMaterial.NormalAlphaMaskOrigin);
        Assert.Contains(FidelityRows(document, material, "uncarried"),
            row => row!["field"]!.GetValue<string>() == "Environment term");

        var filled = slots.ToArray();
        filled[5] = @"textures\k4\cube_m.dds";
        var controlDocument = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 1, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | EnvironmentMapping, TypeFields = [0.625f],
            Slots = filled
        })).Document;
        var controlMask = Assert.Single(MaterialOf(controlDocument).Layers,
            layer => layer.Role == SceneTextureLayerRole.EnvironmentMask);
        Assert.Equal(@"textures\k4\cube_m.dds", ImageOf(controlDocument, controlMask).Name);
        Assert.Equal(RedEverywhere, controlMask.Swizzle);
    }

    /// <summary>
    ///     The Eye technique needs a skinned geometry: MakeValidForRendering clears Eye_Environment_Mapping on one with no
    ///     skin instance. On the skinned scene slots 4 and 5 bind with the Eye Cubemap Scale, and because no Eye package
    ///     ships with Spc and without soft lighting, FindLoadedTechniqueID strips the specular term (K4: specular
    ///     declared). Control: the same shader on the unskinned scene samples neither slot.
    /// </summary>
    [Fact]
    public void EyeEnvironmentNeedsASkinnedGeometry()
    {
        string[] slots =
        [
            NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", @"textures\k4\eye_e.dds",
            @"textures\k4\eye_m.dds", "", "", ""
        ];
        var shader = new NifK4Lighting
        {
            ShaderType = 16, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | EyeEnvironmentMapping,
            TypeFields = [1.25f, 0f, 0f, 1f, 0f, 0f, 1f], Slots = slots
        };
        var document = Read(NifK4SkyrimFixtures.SkinnedScene(shader: shader)).Document;
        var material = MaterialOf(document, "Body");
        var environment = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Environment);
        Assert.Equal(new Vector4(1.25f), environment.Constant);
        Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.EnvironmentMask);
        Assert.Null(material.Source!.SpecularColor);
        Assert.Equal("Eye", Technique(document, material)["uniqueFeature"]!.GetValue<string>());

        var unskinned = Read(NifK4SkyrimFixtures.Scene(shader)).Document;
        var control = MaterialOf(unskinned);
        Assert.DoesNotContain(control.Layers, layer => layer.Role is SceneTextureLayerRole.Environment or
            SceneTextureLayerRole.EnvironmentMask);
        Assert.Equal("None", Technique(unskinned, control)["uniqueFeature"]!.GetValue<string>());
    }

    /// <summary>
    ///     The Envmap technique on a Shader Type 16 material reads the Eye class's environment fields, which sit where the
    ///     Envmap class keeps its own, so slot 4 binds with the Eye Cubemap Scale (K4: only type 1 takes Envmap). Control:
    ///     the same flags on a Shader Type 0 material, which stores no environment fields, sample nothing.
    /// </summary>
    [Fact]
    public void EnvmapTechniqueReadsTheEyeClassFields()
    {
        string[] slots =
            [NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", @"textures\k4\eye_e.dds", "", "", "", ""];
        var material = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 16, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | EnvironmentMapping,
            TypeFields = [0.5f, 0f, 0f, 1f, 0f, 0f, 1f], Slots = slots
        })).Document);
        Assert.Equal(new Vector4(0.5f),
            Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Environment).Constant);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | EnvironmentMapping, Slots = slots
        })).Document);
        Assert.DoesNotContain(control.Layers, layer => layer.Role == SceneTextureLayerRole.Environment);
    }

    /// <summary>
    ///     Changes 5 and 7: slot 2 is sampled as the soft-lighting map whenever the Sss bit survives, on any Shader Type, and
    ///     as the rim-light map under Rim (K4: "does not sample"); Soft_Lighting's value is Lighting Effect 1, Rim_Lighting's
    ///     Lighting Effect 2 (K4: 1), and Back_Lighting reads none (K4: 2), its mask being slot 7. The rows are a type-0
    ///     shader with each of the three bits.
    /// </summary>
    [Theory]
    [InlineData(SoftLighting, 2, NifSkyrimShaderMaterial.SoftLightingMap, "SLSF2 Soft_Lighting", 0.3f)]
    [InlineData(RimLighting, 2, NifSkyrimShaderMaterial.RimLightMap, "SLSF2 Rim_Lighting", 2f)]
    [InlineData(BackLighting, 7, "back-light mask", "SLSF2 Back_Lighting", float.NaN)]
    public void SoftRimAndBackLightingMapsAndValues(uint flags2, int slot, string reason, string field, float value)
    {
        var slots = new NifK4Lighting().Slots.ToArray();
        slots[slot] = @"textures\k4\map.dds";
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags2 = ZBufferWrite | flags2, Slots = slots
        })).Document;
        var material = MaterialOf(document);
        var payload = MaterialPayload(document, material);
        var omitted = Assert.Single(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == $"texture set slot {slot}");
        Assert.Contains(reason, omitted!["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        var row = Assert.Single(payload["uncarried"]!.AsArray(), candidate => candidate!["field"]!.GetValue<string>() == field);
        if (float.IsNaN(value))
        {
            Assert.Null(row!["value"]);
        }
        else
        {
            Assert.Equal(value, row!["value"]!.GetValue<float>());
        }
    }

    /// <summary>
    ///     The glow map and the soft-lighting map share slot 2: under the Glowmap technique with soft lighting the slot is
    ///     bound as the glow and also reported as the soft-lighting map under its own origin. Control: without soft
    ///     lighting only the glow binds.
    /// </summary>
    [Fact]
    public void GlowAndSoftLightingShareSlotTwo()
    {
        var slots = new NifK4Lighting().Slots.ToArray();
        slots[2] = @"textures\k4\base_g.dds";
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 2, Flags2 = ZBufferWrite | GlowMap | SoftLighting, Slots = slots
        })).Document;
        var material = MaterialOf(document);
        Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Glow);
        Assert.Contains(MaterialPayload(document, material)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == NifSkyrimShaderMaterial.SoftOrRimOrigin);

        var control = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 2, Flags2 = ZBufferWrite | GlowMap, Slots = slots
        })).Document;
        Assert.Empty(MaterialPayload(control, MaterialOf(control))["omittedLayers"]!.AsArray());
    }

    /// <summary>
    ///     FindLoadedTechniqueID strips each feature mask independently: no MultiLayerParallax package ships with soft, rim
    ///     and back lighting together, and stripping Sss alone finds one, so soft lighting is not drawn (no row, slot 2 is
    ///     the rim-light map only) while rim and back lighting are (K4: all three reported). Control: Model_Space_Normals
    ///     with Back_Lighting strips the Bk bit, since no model-space package has it.
    /// </summary>
    [Fact]
    public void TheTechniqueFallbackStripsFeatures()
    {
        var slots = new NifK4Lighting().Slots.ToArray();
        slots[2] = @"textures\k4\map.dds";
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 11, Flags2 = ZBufferWrite | MultiLayerParallax | SoftLighting | RimLighting | BackLighting,
            TypeFields = [7f, 0.5f, 2f, 3f, 0.75f], Slots = slots
        })).Document;
        var material = MaterialOf(document);
        var fields = FidelityRows(document, material, "uncarried").Select(row => row!["field"]!.GetValue<string>()).ToList();
        Assert.DoesNotContain("SLSF2 Soft_Lighting", fields);
        Assert.Contains("SLSF2 Rim_Lighting", fields);
        Assert.Contains("SLSF2 Back_Lighting", fields);
        var slot2 = Assert.Single(MaterialPayload(document, material)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 2");
        Assert.Contains(NifSkyrimShaderMaterial.RimLightMap, slot2!["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain(NifSkyrimShaderMaterial.SoftLightingMap, slot2["reason"]!.GetValue<string>(),
            StringComparison.Ordinal);

        var modelSpace = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | ModelSpaceNormals, Flags2 = ZBufferWrite | BackLighting
        })).Document;
        Assert.DoesNotContain(FidelityRows(modelSpace, MaterialOf(modelSpace), "uncarried"),
            row => row!["field"]!.GetValue<string>() == "SLSF2 Back_Lighting");
    }

    /// <summary>
    ///     Changes 5 and 7, parallax occlusion: no ParallaxOcc pixel shader ships, so a type-7 shader draws as the plain
    ///     technique: slot 3 is not sampled and neither the Parallax_Occlusion flag nor the type-7 parameters are
    ///     reported (K4: three uncarried rows). The model-space normal map's omission names TESV.exe's decode. Control: a
    ///     Shader Type 3 Parallax shader binds slot 3.
    /// </summary>
    [Fact]
    public void ParallaxOcclusionDrawsThePlainTechnique()
    {
        var slots = new NifK4Lighting().Slots.ToArray();
        slots[3] = @"textures\k4\base_p.dds";
        var document = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 7, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | ParallaxOcclusion, TypeFields = [4f, 0.5f],
            Slots = slots
        })).Document;
        var material = MaterialOf(document);
        var payload = MaterialPayload(document, material);
        var slot3 = Assert.Single(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 3");
        Assert.Contains("ParallaxOcc", slot3!["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        var fields = payload["uncarried"]!.AsArray().Select(row => row!["field"]!.GetValue<string>()).ToList();
        Assert.DoesNotContain("SLSF1 Parallax_Occlusion", fields);
        Assert.DoesNotContain("Max Passes", fields);
        Assert.DoesNotContain("Scale", fields);
        Assert.Equal("None", Technique(document, material)["uniqueFeature"]!.GetValue<string>());

        var modelSpace = Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | ModelSpaceNormals
        })).Document;
        var normal = Assert.Single(MaterialPayload(modelSpace, MaterialOf(modelSpace))["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 1");
        Assert.Contains("(R, B, G) x 2 - 1", normal!["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = 3, Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | (1u << 11), Slots = slots
        })).Document);
        Assert.Single(control.Layers, layer => layer.Role == SceneTextureLayerRole.Parallax);
    }

    /// <summary>
    ///     Depth and culling: a Decal drops the depth write (K4: written), and No_Transparency_Multisampling sends a
    ///     Double_Sided shader to the culled batch sublist (K4: no culling). Controls: without them the write and the
    ///     two-sided culling stand.
    /// </summary>
    [Fact]
    public void DecalsAndMultisamplingChangeDepthAndCulling()
    {
        var decal = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags1 = NifK4SkyrimFixtures.DefaultFlags1 | Decal
        })).Document);
        Assert.False(decal.RenderState!.Depth!.Write);
        Assert.True(decal.RenderState.Depth.Test);
        Assert.True(MaterialOf(Read(NifK4SkyrimFixtures.Scene()).Document).RenderState!.Depth!.Write);

        var culled = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags2 = ZBufferWrite | DoubleSided | NoTransparencyMultisampling
        })).Document);
        Assert.Null(culled.RenderState!.Cull);
        var twoSided = MaterialOf(Read(NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            Flags2 = ZBufferWrite | DoubleSided
        })).Document);
        Assert.Equal(SceneCullMode.None, twoSided.RenderState!.Cull);
    }

    /// <summary>
    ///     Change 1 on effect shaders: vertex alpha is opacity whenever vertex colors are on (K4: only with SLSF1 3), and
    ///     SetupGeometry turns them on when the data stores colors even without SLSF2 5 (K4: ignored). Control: an effect
    ///     on colorless data without the flag ignores vertex colors.
    /// </summary>
    [Fact]
    public void EffectVertexColorsFollowTheDataAndTheirAlphaIsOpacity()
    {
        var flagged = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { Flags2 = VertexColors },
            colors: true)).Document);
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, flagged.RenderState!.VertexColorUse!.Source);
        Assert.True(flagged.RenderState.VertexColorUse.UseAlphaForOpacity);

        var stored = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene(colors: true)).Document);
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, stored.RenderState!.VertexColorUse!.Source);
        Assert.True(stored.RenderState.VertexColorUse.UseAlphaForOpacity);

        var control = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene()).Document);
        Assert.Equal(SceneVertexColorSource.Ignore, control.RenderState!.VertexColorUse!.Source);
        Assert.False(control.RenderState.VertexColorUse.UseAlphaForOpacity);
    }

    /// <summary>
    ///     Change 6, falloff: TESV.exe weights the opacity by a smoothstep t^2 (3 - 2t); the endpoints are carried exactly
    ///     on the linear contract (ReverseEngineered) and the curve is an 'approximated' row (K4: no row). Controls: with
    ///     Use_Falloff clear, or equal opacities, the linear and smoothstep ramps agree and there is no row.
    /// </summary>
    [Fact]
    public void FalloffSmoothstepIsApproximated()
    {
        var document = Read(NifK4SkyrimFixtures.EffectScene()).Document;
        var material = MaterialOf(document);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, material.RenderState!.ViewAngleOpacity!.Provenance);
        var row = Assert.Single(FidelityRows(document, material, "approximated"));
        Assert.Equal("Falloff curve", row!["field"]!.GetValue<string>());
        Assert.Contains("t^2 (3 - 2t)", row["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var inactive = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { Flags1 = ZBufferTest })).Document;
        Assert.Empty(FidelityRows(inactive, MaterialOf(inactive), "approximated"));
        var flat = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { Falloff = [0.875f, 0.25f, 1f, 1f] }))
            .Document;
        Assert.Empty(FidelityRows(flat, MaterialOf(flat), "approximated"));
    }

    /// <summary>
    ///     Change 6, palette: a greyscale-to-palette lookup needs its flag AND a Greyscale Texture; color and alpha are
    ///     separate rows with their formulas (K4: one row, also without a texture). Control: the flags without a texture
    ///     draw the plain path and report nothing.
    /// </summary>
    [Fact]
    public void PaletteLookupsNeedTheGreyscaleTexture()
    {
        var document = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags1 = ZBufferTest | UseFalloff | PaletteColor | PaletteAlpha, GreyscaleTexture = @"textures\k4\palette.dds"
        })).Document;
        var rows = FidelityRows(document, MaterialOf(document), "uncarried").ToDictionary(
            row => row!["field"]!.GetValue<string>(), row => row!["reason"]!.GetValue<string>());
        Assert.Contains("v = Base Color red x VC red", rows["Greyscale_To_PaletteColor"], StringComparison.Ordinal);
        Assert.Contains("u = Source Texture alpha", rows["Greyscale_To_PaletteAlpha"], StringComparison.Ordinal);

        var control = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags1 = ZBufferTest | UseFalloff | PaletteColor | PaletteAlpha
        })).Document;
        Assert.Empty(FidelityRows(control, MaterialOf(control), "uncarried"));
    }

    /// <summary>
    ///     Change 6, influence and blood: a lit effect's influence is Shader Misc Params byte 1 / 255, a 0 byte keeping
    ///     the default 255, so it raises no row (K4: a row with 0); SLSF2 17 Weapon_Blood selects the visible Blood
    ///     technique, an 'uncarried' row (K4: raw only). Control: a lit effect with byte 1 = 127 reports the influence.
    /// </summary>
    [Fact]
    public void EffectInfluenceAndBlood()
    {
        var zero = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags2 = EffectLighting, MiscParams = 0x0000_0003
        })).Document;
        Assert.DoesNotContain(FidelityRows(zero, MaterialOf(zero), "uncarried"),
            row => row!["field"]!.GetValue<string>() == "Lighting Influence");

        var blood = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect { Flags2 = WeaponBlood })).Document;
        var row = Assert.Single(FidelityRows(blood, MaterialOf(blood), "uncarried"),
            candidate => candidate!["field"]!.GetValue<string>() == "SLSF2 Weapon_Blood");
        Assert.Contains("Blood technique", row!["reason"]!.GetValue<string>(), StringComparison.Ordinal);

        var control = Read(NifK4SkyrimFixtures.EffectScene(new NifK4Effect
        {
            Flags2 = EffectLighting, MiscParams = 0x0000_7F03
        })).Document;
        Assert.Equal(127u, Assert.Single(FidelityRows(control, MaterialOf(control), "uncarried"),
            candidate => candidate!["field"]!.GetValue<string>() == "Lighting Influence")!["value"]!.GetValue<uint>());
    }

    /// <summary>
    ///     Change 9: the Skyrim rules are recorded as reverse engineered, citing the two reports, and no longer as
    ///     assumptions from nif.xml (K4: every rule Assumed). The green-down normal convention, which the reports did not
    ///     settle, stays an assumption. Control: both shaders carry the evidence.
    /// </summary>
    [Fact]
    public void SkyrimRulesAreReverseEngineered()
    {
        foreach (var bytes in new[] { NifK4SkyrimFixtures.Scene(), NifK4SkyrimFixtures.EffectScene() })
        {
            var document = Read(bytes).Document;
            var payload = MaterialPayload(document, MaterialOf(document));
            var confirmed = payload["reverseEngineered"]!.AsArray().Select(row => row!.GetValue<string>()).ToList();
            Assert.Contains(confirmed, rule => rule.Contains("skyrim-shader-re-verify-20261012", StringComparison.Ordinal));
            Assert.DoesNotContain(payload["assumptions"]!.AsArray(),
                row => row!.GetValue<string>().Contains("no Skyrim engine code was read", StringComparison.Ordinal));
        }

        var lighting = Read(NifK4SkyrimFixtures.Scene()).Document;
        Assert.Contains(MaterialPayload(lighting, MaterialOf(lighting))["assumptions"]!.AsArray(),
            row => row!.GetValue<string>().Contains("green down", StringComparison.Ordinal));
    }

    /// <summary>The parsed <c>bmt.nif.material</c> row of one material.</summary>
    private static JsonObject MaterialPayload(ModelDocument document, SceneMaterial material)
    {
        var index = document.Materials.ToList().IndexOf(material);
        var row = Assert.Single(NifModelTestSupport.Rows(document, NifModelMaterialReader.MaterialKind), row => row.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }

    /// <summary>One fidelity-row list ('uncarried' or 'approximated') of a material.</summary>
    private static JsonArray FidelityRows(ModelDocument document, SceneMaterial material, string kind)
    {
        return MaterialPayload(document, material)[kind]!.AsArray();
    }

    /// <summary>The technique the material followed (its shade facts).</summary>
    private static JsonObject Technique(ModelDocument document, SceneMaterial material)
    {
        return MaterialPayload(document, material)["shade"]!["technique"]!.AsObject();
    }
}

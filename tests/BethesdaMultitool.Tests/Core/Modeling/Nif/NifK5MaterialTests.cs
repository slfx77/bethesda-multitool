using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K5 materials: a Skyrim SE shape links its shader and alpha properties as a Skyrim LE geometry does,
///     and the K4b rules (read from TESV.exe) type its BSLightingShaderProperty and BSEffectShaderProperty, applied as
///     Assumed because SkyrimSE.exe has not been read. Each test's control is the same shader on a Skyrim LE fixture
///     (<see cref="NifK4SkyrimFixtures" />), where the rules stay ReverseEngineered.
/// </summary>
public sealed class NifK5MaterialTests
{
    private const uint EyeEnvironmentMapping = 1u << 17;

    /// <summary>The SE effect fixture's stored falloff: start and stop cosine, start and stop opacity.</summary>
    private static readonly double[] EffectFalloff = [0.875, 0.25, 1.0, 0.0];

    /// <summary>
    ///     A Skyrim SE lighting shader carries the K4b rules as assumptions prefixed with the carried-over note, no
    ///     reverse-engineered list, the engineRules fact and one carried-over diagnostic. Control: the Skyrim LE scene keeps
    ///     its reverse-engineered rules and raises no carried-over diagnostic.
    /// </summary>
    [Fact]
    public void SkyrimSeRulesAreAssumed()
    {
        var document = Read(NifK5SkyrimSeFixtures.Scene()).Document;
        var material = MaterialOf(document);
        var payload = MaterialPayload(document, material);
        Assert.False(payload.ContainsKey("reverseEngineered"));
        Assert.Contains(payload["assumptions"]!.AsArray(), row => row!.GetValue<string>()
            .StartsWith(NifModelMaterialBuild.CarriedOverPrefix + "Skyrim BSLightingShaderProperty mapping",
                StringComparison.Ordinal));
        Assert.Contains("SkyrimSE.exe not read", payload["engineRules"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(document.Diagnostics, row => row.Code == NifSkyrimShaderMaterial.CarriedOverDiagnostic);
        Assert.Contains(material.Layers, layer => layer.Role == SceneTextureLayerRole.BaseColor);

        var le = Read(NifK4SkyrimFixtures.Scene()).Document;
        var lePayload = MaterialPayload(le, MaterialOf(le));
        Assert.NotEmpty(lePayload["reverseEngineered"]!.AsArray());
        Assert.DoesNotContain(lePayload["assumptions"]!.AsArray(),
            row => row!.GetValue<string>().StartsWith(NifModelMaterialBuild.CarriedOverPrefix, StringComparison.Ordinal));
        Assert.DoesNotContain(le.Diagnostics, row => row.Code == NifSkyrimShaderMaterial.CarriedOverDiagnostic);
    }

    /// <summary>
    ///     The effect falloff keeps its stored endpoints and declares Assumed provenance with the carried-over evidence at
    ///     the SE key. Control: the same effect shader on a Skyrim LE fixture declares ReverseEngineered.
    /// </summary>
    [Fact]
    public void EffectFalloffProvenanceIsAssumed()
    {
        var ramp = MaterialOf(Read(NifK5SkyrimSeFixtures.EffectScene()).Document).RenderState!.ViewAngleOpacity!;
        Assert.Equal(SceneValueProvenance.Assumed, ramp.Provenance);
        Assert.StartsWith(NifModelMaterialBuild.CarriedOverPrefix, ramp.Evidence, StringComparison.Ordinal);
        Assert.Equal(EffectFalloff,
            new[] { ramp.StartCosine, ramp.StopCosine, ramp.StartOpacity, ramp.StopOpacity });

        var le = MaterialOf(Read(NifK4SkyrimFixtures.EffectScene()).Document).RenderState!.ViewAngleOpacity!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, le.Provenance);
    }

    /// <summary>
    ///     MakeValidForRendering's skin test reads the SE shape's Skin link (a BSTriShape stores no Skin Instance), so a
    ///     skinned SE shape keeps the Eye technique and binds the environment cube and mask. Control: the same shader on an
    ///     unskinned SE shape loses Eye_Environment_Mapping and samples neither.
    /// </summary>
    [Fact]
    public void SkinnedSeEyeKeepsTheEyeTechnique()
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
        var skinned = Read(NifK5SkyrimSeFixtures.SkinnedScene(shader: shader)).Document;
        var material = MaterialOf(skinned, "Body");
        var environment = Assert.Single(material.Layers, layer => layer.Role == SceneTextureLayerRole.Environment);
        Assert.Equal(new Vector4(1.25f), environment.Constant);
        Assert.Equal("Eye", Technique(skinned, material)["uniqueFeature"]!.GetValue<string>());

        var unskinned = Read(NifK5SkyrimSeFixtures.Scene(shader: shader)).Document;
        var control = MaterialOf(unskinned);
        Assert.DoesNotContain(control.Layers, layer => layer.Role is SceneTextureLayerRole.Environment or
            SceneTextureLayerRole.EnvironmentMask);
        Assert.Equal("None", Technique(unskinned, control)["uniqueFeature"]!.GetValue<string>());
    }

    /// <summary>
    ///     Vertex colors are routed by SLSF2 Vertex_Colors as at the Skyrim LE key; at the SE key the descriptor's
    ///     Vertex_Colors bit and the flag agree on every lighting-shaded retail drawable (58,754 both set, 27,894 both clear,
    ///     none mixed). Controls: the default flags (no Vertex_Colors) ignore the stored colors, and the shape without
    ///     color bytes stores no color attribute.
    /// </summary>
    [Fact]
    public void VertexColorsFollowTheFlag()
    {
        var shader = new NifK4Lighting { Flags2 = NifK4SkyrimFixtures.DefaultFlags2 | (1u << 5) };
        var document = Read(NifK5SkyrimSeFixtures.Scene(shader: shader)).Document;
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, MaterialOf(document).RenderState!.VertexColorUse!.Source);
        Assert.NotNull(PrimitiveOf(document, "Shape").PrimaryColorAttributeIndex);
        Assert.Equal(SceneVertexColorSource.Ignore,
            MaterialOf(Read(NifK5SkyrimSeFixtures.Scene()).Document).RenderState!.VertexColorUse!.Source);

        var colorless = Read(NifK5SkyrimSeFixtures.Scene(NifK5SkyrimSeFixtures.StaticAttributes &
            ~NifK5SkyrimSeFixtures.ColorBit)).Document;
        Assert.Null(PrimitiveOf(colorless, "Shape").PrimaryColorAttributeIndex);
    }

    /// <summary>The parsed <c>bmt.nif.material</c> row of one material.</summary>
    private static JsonObject MaterialPayload(ModelDocument document, SceneMaterial material)
    {
        var index = document.Materials.ToList().IndexOf(material);
        var row = Assert.Single(Rows(document, NifModelMaterialReader.MaterialKind), row => row.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }

    /// <summary>The technique the material followed (its shade facts).</summary>
    private static JsonObject Technique(ModelDocument document, SceneMaterial material)
    {
        return MaterialPayload(document, material)["shade"]!["technique"]!.AsObject();
    }
}

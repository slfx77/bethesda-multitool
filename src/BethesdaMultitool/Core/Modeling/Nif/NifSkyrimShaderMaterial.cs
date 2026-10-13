using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Types the two Skyrim LE shader properties a placed geometry links (cut-2 package K4), BSLightingShaderProperty
///     (<see cref="NifSkyrimLightingShaderView" />) and BSEffectShaderProperty (<see cref="NifSkyrimEffectShaderView" />),
///     into the material <see cref="NifModelMaterialReader" /> is building: source scalars, render state and texture
///     layers. One decode path: the views read the decoded value tree the reader already holds, and every layer, sampler,
///     image and fact goes through the material reader's own helpers.
/// </summary>
/// <remarks>
///     <para>
///         Cut-2 package K4b: every rule follows what TESV.exe does, read from the symbol build and its shipped shaders
///         and independently verified (<see cref="Evidence" />; the verifier wins where the two reports differ). A
///         BSLightingShaderProperty is drawn by the technique <see cref="NifSkyrimShaderTechnique" /> selects, so the
///         loaded technique, not the raw flags, decides vertex alpha, vertex RGB, specular, the soft, rim and back-light
///         maps and which texture-set slot each technique samples.
///     </para>
///     <para>
///         Exact where Shared has a carrier, reported where it has none, never dropped silently. Every stored value stays
///         in the material's <c>bmt.nif.material</c> row (<c>shade</c>, every field as stored, plus the selected
///         technique). A texture-set slot the technique does not sample, or samples for a purpose Shared has no layer
///         role for, is an <c>omittedLayers</c> row with its reason; a stored feature with a visible effect and no
///         carrier is an <c>uncarried</c> row; a feature carried with an equation other than the engine's (emission
///         added to the light sum, the hair tint's vertex-green weight, the effect falloff's smoothstep) is an
///         <c>approximated</c> row with the engine's formula. One <see cref="UncarriedDiagnostic" /> diagnostic per shader
///         block names them. Flags with no visible effect, and those TESV.exe never reads (SLSF1 3 Vertex_Alpha,
///         EnvMap_Light_Fade), are kept as the raw flag words only.
///     </para>
///     <para>
///         Skyrim SE (cut-2 package K5): nif.xml gives BSLightingShaderProperty, BSEffectShaderProperty and both Skyrim
///         flag words the same fields at BS 100 as at BS 83 (every BS 100 row is conditioned on NI_BS_LT_FO4 or
///         NI_BS_LTE_FO4, and the flag enums list the same bits for SKY and SSE), and the K5 census tiles every retail SE
///         shader under the BS 83 walkers. SkyrimSE.exe is a different binary and has not been read, so every rule here
///         is applied to an SE file as Assumed: the material's <c>reverseEngineered</c> rules become
///         <c>assumptions</c> with <see cref="NifModelMaterialBuild.CarriedOverPrefix" />, the falloff provenance is
///         Assumed, and one <see cref="CarriedOverDiagnostic" /> per shader block says so.
///     </para>
/// </remarks>
internal static class NifSkyrimShaderMaterial
{
    /// <summary>Diagnostic code naming one Skyrim shader block's features that have no exact Shared carrier.</summary>
    public const string UncarriedDiagnostic = "bmt.nif.skyrim-shader-uncarried";

    /// <summary>
    ///     Diagnostic code for a Skyrim SE shader block whose TESV.exe rules are applied as Assumed (cut-2 package K5;
    ///     SkyrimSE.exe has not been read).
    /// </summary>
    public const string CarriedOverDiagnostic = "bmt.nif.skyrim-se-shader-assumed";

    /// <summary>The Skyrim water shader (no typed vocabulary, as WaterShaderProperty).</summary>
    public const string WaterType = "BSWaterShaderProperty";

    /// <summary>The evidence every Skyrim shader rule cites (cut-2 package K4b).</summary>
    public const string Evidence =
        "ReverseEngineered: read from TESV.exe and its shipped shaders and independently verified " +
        "(TestOutput/skyrim-shader-re-20261012/REPORT.md, verified by TestOutput/skyrim-shader-re-verify-20261012/" +
        "REPORT.md); field layouts from nif.xml";

    /// <summary>The material-key suffix of an Eye_Environment_Mapping shader on a geometry with no skin instance.</summary>
    public const string UnskinnedEyeKey = "|skyrim-eye-unskinned";

    /// <summary>The material-key suffix of an effect shader without Vertex_Colors on geometry that stores colors.</summary>
    public const string StoredColorsKey = "|skyrim-effect-colors";

    /// <summary>The reason token of slot 2 sampled as the soft-lighting map.</summary>
    public const string SoftLightingMap = "soft-lighting map";

    /// <summary>The reason token of slot 2 sampled as the rim-light map.</summary>
    public const string RimLightMap = "rim-light map";

    /// <summary>The omitted-layer origin of slot 2's soft or rim role when slot 2 is also bound as the glow map.</summary>
    public const string SoftOrRimOrigin = "texture set slot 2 (soft or rim map)";

    /// <summary>The omitted-layer origin of slot 7's back-light role when slot 7 is also bound as the specular map.</summary>
    public const string BackLightOrigin = "texture set slot 7 (back-light mask)";

    /// <summary>The layer origin of the environment mask taken from the normal map's alpha.</summary>
    public const string NormalAlphaMaskOrigin = "texture set slot 1 alpha (environment mask)";

    private static readonly SceneTextureSwizzle RedEverywhere = new(SceneTextureChannel.Red, SceneTextureChannel.Red,
        SceneTextureChannel.Red, SceneTextureChannel.Red);

    private static readonly SceneTextureSwizzle AlphaEverywhere = new(SceneTextureChannel.Alpha,
        SceneTextureChannel.Alpha, SceneTextureChannel.Alpha, SceneTextureChannel.Alpha);

    private static readonly SceneTextureSwizzle AlphaFromRed = new(SceneTextureChannel.Red, SceneTextureChannel.Green,
        SceneTextureChannel.Blue, SceneTextureChannel.Red);

    /// <summary>True for the two Skyrim shader types this mapping types.</summary>
    public static bool IsSkyrimShader(string type)
    {
        return type is NifSkyrimLightingShaderView.Type or NifSkyrimEffectShaderView.Type;
    }

    /// <summary>
    ///     The facts of a placed geometry a Skyrim shader's engine state depends on, with the material-key suffix that
    ///     keeps materials apart where they change it: MakeValidForRendering clears Eye_Environment_Mapping on a geometry
    ///     with no skin instance (0x00e3146a..0x00e314bd), and the effect shader's SetupGeometry (0x00e47590) turns vertex
    ///     colors on whenever the data stores them (investigator row 5).
    /// </summary>
    public static (bool Skinned, bool StoresColors, string Key) GeometryContext(NifModelReadState state,
        NifModelPropertySet properties, int geometryBlock, NifModelGeometryData data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(data);
        var shape = state.Blocks[geometryBlock];
        var skinned = NifModelSkinReader.SkinLinkValue(shape, out var link) && link is NifRefValue { IsNone: false };
        var colors = data.Attributes.Any(stream => stream.Name is NifModelGeometryData.VertexColorAttribute or
            NifModelGeometryData.RawVertexColorAttribute);
        if (properties.Get(NifPropertySlot.Shade) is not { } shade)
        {
            return (skinned, colors, "");
        }

        var block = state.Blocks[shade.BlockIndex];
        var key = block.Type switch
        {
            NifSkyrimLightingShaderView.Type when !skinned &&
                                                  (StoredFlags(block, "Shader Flags 1") &
                                                   NifSkyrimShaderFlags.EyeEnvironmentMapping) != 0 => UnskinnedEyeKey,
            NifSkyrimEffectShaderView.Type when colors &&
                                                (StoredFlags(block, "Shader Flags 2") &
                                                 NifSkyrimShaderFlags.VertexColors) == 0 => StoredColorsKey,
            _ => ""
        };
        return (skinned, colors, key);
    }

    /// <summary>Types one effective Skyrim shader property into the material being built.</summary>
    /// <param name="owner">The material reader (its sampler table, texture source, diagnostics and layer helpers).</param>
    /// <param name="build">The material being built (with the geometry facts of <see cref="GeometryContext" />).</param>
    /// <param name="block">The shader property block, one of <see cref="IsSkyrimShader" />'s types.</param>
    /// <exception cref="InvalidDataException">
    ///     The shader or its texture set did not decode exactly, or links a block of the wrong type.
    /// </exception>
    public static void Apply(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentNullException.ThrowIfNull(block);
        NifModelPropertyFields.RequireComplete(block);
        build.Name ??= NifModelPropertyFields.Name(block);
        var rows = new Rows();
        var omittedBefore = build.OmittedLayers.Count;
        if (string.Equals(block.Type, NifSkyrimLightingShaderView.Type, StringComparison.Ordinal))
        {
            ApplyLighting(owner, build, NifSkyrimLightingShaderView.Read(block), rows);
        }
        else
        {
            ApplyEffect(owner, build, NifSkyrimEffectShaderView.Read(block), block, rows);
        }

        build.Facts["uncarried"] = rows.Uncarried;
        build.Facts["approximated"] = rows.Approximated;
        build.TypedBlocks.Add(block.Index);
        if (build.EngineRulesAssumed)
        {
            build.Facts["engineRules"] = "TESV.exe's, carried over to Skyrim SE as Assumed (SkyrimSE.exe not read)";
            if (owner.FirstCarriedOverReport(block.Index))
            {
                owner.Diagnose(CarriedOverDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {block.Index} ({block.Type}) is a Skyrim SE shader: nif.xml and the retail census give it " +
                    $"the Skyrim LE layout, and the material follows the rules read from TESV.exe as Assumed " +
                    $"(SkyrimSE.exe has not been read); its reverse-engineered rules are recorded as assumptions."));
            }
        }

        var omitted = build.OmittedLayers.Count - omittedBefore;
        if ((rows.Uncarried.Count > 0 || rows.Approximated.Count > 0 || omitted > 0) &&
            owner.FirstShaderReport(block.Index))
        {
            owner.Diagnose(UncarriedDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) authors {rows.Uncarried.Count} feature(s) with no Shared carrier" +
                $"{Names(rows.Uncarried)}, {rows.Approximated.Count} carried with an equation other than the " +
                $"engine's{Names(rows.Approximated)} and {omitted} texture layer(s) the material leaves out; each is a " +
                $"row of the material's 'uncarried', 'approximated' or 'omittedLayers' state, and the stored values " +
                $"stay native state."));
        }
    }

    private static void ApplyLighting(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, Rows rows)
    {
        var block = view.Block;
        var technique = NifSkyrimShaderTechnique.Select(view.ShaderFlags1, view.ShaderFlags2, view.Glossiness,
            view.SpecularColor, view.SpecularStrength, build.SkinnedGeometry);
        var facts = view.ToJson();
        facts["block"] = block.Index;
        facts["technique"] = technique.ToJson();
        build.Facts["shade"] = facts;
        build.Confirm("Skyrim BSLightingShaderProperty mapping: " + Evidence);
        build.Confirm("technique: MakeValidForRendering's adjustments, DetermineBaseTechnique and " +
                      "FindLoadedTechniqueID over the shipped lighting pixel shaders (NifSkyrimShaderTechnique); the " +
                      "vertex-shader map is not modeled");
        if (technique.Loaded is null)
        {
            rows.Uncarry("Technique", null,
                "no shipped lighting pixel shader matches this feature set even with its unique feature stripped; " +
                "the engine loads no technique for it (inferred: the pass is not drawn), and the material follows the " +
                "base technique without its unique feature");
        }

        LightingBaseColor(owner, build, view, technique, facts, rows);
        LightingSpecular(owner, build, view, technique, facts, rows);
        LightingEmission(owner, build, view, technique, facts, rows);
        RenderState(build, view.ShaderFlags1, view.ShaderFlags2);
        LightingVertexColors(build, technique);
        LightingFlagRows(view, technique, rows);
        LightingTypeRows(view, technique, rows);
        var sampler = Sampler(owner, build, view.TextureClampMode, block, "Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, rows);
        TextureSetLayers(owner, build, view, technique, sampler, transform, rows);
    }

    private static void LightingBaseColor(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique, JsonObject facts, Rows rows)
    {
        var alpha = 1f;
        if (float.IsFinite(view.Alpha))
        {
            alpha = view.Alpha;
        }
        else
        {
            owner.NonFiniteOptional(view.Block, "Alpha");
            rows.Uncarry("Alpha", NifModelNativeValues.Float(view.Alpha), "not finite: the base color keeps 1");
        }

        build.Confirm("base color alpha: the stored Alpha is the material opacity (MaterialData.z = Alpha x fade, " +
                      "out.a = diffuse.a x MaterialData.z; investigator row 10)");
        var rgb = Vector3.One;
        var rule = "white with the stored Alpha (the material opacity)";
        switch (technique.UniqueFeature)
        {
            case NifSkyrimShaderTechnique.Hair:
                rgb = HairTint(owner, build, view, technique, rows);
                rule = rgb == Vector3.One
                    ? rule
                    : "the stored Hair Tint Color (the Hair technique's tint) with the stored Alpha";
                break;
            case NifSkyrimShaderTechnique.FacegenRgbTint:
                SkinTint(owner, view, rows);
                rule = "white with the stored Alpha: the Skin Tint overlay is an 'uncarried' row";
                break;
            default:
                if (view.SkinTintColor is not null || view.HairTintColor is not null)
                {
                    facts["tintRule"] = "the stored tint is not read: the loaded technique is " +
                                        NifSkyrimShaderTechnique.UniqueName(technique.UniqueFeature);
                }

                break;
        }

        build.BaseColor = new Vector4(rgb, alpha);
        facts["baseColorRule"] = rule;
    }

    /// <summary>The Hair technique's tint (pixel shader pc00001, all 480 Hair shaders; verifier row 3).</summary>
    private static Vector3 HairTint(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique, Rows rows)
    {
        if (view.ShaderType != NifSkyrimLightingShaderView.HairTintType || view.HairTintColor is not { } tint)
        {
            rows.Uncarry("Hair_Tint technique", null,
                "the Hair technique tints by the TintColor constant SetupMaterial reads from a Shader Type 6 " +
                "material (+0x70); this Shader Type stores no Hair Tint Color, so the engine reads another field");
            return Vector3.One;
        }

        if (!IsFinite(tint))
        {
            owner.NonFiniteOptional(view.Block, "Hair Tint Color");
            rows.Uncarry("Hair Tint Color", null, "not finite: the base color keeps white");
            return Vector3.One;
        }

        build.Confirm("Hair technique: lit diffuse x lerp(1, Hair Tint Color, VC.g), the vertex RGB never multiplied " +
                      "(pc00001: add -1, TintColor; mad v4.y, r1, 1; the vertex RGB is ignored)");
        if (technique.Has(NifSkyrimShaderTechnique.VertexColorFeature) && tint != Vector3.One)
        {
            rows.Approximate("Hair Tint Color", Color(tint),
                "TESV.exe: lit diffuse x lerp(1, Hair Tint Color, VC.g), the vertex RGB itself never multiplied; " +
                "carried as the base color Hair Tint Color with the vertex RGB ignored, exact where VC.g is 1 (retail: " +
                "1,061 of the 11,115 hair drawables store a VC.g below 1)");
        }

        return tint;
    }

    /// <summary>The FacegenRGBTint technique's overlay (pixel shader pa00001, all 560 FacegenRGBTint shaders).</summary>
    private static void SkinTint(NifModelMaterialReader owner, NifSkyrimLightingShaderView view, Rows rows)
    {
        if (view.ShaderType != NifSkyrimLightingShaderView.SkinTintType || view.SkinTintColor is not { } tint)
        {
            rows.Uncarry("Skin_Tint technique", null,
                "the FacegenRGBTint technique tints by the TintColor constant SetupMaterial reads from a Shader Type 5 " +
                "material (+0x70); this Shader Type stores no Skin Tint Color, so the engine reads another field");
            return;
        }

        if (!IsFinite(tint))
        {
            owner.NonFiniteOptional(view.Block, "Skin Tint Color");
        }

        rows.Uncarry("Skin Tint Color", IsFinite(tint) ? Color(tint) : null,
            "TESV.exe: per channel d^2 + 2 d T (1 - d), with d the lit diffuse and T the Skin Tint Color, then times " +
            "(1.01171875, 0.99609375, 1.01171875); an overlay, not a factor, so the base color stays white (no tint " +
            "leaves the diffuse exactly unchanged; 0 of the 1,639 retail skin tints is 0.5)");
    }

    private static void LightingSpecular(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique, JsonObject facts, Rows rows)
    {
        if (!technique.Has(NifSkyrimShaderTechnique.SpecularFeature))
        {
            facts["specularRule"] = SpecularAbsence(view, technique);
            return;
        }

        var block = view.Block;
        build.SpecularColor = Finite(owner, block, view.SpecularColor, "Specular Color", rows);
        build.SpecularFactor = Finite(owner, block, view.SpecularStrength, "Specular Strength", rows);
        build.Glossiness = Finite(owner, block, technique.Glossiness, "Glossiness", rows);
        facts["specularRule"] = "the loaded technique keeps Spc: Specular Color, Specular Strength and Glossiness " +
                                "declared (Glossiness at or below 0 becomes 1.0 under SLSF1 Specular)";
        build.Confirm("specular: pow(sat(N.H), Glossiness) x light x mask x (Specular Color x Specular Strength), " +
                      "added after the vertex-color multiply, only under the Spc technique bit (SLSF1 0 or SLSF2 9); " +
                      "Glossiness at or below 0 becomes 1.0 when SLSF1 Specular is set (0x00e313b5..0x00e31406)");
    }

    private static string SpecularAbsence(NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique)
    {
        if ((view.ShaderFlags1 & NifSkyrimShaderFlags.Specular) == 0 &&
            (view.ShaderFlags2 & NifSkyrimShaderFlags.MultiIndexSnow) == 0)
        {
            return "no Spc technique bit (SLSF1 0 and SLSF2 9 clear): no specular, glossiness unused (the stored " +
                   "values stay native)";
        }

        return (technique.Flags1 & NifSkyrimShaderFlags.Specular) == 0 &&
               (view.ShaderFlags1 & NifSkyrimShaderFlags.Specular) != 0
            ? "SLSF1 Specular cleared at load: Specular Color x Specular Strength is black (0x00e314c2..0x00e314f9)"
            : "the loaded technique has no Spc variant (FindLoadedTechniqueID stripped it): no specular";
    }

    private static void LightingEmission(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique, JsonObject facts, Rows rows)
    {
        var block = view.Block;
        var ownEmit = (view.ShaderFlags1 & NifSkyrimShaderFlags.OwnEmit) != 0;
        build.EmissiveColor = ownEmit ? Finite(owner, block, view.EmissiveColor, "Emissive Color", rows) : Vector3.Zero;
        build.EmissiveMultiplier = Finite(owner, block, view.EmissiveMultiple, "Emissive Multiple", rows);
        facts["emissiveRule"] = ownEmit
            ? "SLSF1 22 Own_Emit set: the stored Emissive Color, and Emissive Multiple kept separate"
            : "SLSF1 22 Own_Emit clear: the constructor's black emission (the stored color is never copied)";
        build.Confirm("emission: LoadBinary copies Emissive Color only under SLSF1 22 Own_Emit, else the constructor's " +
                      "black stays (0x00e30a20..0x00e30a3a); EmitColor = color x Emissive Multiple, uploaded every " +
                      "draw (GetEmitColor 0x00e5ccb0)");
        if (build.EmissiveColor is not { } color || build.EmissiveMultiplier is not { } multiple ||
            color * multiple == Vector3.Zero)
        {
            return;
        }

        var glow = technique.UniqueFeature == NifSkyrimShaderTechnique.Glowmap &&
                   view.ShaderType == NifSkyrimLightingShaderView.GlowType;
        rows.Approximate("Emission", new JsonArray(NifModelNativeValues.Float(color.X), NifModelNativeValues.Float(color.Y),
                NifModelNativeValues.Float(color.Z), NifModelNativeValues.Float(multiple)),
            "TESV.exe adds EmitColor (Emissive Color x Emissive Multiple" + (glow ? ", times the glow texel" : "") +
            ") into the light sum, ambient + EmitColor + direct light, which then multiplies the diffuse texture " +
            "and the vertex color (every lighting pixel shader: 7,852 add it, the 800 glow shaders mad it with the " +
            "glow map sample); Shared's emission is additive and independent of the base color, so the export adds it " +
            "unmultiplied: exact only where diffuse x vertex color is white");
    }

    /// <summary>Depth and culling from the two flag words (the key stores no such property).</summary>
    private static void RenderState(NifModelMaterialBuild build, uint flags1, uint flags2)
    {
        var decal = (flags1 & (NifSkyrimShaderFlags.Decal | NifSkyrimShaderFlags.DynamicDecal)) != 0;
        build.Depth = new SceneDepthState((flags1 & NifSkyrimShaderFlags.ZBufferTest) != 0,
            (flags2 & NifSkyrimShaderFlags.ZBufferWrite) != 0 && !decal, SceneCompareFunction.LessEqual);
        build.Confirm("depth: SLSF1 31 ZBuffer_Test and SLSF2 0 ZBuffer_Write (SetupGeometry 0x00e5b103..0x00e5b135), " +
                      "compare LessEqual (SetDefaultRenderStates SetZFunc(3)); a Decal or Dynamic_Decal drops the " +
                      "depth write (0x00e6ef74..0x00e6efd2)");
        if ((flags2 & NifSkyrimShaderFlags.DoubleSided) == 0)
        {
            return;
        }

        if ((flags2 & NifSkyrimShaderFlags.NoTransparencyMultisampling) == 0)
        {
            build.Cull = SceneCullMode.None;
            build.Confirm("SLSF2 4 Double_Sided selects the two-sided batch sublists, drawn with D3DCULL_NONE " +
                          "(GetTwoSidedBatchRendererFlag 0x00e70a10, RenderBatches 0x00e6ddd0)");
        }
        else
        {
            build.Confirm("SLSF2 22 No_Transparency_Multisampling forces batch sublist 4, culled clockwise, even " +
                          "with Double_Sided set");
        }
    }

    private static void LightingVertexColors(NifModelMaterialBuild build, NifSkyrimShaderTechnique technique)
    {
        var colors = technique.Has(NifSkyrimShaderTechnique.VertexColorFeature);
        var source = colors && technique.UniqueFeature != NifSkyrimShaderTechnique.Hair
            ? SceneVertexColorSource.AmbientDiffuse
            : SceneVertexColorSource.Ignore;
        build.VertexColorUse = new SceneVertexColorUse(source, SceneVertexLightingMode.EmissiveAmbientDiffuse,
            Vector4.One, technique.VertexAlphaIsOpacity);
        build.Confirm("vertex colors: SLSF2 5 Vertex_Colors (the Vc bit; vertex shader 0x0 writes COLOR = 1) " +
                      "multiplies the lit diffuse by VC.rgb, except the Hair technique, which uses VC.g as its tint " +
                      "weight only; vertex alpha is opacity whenever Vc is on, except the loaded Tree, LODObj, LODObjHD " +
                      "and MTLand techniques; SLSF1 3 Vertex_Alpha is never read (verifier rows 1a to 1c)");
    }

    private static void LightingFlagRows(NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique,
        Rows rows)
    {
        foreach (var (mask, name, reason) in NifSkyrimShaderFlags.UncarriedFlags1)
        {
            if ((view.ShaderFlags1 & mask) != 0)
            {
                var value = mask is NifSkyrimShaderFlags.Refraction or NifSkyrimShaderFlags.FireRefraction
                    ? NifModelNativeValues.Float(view.RefractionStrength)
                    : null;
                rows.Uncarry("SLSF1 " + name, value, reason);
            }
        }

        foreach (var (mask, name, reason) in NifSkyrimShaderFlags.LightingFlags2)
        {
            if ((view.ShaderFlags2 & mask) != 0)
            {
                rows.Uncarry("SLSF2 " + name, null, reason);
            }
        }

        var unique = technique.UniqueFeature;
        if (unique == NifSkyrimShaderTechnique.MultiIndexSnow)
        {
            rows.Uncarry("SLSF2 Multi_Index_Snow", null,
                "the loaded MultiIndexTriShapeSnow technique (SLSF2 9 with SLSF1 23) draws projected snow and its " +
                "sparkle; no Shared carrier");
        }

        if (technique.Has(NifSkyrimShaderTechnique.AnisotropicFeature))
        {
            rows.Uncarry("SLSF2 Anisotropic_Lighting", null, "the anisotropic technique bit survives; no Shared carrier");
        }

        if (unique == NifSkyrimShaderTechnique.MultiLayerParallax)
        {
            rows.Uncarry("SLSF2 Multi_Layer_Parallax", null,
                "the loaded MultiLayerParallax technique draws an inner layer (slot 6) under the surface; no Shared " +
                "carrier");
        }

        if (technique.Has(NifSkyrimShaderTechnique.SoftLightingFeature))
        {
            rows.Uncarry("SLSF2 Soft_Lighting", NifModelNativeValues.Float(view.LightingEffect1),
                "soft (subsurface) lighting through slot 2's soft-lighting map; Lighting Effect 1 is its rolloff " +
                "(SetSubSurfaceLightRolloff, LightingEffectParams.x); no Shared carrier");
        }

        if (technique.Has(NifSkyrimShaderTechnique.RimLightingFeature))
        {
            rows.Uncarry("SLSF2 Rim_Lighting", NifModelNativeValues.Float(view.LightingEffect2),
                "rim lighting through slot 2's rim-light map; Lighting Effect 2 is the pow exponent (SetRimLightPower, " +
                "LightingEffectParams.y); no Shared carrier");
        }

        if (technique.Has(NifSkyrimShaderTechnique.BackLightingFeature))
        {
            rows.Uncarry("SLSF2 Back_Lighting", null,
                "back lighting through slot 7's back-light mask; it reads no Lighting Effect value; no Shared carrier");
        }

        if (unique == NifSkyrimShaderTechnique.Tree)
        {
            rows.Uncarry("SLSF2 Tree_Anim", null,
                "the loaded Tree technique sways the vertices in the wind (TreeParams.z x VC.a is the flutter " +
                "amplitude) and never takes vertex alpha as opacity; the wind has no Shared carrier");
        }
    }

    /// <summary>One uncarried row per type-specific field the loaded technique reads and Shared cannot carry.</summary>
    private static void LightingTypeRows(NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique,
        Rows rows)
    {
        string[] fields = (view.ShaderType, technique.UniqueFeature) switch
        {
            (NifSkyrimLightingShaderView.MultiLayerParallaxType, NifSkyrimShaderTechnique.MultiLayerParallax) =>
                ["Parallax Inner Layer Thickness", "Parallax Refraction Scale", "Parallax Inner Layer Texture Scale"],
            (NifSkyrimLightingShaderView.SparkleSnowType, NifSkyrimShaderTechnique.MultiIndexSnow) =>
                ["Sparkle Parameters"],
            (NifSkyrimLightingShaderView.EyeEnvironmentMapType, NifSkyrimShaderTechnique.Eye) =>
                ["Left Eye Reflection Center", "Right Eye Reflection Center"],
            _ => []
        };
        foreach (var field in fields)
        {
            if (view.Block.Root.TryGet(field, out var value))
            {
                rows.Uncarry(field, NifModelNativeValues.ToJson(value), string.Create(CultureInfo.InvariantCulture,
                    $"a parameter the loaded {NifSkyrimShaderTechnique.UniqueName(technique.UniqueFeature)} technique " +
                    $"reads (Shader Type {view.ShaderType}); no Shared carrier"));
            }
        }
    }

    private static void TextureSetLayers(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, NifSkyrimShaderTechnique technique, int sampler,
        SceneTextureTransform? transform, Rows rows)
    {
        var setIndex = view.TextureSet;
        if (setIndex < 0)
        {
            build.Facts["textureSet"] = "none";
            return;
        }

        if (owner.OmitWithoutUvSets(build, setIndex, "texture set"))
        {
            return;
        }

        var setBlock = owner.State.Blocks[setIndex];
        if (!string.Equals(setBlock.Type, "BSShaderTextureSet", StringComparison.Ordinal))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"A {view.Block.Type} links block {setIndex} ({setBlock.Type}) as its Texture Set; it must be a " +
                $"BSShaderTextureSet."));
        }

        NifModelPropertyFields.RequireComplete(setBlock);
        var set = NifTextureSetView.Read(setBlock);
        build.TypedBlocks.Add(setIndex);
        build.Facts["textureSet"] = new JsonObject { ["block"] = setIndex, ["count"] = set.Textures.Count };
        build.Confirm("texture-set slots: SetupMaterial's case for the loaded unique feature (0x00e5a630, jump table " +
                      "0x00e5ac90) and its common tail (soft, rim and back-light maps, model-space specular), over the " +
                      "fields each material class's LoadTextureSet fills (verifier row 4e)");
        var slots = new SlotContext(owner, build, view, technique, setIndex, sampler, transform);
        for (var slot = 0; slot < set.Textures.Count; slot++)
        {
            var path = set.Textures[slot];
            if (!string.IsNullOrWhiteSpace(path.Text))
            {
                slots.Add(slot, path);
            }
        }

        var slot5Empty = set.Textures.Count <= 5 || string.IsNullOrWhiteSpace(set.Textures[5].Text);
        if (slots.EnvironmentBound && slot5Empty && slots.Slot1 is { } normalMap)
        {
            var mask = Bind(owner, normalMap, SceneTextureLayerRole.EnvironmentMask, setIndex, sampler, transform);
            NifModelMaterialReader.AddLayer(build,
                NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.EnvironmentMask, mask, swizzle: AlphaEverywhere),
                NormalAlphaMaskOrigin, setIndex, "product, the mask from the alpha channel",
                NifModelLayerOrigin.TextureSetSlot(1));
            build.Confirm("an empty slot 5 binds the default normal map to texture 5 with EnvmapData.y = 0, so the " +
                          "environment mask is the normal map's alpha (lrp r0.w, EnvmapData.y, mask.r, normal.a; " +
                          "Envmap, Eye and MultiLayerParallax; verifier row 4a)");
        }

        if (slots.EnvironmentBound)
        {
            rows.Uncarry("Environment term", null,
                "TESV.exe: cube x mask x scale x envmap LOD fade x (ambient + EmitColor + direct light), added after " +
                "the vertex-color multiply, so it is lit and is tinted by neither the base color nor the vertex color; " +
                "Shared's environment layers carry no lighting or combination rule");
        }

        SpecularLayer(build, view, technique, slots, setIndex);
    }

    private static void SpecularLayer(NifModelMaterialBuild build, NifSkyrimLightingShaderView view,
        NifSkyrimShaderTechnique technique, SlotContext slots, int setIndex)
    {
        if (!technique.Has(NifSkyrimShaderTechnique.SpecularFeature))
        {
            build.Facts["specular"] = "not bound: " + SpecularAbsence(view, technique);
            return;
        }

        if (technique.Has(NifSkyrimShaderTechnique.ModelSpaceNormalFeature))
        {
            build.Facts["specular"] = "model space: texture set slot 7's red channel, when the slot names a file";
            return;
        }

        if (slots.Normal is not { } gloss)
        {
            build.Facts["specular"] = "not bound: the Spc technique bit survives but texture set slot 1 is empty";
            return;
        }

        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.Specular, gloss),
            "texture set slot 1 alpha (normal-map gloss)", setIndex, "product", NifModelLayerOrigin.NormalMapGloss);
        build.Facts["specular"] = "the normal map's alpha (tangent space, Spc)";
    }

    private static void ApplyEffect(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block, Rows rows)
    {
        var facts = view.ToJson();
        facts["block"] = block.Index;
        build.Facts["shade"] = facts;
        build.Confirm("Skyrim BSEffectShaderProperty mapping: " + Evidence);
        EffectBaseColor(owner, build, view, block, facts, rows);
        build.Unlit = !view.Has2(NifSkyrimShaderFlags.EffectLighting);
        build.Confirm("effect lighting: lit only with SLSF2 30 Effect_Lighting (and the INI bLightingEnabled, " +
                      "default on): color x lerp(1, directional + 4 point lights, influence); unlit: color x lerp(1, " +
                      "external emittance or white, influence); influence = Shader Misc Params byte 1 / 255, a 0 " +
                      "byte keeping the default 255 (0x00e470a9, 0x00e6a930)");
        var influence = view.LightingInfluence == 0 ? 255u : view.LightingInfluence;
        facts["lightingInfluenceRule"] = view.LightingInfluence == 0
            ? "byte 1 is 0: the default influence 255 stays"
            : "byte 1 / 255";
        if (influence != 255 && (!build.Unlit || view.Has1(NifSkyrimShaderFlags.ExternalEmittance)))
        {
            rows.Uncarry("Lighting Influence", influence, !build.Unlit
                ? "the color is lerp(1, directional + 4 point lights, influence / 255) times the base; the partial " +
                  "lighting weight has no Shared carrier, so the material is fully lit"
                : "the color is lerp(1, the reference's external emittance, influence / 255) times the base; no " +
                  "Shared carrier");
        }

        RenderState(build, view.ShaderFlags1, view.ShaderFlags2);
        var colors = view.Has2(NifSkyrimShaderFlags.VertexColors) || build.GeometryStoresColors;
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, colors);
        build.Confirm("effect vertex colors: (r s, g s, b s, a) x VC x texture, so vertex alpha is opacity whenever " +
                      "vertex colors are on; SetupGeometry (0x00e47590) turns SLSF2 5 on whenever the data stores " +
                      "colors; SLSF1 3 Vertex_Alpha is never read");
        EffectFlagRows(view, rows);
        Falloff(owner, build, view, block, rows);
        var sampler = Sampler(owner, build, view.TextureClampMode, block, "Shader Misc Params Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, rows);
        if (string.IsNullOrWhiteSpace(view.SourceTexture.Text))
        {
            build.Facts["sourceTexture"] = "none";
        }
        else if (!owner.OmitWithoutUvSets(build, block.Index, "effect Source Texture"))
        {
            var binding = Bind(owner, view.SourceTexture, SceneTextureLayerRole.BaseColor, block.Index, sampler,
                transform);
            NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.BaseColor, binding),
                "effect Source Texture", block.Index, "product", NifModelLayerOrigin.ShaderFileName);
        }

        Palette(build, view, rows);
    }

    private static void EffectBaseColor(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block, JsonObject facts, Rows rows)
    {
        var stored = view.BaseColor;
        var scaled = new Vector4(stored.X * view.BaseColorScale, stored.Y * view.BaseColorScale,
            stored.Z * view.BaseColorScale, stored.W);
        if (IsFinite(scaled))
        {
            build.BaseColor = scaled;
            facts["baseColorRule"] = "Base Color RGB times Base Color Scale, Base Color alpha as stored";
            build.Confirm("effect base color: (Base Color RGB x Base Color Scale, Base Color alpha) x VC x the " +
                          "Source Texture (BSEffectShader::SetupMaterial 0x00e69600; investigator row 13)");
            return;
        }

        owner.NonFiniteOptional(block, "Base Color or Base Color Scale");
        rows.Uncarry("Base Color", null, "not finite (or its scaled product is not): the base color keeps white");
    }

    private static void EffectFlagRows(NifSkyrimEffectShaderView view, Rows rows)
    {
        foreach (var (mask, name, reason) in NifSkyrimShaderFlags.UncarriedFlags1)
        {
            if ((view.ShaderFlags1 & mask) != 0)
            {
                rows.Uncarry("SLSF1 " + name, mask == NifSkyrimShaderFlags.SoftEffect
                    ? NifModelNativeValues.Float(view.SoftFalloffDepth)
                    : null, reason);
            }
        }

        foreach (var (mask, name, reason) in NifSkyrimShaderFlags.EffectFlags2)
        {
            if ((view.ShaderFlags2 & mask) != 0)
            {
                rows.Uncarry("SLSF2 " + name, null, reason);
            }
        }
    }

    private static void Falloff(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block, Rows rows)
    {
        if (!float.IsFinite(view.FalloffStartAngle) || !float.IsFinite(view.FalloffStopAngle) ||
            !float.IsFinite(view.FalloffStartOpacity) || !float.IsFinite(view.FalloffStopOpacity))
        {
            owner.NonFiniteOptional(block, "Falloff");
            return;
        }

        var enabled = view.Has1(NifSkyrimShaderFlags.UseFalloff);
        build.ViewAngleOpacity = new SceneViewAngleOpacity(view.FalloffStartAngle, view.FalloffStopAngle,
            view.FalloffStartOpacity, view.FalloffStopOpacity, true, enabled,
            provenance: build.EngineRulesAssumed ? SceneValueProvenance.Assumed : SceneValueProvenance.ReverseEngineered,
            evidence: (build.EngineRulesAssumed ? NifModelMaterialBuild.CarriedOverPrefix : "") +
                      "TESV.exe falloff vertex shader 0x292: t = sat((abs(N.V) - start) / (stop - start)), the " +
                      "opacity lerps start to stop by t^2 (3 - 2t) and multiplies alpha only; active exactly with " +
                      "SLSF1 6 Use_Falloff (0x00e47d55); the endpoints are exact, the curve is smoothstep, not this " +
                      "contract's linear ramp");
        if (!enabled || view.FalloffStartOpacity.CompareTo(view.FalloffStopOpacity) == 0)
        {
            return;
        }

        rows.Approximate("Falloff curve", new JsonArray(NifModelNativeValues.Float(view.FalloffStartAngle),
                NifModelNativeValues.Float(view.FalloffStopAngle), NifModelNativeValues.Float(view.FalloffStartOpacity),
                NifModelNativeValues.Float(view.FalloffStopOpacity)),
            "TESV.exe weights the opacity by a smoothstep t^2 (3 - 2t) of t = sat((abs(N.V) - start) / (stop - start)) " +
            "(all 52 effect vertex shaders reading FalloffData); Shared's SceneViewAngleOpacity is linear, so the " +
            "endpoints are exact and the curve between them is approximated" +
            (view.FalloffStartAngle.CompareTo(view.FalloffStopAngle) == 0
                ? "; a zero span is a step in the engine, not the contract's constant degenerate weight"
                : ""));
    }

    private static void Palette(NifModelMaterialBuild build, NifSkyrimEffectShaderView view, Rows rows)
    {
        var grey = !string.IsNullOrWhiteSpace(view.GreyscaleTexture.Text);
        var color = grey && view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteColor);
        var alpha = grey && view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteAlpha);
        if (grey)
        {
            NifModelMaterialReader.Omit(build, "effect Greyscale Texture", color || alpha
                ? "the greyscale-to-palette lookup (SLSF1 bits 4 and 5) has no Shared carrier; the Source Texture is " +
                  "bound unmapped"
                : "neither greyscale-to-palette flag (SLSF1 bits 4 and 5) is set, so the palette is not sampled");
        }
        else if (view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteColor) ||
                 view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteAlpha))
        {
            build.Facts["palette"] = "a greyscale-to-palette flag without a Greyscale Texture: the plain path " +
                                     "(DetermineTechniqueID 0x00e47ce0 needs both)";
        }

        var path = NifModelNativeValues.Text(view.GreyscaleTexture.RawBytes.Span);
        if (color)
        {
            rows.Uncarry("Greyscale_To_PaletteColor", path,
                "TESV.exe: rgb = palette(u = Source Texture green, v = Base Color red x VC red) x Base Color Scale, " +
                "Base Color green and blue unused; the bound Source Texture and Base Color RGB x scale are not the " +
                "engine's color; no Shared carrier");
        }

        if (alpha)
        {
            rows.Uncarry("Greyscale_To_PaletteAlpha", path.DeepClone(),
                "TESV.exe: alpha = palette(u = Source Texture alpha, v = Base Color alpha x VC alpha x falloff x " +
                "property alpha).alpha; no Shared carrier");
        }
    }

    private static int Sampler(NifModelMaterialReader owner, NifModelMaterialBuild build, uint clamp,
        NifDecodedBlock block, string field)
    {
        build.Confirm("one sampler from the shader's texture clamp mode for every material texture " +
                      "(MaterialSetupTexture 0x00e5c060; address tables U (3,3,1,1), V (3,1,3,1))");
        if (NifModelRenderStateMapping.Clamp(clamp) is { } wrap)
        {
            return owner.Sampler(new SceneSampler(wrap.U, wrap.V));
        }

        owner.Undefined(block, field, clamp, "the sampler wraps in both directions as an assumption");
        build.Assume(string.Create(CultureInfo.InvariantCulture,
            $"undefined {field} {clamp}: wrap in both directions (Assumed)"));
        return owner.Sampler(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat));
    }

    /// <summary>
    ///     The UV Offset and UV Scale as one texture transform (uv * scale + offset), null when they are the identity; a
    ///     non-finite pair is an uncarried row and no transform.
    /// </summary>
    private static SceneTextureTransform? UvTransform(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifDecodedBlock block, Vector2 offset, Vector2 scale, Rows rows)
    {
        if (offset == Vector2.Zero && scale == Vector2.One)
        {
            return null;
        }

        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || !float.IsFinite(scale.X) ||
            !float.IsFinite(scale.Y))
        {
            owner.NonFiniteOptional(block, "UV Offset or UV Scale");
            rows.Uncarry("UV Offset/UV Scale", null, "not finite: the layers keep the identity transform");
            return null;
        }

        build.Confirm("UV Offset and UV Scale: every UV-sampled texture reads uv x scale + offset (TexcoordOffset = " +
                      "(offset, scale); mad oT, uv, TO.zw, TO.xy in all 608 vertex shaders declaring it)");
        return new SceneTextureTransform(offset, scale);
    }

    private static SceneTextureBinding Bind(NifModelMaterialReader owner, NifSizedStringValue path,
        SceneTextureLayerRole role, int sourceBlock, int sampler, SceneTextureTransform? transform)
    {
        var image = owner.Textures.Resolve(path.Text, path.RawBytes, role, sourceBlock);
        return new SceneTextureBinding(image, sampler) { Transform = transform };
    }

    private static Vector3? Finite(NifModelMaterialReader owner, NifDecodedBlock block, Vector3 value, string field,
        Rows rows)
    {
        if (IsFinite(value))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        rows.Uncarry(field, null, "not finite: left undeclared");
        return null;
    }

    private static float? Finite(NifModelMaterialReader owner, NifDecodedBlock block, float value, string field,
        Rows rows)
    {
        if (float.IsFinite(value))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        rows.Uncarry(field, NifModelNativeValues.Float(value), "not finite: left undeclared");
        return null;
    }

    private static uint StoredFlags(NifDecodedBlock block, string field)
    {
        return block.Root.TryGet(field, out var value) && value is NifIntegerValue integer ? (uint)integer.RawBits : 0u;
    }

    private static string Names(JsonArray rows)
    {
        return rows.Count == 0
            ? ""
            : " (" + string.Join(", ", rows.Select(row => row!["field"]!.GetValue<string>())) + ")";
    }

    private static JsonArray Color(Vector3 value)
    {
        return new JsonArray(NifModelNativeValues.Float(value.X), NifModelNativeValues.Float(value.Y),
            NifModelNativeValues.Float(value.Z));
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static bool IsFinite(Vector4 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
    }

    /// <summary>The material's two fidelity-row lists: features with no carrier, and features carried approximately.</summary>
    private sealed class Rows
    {
        /// <summary>The <c>uncarried</c> rows (<c>{field, value, reason}</c>).</summary>
        public JsonArray Uncarried { get; } = new();

        /// <summary>The <c>approximated</c> rows (<c>{field, value, reason}</c>, the reason holding the engine's formula).</summary>
        public JsonArray Approximated { get; } = new();

        public void Uncarry(string field, JsonNode? value, string reason)
        {
            Uncarried.Add((JsonNode)new JsonObject { ["field"] = field, ["value"] = value, ["reason"] = reason });
        }

        public void Approximate(string field, JsonNode? value, string reason)
        {
            Approximated.Add((JsonNode)new JsonObject { ["field"] = field, ["value"] = value, ["reason"] = reason });
        }
    }

    /// <summary>
    ///     The texture-set slot roles of one BSLightingShaderProperty under its loaded technique (SetupMaterial
    ///     0x00e5a630 with its jump table and common tail; each material class's LoadTextureSet, verifier row 4e).
    /// </summary>
    private sealed class SlotContext
    {
        private readonly NifModelMaterialBuild _build;
        private readonly NifModelMaterialReader _owner;
        private readonly int _sampler;
        private readonly int _setIndex;
        private readonly NifSkyrimShaderTechnique _technique;
        private readonly SceneTextureTransform? _transform;
        private readonly uint _type;
        private readonly int _unique;
        private readonly NifSkyrimLightingShaderView _view;

        public SlotContext(NifModelMaterialReader owner, NifModelMaterialBuild build, NifSkyrimLightingShaderView view,
            NifSkyrimShaderTechnique technique, int setIndex, int sampler, SceneTextureTransform? transform)
        {
            _owner = owner;
            _build = build;
            _view = view;
            _technique = technique;
            _setIndex = setIndex;
            _sampler = sampler;
            _transform = transform;
            _type = view.ShaderType;
            _unique = technique.UniqueFeature;
        }

        /// <summary>The bound tangent-space normal map, if any.</summary>
        public SceneTextureBinding? Normal { get; private set; }

        /// <summary>Slot 1's path (tangent or model space), if filled.</summary>
        public NifSizedStringValue? Slot1 { get; private set; }

        /// <summary>True once slot 4 is bound as the environment cube.</summary>
        public bool EnvironmentBound { get; private set; }

        /// <summary>Binds or omits one filled slot.</summary>
        public void Add(int slot, NifSizedStringValue path)
        {
            var origin = string.Create(CultureInfo.InvariantCulture, $"texture set slot {slot}");
            switch (slot)
            {
                case 0:
                    Layer(SceneTextureLayerRole.BaseColor, path, slot, null, null, "product");
                    break;
                case 1:
                    Slot1 = path;
                    NormalMap(path, origin);
                    break;
                case 2:
                    SoftRimOrGlow(path, origin);
                    break;
                case 3:
                    Height(path, origin);
                    break;
                case 4:
                    EnvironmentCube(path, origin);
                    break;
                case 5:
                    EnvironmentMask(path, origin);
                    break;
                case 6:
                    Omit(origin, Slot6Reason());
                    break;
                case 7:
                    SpecularOrBackLight(path, origin);
                    break;
                default:
                    Omit(origin, NotSampled(slot));
                    break;
            }
        }

        private void NormalMap(NifSizedStringValue path, string origin)
        {
            if (_technique.Has(NifSkyrimShaderTechnique.ModelSpaceNormalFeature))
            {
                Omit(origin, "a model-space normal map (SLSF1 bit 12 Model_Space_Normals): TESV.exe decodes it as " +
                             "(x, y, z) = (R, B, G) x 2 - 1 (pixel shader p405, all 1,044 Msn shaders read x, z, y), " +
                             "and Shared declares tangent-space normal layers only");
                return;
            }

            Normal = Layer(SceneTextureLayerRole.Normal, path, 1, null, null, "product");
            NifModelMaterialReader.DeclareNormalGreen(_build);
        }

        private void SoftRimOrGlow(NifSizedStringValue path, string origin)
        {
            var softRim = SoftRimReason();
            if (_unique == NifSkyrimShaderTechnique.Glowmap && _type == NifSkyrimLightingShaderView.GlowType)
            {
                Layer(SceneTextureLayerRole.Glow, path, 2, null, null, "product");
                if (softRim is not null)
                {
                    Omit(SoftOrRimOrigin, softRim);
                }

                return;
            }

            var facegen = _unique == NifSkyrimShaderTechnique.Facegen && _type == NifSkyrimLightingShaderView.FacegenType;
            string reason;
            if (softRim is not null)
            {
                reason = softRim + (facegen ? "; the Facegen technique also samples it as its subsurface map" : "");
            }
            else if (facegen)
            {
                reason = "the Facegen technique's subsurface map (texture 9 from material +0x78): no Shared carrier";
            }
            else
            {
                reason = NotSampled(2);
            }

            Omit(origin, reason);
        }

        private string? SoftRimReason()
        {
            var soft = _technique.Has(NifSkyrimShaderTechnique.SoftLightingFeature);
            var rim = _technique.Has(NifSkyrimShaderTechnique.RimLightingFeature);
            if (!soft && !rim)
            {
                return null;
            }

            string role;
            if (soft && rim)
            {
                role = SoftLightingMap + " and the " + RimLightMap;
            }
            else
            {
                role = soft ? SoftLightingMap : RimLightMap;
            }

            return "sampled as the " + role + " (texture 9, SubSurface, from material +0x44 under the surviving Sss or " +
                   "Rim technique bit, any Shader Type; 0x00e5abc4..0x00e5ac28): no Shared carrier";
        }

        private void Height(NifSizedStringValue path, string origin)
        {
            if (_unique == NifSkyrimShaderTechnique.ParallaxUnique && _type == NifSkyrimLightingShaderView.ParallaxType)
            {
                Layer(SceneTextureLayerRole.Parallax, path, 3, null, null, "product");
                return;
            }

            string reason;
            if (_unique == NifSkyrimShaderTechnique.Facegen && _type == NifSkyrimLightingShaderView.FacegenType)
            {
                reason = "the Facegen technique's detail map (texture 8 from material +0x74): no Shared carrier";
            }
            else if (_type == NifSkyrimLightingShaderView.ParallaxOcclusionType)
            {
                reason = "a parallax-occlusion height map: no ParallaxOcc pixel shader ships, so the plain technique " +
                         "draws and never samples it (verifier row 4c)";
            }
            else
            {
                reason = NotSampled(3);
            }

            Omit(origin, reason);
        }

        private void EnvironmentCube(NifSizedStringValue path, string origin)
        {
            var (active, scale, field) = EnvironmentRole();
            if (!active)
            {
                Omit(origin, NotSampled(4));
                return;
            }

            if (scale is not { } value || !float.IsFinite(value))
            {
                Omit(origin, "the " + field + " is absent or not finite");
                return;
            }

            Layer(SceneTextureLayerRole.Environment, path, 4, new Vector4(value), null, "product");
            EnvironmentBound = true;
            _build.Confirm("environment: EnvmapData.x is the " + field + " (SetupMaterial uploads it with the mask " +
                          "flag; investigator row 12)");
        }

        private void EnvironmentMask(NifSizedStringValue path, string origin)
        {
            if (!EnvironmentRole().Active)
            {
                Omit(origin, NotSampled(5));
                return;
            }

            Layer(SceneTextureLayerRole.EnvironmentMask, path, 5, null, RedEverywhere, "product, the mask from red");
            _build.Confirm("environment mask: slot 5's red channel (lrp r0.w, EnvmapData.y, mask.r, normal.a in the " +
                          "Envmap shaders; the Eye and MultiLayerParallax shaders take the same mask switch)");
        }

        private string Slot6Reason()
        {
            return (_unique, _type) switch
            {
                (NifSkyrimShaderTechnique.Facegen, NifSkyrimLightingShaderView.FacegenType) =>
                    "the Facegen technique's tint map (texture 7 from material +0x70), an overlay of the diffuse: no " +
                    "Shared carrier",
                (NifSkyrimShaderTechnique.MultiLayerParallax, NifSkyrimLightingShaderView.MultiLayerParallaxType) =>
                    "the MultiLayerParallax technique's inner layer (texture 14 from material +0x70): no Shared carrier",
                _ => NotSampled(6)
            };
        }

        private void SpecularOrBackLight(NifSizedStringValue path, string origin)
        {
            var backLight = _technique.Has(NifSkyrimShaderTechnique.BackLightingFeature)
                ? "the back-light mask (texture 15 from material +0x48 under the surviving Bk technique bit): no " +
                  "Shared carrier"
                : null;
            if (_technique.Has(NifSkyrimShaderTechnique.SpecularFeature) &&
                (_technique.Has(NifSkyrimShaderTechnique.ModelSpaceNormalFeature) ||
                 _technique.Has(NifSkyrimShaderTechnique.ModelSpaceSpecularFeature)))
            {
                Layer(SceneTextureLayerRole.Specular, path, 7, null, AlphaFromRed, "product, alpha from the red channel");
                _build.Confirm("model-space specular: slot 7 (material +0x48) binds as the specular map under Spc with " +
                              "Msn or Msnspu, its red channel the mask (pixel shader p405; verifier row 4e)");
                if (backLight is not null)
                {
                    Omit(BackLightOrigin, backLight);
                }

                return;
            }

            Omit(origin, backLight ?? NotSampled(7));
        }

        private (bool Active, float? Scale, string Field) EnvironmentRole()
        {
            return (_unique, _type) switch
            {
                (NifSkyrimShaderTechnique.Envmap, NifSkyrimLightingShaderView.EnvironmentMapType) =>
                    (true, _view.EnvironmentMapScale, "Environment Map Scale"),
                (NifSkyrimShaderTechnique.Envmap, NifSkyrimLightingShaderView.EyeEnvironmentMapType) or
                    (NifSkyrimShaderTechnique.Eye, NifSkyrimLightingShaderView.EyeEnvironmentMapType) =>
                    (true, _view.EyeCubemapScale, "Eye Cubemap Scale"),
                (NifSkyrimShaderTechnique.MultiLayerParallax, NifSkyrimLightingShaderView.MultiLayerParallaxType) =>
                    (true, _view.ParallaxEnvmapStrength, "Parallax Envmap Strength"),
                _ => (false, null, "")
            };
        }

        private string NotSampled(int slot)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the loaded {NifSkyrimShaderTechnique.UniqueName(_unique)} technique does not sample texture set " +
                $"slot {slot} on a Shader Type {_type} material (SetupMaterial 0x00e5a630)");
        }

        private SceneTextureBinding Layer(SceneTextureLayerRole role, NifSizedStringValue path, int slot,
            Vector4? constant, SceneTextureSwizzle? swizzle, string equation)
        {
            var binding = Bind(_owner, path, role, _setIndex, _sampler, _transform);
            NifModelMaterialReader.AddLayer(_build, NifModelLayerAlgebra.Modulate(role, binding, constant, swizzle),
                string.Create(CultureInfo.InvariantCulture, $"texture set slot {slot}"), _setIndex, equation,
                NifModelLayerOrigin.TextureSetSlot(slot));
            return binding;
        }

        private void Omit(string origin, string reason)
        {
            NifModelMaterialReader.Omit(_build, origin, reason);
        }
    }
}

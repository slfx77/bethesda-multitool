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
///         Exact where Shared has a carrier, reported where it has none, never dropped silently. Every stored value stays
///         in the material's <c>bmt.nif.material</c> row (<c>shade</c>, every field as stored). A texture-set slot the
///         shader does not sample, or samples for a purpose Shared has no layer role for, is an <c>omittedLayers</c> row
///         with its reason; a stored feature with a visible effect and no carrier (refraction, rim, soft and back
///         lighting, decals, the type-specific parallax, sparkle and eye fields, the effect shader's palette and soft
///         depth) is an <c>uncarried</c> row; one <see cref="UncarriedDiagnostic" /> diagnostic per shader block names
///         them. Flags whose effect is a pipeline hint on a static export (shadows, LOD, fade, skinning) are kept as the
///         raw flag words only.
///     </para>
///     <para>
///         BSLightingShaderProperty slot roles follow nif.xml's BSLightingShaderType documentation (nif.xml:5169-5260),
///         whose TS numbers are 1-based: slot 0 base color; slot 1 the tangent-space normal map, unless SLSF1 bit 12
///         Model_Space_Normals makes it model space (no Shared carrier: omitted); slot 2 the glow map of Shader Type 2 with
///         SLSF2 Glow_Map; slot 3 the height map of Shader Type 3 with SLSF1 Parallax; slots 4 and 5 the environment cube
///         and mask of Shader Type 1 with SLSF1 Environment_Mapping (constant: Environment Map Scale) or Shader Type 16 with
///         Eye_Environment_Mapping (constant: Eye Cubemap Scale); slot 7 the specular map of a model-space shader. All of
///         it is Assumed (no engine code was read for K4); the retail census agrees with every rule on every shader
///         (receipts/k4-census.json: the type-2, type-3 and environment flags are set on exactly their shader types, slot 7
///         names an <c>_s</c> map on all 3,708 model-space shaders that fill it and on no tangent-space shader).
///     </para>
/// </remarks>
internal static class NifSkyrimShaderMaterial
{
    /// <summary>Diagnostic code naming one Skyrim shader block's features that have no Shared carrier.</summary>
    public const string UncarriedDiagnostic = "bmt.nif.skyrim-shader-uncarried";

    /// <summary>The Skyrim water shader (no typed vocabulary, as WaterShaderProperty).</summary>
    public const string WaterType = "BSWaterShaderProperty";

    /// <summary>The evidence every Skyrim shader assumption cites.</summary>
    public const string Evidence =
        "Assumed from nif.xml (BSLightingShaderProperty, BSEffectShaderProperty, BSLightingShaderType and the SLSF1/SLSF2 " +
        "flag documentation); no Skyrim engine code was read for K4";

    /// <summary>True for the two Skyrim shader types this mapping types.</summary>
    public static bool IsSkyrimShader(string type)
    {
        return type is NifSkyrimLightingShaderView.Type or NifSkyrimEffectShaderView.Type;
    }

    /// <summary>Types one effective Skyrim shader property into the material being built.</summary>
    /// <param name="owner">The material reader (its sampler table, texture source, diagnostics and layer helpers).</param>
    /// <param name="build">The material being built.</param>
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
        var uncarried = new JsonArray();
        var omittedBefore = build.OmittedLayers.Count;
        if (string.Equals(block.Type, NifSkyrimLightingShaderView.Type, StringComparison.Ordinal))
        {
            ApplyLighting(owner, build, NifSkyrimLightingShaderView.Read(block), uncarried);
        }
        else
        {
            ApplyEffect(owner, build, NifSkyrimEffectShaderView.Read(block), block, uncarried);
        }

        build.Facts["uncarried"] = uncarried;
        build.TypedBlocks.Add(block.Index);
        var omitted = build.OmittedLayers.Count - omittedBefore;
        if ((uncarried.Count > 0 || omitted > 0) && owner.FirstShaderReport(block.Index))
        {
            var names = uncarried.Select(row => row!["field"]!.GetValue<string>());
            owner.Diagnose(UncarriedDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) authors {uncarried.Count} feature(s) with no Shared carrier" +
                $"{(uncarried.Count > 0 ? " (" + string.Join(", ", names) + ")" : "")} and {omitted} texture layer(s) " +
                $"the material leaves out; each is a row of the material's 'uncarried' or 'omittedLayers' state, and the " +
                $"stored values stay native state."));
        }
    }

    private static void ApplyLighting(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, JsonArray uncarried)
    {
        var block = view.Block;
        var facts = view.ToJson();
        facts["block"] = block.Index;
        build.Facts["shade"] = facts;
        build.Assume("Skyrim BSLightingShaderProperty mapping: " + Evidence);

        BaseColor(owner, build, view, facts, uncarried);
        if (view.Has1(NifSkyrimShaderFlags.Specular))
        {
            build.SpecularColor = Finite(owner, block, view.SpecularColor, "Specular Color", uncarried);
            build.SpecularFactor = Finite(owner, block, view.SpecularStrength, "Specular Strength", uncarried);
            facts["specularRule"] = "SLSF1 bit 0 Specular set: Specular Color and Specular Strength declared as stored";
        }
        else
        {
            facts["specularRule"] = "SLSF1 bit 0 Specular clear: no specular declared (the stored values stay native)";
        }

        build.Glossiness = Finite(owner, block, view.Glossiness, "Glossiness", uncarried);
        if (view.Has1(NifSkyrimShaderFlags.OwnEmit))
        {
            build.EmissiveColor = Finite(owner, block, view.EmissiveColor, "Emissive Color", uncarried);
            build.EmissiveMultiplier = Finite(owner, block, view.EmissiveMultiple, "Emissive Multiple", uncarried);
            facts["emissiveRule"] = "SLSF1 bit 22 Own_Emit set: Emissive Color and Emissive Multiple declared, separate";
        }
        else
        {
            facts["emissiveRule"] = "SLSF1 bit 22 Own_Emit clear: no emission declared (the stored values stay native)";
        }

        build.Assume("Skyrim emission: SLSF1 Own_Emit gates Emissive Color and Emissive Multiple (Assumed; retail Skyrim " +
                     "LE: the 92 lighting-shaded drawables whose shader clears it all store a zero Emissive Color)");
        RenderState(build, view.ShaderFlags1, view.ShaderFlags2);
        FlagRows(view.ShaderFlags1, view.ShaderFlags2, view, null, uncarried);
        TypeRows(view, uncarried);
        var sampler = Sampler(owner, build, view.TextureClampMode, block, "Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, uncarried);
        TextureSetLayers(owner, build, view, sampler, transform);
    }

    private static void BaseColor(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, JsonObject facts, JsonArray uncarried)
    {
        var alpha = 1f;
        if (float.IsFinite(view.Alpha))
        {
            alpha = view.Alpha;
        }
        else
        {
            owner.NonFiniteOptional(view.Block, "Alpha");
            Uncarried(uncarried, "Alpha", NifModelNativeValues.Float(view.Alpha), "not finite: the base color keeps 1");
        }

        var (tint, field) = view.ShaderType switch
        {
            NifSkyrimLightingShaderView.SkinTintType => (view.SkinTintColor, "Skin Tint Color"),
            NifSkyrimLightingShaderView.HairTintType => (view.HairTintColor, "Hair Tint Color"),
            _ => ((Vector3?)null, (string?)null)
        };
        var rgb = Vector3.One;
        if (tint is { } color && field is not null)
        {
            if (float.IsFinite(color.X) && float.IsFinite(color.Y) && float.IsFinite(color.Z))
            {
                rgb = color;
                build.Assume(string.Create(CultureInfo.InvariantCulture,
                    $"Shader Type {view.ShaderType}: the stored {field} multiplies the base texture (nif.xml: \"Tints the " +
                    $"base texture. Overridden by game settings.\"); an actor's own tint, which replaces it at run time, " +
                    $"is not part of the file (Assumed)"));
            }
            else
            {
                owner.NonFiniteOptional(view.Block, field);
                Uncarried(uncarried, field, null, "not finite: the base color keeps white");
            }
        }

        build.BaseColor = new Vector4(rgb, alpha);
        facts["baseColorRule"] = field is null
            ? "white with the stored Alpha (the material opacity)"
            : "the stored " + field + " with the stored Alpha (the material opacity)";
    }

    private static void TextureSetLayers(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimLightingShaderView view, int sampler, SceneTextureTransform? transform)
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
        var modelSpace = view.Has1(NifSkyrimShaderFlags.ModelSpaceNormals);
        SceneTextureBinding? normal = null;
        for (var slot = 0; slot < set.Textures.Count; slot++)
        {
            var path = set.Textures[slot];
            if (string.IsNullOrWhiteSpace(path.Text))
            {
                continue;
            }

            var origin = string.Create(CultureInfo.InvariantCulture, $"texture set slot {slot}");
            if (slot == 7 && modelSpace && view.Has1(NifSkyrimShaderFlags.Specular))
            {
                var specular = Bind(owner, path, SceneTextureLayerRole.Specular, setIndex, sampler, transform);
                var red = new SceneTextureSwizzle(SceneTextureChannel.Red, SceneTextureChannel.Green,
                    SceneTextureChannel.Blue, SceneTextureChannel.Red);
                NifModelMaterialReader.AddLayer(build,
                    NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.Specular, specular, swizzle: red), origin,
                    setIndex, "product, alpha from the red channel", NifModelLayerOrigin.TextureSetSlot(slot));
                build.Assume("model-space shaders: texture set slot 7 is the specular map and its red channel the " +
                             "strength (Assumed; retail: all 3,708 model-space shaders that fill slot 7 name an _s map)");
                continue;
            }

            var (role, constant, reason) = LightingSlot(view, slot);
            if (role is not { } bound)
            {
                NifModelMaterialReader.Omit(build, origin, reason!);
                continue;
            }

            var binding = Bind(owner, path, bound, setIndex, sampler, transform);
            NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(bound, binding, constant), origin,
                setIndex, "product", NifModelLayerOrigin.TextureSetSlot(slot));
            if (bound == SceneTextureLayerRole.Normal)
            {
                normal = binding;
                NifModelMaterialReader.DeclareNormalGreen(build);
            }
        }

        if (modelSpace)
        {
            build.Facts["specular"] = view.Has1(NifSkyrimShaderFlags.Specular)
                ? "model space: texture set slot 7's red channel, when the slot names a file"
                : "not bound: SLSF1 bit 0 (Specular) is clear";
            return;
        }

        if (!view.Has1(NifSkyrimShaderFlags.Specular))
        {
            build.Facts["specular"] = "not bound: SLSF1 bit 0 (Specular) is clear";
            return;
        }

        if (normal is not { } gloss)
        {
            build.Facts["specular"] = "not bound: SLSF1 bit 0 (Specular) is set but texture set slot 1 is empty";
            return;
        }

        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(SceneTextureLayerRole.Specular, gloss),
            "texture set slot 1 alpha (normal-map gloss)", setIndex, "product", NifModelLayerOrigin.NormalMapGloss);
        build.Facts["specular"] = "the normal map's alpha (SLSF1 bit 0 set)";
    }

    /// <summary>
    ///     The layer role of a BSLightingShaderProperty texture-set slot under its shader type and flags, with the
    ///     environment constant, or the reason the slot is left out (see the type remarks).
    /// </summary>
    private static (SceneTextureLayerRole? Role, Vector4? Constant, string? Reason) LightingSlot(
        NifSkyrimLightingShaderView view, int slot)
    {
        var type = view.ShaderType;
        var environment = (type == NifSkyrimLightingShaderView.EnvironmentMapType &&
                           view.Has1(NifSkyrimShaderFlags.EnvironmentMapping)) ||
                          (type == NifSkyrimLightingShaderView.EyeEnvironmentMapType &&
                           view.Has1(NifSkyrimShaderFlags.EyeEnvironmentMapping));
        switch (slot)
        {
            case 0:
                return (SceneTextureLayerRole.BaseColor, null, null);
            case 1:
                return view.Has1(NifSkyrimShaderFlags.ModelSpaceNormals)
                    ? (null, null, "a model-space normal map (SLSF1 bit 12 Model_Space_Normals): Shared declares " +
                                   "tangent-space normal layers only")
                    : (SceneTextureLayerRole.Normal, null, null);
            case 2 when type == NifSkyrimLightingShaderView.GlowType && view.Has2(NifSkyrimShaderFlags.GlowMap):
                return (SceneTextureLayerRole.Glow, null, null);
            case 2 when type is NifSkyrimLightingShaderView.FacegenType or NifSkyrimLightingShaderView.SkinTintType:
                return (null, null, "the skin (subsurface) map of a FaceGen or Skin Tint shader: no Shared carrier");
            case 2 when view.Has2(NifSkyrimShaderFlags.RimLighting):
                return (null, null, "the rim-light map (SLSF2 bit 26 Rim_Lighting): no Shared carrier");
            case 3 when type == NifSkyrimLightingShaderView.ParallaxType && view.Has1(NifSkyrimShaderFlags.Parallax):
                return (SceneTextureLayerRole.Parallax, null, null);
            case 3 when type == NifSkyrimLightingShaderView.ParallaxOcclusionType:
                return (null, null, "the parallax-occlusion height map of Shader Type 7, which nif.xml marks " +
                                    "unimplemented: no Shared carrier");
            case 3 when type == NifSkyrimLightingShaderView.FacegenType:
                return (null, null, "the FaceGen detail map: no Shared carrier");
            case 4 when environment:
                return EnvironmentLayer(view);
            case 5 when environment:
                return (SceneTextureLayerRole.EnvironmentMask, null, null);
            case 4 or 5 or 6 when type == NifSkyrimLightingShaderView.MultiLayerParallaxType:
                return (null, null, "a multilayer-parallax map of Shader Type 11 (inner layer or its environment): " +
                                    "no Shared carrier");
            case 6 when type == NifSkyrimLightingShaderView.FacegenType:
                return (null, null, "the FaceGen tint map: no Shared carrier");
            case 7 when view.Has2(NifSkyrimShaderFlags.BackLighting):
                return (null, null, "the back-light map (SLSF2 bit 27 Back_Lighting): no Shared carrier");
            default:
                return (null, null, string.Create(CultureInfo.InvariantCulture,
                    $"Shader Type {type} with these flags does not sample texture set slot {slot} (Assumed from " +
                    $"nif.xml's BSLightingShaderType documentation)"));
        }
    }

    private static (SceneTextureLayerRole? Role, Vector4? Constant, string? Reason) EnvironmentLayer(
        NifSkyrimLightingShaderView view)
    {
        var (scale, field) = view.ShaderType == NifSkyrimLightingShaderView.EnvironmentMapType
            ? (view.EnvironmentMapScale, "Environment Map Scale")
            : (view.EyeCubemapScale, "Eye Cubemap Scale");
        return scale is { } value && float.IsFinite(value)
            ? (SceneTextureLayerRole.Environment, new Vector4(value), null)
            : (null, null, "the " + field + " is absent or not finite");
    }

    private static void ApplyEffect(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block, JsonArray uncarried)
    {
        var facts = view.ToJson();
        facts["block"] = block.Index;
        build.Facts["shade"] = facts;
        build.Assume("Skyrim BSEffectShaderProperty mapping: " + Evidence);

        var stored = view.BaseColor;
        var scaled = new Vector4(stored.X * view.BaseColorScale, stored.Y * view.BaseColorScale,
            stored.Z * view.BaseColorScale, stored.W);
        if (IsFinite(scaled))
        {
            build.BaseColor = scaled;
            facts["baseColorRule"] = "Base Color RGB times Base Color Scale, Base Color alpha as stored";
            build.Assume("effect shader: the base color is Base Color RGB times Base Color Scale with the stored alpha " +
                         "(Assumed; 2,329 of the 6,267 retail effect shaders store a scale other than 1)");
        }
        else
        {
            owner.NonFiniteOptional(block, "Base Color or Base Color Scale");
            Uncarried(uncarried, "Base Color", null,
                "not finite (or its scaled product is not): the base color keeps white");
        }

        build.Unlit = !view.Has2(NifSkyrimShaderFlags.EffectLighting);
        build.Assume("effect shader: unlit unless SLSF2 bit 30 Effect_Lighting is set (Assumed)");
        if (!build.Unlit && view.LightingInfluence != 255)
        {
            Uncarried(uncarried, "Lighting Influence", view.LightingInfluence,
                "the partial lighting weight (of 255) has no Shared carrier; the material is fully lit");
        }

        RenderState(build, view.ShaderFlags1, view.ShaderFlags2);
        FlagRows(view.ShaderFlags1, view.ShaderFlags2, null, view, uncarried);
        Falloff(owner, build, view, block);
        var sampler = Sampler(owner, build, view.TextureClampMode, block, "Shader Misc Params Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, uncarried);
        var palette = view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteColor) ||
                      view.Has1(NifSkyrimShaderFlags.GreyscaleToPaletteAlpha);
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

        if (!string.IsNullOrWhiteSpace(view.GreyscaleTexture.Text))
        {
            NifModelMaterialReader.Omit(build, "effect Greyscale Texture", palette
                ? "the greyscale-to-palette lookup (SLSF1 bits 4 and 5) has no Shared carrier; the Source Texture is " +
                  "bound unmapped"
                : "neither greyscale-to-palette flag (SLSF1 bits 4 and 5) is set, so the palette is not sampled");
        }

        if (palette)
        {
            Uncarried(uncarried, "Greyscale_To_Palette", NifModelNativeValues.Text(view.GreyscaleTexture.RawBytes.Span),
                "the palette lookup has no Shared carrier; the Source Texture's own colors are bound");
        }
    }

    private static void Falloff(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block)
    {
        if (!float.IsFinite(view.FalloffStartAngle) || !float.IsFinite(view.FalloffStopAngle) ||
            !float.IsFinite(view.FalloffStartOpacity) || !float.IsFinite(view.FalloffStopOpacity))
        {
            owner.NonFiniteOptional(block, "Falloff");
            return;
        }

        build.ViewAngleOpacity = new SceneViewAngleOpacity(view.FalloffStartAngle, view.FalloffStopAngle,
            view.FalloffStartOpacity, view.FalloffStopOpacity, true, view.Has1(NifSkyrimShaderFlags.UseFalloff),
            provenance: SceneValueProvenance.Assumed,
            evidence: "nif.xml stores the falloff angles as cosines; the ramp over the absolute normal/view dot product " +
                      "is active exactly when SLSF1 bit 6 Use_Falloff is set");
    }

    /// <summary>Depth, culling and vertex-color use from the two flag words (the key stores no such property).</summary>
    private static void RenderState(NifModelMaterialBuild build, uint flags1, uint flags2)
    {
        build.Depth = new SceneDepthState((flags1 & NifSkyrimShaderFlags.ZBufferTest) != 0,
            (flags2 & NifSkyrimShaderFlags.ZBufferWrite) != 0, SceneCompareFunction.LessEqual);
        build.Assume("depth from SLSF1 bit 31 (ZBuffer_Test) and SLSF2 bit 0 (ZBuffer_Write) with compare LessEqual " +
                     "(Assumed)");
        if ((flags2 & NifSkyrimShaderFlags.DoubleSided) != 0)
        {
            build.Cull = SceneCullMode.None;
            build.Assume("SLSF2 bit 4 Double_Sided: neither face orientation is culled (Assumed)");
        }

        var colors = (flags2 & NifSkyrimShaderFlags.VertexColors) != 0;
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, (flags1 & NifSkyrimShaderFlags.VertexAlpha) != 0);
        build.Assume("vertex colors: SLSF2 bit 5 Vertex_Colors routes them to ambient and diffuse and SLSF1 bit 3 " +
                     "Vertex_Alpha makes vertex alpha opacity (Assumed; retail Skyrim LE sets bit 5 on exactly the 54,976 " +
                     "of 82,455 lighting-shaded drawables that store colors and on none of the other 27,479)");
    }

    /// <summary>
    ///     One uncarried row per set flag of <see cref="NifSkyrimShaderFlags" />'s visible lists, with the stored value
    ///     the flag puts to use (Refraction Strength, Lighting Effect 1 or 2, the effect's Soft Falloff Depth) when there
    ///     is one.
    /// </summary>
    private static void FlagRows(uint flags1, uint flags2, NifSkyrimLightingShaderView? lighting,
        NifSkyrimEffectShaderView? effect, JsonArray uncarried)
    {
        foreach (var (mask, name) in NifSkyrimShaderFlags.UncarriedFlags1)
        {
            if ((flags1 & mask) != 0)
            {
                JsonNode? value = null;
                if (lighting is not null && mask is NifSkyrimShaderFlags.Refraction or NifSkyrimShaderFlags.FireRefraction)
                {
                    value = NifModelNativeValues.Float(lighting.RefractionStrength);
                }
                else if (effect is not null && mask == NifSkyrimShaderFlags.SoftEffect)
                {
                    value = NifModelNativeValues.Float(effect.SoftFalloffDepth);
                }

                Uncarried(uncarried, "SLSF1 " + name, value, "no Shared carrier; the raw flag stays native");
            }
        }

        foreach (var (mask, name) in NifSkyrimShaderFlags.UncarriedFlags2)
        {
            if ((flags2 & mask) != 0)
            {
                JsonNode? value = null;
                if (lighting is not null && mask is NifSkyrimShaderFlags.SoftLighting or NifSkyrimShaderFlags.RimLighting)
                {
                    value = NifModelNativeValues.Float(lighting.LightingEffect1);
                }
                else if (lighting is not null && mask == NifSkyrimShaderFlags.BackLighting)
                {
                    value = NifModelNativeValues.Float(lighting.LightingEffect2);
                }

                Uncarried(uncarried, "SLSF2 " + name, value, "no Shared carrier; the raw flag stays native");
            }
        }
    }

    /// <summary>One uncarried row per type-specific field with no carrier (tints and environment scales have one).</summary>
    private static void TypeRows(NifSkyrimLightingShaderView view, JsonArray uncarried)
    {
        string[] fields = view.ShaderType switch
        {
            NifSkyrimLightingShaderView.ParallaxOcclusionType => ["Max Passes", "Scale"],
            NifSkyrimLightingShaderView.MultiLayerParallaxType =>
            [
                "Parallax Inner Layer Thickness", "Parallax Refraction Scale", "Parallax Inner Layer Texture Scale",
                "Parallax Envmap Strength"
            ],
            NifSkyrimLightingShaderView.SparkleSnowType => ["Sparkle Parameters"],
            NifSkyrimLightingShaderView.EyeEnvironmentMapType =>
                ["Left Eye Reflection Center", "Right Eye Reflection Center"],
            _ => []
        };
        foreach (var field in fields)
        {
            if (view.Block.Root.TryGet(field, out var value))
            {
                Uncarried(uncarried, field, NifModelNativeValues.ToJson(value), string.Create(CultureInfo.InvariantCulture,
                    $"a Shader Type {view.ShaderType} parameter with no Shared carrier"));
            }
        }
    }

    private static int Sampler(NifModelMaterialReader owner, NifModelMaterialBuild build, uint clamp,
        NifDecodedBlock block, string field)
    {
        build.Assume("one sampler from the shader's texture clamp mode (S to U, T to V) for every shader layer (Assumed)");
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
        NifDecodedBlock block, Vector2 offset, Vector2 scale, JsonArray uncarried)
    {
        if (offset == Vector2.Zero && scale == Vector2.One)
        {
            return null;
        }

        if (!float.IsFinite(offset.X) || !float.IsFinite(offset.Y) || !float.IsFinite(scale.X) ||
            !float.IsFinite(scale.Y))
        {
            owner.NonFiniteOptional(block, "UV Offset or UV Scale");
            Uncarried(uncarried, "UV Offset/UV Scale", null, "not finite: the layers keep the identity transform");
            return null;
        }

        build.Assume("UV Offset and UV Scale: every shader layer samples at uv * scale + offset (Assumed; the engine's " +
                     "texture-coordinate transform was not read)");
        return new SceneTextureTransform(offset, scale);
    }

    private static SceneTextureBinding Bind(NifModelMaterialReader owner, NifSizedStringValue path,
        SceneTextureLayerRole role, int sourceBlock, int sampler, SceneTextureTransform? transform)
    {
        var image = owner.Textures.Resolve(path.Text, path.RawBytes, role, sourceBlock);
        return new SceneTextureBinding(image, sampler) { Transform = transform };
    }

    private static Vector3? Finite(NifModelMaterialReader owner, NifDecodedBlock block, Vector3 value, string field,
        JsonArray uncarried)
    {
        if (float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        Uncarried(uncarried, field, null, "not finite: left undeclared");
        return null;
    }

    private static float? Finite(NifModelMaterialReader owner, NifDecodedBlock block, float value, string field,
        JsonArray uncarried)
    {
        if (float.IsFinite(value))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        Uncarried(uncarried, field, NifModelNativeValues.Float(value), "not finite: left undeclared");
        return null;
    }

    private static bool IsFinite(Vector4 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
    }

    private static void Uncarried(JsonArray rows, string field, JsonNode? value, string reason)
    {
        rows.Add((JsonNode)new JsonObject { ["field"] = field, ["value"] = value, ["reason"] = reason });
    }
}

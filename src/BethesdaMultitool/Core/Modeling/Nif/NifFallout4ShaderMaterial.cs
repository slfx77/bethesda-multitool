using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Types the two Fallout 4 shader properties a placed geometry links (cut-2 package K6), BSLightingShaderProperty
///     (<see cref="NifFallout4LightingShaderView" />) and BSEffectShaderProperty (the Skyrim view of its shared fields,
///     <see cref="NifSkyrimEffectShaderView" />, plus the four Fallout 4 texture and scale fields), into the material
///     <see cref="NifModelMaterialReader" /> is building, through the reader's sampler, texture and layer helpers.
/// </summary>
/// <remarks>
///     <para>
///         The material file. A Fallout 4 shader's Name is usually the path of a .bgsm (lighting) or .bgem (effect)
///         material file, which nif.xml says "mostly overrides" the block. When the Name names one that resolves
///         through the read's companion resolver (the resolver the textures use;
///         <see cref="NifModelTextureSource.ReadMaterialFile" />) and BMT's <see cref="BgsmMaterial" /> parses it, the
///         file supplies the texture paths, the alpha block (blend enable and factors, test enable and threshold), the
///         two-sided flag, the UV transform and tile flags, and (lighting) the opacity, specular and emission or
///         (effect) the base color, falloff and lighting switch; the block supplies the rest. Otherwise the block's own
///         values are used and, when the Name named a material file, one <see cref="MaterialFileDiagnostic" /> says why
///         it was not read. This is the precedence BMT's renderer applies (<c>NifGeometryExtractor</c>); on the retail
///         archives the block and its material file disagree on textures, alpha, two-sided and specular for thousands
///         of placements (<c>TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-agreement.json</c>), so the choice
///         is visible.
///     </para>
///     <para>
///         The lighting material precedence is Read (FO4-MATERIALS: Fallout4.exe 1.10.155 with its PDB, confirmed in
///         the 1.11.240 Steam exe; <see cref="Fallout4MaterialPrecedence" />, the one implementation BMT's renderer also
///         calls) and recorded under <see cref="ReadPrefix" />: the Name binds through PrepareName with no extension
///         test, the material's Double_Sided REPLACES the block's, and the material's alpha block creates, edits or
///         removes the NiAlphaProperty and is compared GreaterEqual against the shaders' float threshold. The lighting
///         equation (smoothness x _s.G, mask x _s.R, the deferred light and environment terms) has no Shared carrier
///         (Shared request S-2). The rest (depth, the sampler mapping, the effect shader) is still Assumed and recorded
///         under <see cref="AssumedPrefix" />, and one <see cref="AssumedDiagnostic" /> per shader block says so. A
///         stored feature with no Shared carrier is an <c>uncarried</c> row and a carried feature whose
///         equation is not established an <c>approximated</c> row, with one <see cref="UncarriedDiagnostic" /> per
///         block. Every stored value stays in the material's <c>bmt.nif.material</c> row (<c>shade</c>, and the
///         material file's outcome and, when read, its path, size and SHA-256 under <c>materialFile</c>).
///     </para>
/// </remarks>
internal static class NifFallout4ShaderMaterial
{
    /// <summary>Diagnostic code for a Fallout 4 shader block typed by Assumed rules (one per block).</summary>
    public const string AssumedDiagnostic = "bmt.nif.fallout4-shader-assumed";

    /// <summary>Diagnostic code for a material file the Name names that was not read (one per shader block).</summary>
    public const string MaterialFileDiagnostic = "bmt.nif.fallout4-material-file";

    /// <summary>Diagnostic code naming one Fallout 4 shader block's features with no exact Shared carrier.</summary>
    public const string UncarriedDiagnostic = "bmt.nif.fallout4-shader-uncarried";

    /// <summary>The prefix of every rule this mapping records as an assumption.</summary>
    public const string AssumedPrefix = "Fallout 4, Assumed (Fallout4.exe not read): ";

    private const string LightingDiagnosticText =
        "Its material precedence is Read (FO4-MATERIALS) and its lighting equation has no Shared carrier; its depth " +
        "and sampler rules are Assumed (Fallout4.exe has not been read for them), recorded as the material's assumptions.";

    private const string EffectDiagnosticText =
        "Its material follows rules that are Assumed (Fallout4.exe has not been read for them): BMT's renderer " +
        "precedence and texture roles, recorded as the material's assumptions.";

    /// <summary>The provenance of <see cref="ApplyFallout4BlockAlphaTest" /> for a shader with no applied file.</summary>
    private const string BlockAlphaTestProvenance = "without a material file the NiAlphaProperty's test";

    /// <summary>
    ///     The provenance of <see cref="ApplyFallout4BlockAlphaTest" /> for the blending property R3 retains under a
    ///     version 2 lighting material file whose blend and test bits are both off.
    /// </summary>
    private const string RetainedAlphaTestProvenance =
        "under a version 2 lighting material file whose blend and test bits are both off (R3), the retained " +
        "blending NiAlphaProperty's test";

    /// <summary>The prefix of every rule read in Fallout4.exe (FO4-MATERIALS).</summary>
    public const string ReadPrefix =
        "Fallout 4, Read (Fallout4.exe 1.10.155, confirmed in 1.11.240; FO4-MATERIALS): ";

    /// <summary>The evidence the mapping cites.</summary>
    public const string Evidence =
        "field layouts from nif.xml at BS 130 (every retail block tiles exactly); material files read by BgsmMaterial " +
        "(a fo76utils port; its layout tiles 9,635 of 9,635 retail files under an independent walker, and its Fallout 4 " +
        "field roles are Read: FO4-MATERIALS C11); the lighting material precedence Read in Fallout4.exe (FO4-MATERIALS " +
        "claims C1 to C6, C13 to C15 and C24; Fallout4MaterialPrecedence; docs/formats/" +
        "fallout4-bslighting-materials-20261029.md); slot roles of the block's own texture set measured against the " +
        "material files (TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-agreement.json)";

    /// <summary>The reason recorded for the environment term (Shared proposals X6 and P5).</summary>
    public const string EnvironmentReason =
        "Fallout4.exe's environment rule is Read (docs/formats/fallout4-bslighting-materials-20261029.md, R10), but " +
        "this reader does not lower it yet: the layer is declared without its scale and its mask, which Shared's " +
        "layer Constant and an EnvironmentMask layer could carry";

    /// <summary>The rule recorded for a lighting material file's precedence (Read, FO4-MATERIALS rules R1 to R6).</summary>
    public const string MaterialFileRule =
        "a non-empty Name binds the material PrepareName roots at materials\\ (no extension test); when it resolves " +
        "and parses, its WHOLE texture set replaces the block's (string order to engine slots 0, 1, 7, 3, 4, 2, 6, 5, " +
        "8; an empty slot takes the engine default: White for smooth/spec, EyeCubeMap for the cube), its Alpha replaces " +
        "the block's (R4, the verifier-confirmed part of the PARTIAL claim C3), its alpha block creates, edits or removes the NiAlphaProperty (test compared GreaterEqual " +
        "against the shaders' float threshold), and its specular switch, Environment_Mapping, decal and Double_Sided " +
        "replace the block's bits; scalars are taken as stored (BgsmMaterial's Stored* values)";

    /// <summary>The rule recorded for an effect material file's precedence (still Assumed).</summary>
    public const string EffectMaterialFileRule =
        "the material file a .bgsm or .bgem Name names, when it resolves and parses, supplies the texture paths, the " +
        "alpha block (blend enable and factors, test enable and threshold compared Greater), the two-sided flag (OR'd " +
        "with Double_Sided), the UV offset and scale and the tile flags, and (lighting) the opacity, specular and " +
        "emission, (effect) the base color, falloff and lighting switch, in place of the block's own; scalars are taken " +
        "as stored (BgsmMaterial's Stored* values, before its renderer guards)";

    /// <summary>
    ///     The omission reason of a model-space normal map (the K4/K5 treatment until Shared declares object-space
    ///     normal maps: Shared proposal P1, the FO4-MATERIALS request S-1).
    /// </summary>
    public const string ModelSpaceNormalReason =
        "a model-space normal map (F4SF1 12 Model_Space_Normals, or the material file's model-space byte): Fallout4.exe " +
        "decodes it in object space as (x, y, z) = (R, B, front face ? G : -G) x 2 - 1 (FO4-MATERIALS C26, DFPrePass " +
        "PS 0x2002), and Shared declares tangent-space normal layers only, so binding it would draw wrong normals";

    private static readonly SceneTextureSwizzle RedEverywhere = new(SceneTextureChannel.Red, SceneTextureChannel.Red,
        SceneTextureChannel.Red, SceneTextureChannel.Red);

    /// <summary>True for a lighting or effect shader block of a Fallout 4 file.</summary>
    public static bool IsFallout4Shader(NifModelReadState state, string type)
    {
        ArgumentNullException.ThrowIfNull(state);
        return NifModelProbe.IsFallout4Key(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
                   state.Info.IsBigEndian) &&
               type is NifFallout4LightingShaderView.Type or NifSkyrimEffectShaderView.Type;
    }

    /// <summary>
    ///     The geometry facts a Fallout 4 material records (a skin link, stored vertex colors). No rule here depends on
    ///     them, so the material key gains no suffix.
    /// </summary>
    public static (bool Skinned, bool StoresColors, string Key) GeometryContext(NifModelReadState state,
        int geometryBlock, NifModelGeometryData data)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);
        var shape = state.Blocks[geometryBlock];
        var skinned = NifModelSkinReader.SkinLinkValue(shape, out var link) && link is NifRefValue { IsNone: false };
        var colors = data.Attributes.Any(stream => stream.Name is NifModelGeometryData.VertexColorAttribute or
            NifModelGeometryData.RawVertexColorAttribute);
        return (skinned, colors, "");
    }

    /// <summary>Types one effective Fallout 4 shader property into the material being built.</summary>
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
        var lighting = string.Equals(block.Type, NifFallout4LightingShaderView.Type, StringComparison.Ordinal);
        var file = MaterialFile(owner, block, NifModelPropertyFields.Name(block) ?? "", lighting);
        build.Fallout4MaterialFile = file?.Material is null ? null : file;
        build.Fallout4LightingShader = lighting;
        build.Assume(AssumedPrefix + block.Type + " at BS 130: " + Evidence);
        if (file?.Material is not null)
        {
            build.Assume(lighting
                ? ReadPrefix + "material file precedence: " + MaterialFileRule
                : AssumedPrefix + "material file precedence: " + EffectMaterialFileRule);
        }

        if (lighting)
        {
            ApplyLighting(owner, build, NifFallout4LightingShaderView.Read(block), file, rows);
        }
        else
        {
            ApplyEffect(owner, build, NifSkyrimEffectShaderView.Read(block), block, file, rows);
        }

        build.Facts["uncarried"] = rows.Uncarried;
        build.Facts["approximated"] = rows.Approximated;
        build.Facts["engineRules"] = lighting
            ? "Fallout 4: lighting material precedence Read (FO4-MATERIALS); the lighting equation has no Shared " +
              "carrier (Shared request S-2); depth, sampler and effect rules Assumed (Fallout4.exe not read for them)"
            : "Fallout 4: Assumed (Fallout4.exe not read)";
        build.TypedBlocks.Add(block.Index);
        if (owner.FirstCarriedOverReport(block.Index))
        {
            owner.Diagnose(AssumedDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) is a Fallout 4 shader: its fields are nif.xml's at BS 130. " +
                $"{(lighting ? LightingDiagnosticText : EffectDiagnosticText)}"));
        }

        var omitted = build.OmittedLayers.Count - omittedBefore;
        if ((rows.Uncarried.Count > 0 || rows.Approximated.Count > 0 || omitted > 0) &&
            owner.FirstShaderReport(block.Index))
        {
            owner.Diagnose(UncarriedDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) authors {rows.Uncarried.Count} feature(s) with no Shared carrier" +
                $"{Names(rows.Uncarried)}, {rows.Approximated.Count} carried with an equation not established" +
                $"{Names(rows.Approximated)} and {omitted} texture layer(s) the material leaves out; each is a row of " +
                $"the material's 'uncarried', 'approximated' or 'omittedLayers' state."));
        }
    }

    /// <summary>
    ///     After the alpha property: a resolved material file's alpha block replaces the NiAlphaProperty's blend and
    ///     test (an effect material's only when it enables blend or test, as BMT's renderer does), the property's own
    ///     values staying in the material's facts. A Fallout 4 (version 2) lighting file follows Fallout4.exe's rule R3
    ///     instead (<see cref="ApplyFallout4LightingAlpha" />); a Fallout 76 file keeps this route (design review FM-9).
    ///     A Fallout 4 lighting shader with no applied file keeps its NiAlphaProperty, its test compared GreaterEqual
    ///     against the shaders' float threshold (<see cref="ApplyFallout4BlockAlphaTest" />, review PB-3), as does a
    ///     blending property R3 retains under a version 2 lighting file whose blend and test bits are both off.
    /// </summary>
    public static void ApplyMaterialFileAlpha(NifModelMaterialReader owner, NifModelMaterialBuild build)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(build);
        if (build.Fallout4LightingShader && build.Fallout4MaterialFile?.Material is null)
        {
            _ = ApplyFallout4BlockAlphaTest(build, BlockAlphaTestProvenance);
            return;
        }

        if (build.Fallout4MaterialFile?.Material is not { } material ||
            (material.IsEffect && !material.AlphaBlendEnabled && !material.AlphaTestEnabled))
        {
            return;
        }

        if (build.MaterialFileAssumedPrefix is null && material is { IsEffect: false, Version: 2 })
        {
            ApplyFallout4LightingAlpha(build, material);
            return;
        }

        var facts = new JsonObject
        {
            ["blend"] = material.AlphaBlendEnabled,
            ["sourceBlendMode"] = material.SourceBlendMode,
            ["destinationBlendMode"] = material.DestinationBlendMode,
            ["test"] = material.AlphaTestEnabled,
            ["threshold"] = material.AlphaTestThreshold,
            ["replacesAlphaProperty"] = build.Facts["alpha"] is not null
        };
        var source = NifModelRenderStateMapping.BlendFactor(material.SourceBlendMode);
        var destination = NifModelRenderStateMapping.BlendFactor(material.DestinationBlendMode);
        if (source is not null && destination is not null)
        {
            var equation = new SceneBlendEquation(source, destination, SceneBlendOperation.Add, true);
            build.Blend = new SceneBlendState(equation, equation, material.AlphaBlendEnabled);
            build.DrawOrder = material.AlphaBlendEnabled ? new SceneDrawOrder(0, SceneDrawSort.BackToFront) : null;
        }
        else
        {
            facts["blendFactors"] = "undefined AlphaFunction value: the blend is left as the alpha property set it";
        }

        build.AlphaTest = new SceneAlphaTest(SceneCompareFunction.Greater, material.AlphaTestThreshold / 255.0,
            material.AlphaTestThreshold, material.AlphaTestEnabled);
        build.Facts["materialFileAlpha"] = facts;
        // Cut-2 package K7: a Fallout 76 material file records the rule under its own game's prefix.
        build.Assume((build.MaterialFileAssumedPrefix ?? AssumedPrefix) +
                     "the material file's alpha block replaces the NiAlphaProperty's: blend enable and " +
                     "AlphaFunction factors, Add, clamped; test enable with threshold T compared Greater (T/255); a " +
                     "blending material draws back to front");
    }

    /// <summary>
    ///     FO4-MATERIALS R3 (C6, C24): with the file's blend or test on, the NiAlphaProperty is created when absent
    ///     (flags 0xEC, threshold 0) and takes the file's factors, blend and test bits, threshold and editor bit; with
    ///     neither on, a non-blending property is removed and a blending one kept, its own test converted as a
    ///     block-only shader's (<see cref="ApplyFallout4BlockAlphaTest" />). The test compares GreaterEqual against the
    ///     shaders' float threshold t, which keeps alpha == t and discards a &lt; t, whatever the function.
    /// </summary>
    private static void ApplyFallout4LightingAlpha(NifModelMaterialBuild build, BgsmMaterial material)
    {
        var hadProperty = build.Facts["alpha"] is not null;
        // The property's STORED blend bit, as Fallout4MaterialPrecedence.ResolveAlpha tests it: build.Blend is null
        // when the property's factors are undefined, and keying on it would remove a property the renderer keeps.
        var blending = build.Facts["alpha"] is JsonObject property && property["alphaBlend"]?.GetValue<bool>() is true;
        var facts = new JsonObject
        {
            ["blend"] = material.AlphaBlendEnabled,
            ["sourceBlendMode"] = material.SourceBlendMode,
            ["destinationBlendMode"] = material.DestinationBlendMode,
            ["test"] = material.AlphaTestEnabled,
            ["threshold"] = material.AlphaTestThreshold,
            ["replacesAlphaProperty"] = hadProperty
        };
        if (material.AlphaBlendEnabled || material.AlphaTestEnabled)
        {
            facts["outcome"] = hadProperty ? "modified" : "created";
            var source = NifModelRenderStateMapping.BlendFactor(material.SourceBlendMode);
            var destination = NifModelRenderStateMapping.BlendFactor(material.DestinationBlendMode);
            if (source is not null && destination is not null)
            {
                var equation = new SceneBlendEquation(source, destination, SceneBlendOperation.Add, true);
                build.Blend = new SceneBlendState(equation, equation, material.AlphaBlendEnabled);
                build.DrawOrder = material.AlphaBlendEnabled ? new SceneDrawOrder(0, SceneDrawSort.BackToFront) : null;
            }
            else
            {
                // Stated difference (0 retail files: the largest stored factor is 7): the renderer writes the file's
                // blend bit and raw factor codes into the property whatever their values.
                facts["blendFactors"] = "undefined AlphaFunction value: the blend is left as the alpha property set it " +
                                        "(the renderer writes the file's blend bit and raw factor codes)";
            }

            var threshold = Fallout4MaterialPrecedence.AlphaTestThreshold(material.AlphaTestThreshold);
            facts["shaderThreshold"] = NifModelNativeValues.Float(threshold);
            build.AlphaTest = new SceneAlphaTest(SceneCompareFunction.GreaterEqual, threshold,
                material.AlphaTestThreshold, material.AlphaTestEnabled);
        }
        else if (hadProperty && !blending)
        {
            facts["outcome"] = "removed";
            build.Blend = null;
            build.AlphaTest = null;
            build.DrawOrder = null;
        }
        else if (hadProperty)
        {
            // R3 keeps the blending property as stored and C24 still decides its test: the same conversion as a
            // block-only shader's, so the document agrees with the renderer (Fallout4MaterialPrecedence.ResolveAlpha
            // returns the property, its threshold's t compared GEQUAL by ReferenceSubmeshDecoder12).
            facts["outcome"] = "kept (the property blends)";
            if (build.Blend is null)
            {
                facts["blendFactors"] = "undefined AlphaFunction value on the kept property: the document carries no " +
                                        "blend, the renderer draws the property's raw factor codes";
            }

            if (ApplyFallout4BlockAlphaTest(build, RetainedAlphaTestProvenance) is { } threshold)
            {
                facts["shaderThreshold"] = NifModelNativeValues.Float(threshold);
                facts["retainedTest"] =
                    "the blending NiAlphaProperty retained under this file (blend and test both off): its own enable " +
                    "bit and raw reference, compared GreaterEqual against t of that reference (C24)";
            }
        }
        else
        {
            facts["outcome"] = "none";
        }

        build.Facts["materialFileAlpha"] = facts;
        build.Assume(ReadPrefix + "the material file's alpha block (R3: C6 SetupAlphaProperty 0x1427c43b0, C24 " +
                     "0x142865d15): blend or test on creates the NiAlphaProperty (flags 0xEC, threshold 0) when absent " +
                     "and writes the factors, the blend and test bits, the threshold and the editor bit; neither on " +
                     "removes a non-blending property and keeps a blending one as stored; the test keeps alpha >= " +
                     "f32(f32(T x 1/255) + 0.0039215292) (+ 1/255 when T == 4), whatever the stored function; a " +
                     "blending material draws back to front");
    }

    /// <summary>
    ///     FO4-MATERIALS C24 for a test the NiAlphaProperty itself holds: a lighting shader with no applied material file
    ///     (review PB-3), or the blending property R3 retains under a version 2 lighting file whose blend and test bits
    ///     are both off (integrator review). The shaders discard a &lt; t whatever the stored function, so the
    ///     property's test compares GreaterEqual against t of its stored reference, as BMT's renderer draws it. The
    ///     enable bit, the blend and the raw reference stay the property's.
    /// </summary>
    /// <param name="build">The material build whose NiAlphaProperty test is converted.</param>
    /// <param name="provenance">Which property this is, worded as the subject of the recorded assumption.</param>
    /// <returns>The float threshold t, or null when the build holds no test with an 8-bit reference.</returns>
    private static float? ApplyFallout4BlockAlphaTest(NifModelMaterialBuild build, string provenance)
    {
        if (build.AlphaTest is not { RawReference: { } raw } test || raw > byte.MaxValue)
        {
            return null;
        }

        var threshold = Fallout4MaterialPrecedence.AlphaTestThreshold((byte)raw);
        build.AlphaTest = new SceneAlphaTest(SceneCompareFunction.GreaterEqual, threshold, raw, test.Enabled);
        if (build.Facts["alpha"] is JsonObject alpha)
        {
            alpha["shaderThreshold"] = NifModelNativeValues.Float(threshold);
            alpha["testReference"] =
                "alpha >= f32(f32(T x 1/255) + 0.0039215292) (+ 1/255 when T == 4), whatever the stored function " +
                "(FO4-MATERIALS C24)";
        }

        build.Assume(ReadPrefix + provenance + " (C24 0x142865d15) keeps alpha >= f32(f32(T x 1/255) + " +
                     "0.0039215292) (+ 1/255 when T == 4), whatever the stored function");
        return threshold;
    }

    private static NifFallout4MaterialFile? MaterialFile(NifModelMaterialReader owner, NifDecodedBlock block,
        string name, bool lighting)
    {
        if (lighting)
        {
            // FO4-MATERIALS R1 (C1, C2): an empty Name binds nothing; any other goes through PrepareName with no
            // extension test (0 retail lighting Names lack one: design D1).
            if (Fallout4MaterialName.Prepare(name) is not { } prepared)
            {
                return null;
            }

            name = prepared;
        }
        else
        {
            var trimmed = name.Trim();
            if (!trimmed.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        var file = owner.Textures.ReadMaterialFile(name);
        if (file.Material is { } material && material.IsEffect == lighting)
        {
            var facts = (JsonObject)file.Facts.DeepClone();
            file = NifFallout4MaterialFile.Failed(name, "kind", lighting
                ? "a lighting shader names a BGEM effect material; it reads a BGSM"
                : "an effect shader names a BGSM lighting material; it reads a BGEM", facts);
        }

        if (file.Material is null && owner.FirstMaterialFileReport(block.Index))
        {
            owner.Diagnose(MaterialFileDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) names the material file '{name}', which was not read ({file.Outcome}: " +
                $"{file.Reason}); the material is typed from the block's own values, which can differ from the file's."));
        }

        return file;
    }

    private static void ApplyLighting(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout4LightingShaderView view, NifFallout4MaterialFile? file, Rows rows)
    {
        var block = view.Block;
        var material = file?.Material;
        var facts = view.ToJson();
        facts["block"] = block.Index;
        facts["materialFile"] = MaterialFileFacts(file);
        build.Facts["shade"] = facts;

        var defaultDiffuse = UsesDefaultDiffuse(owner, view, material);
        var rgb = defaultDiffuse ? Fallout4MaterialPrecedence.DefaultDiffuseLinear : Vector3.One;
        var alpha = material?.StoredAlpha ?? view.Alpha;
        if (float.IsFinite(alpha))
        {
            build.BaseColor = new Vector4(rgb, alpha);
        }
        else
        {
            build.BaseColor = new Vector4(rgb, 1f);
            owner.NonFiniteOptional(block, "Alpha");
            rows.Uncarry("Alpha", NifModelNativeValues.Float(alpha), "not finite: the base color keeps opacity 1");
        }

        facts["baseColorRule"] = defaultDiffuse
            ? "DefaultTexture_DiffuseMap: linear RGBA (128/255, 0, 1, 1), multiplied by material opacity (R12-R15)"
            : "white factor for the named diffuse, with the material file's Alpha (else the block's)";
        if (!defaultDiffuse)
        {
            build.Assume(AssumedPrefix + "base color: white, the opacity the material file's Alpha (else the block's)");
        }
        LightingSpecular(owner, build, view, material, facts, rows);
        LightingEmission(owner, build, view, material, facts);
        RenderState(build, view.ShaderFlags1, view.ShaderFlags2, material, true);
        var colors = view.Has2(NifFallout4ShaderFlags.VertexColors);
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One,
            colors && view.Has1(NifFallout4ShaderFlags.VertexAlpha));
        build.Assume(AssumedPrefix + "vertex colors: F4SF2 5 Vertex_Colors multiplies the lit diffuse; vertex alpha is " +
                     "opacity only with F4SF1 3 Vertex_Alpha (measured: Vertex_Colors and the descriptor's " +
                     "Vertex_Colors bit agree on every retail lighting placement)");
        LightingRows(view, material, rows);
        var sampler = Sampler(owner, build, material, view.TextureClampMode, block, "Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, material?.UvOffset ?? view.UvOffset,
            material?.UvScale ?? view.UvScale, rows);
        if (material is not null)
        {
            LightingMaterialLayers(owner, build, view, material, sampler, transform, rows);
        }
        else
        {
            LightingTextureSetLayers(owner, build, view, sampler, transform, rows);
        }
    }

    /// <summary>Resolves only the BS130 lighting slot-zero binding; failed nonempty image paths stay named.</summary>
    private static bool UsesDefaultDiffuse(NifModelMaterialReader owner, NifFallout4LightingShaderView view,
        BgsmMaterial? material)
    {
        if (material is { IsEffect: false, Version: 2 })
        {
            return material.Fallout4TextureStrings.Count == 0 ||
                   string.IsNullOrWhiteSpace(material.Fallout4TextureStrings[0]);
        }

        if (view.TextureSet < 0)
        {
            return true;
        }

        var block = owner.State.Blocks[view.TextureSet];
        if (!string.Equals(block.Type, "BSShaderTextureSet", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"A Fallout 4 lighting shader links {block.Type} as its Texture Set.");
        }

        NifModelPropertyFields.RequireComplete(block);
        var set = NifTextureSetView.Read(block);
        return set.Textures.Count == 0 || string.IsNullOrWhiteSpace(set.Textures[0].Text);
    }

    private static void LightingSpecular(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout4LightingShaderView view, BgsmMaterial? material, JsonObject facts, Rows rows)
    {
        var enabled = material?.SpecularEnabled ?? view.Has1(NifFallout4ShaderFlags.Specular);
        if (!enabled)
        {
            facts["specularRule"] = material is null
                ? "F4SF1 0 Specular clear: no specular (the stored values stay native)"
                : "the material file's specular is off: no specular (the stored values stay native)";
            return;
        }

        var block = view.Block;
        build.SpecularColor = Finite(owner, block, material?.StoredSpecularColor ?? view.SpecularColor,
            "Specular Color", rows);
        build.SpecularFactor = Finite(owner, block, material?.StoredSpecularStrength ?? view.SpecularStrength,
            "Specular Strength", rows);
        facts["specularRule"] = material is null
            ? "F4SF1 0 Specular set: the block's Specular Color and Specular Strength"
            : "the material file's specular on: its Specular Color and Specular Strength (multiplier)";
        build.Assume(AssumedPrefix + "specular: color and strength declared when specular is on (the material " +
                     "file's switch, else F4SF1 0 Specular); the smoothness has no Shared carrier");
    }

    private static void LightingEmission(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout4LightingShaderView view, BgsmMaterial? material, JsonObject facts)
    {
        var block = view.Block;
        if (material is not null)
        {
            build.EmissiveColor = material.EmissiveEnabled ? material.StoredEmissiveColor : Vector3.Zero;
            build.EmissiveMultiplier = material.EmissiveEnabled ? material.StoredEmissiveScale : 0f;
            facts["emissiveRule"] = material.EmissiveEnabled
                ? "the material file's emittance color and multiplier (its glow flag and payload are set)"
                : "the material file's emission is off: black";
            build.Assume(AssumedPrefix + "emission: the material file's emittance color and multiplier when its glow " +
                         "flag and emittance payload are both set (BgsmMaterial EmissiveEnabled), else none");
            return;
        }

        var ownEmit = view.Has1(NifFallout4ShaderFlags.OwnEmit);
        build.EmissiveColor = ownEmit ? Finite(owner, block, view.EmissiveColor, "Emissive Color", null) : Vector3.Zero;
        build.EmissiveMultiplier = Finite(owner, block, view.EmissiveMultiple, "Emissive Multiple", null);
        facts["emissiveRule"] = ownEmit
            ? "F4SF1 22 Own_Emit set: the block's Emissive Color, and Emissive Multiple kept separate"
            : "F4SF1 22 Own_Emit clear: black";
        build.Assume(AssumedPrefix + "emission without a material file: the block's Emissive Color under F4SF1 22 " +
                     "Own_Emit, else black; Emissive Multiple kept separate (Own_Emit is set on all 132,748 retail " +
                     "lighting blocks, so the stored color decides)");
    }

    private static void LightingRows(NifFallout4LightingShaderView view, BgsmMaterial? material, Rows rows)
    {
        rows.Uncarry("Smoothness",
            material is null
                ? NifModelNativeValues.Float(view.Smoothness)
                : new JsonArray(NifModelNativeValues.Float(material.StoredSmoothness),
                    NifModelNativeValues.Float(material.StoredBackLightPower),
                    NifModelNativeValues.Float(material.StoredSubsurfaceLighting ? material.StoredSubsurfaceRolloff : 0f)),
            "Fallout 4's read light pass (FO4-MATERIALS R6 to R8: s = smoothness x _s.G, the backlight power and the " +
            "subsurface rolloff, listed after the smoothness when a material file supplies them) has no Shared carrier " +
            "(Shared request S-2)");
        if (view.Has1(NifFallout4ShaderFlags.GreyscaleToPaletteColor) || material?.GradientMap is not null)
        {
            rows.Uncarry("Greyscale to palette", NifModelNativeValues.Float(material?.GradientMapV ??
                                                                            view.GrayscaleToPaletteScale),
                "the palette lookup (the diffuse's green as u, the palette row as v) has no Shared carrier; the diffuse " +
                "is bound unmapped");
        }

        if (view.Has1(NifFallout4ShaderFlags.Decal) || view.Has1(NifFallout4ShaderFlags.DynamicDecal) ||
            material?.Decal == true)
        {
            rows.Uncarry("Decal", null,
                "the decal depth bias is not declared: Shared's SceneDepthState carries a constant and a slope bias, but " +
                "the value Fallout4.exe applies has not been read");
        }

        if (view.Has1(NifFallout4ShaderFlags.Refraction))
        {
            rows.Uncarry("Refraction", NifModelNativeValues.Float(view.RefractionStrength),
                "the screen-space refraction has no Shared carrier");
        }

        if (view.RootMaterial.Length > 0)
        {
            rows.Uncarry("Root Material", view.RootMaterial, "the root (template) material is not read");
        }

        if (view.Block.Root.TryGet("Hair Tint Color", out var hair))
        {
            rows.Uncarry("Hair Tint Color", NifModelNativeValues.ToJson(hair),
                "the hair tint is set by the game at run time; no Shared carrier");
        }

        if (view.Block.Root.TryGet("Skin Tint Color", out var skin))
        {
            rows.Uncarry("Skin Tint Color", NifModelNativeValues.ToJson(skin),
                "the skin tint is set by the game at run time; no Shared carrier");
        }
    }

    private static void LightingMaterialLayers(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout4LightingShaderView view, BgsmMaterial material, int sampler, SceneTextureTransform? transform,
        Rows rows)
    {
        var block = view.Block;
        if (owner.OmitWithoutUvSets(build, block.Index, "material file textures"))
        {
            return;
        }

        build.Assume(AssumedPrefix + "material file texture roles (BMT's renderer): slot 0 diffuse BaseColor, 1 normal " +
                     "Normal (omitted when model space), 2 glow Glow when the emission is on, 4 cube map Environment " +
                     "when the environment scale is above 0, 6 smooth/spec Specular (red) when the specular is on; 3 " +
                     "palette and 7 wrinkles omitted");
        Layer(owner, build, block, material.GetTexturePath(0), 0, SceneTextureLayerRole.BaseColor, sampler, transform);
        if (ModelSpace(build, view, material))
        {
            Omitted(build, material.GetTexturePath(1), 1, ModelSpaceNormalReason);
        }
        else if (Layer(owner, build, block, material.GetTexturePath(1), 1, SceneTextureLayerRole.Normal, sampler,
                     transform))
        {
            NifModelMaterialReader.DeclareNormalGreen(build);
        }

        Conditional(owner, build, block, material.GetTexturePath(2), 2, SceneTextureLayerRole.Glow, sampler, transform,
            material.EmissiveEnabled, "the material file's emission is off");
        Omitted(build, material.GetTexturePath(3), 3, "the greyscale-to-palette lookup has no Shared carrier");
        // FO4-MATERIALS R5 and R10 (C11, C14): Environment_Mapping is file byte 57; an empty string 4 under it takes
        // Fallout4.exe's Textures\Shared\Cubemaps\EyeCubeMap.dds.
        var environment = material.StoredEnvironmentEnabled;
        var cube = material.GetTexturePath(4);
        if (environment && string.IsNullOrWhiteSpace(cube))
        {
            cube = Fallout4MaterialPrecedence.EyeCubeMapPath;
        }

        Conditional(owner, build, block, cube, 4, SceneTextureLayerRole.Environment, sampler,
            transform, environment, "the material file's environment mapping is off");
        if (environment)
        {
            rows.Uncarry("Environment term", NifModelNativeValues.Float(material.StoredEnvironmentScale),
                EnvironmentReason);
        }

        if (material.GetTexturePath(6) is { Length: > 0 } specular)
        {
            if (material.SpecularEnabled)
            {
                Bind(owner, build, block, specular, 6, SceneTextureLayerRole.Specular, sampler, transform,
                    RedEverywhere, "product, the specular mask from the red channel");
            }
            else
            {
                Omitted(build, specular, 6, "the material file's specular is off");
            }
        }

        Omitted(build, material.GetTexturePath(7), 7, "the wrinkle map has no Shared carrier");
        for (var slot = 8; slot < 10; slot++)
        {
            Omitted(build, material.GetTexturePath(slot), slot, "a Fallout 76 slot; no Fallout 4 role");
        }
    }

    /// <summary>
    ///     True when the normal map is model space: F4SF1 12 Model_Space_Normals on the block, or the material file's
    ///     model-space byte (Assumed: either one; 58 retail placements carry the flag with a material file whose byte
    ///     is clear, and none the reverse, TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-agreement.json).
    ///     Records the decision as a fact.
    /// </summary>
    private static bool ModelSpace(NifModelMaterialBuild build, NifFallout4LightingShaderView view,
        BgsmMaterial? material)
    {
        var block = view.Has1(NifFallout4ShaderFlags.ModelSpaceNormals);
        var file = material?.ModelSpaceNormals == true;
        if (block || file)
        {
            build.Facts["normalSpace"] = string.Create(CultureInfo.InvariantCulture,
                $"model (F4SF1 12 {(block ? "set" : "clear")}, material file byte {(file ? "set" : "clear")}): the " +
                $"normal map is omitted");
        }
        else
        {
            build.Facts["normalSpace"] = "tangent";
        }

        if (block || file)
        {
            build.Assume(AssumedPrefix + "a model-space normal map (F4SF1 12 or the material file's byte) is omitted " +
                         "until Shared declares object-space normal maps");
        }

        return block || file;
    }

    private static void LightingTextureSetLayers(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout4LightingShaderView view, int sampler, SceneTextureTransform? transform, Rows rows)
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
        build.Assume(AssumedPrefix + "texture set slot roles without a material file (measured against the material " +
                     "files): 0 BaseColor, 1 Normal (omitted under F4SF1 12 Model_Space_Normals), 2 Glow under F4SF2 6 " +
                     "Glow_Map, 4 Environment under F4SF1 7 " +
                     "Environment_Mapping, 7 smooth/spec Specular (red) under F4SF1 0 Specular; 3 palette, 5 wrinkles " +
                     "and 6 inner layer omitted");
        for (var slot = 0; slot < set.Textures.Count; slot++)
        {
            var path = set.Textures[slot];
            if (string.IsNullOrWhiteSpace(path.Text))
            {
                continue;
            }

            switch (slot)
            {
                case 0:
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.BaseColor, sampler, transform,
                        null);
                    break;
                case 1 when ModelSpace(build, view, null):
                    NifModelMaterialReader.Omit(build, "texture set slot 1", ModelSpaceNormalReason);
                    break;
                case 1:
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Normal, sampler, transform, null);
                    NifModelMaterialReader.DeclareNormalGreen(build);
                    break;
                case 2 when view.Has2(NifFallout4ShaderFlags.GlowMap):
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Glow, sampler, transform, null);
                    break;
                case 4 when view.Has1(NifFallout4ShaderFlags.EnvironmentMapping):
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Environment, sampler, transform,
                        null);
                    rows.Uncarry("Environment term", null, EnvironmentReason);
                    break;
                case 7 when view.Has1(NifFallout4ShaderFlags.Specular):
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Specular, sampler, transform,
                        RedEverywhere);
                    break;
                default:
                    NifModelMaterialReader.Omit(build, "texture set slot " + slot.ToString(CultureInfo.InvariantCulture),
                        slot switch
                        {
                            2 => "F4SF2 6 Glow_Map is clear",
                            3 => "the greyscale-to-palette lookup has no Shared carrier",
                            4 => "F4SF1 7 Environment_Mapping is clear",
                            5 => "the wrinkle map has no Shared carrier",
                            6 => "the inner layer has no Shared carrier",
                            7 => "F4SF1 0 Specular is clear",
                            _ => "a slot with no measured Fallout 4 role"
                        });
                    break;
            }
        }
    }

    private static void ApplyEffect(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, NifDecodedBlock block, NifFallout4MaterialFile? file, Rows rows)
    {
        var material = file?.Material;
        var facts = view.ToJson();
        facts["block"] = block.Index;
        facts["name"] = NifModelPropertyFields.Name(block) ?? "";
        foreach (var field in new[] { "Env Map Texture", "Normal Texture", "Env Mask Texture", "Environment Map Scale" })
        {
            facts[field] = block.Root.TryGet(field, out var value) ? NifModelNativeValues.ToJson(value) : null;
        }

        facts["materialFile"] = MaterialFileFacts(file);
        build.Facts["shade"] = facts;
        var lit = material?.EffectLightingEnabled ?? view.Has2(NifFallout4ShaderFlags.EffectLighting);
        build.Unlit = !lit;
        build.Assume(AssumedPrefix + "effect lighting: lit only with the material file's effect lighting (else F4SF2 " +
                     "30 Effect_Lighting)");
        var rgb = (material?.StoredBaseColor ?? new Vector3(view.BaseColor.X, view.BaseColor.Y, view.BaseColor.Z)) *
                  (material?.StoredBaseColorScale ?? view.BaseColorScale);
        var color = new Vector4(rgb, view.BaseColor.W * (material?.StoredAlpha ?? 1f));
        if (float.IsFinite(color.X) && float.IsFinite(color.Y) && float.IsFinite(color.Z) && float.IsFinite(color.W))
        {
            build.BaseColor = color;
        }
        else
        {
            owner.NonFiniteOptional(block, "Base Color or Base Color Scale");
            rows.Uncarry("Base Color", null, "not finite (or its scaled product is not): the base color keeps white");
        }

        facts["baseColorRule"] = material is null
            ? "the block's Base Color RGB times Base Color Scale, its alpha as stored"
            : "the material file's base color times its scale; the block's Base Color alpha times the file's Alpha";
        build.Assume(AssumedPrefix + "effect base color: RGB x scale (the material file's, else the block's), alpha the " +
                     "block's Base Color alpha times the material file's Alpha (BMT's renderer)");
        RenderState(build, view.ShaderFlags1, view.ShaderFlags2, material, false);
        var colors = view.Has2(NifFallout4ShaderFlags.VertexColors);
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, colors);
        build.Assume(AssumedPrefix + "effect vertex colors: F4SF2 5 Vertex_Colors multiplies, and its alpha is opacity");
        Falloff(owner, build, view, material, block, rows);
        if (view.Has1(NifFallout4ShaderFlags.SoftEffect))
        {
            rows.Uncarry("Soft_Effect", NifModelNativeValues.Float(view.SoftFalloffDepth),
                "the soft (depth-faded) edge has no Shared carrier");
        }

        if (view.Has1(NifFallout4ShaderFlags.GreyscaleToPaletteColor) ||
            view.Has1(NifFallout4ShaderFlags.GreyscaleToPaletteAlpha))
        {
            rows.Uncarry("Greyscale to palette", null, "the palette lookup has no Shared carrier");
        }

        var sampler = Sampler(owner, build, material, view.TextureClampMode, block,
            "Shader Misc Params Texture Clamp Mode");
        var transform = UvTransform(owner, build, block, material?.UvOffset ?? view.UvOffset,
            material?.UvScale ?? view.UvScale, rows);
        if (owner.OmitWithoutUvSets(build, block.Index, "effect textures"))
        {
            return;
        }

        if (material is not null)
        {
            build.Assume(AssumedPrefix + "material file effect texture roles: slot 0 BaseColor, 1 Normal, 4 " +
                         "Environment, 5 EnvironmentMask; 3 palette omitted");
            Layer(owner, build, block, material.GetTexturePath(0), 0, SceneTextureLayerRole.BaseColor, sampler,
                transform);
            if (Layer(owner, build, block, material.GetTexturePath(1), 1, SceneTextureLayerRole.Normal, sampler,
                    transform))
            {
                NifModelMaterialReader.DeclareNormalGreen(build);
            }

            Omitted(build, material.GetTexturePath(3), 3, "the greyscale-to-palette lookup has no Shared carrier");
            Layer(owner, build, block, material.GetTexturePath(4), 4, SceneTextureLayerRole.Environment, sampler,
                transform);
            Layer(owner, build, block, material.GetTexturePath(5), 5, SceneTextureLayerRole.EnvironmentMask, sampler,
                transform);
            return;
        }

        build.Assume(AssumedPrefix + "effect textures without a material file: Source Texture BaseColor, Normal " +
                     "Texture Normal, Env Map Texture Environment, Env Mask Texture EnvironmentMask; Greyscale Texture " +
                     "omitted");
        EffectField(owner, build, block, view.SourceTexture, "effect Source Texture", SceneTextureLayerRole.BaseColor,
            sampler, transform);
        if (EffectField(owner, build, block, NifModelPropertyFields.OptionalSizedString(block, block.Root,
                "Normal Texture"), "effect Normal Texture", SceneTextureLayerRole.Normal, sampler, transform))
        {
            NifModelMaterialReader.DeclareNormalGreen(build);
        }

        EffectField(owner, build, block, NifModelPropertyFields.OptionalSizedString(block, block.Root,
            "Env Map Texture"), "effect Env Map Texture", SceneTextureLayerRole.Environment, sampler, transform);
        EffectField(owner, build, block, NifModelPropertyFields.OptionalSizedString(block, block.Root,
            "Env Mask Texture"), "effect Env Mask Texture", SceneTextureLayerRole.EnvironmentMask, sampler, transform);
        if (!string.IsNullOrWhiteSpace(view.GreyscaleTexture.Text))
        {
            NifModelMaterialReader.Omit(build, "effect Greyscale Texture",
                "the greyscale-to-palette lookup has no Shared carrier");
        }
    }

    private static void Falloff(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifSkyrimEffectShaderView view, BgsmMaterial? material, NifDecodedBlock block, Rows rows)
    {
        var stored = material?.StoredFalloff ?? new Vector4(view.FalloffStartAngle, view.FalloffStopAngle,
            view.FalloffStartOpacity, view.FalloffStopOpacity);
        if (!float.IsFinite(stored.X) || !float.IsFinite(stored.Y) || !float.IsFinite(stored.Z) ||
            !float.IsFinite(stored.W))
        {
            owner.NonFiniteOptional(block, "Falloff");
            return;
        }

        var enabled = material?.FalloffEnabled ?? view.Has1(NifFallout4ShaderFlags.UseFalloff);
        build.ViewAngleOpacity = new SceneViewAngleOpacity(stored.X, stored.Y, stored.Z, stored.W, true, enabled,
            provenance: SceneValueProvenance.Assumed,
            evidence: AssumedPrefix + "the falloff endpoints exactly as stored (the material file's, else the " +
                      "block's), enabled by the material file's falloff (else F4SF1 6 Use_Falloff); the curve between " +
                      "them is not read");
        if (enabled && stored.Z.CompareTo(stored.W) != 0)
        {
            rows.Approximate("Falloff curve", new JsonArray(NifModelNativeValues.Float(stored.X),
                    NifModelNativeValues.Float(stored.Y), NifModelNativeValues.Float(stored.Z),
                    NifModelNativeValues.Float(stored.W)),
                "Fallout4.exe's opacity curve between the endpoints is not read; the contract's ramp is linear");
        }
    }

    /// <summary>
    ///     Depth and culling from the two flag words and the material file's two-sided flag. A lighting material file's
    ///     Double_Sided REPLACES the block's (FO4-MATERIALS R5: SetupShaderFlags 0x1427be070 writes flags2 bit 4 from file
    ///     byte 48, 0x1427be3af); an effect material keeps BMT's OR (Assumed).
    /// </summary>
    private static void RenderState(NifModelMaterialBuild build, uint flags1, uint flags2, BgsmMaterial? material,
        bool lighting)
    {
        build.Depth = new SceneDepthState((flags1 & NifFallout4ShaderFlags.ZBufferTest) != 0,
            (flags2 & NifFallout4ShaderFlags.ZBufferWrite) != 0, SceneCompareFunction.LessEqual);
        build.Assume(AssumedPrefix + "depth: F4SF1 31 ZBuffer_Test and F4SF2 0 ZBuffer_Write, compare LessEqual");
        if (lighting && material is not null)
        {
            if (material.TwoSided)
            {
                build.Cull = SceneCullMode.None;
            }

            build.Assume(ReadPrefix + "culling: the material file's two-sided byte replaces F4SF2 4 Double_Sided");
            return;
        }

        if ((flags2 & NifFallout4ShaderFlags.DoubleSided) != 0 || material?.TwoSided == true)
        {
            build.Cull = SceneCullMode.None;
            build.Assume(AssumedPrefix + "no culling with F4SF2 4 Double_Sided or the material file's two-sided flag " +
                         "(BMT's renderer ORs them)");
        }
    }

    private static int Sampler(NifModelMaterialReader owner, NifModelMaterialBuild build, BgsmMaterial? material,
        uint clamp, NifDecodedBlock block, string field)
    {
        if (material is not null)
        {
            build.Assume(AssumedPrefix + "one sampler from the material file's tile flags (bit 0 U, bit 1 V; set " +
                         "repeats, clear clamps; BMT's renderer)");
            return owner.Sampler(new SceneSampler(material.TileU ? SceneTextureWrap.Repeat : SceneTextureWrap.ClampToEdge,
                material.TileV ? SceneTextureWrap.Repeat : SceneTextureWrap.ClampToEdge));
        }

        build.Assume(AssumedPrefix + "one sampler from the block's texture clamp mode (TexClampMode)");
        if (NifModelRenderStateMapping.Clamp(clamp) is { } wrap)
        {
            return owner.Sampler(new SceneSampler(wrap.U, wrap.V));
        }

        owner.Undefined(block, field, clamp, "the sampler wraps in both directions as an assumption");
        return owner.Sampler(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat));
    }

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

        build.Assume(AssumedPrefix + "UV offset and scale: every texture reads uv x scale + offset (the material " +
                     "file's, else the block's)");
        return new SceneTextureTransform(offset, scale);
    }

    /// <summary>Binds a material file slot when it names a file; true when it did.</summary>
    private static bool Layer(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        string? path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        Bind(owner, build, block, path, slot, role, sampler, transform, null, "product");
        return true;
    }

    private static void Conditional(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        string? path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform, bool bound,
        string reason)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (bound)
        {
            Bind(owner, build, block, path, slot, role, sampler, transform, null, "product");
        }
        else
        {
            Omitted(build, path, slot, reason);
        }
    }

    private static void Bind(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        string path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform,
        SceneTextureSwizzle? swizzle, string equation)
    {
        var image = owner.Textures.Resolve(path, Encoding.Latin1.GetBytes(path), role, block.Index);
        var binding = new SceneTextureBinding(image, sampler) { Transform = transform };
        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(role, binding, swizzle: swizzle),
            "material file slot " + slot.ToString(CultureInfo.InvariantCulture), block.Index, equation,
            NifModelLayerOrigin.MaterialFileSlot(slot));
    }

    private static void Omitted(NifModelMaterialBuild build, string? path, int slot, string reason)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            NifModelMaterialReader.Omit(build, "material file slot " + slot.ToString(CultureInfo.InvariantCulture),
                reason);
        }
    }

    private static void SetLayer(NifModelMaterialReader owner, NifModelMaterialBuild build, int setIndex,
        NifSizedStringValue path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform,
        SceneTextureSwizzle? swizzle)
    {
        var image = owner.Textures.Resolve(path.Text, path.RawBytes, role, setIndex);
        var binding = new SceneTextureBinding(image, sampler) { Transform = transform };
        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(role, binding, swizzle: swizzle),
            "texture set slot " + slot.ToString(CultureInfo.InvariantCulture), setIndex,
            swizzle is null ? "product" : "product, the specular mask from the red channel",
            NifModelLayerOrigin.TextureSetSlot(slot));
    }

    private static bool EffectField(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        NifSizedStringValue? path, string origin, SceneTextureLayerRole role, int sampler,
        SceneTextureTransform? transform)
    {
        if (path is null || string.IsNullOrWhiteSpace(path.Text))
        {
            return false;
        }

        var image = owner.Textures.Resolve(path.Text, path.RawBytes, role, block.Index);
        var binding = new SceneTextureBinding(image, sampler) { Transform = transform };
        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(role, binding), origin, block.Index,
            "product", NifModelLayerOrigin.ShaderFileName);
        return true;
    }

    private static JsonObject MaterialFileFacts(NifFallout4MaterialFile? file)
    {
        if (file is null)
        {
            return new JsonObject
            {
                ["outcome"] = "none",
                ["reason"] = "the Name names no .bgsm or .bgem file"
            };
        }

        var facts = (JsonObject)file.Facts.DeepClone();
        facts["rule"] = file.Material is { IsEffect: true } ? EffectMaterialFileRule : MaterialFileRule;
        return facts;
    }

    private static Vector3? Finite(NifModelMaterialReader owner, NifDecodedBlock block, Vector3 value, string field,
        Rows? rows)
    {
        if (float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        rows?.Uncarry(field, null, "not finite: left undeclared");
        return null;
    }

    private static float? Finite(NifModelMaterialReader owner, NifDecodedBlock block, float value, string field,
        Rows? rows)
    {
        if (float.IsFinite(value))
        {
            return value;
        }

        owner.NonFiniteOptional(block, field);
        rows?.Uncarry(field, NifModelNativeValues.Float(value), "not finite: left undeclared");
        return null;
    }

    private static string Names(JsonArray rows)
    {
        return rows.Count == 0
            ? ""
            : " (" + string.Join(", ", rows.Select(row => row!["field"]!.GetValue<string>())) + ")";
    }

    /// <summary>The material's two fidelity-row lists: features with no carrier, and features carried
    /// approximately.</summary>
    private sealed class Rows
    {
        public JsonArray Uncarried { get; } = new();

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
}

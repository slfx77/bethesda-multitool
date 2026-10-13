using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Types the two Fallout 76 shader properties a placed geometry links (cut-2 package K7), BSLightingShaderProperty and
///     BSEffectShaderProperty at BS 155 (<see cref="NifFallout76ShaderView" />), into the material
///     <see cref="NifModelMaterialReader" /> is building, through the reader's sampler, texture and layer helpers.
/// </summary>
/// <remarks>
///     <para>
///         Two shapes of block. A shader whose Name holds a string stores nothing else (nif.xml's 'Shader Property Data'
///         is stored only under <c>cond="!$Name"</c>; measured on every retail block): its material is the .bgsm or
///         .bgem the Name names, read through the read's companion resolver
///         (<see cref="NifModelTextureSource.ReadMaterialFile" />) and parsed by BMT's <see cref="BgsmMaterial" />, which
///         supplies the texture paths, the alpha block, the depth bytes, the two-sided flag, the UV transform and tile
///         flags, and (lighting) the opacity, specular and emission or (effect) the base color, falloff and lighting
///         switch, every scalar as stored. When the file does not resolve the material carries no values from the block
///         (it has none) and one <see cref="MaterialFileDiagnostic" /> names the outcome. A shader whose Name holds no
///         string stores its data: the flag lists (<see cref="NifFallout76ShaderFlags" />), the texture set (lighting) or
///         the inline texture paths (effect) and the scalars, which the material takes from the block.
///     </para>
///     <para>
///         Every rule is Assumed: Fallout76.exe has not been read. For the material-file branch the precedence and the
///         texture roles are BMT's renderer's (<c>NifGeometryExtractor</c>: the FO76 reflectance map as the specular
///         mask); BMT's renderer reads no Fallout 76 shader data, so the data branch's flag and slot rules are nif.xml's
///         names, with the texture-set slot roles measured against the retail texture names' suffixes
///         (<c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-census-*.json</c>). Each material records its
///         rules as assumptions prefixed <see cref="AssumedPrefix" />, with one <see cref="AssumedDiagnostic" /> per
///         shader block; a stored feature with no Shared carrier is an <c>uncarried</c> row and a carried feature whose
///         equation is not established an <c>approximated</c> row, with one <see cref="UncarriedDiagnostic" /> per block.
///     </para>
/// </remarks>
internal static class NifFallout76ShaderMaterial
{
    /// <summary>Diagnostic code for a Fallout 76 shader block typed by Assumed rules (one per block).</summary>
    public const string AssumedDiagnostic = "bmt.nif.fallout76-shader-assumed";

    /// <summary>Diagnostic code for a named material file that was not read (one per shader block).</summary>
    public const string MaterialFileDiagnostic = "bmt.nif.fallout76-material-file";

    /// <summary>Diagnostic code naming one Fallout 76 shader block's features with no exact Shared carrier.</summary>
    public const string UncarriedDiagnostic = "bmt.nif.fallout76-shader-uncarried";

    /// <summary>The prefix of every rule this mapping records as an assumption.</summary>
    public const string AssumedPrefix = "Fallout 76, Assumed (Fallout76.exe not read): ";

    /// <summary>The evidence the mapping cites.</summary>
    public const string Evidence =
        "field layouts from nif.xml at BS 155 (every retail block tiles exactly, the shader data stored exactly when the " +
        "Name holds no string); material files read by BgsmMaterial (a fo76utils port), checked field by field against " +
        "an independent walker on every retail file; the material-file precedence and texture roles BMT's renderer " +
        "applies (NifGeometryExtractor); the shader-data flags by nif.xml's BSShaderCRC32 names; the texture-set slot " +
        "roles measured against the retail texture names (TestOutput/cut2-k7-fallout76-reader-20261012/receipts)";

    /// <summary>The rule recorded for the material file's precedence.</summary>
    public const string MaterialFileRule =
        "a shader whose Name holds a string stores no data; the .bgsm or .bgem the Name names, when it resolves and " +
        "parses, supplies the texture paths, the alpha block (blend enable and factors, test enable and threshold " +
        "compared Greater), the z-test and z-write bytes, the two-sided flag, the UV offset and scale and the tile " +
        "flags, and (lighting) the opacity, specular and emission, (effect) the base color, falloff and lighting " +
        "switch; scalars are taken as stored (BgsmMaterial's Stored* values, before its renderer guards)";

    /// <summary>
    ///     The omission reason of a model-space normal map (the K4 to K6 treatment until Shared declares object-space
    ///     normal maps: Shared proposal P1).
    /// </summary>
    public const string ModelSpaceNormalReason =
        "a model-space normal map (MODELSPACENORMALS in the shader data, or the material file's model-space byte): " +
        "Fallout76.exe has not been read; " +
        "TESV.exe decodes such a map as (x, y, z) = (R, B, G) x 2 - 1 in object space (pixel shader p405), and Shared " +
        "declares tangent-space normal layers only, so binding it would draw wrong normals";

    /// <summary>
    ///     The texture-set slot roles of a lighting shader's data, measured: every retail BS 155 BSShaderTextureSet a
    ///     lighting shader's data links has 15 slots, and the stored file names give each used slot's map, over the
    ///     33,211 placed shapes whose lighting shader stores its data and links a texture set: slot 0 _d 29,340 of
    ///     33,154 named; 1 _n 33,045 of 33,097; 2 _g 132 of 186; 3 a palette gradient (LGrad) 5,136 of 5,136; 4 a
    ///     Cubemaps path 518 of 519; 5 a crease normal map (_n) 73 of 73; 6 _s 1,615 of 1,663; 7 a generated LOD texture
    ///     10,918 of 10,918; 9 _r 30,829 of 30,830; 10 _l 30,820 of 30,830; 11 _f 3,782 of 3,782; 8 and 12 to 14 empty on
    ///     every shape (TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-texture-set-slots.txt).
    /// </summary>
    public const string TextureSetSlotRoles =
        "slot 0 BaseColor, 1 Normal (omitted under MODELSPACENORMALS), 2 Glow under GLOWMAP, 9 reflectance as the " +
        "red-channel Specular layer, else 6 smooth/spec; 3 palette, 4 environment, 5 wrinkles, 7 generated LOD, 10 " +
        "lighting, 11 hair flow and the empty slots 8, 12, 13 and 14 omitted";

    /// <summary>The reason recorded for the Fallout 76 lighting map (material file slot 9, texture-set slot 10).</summary>
    public const string LightingMapReason =
        "the Fallout 76 lighting map (_l) has no established channel meaning: Fallout76.exe has not been read and BMT's " +
        "renderer does not sample it";

    private static readonly SceneTextureSwizzle RedEverywhere = new(SceneTextureChannel.Red, SceneTextureChannel.Red,
        SceneTextureChannel.Red, SceneTextureChannel.Red);

    /// <summary>True for a lighting or effect shader block of a Fallout 76 file.</summary>
    public static bool IsFallout76Shader(NifModelReadState state, string type)
    {
        ArgumentNullException.ThrowIfNull(state);
        return NifModelProbe.IsFallout76Key(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
                   state.Info.IsBigEndian) &&
               type is NifFallout76ShaderView.LightingType or NifFallout76ShaderView.EffectType;
    }

    /// <summary>
    ///     The geometry facts a Fallout 76 material depends on: a skin link and stored vertex colors are recorded, and a
    ///     placement under a BSLeafAnimNode or BSTreeNode (the renderer's tree-animation rule: vertex alpha is wind
    ///     data, not opacity) joins the material key.
    /// </summary>
    public static (bool Skinned, bool StoresColors, string Key) GeometryContext(NifModelReadState state,
        int geometryBlock, NifModelGeometryData data, bool treeAnimation)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(data);
        var shape = state.Blocks[geometryBlock];
        var skinned = NifModelSkinReader.SkinLinkValue(shape, out var link) && link is NifRefValue { IsNone: false };
        var colors = data.Attributes.Any(stream => stream.Name is NifModelGeometryData.VertexColorAttribute or
            NifModelGeometryData.RawVertexColorAttribute);
        return (skinned, colors, treeAnimation ? "|fo76-tree-animation" : "");
    }

    /// <summary>Types one effective Fallout 76 shader property into the material being built.</summary>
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
        var view = NifFallout76ShaderView.Read(block);
        var rows = new Rows();
        var omittedBefore = build.OmittedLayers.Count;
        var file = view.HasData ? null : MaterialFile(owner, block, view.Name, view.IsLighting);
        build.Fallout4MaterialFile = file?.Material is null ? null : file;
        build.MaterialFileAssumedPrefix = AssumedPrefix;
        build.Assume(AssumedPrefix + block.Type + " at BS 155: " + Evidence);
        var facts = view.ToJson();
        facts["block"] = block.Index;
        facts["materialFile"] = MaterialFileFacts(view, file);
        build.Facts["shade"] = facts;
        if (file?.Material is { } material)
        {
            build.Assume(AssumedPrefix + "material file precedence: " + MaterialFileRule);
            if (view.IsLighting)
            {
                LightingFromFile(owner, build, block, material, facts, rows);
            }
            else
            {
                EffectFromFile(owner, build, block, material, facts, rows);
            }
        }
        else if (view.HasData)
        {
            if (view.IsLighting)
            {
                LightingFromData(owner, build, view, facts, rows);
            }
            else
            {
                EffectFromData(owner, build, view, facts, rows);
            }
        }
        else
        {
            facts["rule"] = "the block stores no shader data (its Name holds a string) and no material file was read: " +
                            "the material declares nothing from it";
            build.Assume(AssumedPrefix + "a shader whose Name holds a string and whose material file was not read " +
                         "contributes nothing: the block stores no values");
        }

        build.Facts["uncarried"] = rows.Uncarried;
        build.Facts["approximated"] = rows.Approximated;
        build.Facts["engineRules"] = "Fallout 76: Assumed (Fallout76.exe not read)";
        build.TypedBlocks.Add(block.Index);
        if (owner.FirstCarriedOverReport(block.Index))
        {
            owner.Diagnose(AssumedDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) is a Fallout 76 shader: its fields are nif.xml's at BS 155 and its " +
                $"material follows rules that are Assumed (Fallout76.exe has not been read), recorded as the " +
                $"material's assumptions."));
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

    private static NifFallout4MaterialFile? MaterialFile(NifModelMaterialReader owner, NifDecodedBlock block,
        string name, bool lighting)
    {
        var trimmed = name.Trim();
        if (!trimmed.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase))
        {
            if (owner.FirstMaterialFileReport(block.Index))
            {
                owner.Diagnose(MaterialFileDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {block.Index} ({block.Type}) stores no shader data (its Name '{name}' holds a string) and " +
                    $"the Name names no .bgsm or .bgem file; the material declares nothing from it."));
            }

            return null;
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
                $"{file.Reason}); the block stores no shader data, so the material declares nothing from it."));
        }

        return file;
    }

    private static void LightingFromFile(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifDecodedBlock block, BgsmMaterial material, JsonObject facts, Rows rows)
    {
        var alpha = material.StoredAlpha;
        if (float.IsFinite(alpha))
        {
            build.BaseColor = new Vector4(1f, 1f, 1f, alpha);
        }
        else
        {
            owner.NonFiniteOptional(block, "material file Alpha");
            rows.Uncarry("Alpha", NifModelNativeValues.Float(alpha), "not finite: the base color keeps 1");
        }

        facts["baseColorRule"] = "white with the material file's Alpha";
        build.Assume(AssumedPrefix + "base color: white, the opacity the material file's Alpha");
        if (material.SpecularEnabled)
        {
            build.SpecularColor = Finite(owner, block, material.StoredSpecularColor, "Specular Color", rows);
            build.SpecularFactor = Finite(owner, block, material.StoredSpecularStrength, "Specular Strength", rows);
            facts["specularRule"] = "the material file's specular on: its Specular Color and Specular Strength";
            build.Assume(AssumedPrefix + "specular: the material file's color and strength (as stored) when its " +
                         "specular is on; the smoothness has no Shared carrier");
        }
        else
        {
            facts["specularRule"] = "the material file's specular is off: no specular";
        }

        Emission(build, material, facts);
        FileRenderState(build, material);
        build.VertexColorUse = new SceneVertexColorUse(SceneVertexColorSource.AmbientDiffuse,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, !build.TreeAnimationGeometry);
        build.Assume(AssumedPrefix + "vertex colors with a material file: stored colors multiply the lit diffuse; " +
                     "vertex alpha is opacity except under a BSLeafAnimNode or BSTreeNode, where it is wind data (BMT's " +
                     "renderer: the block stores no flags)");
        rows.Uncarry("Smoothness", NifModelNativeValues.Float(material.StoredSmoothness),
            "the glossiness of Fallout 76's lighting has no Shared carrier for a Blinn-Phong material");
        if (material.GradientMap is not null)
        {
            rows.Uncarry("Greyscale to palette",
                NifModelNativeValues.Float(material.StoredGrayscaleToPaletteScale ?? material.GradientMapV),
                "the palette lookup has no Shared carrier; the diffuse is bound unmapped");
        }

        if (material.Decal)
        {
            rows.Uncarry("Decal", null,
                "the decal depth bias is not declared: Shared's SceneDepthState carries a constant and a slope bias, but " +
                "the value Fallout76.exe applies has not been read");
        }

        var sampler = FileSampler(owner, build, material);
        var transform = UvTransform(owner, build, block, material.UvOffset, material.UvScale, rows);
        if (owner.OmitWithoutUvSets(build, block.Index, "material file textures"))
        {
            return;
        }

        build.Assume(AssumedPrefix + "material file texture roles (BMT's renderer): slot 0 diffuse BaseColor, 1 normal " +
                     "Normal (omitted when the file's model-space byte is set), 2 glow Glow when the emission is on, 8 " +
                     "reflectance Specular (red) when the specular is on; 3 palette, 7 wrinkles and 9 lighting omitted");
        Layer(owner, build, block, material.GetTexturePath(0), 0, SceneTextureLayerRole.BaseColor, sampler, transform,
            null);
        build.Facts["normalSpace"] = material.ModelSpaceNormals
            ? "model (the material file's model-space byte): the normal map is omitted"
            : "tangent";
        if (material.ModelSpaceNormals)
        {
            Omitted(build, material.GetTexturePath(1), 1, ModelSpaceNormalReason);
        }
        else if (Layer(owner, build, block, material.GetTexturePath(1), 1, SceneTextureLayerRole.Normal, sampler,
                     transform, null))
        {
            NifModelMaterialReader.DeclareNormalGreen(build);
        }

        Conditional(owner, build, block, material.GetTexturePath(2), 2, SceneTextureLayerRole.Glow, sampler, transform,
            material.StoredEmissiveEnabled, "the material file's emission is off", null);
        Omitted(build, material.GetTexturePath(3), 3, "the greyscale-to-palette lookup has no Shared carrier");
        Omitted(build, material.GetTexturePath(7), 7, "the wrinkle map has no Shared carrier");
        Conditional(owner, build, block, material.GetTexturePath(8), 8, SceneTextureLayerRole.Specular, sampler,
            transform, material.SpecularEnabled, "the material file's specular is off", RedEverywhere);
        Omitted(build, material.GetTexturePath(9), 9, LightingMapReason);
    }

    private static void EffectFromFile(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        BgsmMaterial material, JsonObject facts, Rows rows)
    {
        build.Unlit = !material.EffectLightingEnabled;
        build.Assume(AssumedPrefix + "effect lighting: lit only with the material file's effect lighting");
        var color = new Vector4(material.StoredBaseColor * material.StoredBaseColorScale, material.StoredAlpha);
        if (float.IsFinite(color.X) && float.IsFinite(color.Y) && float.IsFinite(color.Z) && float.IsFinite(color.W))
        {
            build.BaseColor = color;
        }
        else
        {
            owner.NonFiniteOptional(block, "material file Base Color, Base Color Scale or Alpha");
            rows.Uncarry("Base Color", null, "not finite (or its scaled product is not): the base color keeps white");
        }

        facts["baseColorRule"] = "the material file's base color times its scale, its Alpha as the opacity";
        build.Assume(AssumedPrefix + "effect base color: the material file's RGB x scale, alpha its Alpha (the block " +
                     "stores no Base Color)");
        FileRenderState(build, material);
        build.VertexColorUse = new SceneVertexColorUse(SceneVertexColorSource.AmbientDiffuse,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, true);
        build.Assume(AssumedPrefix + "effect vertex colors with a material file: stored colors multiply and their " +
                     "alpha is opacity (BMT's renderer: the block stores no flags)");
        Falloff(owner, build, block, material.StoredFalloff, material.FalloffEnabled, "the material file's", rows);
        var sampler = FileSampler(owner, build, material);
        var transform = UvTransform(owner, build, block, material.UvOffset, material.UvScale, rows);
        if (owner.OmitWithoutUvSets(build, block.Index, "effect textures"))
        {
            return;
        }

        build.Assume(AssumedPrefix + "material file effect texture roles: slot 0 BaseColor, 1 Normal, 4 Environment, " +
                     "5 EnvironmentMask; 3 palette, 8 specular and 9 lighting omitted");
        Layer(owner, build, block, material.GetTexturePath(0), 0, SceneTextureLayerRole.BaseColor, sampler, transform,
            null);
        if (Layer(owner, build, block, material.GetTexturePath(1), 1, SceneTextureLayerRole.Normal, sampler, transform,
                null))
        {
            NifModelMaterialReader.DeclareNormalGreen(build);
        }

        Omitted(build, material.GetTexturePath(3), 3, "the greyscale-to-palette lookup has no Shared carrier");
        Layer(owner, build, block, material.GetTexturePath(4), 4, SceneTextureLayerRole.Environment, sampler, transform,
            null);
        Layer(owner, build, block, material.GetTexturePath(5), 5, SceneTextureLayerRole.EnvironmentMask, sampler,
            transform, null);
        Omitted(build, material.GetTexturePath(8), 8, "the effect specular map has no established Fallout 76 role");
        Omitted(build, material.GetTexturePath(9), 9, LightingMapReason);
    }

    private static void LightingFromData(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout76ShaderView view, JsonObject facts, Rows rows)
    {
        var block = view.Block;
        if (float.IsFinite(view.Alpha))
        {
            build.BaseColor = new Vector4(1f, 1f, 1f, view.Alpha);
        }
        else
        {
            owner.NonFiniteOptional(block, "Alpha");
            rows.Uncarry("Alpha", NifModelNativeValues.Float(view.Alpha), "not finite: the base color keeps 1");
        }

        facts["baseColorRule"] = "white with the shader data's Alpha";
        build.SpecularColor = Finite(owner, block, view.SpecularColor, "Specular Color", rows);
        build.SpecularFactor = Finite(owner, block, view.SpecularStrength, "Specular Strength", rows);
        build.Assume(AssumedPrefix + "shader data: base color white with its Alpha; specular color and strength always " +
                     "declared (no flag gates them in the BSShaderCRC32 lists); smoothness uncarried");
        var emit = view.Has(NifFallout76ShaderFlags.EmitEnabled);
        build.EmissiveColor = emit ? Finite(owner, block, view.EmissiveColor, "Emissive Color", null) : Vector3.Zero;
        build.EmissiveMultiplier = emit ? Finite(owner, block, view.EmissiveMultiple, "Emissive Multiple", null) : 0f;
        facts["emissiveRule"] = emit
            ? "EMIT_ENABLED: the shader data's Emissive Color, Emissive Multiple kept separate"
            : "EMIT_ENABLED absent: black";
        build.Assume(AssumedPrefix + "emission: the shader data's Emissive Color and Multiple under EMIT_ENABLED, else " +
                     "black");
        DataRenderState(build, view);
        var colors = view.Has(NifFallout76ShaderFlags.VertexColors);
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One,
            colors && view.Has(NifFallout76ShaderFlags.VertexAlpha));
        build.Assume(AssumedPrefix + "vertex colors under VERTEXCOLORS; vertex alpha is opacity only with VERTEX_ALPHA");
        rows.Uncarry("Smoothness", NifModelNativeValues.Float(view.Smoothness),
            "the glossiness of Fallout 76's lighting has no Shared carrier for a Blinn-Phong material");
        if (view.Has(NifFallout76ShaderFlags.GrayscaleToPaletteColor))
        {
            rows.Uncarry("Greyscale to palette", NifModelNativeValues.Float(view.GrayscaleToPaletteScale),
                "the palette lookup has no Shared carrier; the diffuse is bound unmapped");
        }

        if (view.Has(NifFallout76ShaderFlags.Decal) || view.Has(NifFallout76ShaderFlags.DynamicDecal))
        {
            rows.Uncarry("Decal", null,
                "the decal depth bias is not declared: Shared's SceneDepthState carries a constant and a slope bias, but " +
                "the value Fallout76.exe applies has not been read");
        }

        if (view.Has(NifFallout76ShaderFlags.Refraction))
        {
            rows.Uncarry("Refraction", NifModelNativeValues.Float(view.RefractionStrength),
                "the screen-space refraction has no Shared carrier");
        }

        if (view.RootMaterial.Length > 0)
        {
            rows.Uncarry("Root Material", view.RootMaterial, "the root (template) material is not read");
        }

        foreach (var (field, value) in view.LightingOptionals())
        {
            rows.Uncarry(field, NifModelNativeValues.ToJson(value), field is "Num Texture Arrays" or "Texture Arrays"
                ? "the shader data's texture arrays (BSTextureArray, stored instead of a texture set by the retail LOD " +
                  "objects) have no Shared carrier: the material binds none of their textures"
                : "a shader-type or translucency field with no Shared carrier (its engine use is not read)");
        }

        var sampler = DataSampler(owner, build, view);
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, rows);
        TextureSetLayers(owner, build, view, sampler, transform, rows);
    }

    private static void TextureSetLayers(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout76ShaderView view, int sampler, SceneTextureTransform? transform, Rows rows)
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
        var modelSpace = view.Has(NifFallout76ShaderFlags.ModelSpaceNormals);
        build.Facts["normalSpace"] = modelSpace ? "model (MODELSPACENORMALS): the normal map is omitted" : "tangent";
        build.Assume(AssumedPrefix + "texture set slot roles (measured against the retail texture names): " +
                     TextureSetSlotRoles);
        var reflectance = set.Textures.Count > 9 && !string.IsNullOrWhiteSpace(set.Textures[9].Text);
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
                case 1 when modelSpace:
                    NifModelMaterialReader.Omit(build, "texture set slot 1", ModelSpaceNormalReason);
                    break;
                case 1:
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Normal, sampler, transform, null);
                    NifModelMaterialReader.DeclareNormalGreen(build);
                    break;
                case 2 when view.Has(NifFallout76ShaderFlags.GlowMap):
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Glow, sampler, transform, null);
                    break;
                case 6 when !reflectance:
                case 9:
                    SetLayer(owner, build, setIndex, path, slot, SceneTextureLayerRole.Specular, sampler, transform,
                        RedEverywhere);
                    break;
                default:
                    NifModelMaterialReader.Omit(build, "texture set slot " + slot.ToString(CultureInfo.InvariantCulture),
                        slot switch
                        {
                            2 => "GLOWMAP is absent",
                            3 => "the greyscale-to-palette lookup has no Shared carrier",
                            4 => "the environment term's rule is not read (Shared proposal P5)",
                            5 => "the wrinkle (crease) normal map has no Shared carrier",
                            6 => "the reflectance map (slot 9) supplies the Specular layer",
                            7 => "a generated LOD texture (the retail LOD objects name an ..._LOD_0(null).dds here) whose " +
                                 "role has not been read",
                            10 => LightingMapReason,
                            11 => "the hair flow map (_f) has no Shared carrier",
                            _ => "a slot with no measured Fallout 76 role (empty on every retail texture set)"
                        });
                    break;
            }
        }

        if (view.Has(NifFallout76ShaderFlags.Envmap))
        {
            rows.Uncarry("Environment term", null,
                "Fallout76.exe's environment rule (ENVMAP) has not been read; no environment layer is declared");
        }
    }

    private static void EffectFromData(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout76ShaderView view, JsonObject facts, Rows rows)
    {
        var block = view.Block;
        build.Unlit = !view.Has(NifFallout76ShaderFlags.EffectLighting);
        build.Assume(AssumedPrefix + "effect lighting: lit only with EFFECT_LIGHTING");
        var color = new Vector4(new Vector3(view.BaseColor.X, view.BaseColor.Y, view.BaseColor.Z) * view.BaseColorScale,
            view.BaseColor.W);
        if (float.IsFinite(color.X) && float.IsFinite(color.Y) && float.IsFinite(color.Z) && float.IsFinite(color.W))
        {
            build.BaseColor = color;
        }
        else
        {
            owner.NonFiniteOptional(block, "Base Color or Base Color Scale");
            rows.Uncarry("Base Color", null, "not finite (or its scaled product is not): the base color keeps white");
        }

        facts["baseColorRule"] = "the shader data's Base Color RGB times Base Color Scale, its alpha as stored";
        build.Assume(AssumedPrefix + "effect base color: Base Color RGB x Base Color Scale, alpha as stored");
        DataRenderState(build, view);
        var colors = view.Has(NifFallout76ShaderFlags.VertexColors);
        build.VertexColorUse = new SceneVertexColorUse(
            colors ? SceneVertexColorSource.AmbientDiffuse : SceneVertexColorSource.Ignore,
            SceneVertexLightingMode.EmissiveAmbientDiffuse, Vector4.One, colors);
        build.Assume(AssumedPrefix + "effect vertex colors under VERTEXCOLORS, and their alpha is opacity");
        Falloff(owner, build, block, view.Falloff, view.Has(NifFallout76ShaderFlags.Falloff), "the shader data's", rows);
        if (view.Has(NifFallout76ShaderFlags.SoftEffect))
        {
            rows.Uncarry("Soft_Effect", NifModelNativeValues.Float(view.SoftFalloffDepth),
                "the soft (depth-faded) edge has no Shared carrier");
        }

        if (view.Has(NifFallout76ShaderFlags.GrayscaleToPaletteColor) ||
            view.Has(NifFallout76ShaderFlags.GrayscaleToPaletteAlpha))
        {
            rows.Uncarry("Greyscale to palette", null, "the palette lookup has no Shared carrier");
        }

        var sampler = DataSampler(owner, build, view);
        var transform = UvTransform(owner, build, block, view.UvOffset, view.UvScale, rows);
        if (owner.OmitWithoutUvSets(build, block.Index, "effect textures"))
        {
            return;
        }

        build.Assume(AssumedPrefix + "effect textures from the shader data: Source Texture BaseColor, Normal Texture " +
                     "Normal, Env Map Texture Environment and Env Mask Texture EnvironmentMask under ENVMAP; the " +
                     "greyscale, reflectance, lighting and emit-gradient textures omitted");
        EffectField(owner, build, block, view.SourceTexture, "effect Source Texture", SceneTextureLayerRole.BaseColor,
            sampler, transform);
        if (EffectField(owner, build, block, view.EffectString("Normal Texture"), "effect Normal Texture",
                SceneTextureLayerRole.Normal, sampler, transform))
        {
            NifModelMaterialReader.DeclareNormalGreen(build);
        }

        var environment = view.Has(NifFallout76ShaderFlags.Envmap);
        foreach (var (field, role) in new[]
                 {
                     ("Env Map Texture", SceneTextureLayerRole.Environment),
                     ("Env Mask Texture", SceneTextureLayerRole.EnvironmentMask)
                 })
        {
            var path = view.EffectString(field);
            if (path is null || string.IsNullOrWhiteSpace(path.Text))
            {
                continue;
            }

            if (environment)
            {
                EffectField(owner, build, block, path, "effect " + field, role, sampler, transform);
            }
            else
            {
                NifModelMaterialReader.Omit(build, "effect " + field, "ENVMAP is absent");
            }
        }

        foreach (var field in new[] { "Greyscale Texture", "Reflectance Texture", "Lighting Texture",
                     "Emit Gradient Texture" })
        {
            if (view.EffectString(field) is { } path && !string.IsNullOrWhiteSpace(path.Text))
            {
                NifModelMaterialReader.Omit(build, "effect " + field,
                    field == "Greyscale Texture"
                        ? "the greyscale-to-palette lookup has no Shared carrier"
                        : "a Fallout 76 effect texture with no established role (Fallout76.exe not read)");
            }
        }
    }

    private static void Emission(NifModelMaterialBuild build, BgsmMaterial material, JsonObject facts)
    {
        // The glowmap byte located by the file's own layout (BgsmMaterial.StoredEmissiveEnabled), not the renderer's
        // EOF-relative read, which misses it on a terrain material.
        if (!material.StoredEmissiveEnabled)
        {
            build.EmissiveColor = Vector3.Zero;
            build.EmissiveMultiplier = 0f;
            facts["emissiveRule"] = "the material file's emission is off: black";
            return;
        }

        build.EmissiveColor = material.StoredEmissiveColorPresent ? material.StoredEmissiveColor : Vector3.One;
        build.EmissiveMultiplier = material.StoredEmissiveScale;
        facts["emissiveRule"] = material.StoredEmissiveColorPresent
            ? "the material file's emittance color and multiplier (its glow flag and payload are set)"
            : "the material file stores no emittance color (its emit byte is clear) but a glow map: white times its " +
              "stored multiplier";
        build.Assume(AssumedPrefix + "emission: the material file's emittance color (white when it stores none and " +
                     "names a glow map) and its stored multiplier, when its glow flag and payload are set");
    }

    /// <summary>Depth and culling from a material file's z bytes and two-sided flag.</summary>
    private static void FileRenderState(NifModelMaterialBuild build, BgsmMaterial material)
    {
        build.Depth = new SceneDepthState(material.ZBufferTest, material.ZBufferWrite, SceneCompareFunction.LessEqual);
        build.Assume(AssumedPrefix + "depth: the material file's z-test and z-write bytes, compare LessEqual");
        if (material.TwoSided)
        {
            build.Cull = SceneCullMode.None;
            build.Assume(AssumedPrefix + "no culling with the material file's two-sided flag");
        }
    }

    /// <summary>Depth and culling from the shader data's flag lists.</summary>
    private static void DataRenderState(NifModelMaterialBuild build, NifFallout76ShaderView view)
    {
        build.Depth = new SceneDepthState(view.Has(NifFallout76ShaderFlags.ZBufferTest),
            view.Has(NifFallout76ShaderFlags.ZBufferWrite), SceneCompareFunction.LessEqual);
        build.Assume(AssumedPrefix + "depth: ZBUFFER_TEST and ZBUFFER_WRITE in the shader data's flag lists, compare " +
                     "LessEqual");
        if (view.Has(NifFallout76ShaderFlags.TwoSided))
        {
            build.Cull = SceneCullMode.None;
            build.Assume(AssumedPrefix + "no culling with TWO_SIDED");
        }
    }

    private static int FileSampler(NifModelMaterialReader owner, NifModelMaterialBuild build, BgsmMaterial material)
    {
        build.Assume(AssumedPrefix + "one sampler from the material file's tile flags (bit 0 U, bit 1 V; set repeats, " +
                     "clear clamps; BMT's renderer)");
        return owner.Sampler(new SceneSampler(material.TileU ? SceneTextureWrap.Repeat : SceneTextureWrap.ClampToEdge,
            material.TileV ? SceneTextureWrap.Repeat : SceneTextureWrap.ClampToEdge));
    }

    private static int DataSampler(NifModelMaterialReader owner, NifModelMaterialBuild build,
        NifFallout76ShaderView view)
    {
        build.Assume(AssumedPrefix + "one sampler from the shader data's texture clamp mode (TexClampMode)");
        if (NifModelRenderStateMapping.Clamp(view.TextureClampMode) is { } wrap)
        {
            return owner.Sampler(new SceneSampler(wrap.U, wrap.V));
        }

        owner.Undefined(view.Block, view.IsLighting ? "Texture Clamp Mode" : "Shader Misc Params Texture Clamp Mode",
            view.TextureClampMode, "the sampler wraps in both directions as an assumption");
        return owner.Sampler(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat));
    }

    private static void Falloff(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        Vector4 stored, bool enabled, string source, Rows rows)
    {
        if (!float.IsFinite(stored.X) || !float.IsFinite(stored.Y) || !float.IsFinite(stored.Z) ||
            !float.IsFinite(stored.W))
        {
            owner.NonFiniteOptional(block, "Falloff");
            return;
        }

        build.ViewAngleOpacity = new SceneViewAngleOpacity(stored.X, stored.Y, stored.Z, stored.W, true, enabled,
            provenance: SceneValueProvenance.Assumed,
            evidence: AssumedPrefix + "the falloff endpoints exactly as stored (" + source + "), enabled by " + source +
                      " falloff switch; the curve between them is not read");
        if (enabled && stored.Z.CompareTo(stored.W) != 0)
        {
            rows.Approximate("Falloff curve", new JsonArray(NifModelNativeValues.Float(stored.X),
                    NifModelNativeValues.Float(stored.Y), NifModelNativeValues.Float(stored.Z),
                    NifModelNativeValues.Float(stored.W)),
                "Fallout76.exe's opacity curve between the endpoints is not read; the contract's ramp is linear");
        }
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

        build.Assume(AssumedPrefix + "UV offset and scale: every texture reads uv x scale + offset");
        return new SceneTextureTransform(offset, scale);
    }

    /// <summary>Binds a material file slot when it names a file; true when it did.</summary>
    private static bool Layer(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        string? path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform,
        SceneTextureSwizzle? swizzle)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var image = owner.Textures.Resolve(path, Encoding.Latin1.GetBytes(path), role, block.Index);
        var binding = new SceneTextureBinding(image, sampler) { Transform = transform };
        NifModelMaterialReader.AddLayer(build, NifModelLayerAlgebra.Modulate(role, binding, swizzle: swizzle),
            "material file slot " + slot.ToString(CultureInfo.InvariantCulture), block.Index,
            swizzle is null ? "product" : "product, the specular mask from the red channel",
            NifModelLayerOrigin.MaterialFileSlot(slot));
        return true;
    }

    private static void Conditional(NifModelMaterialReader owner, NifModelMaterialBuild build, NifDecodedBlock block,
        string? path, int slot, SceneTextureLayerRole role, int sampler, SceneTextureTransform? transform, bool bound,
        string reason, SceneTextureSwizzle? swizzle)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (bound)
        {
            Layer(owner, build, block, path, slot, role, sampler, transform, swizzle);
        }
        else
        {
            Omitted(build, path, slot, reason);
        }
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

    private static JsonObject MaterialFileFacts(NifFallout76ShaderView view, NifFallout4MaterialFile? file)
    {
        if (view.HasData)
        {
            return new JsonObject
            {
                ["outcome"] = "none",
                ["reason"] = "the Name holds no string: the block stores its shader data"
            };
        }

        if (file is null)
        {
            return new JsonObject
            {
                ["outcome"] = "none",
                ["reason"] = "the Name names no .bgsm or .bgem file"
            };
        }

        var facts = (JsonObject)file.Facts.DeepClone();
        facts["rule"] = MaterialFileRule;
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

    /// <summary>The material's two fidelity-row lists: features with no carrier, and features carried approximately.</summary>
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

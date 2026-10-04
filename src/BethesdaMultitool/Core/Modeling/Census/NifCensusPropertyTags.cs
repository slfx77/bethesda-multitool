using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Plan section 5.1 rows 1 to 25 (the probe's <c>extract_tags</c> property branches): the NiAlphaProperty blend,
///     test and sorter tags; NiStencilProperty, NiZBufferProperty, NiMaterialProperty and NiVertexColorProperty; the
///     BSShader*Property tags (shader type, both flag words by name, the shader z-buffer bits, environment-map scale,
///     clamp, falloff, refraction, the texture-set slots, normal-map alpha and the X360 specular companion);
///     NiTexturingProperty's apply mode, map clamps and UV transforms; and NiTextureEffect. Every value is the decoded
///     field under its nif.xml name, decoded with the probe's own shifts and masks.
/// </summary>
internal static class NifCensusPropertyTags
{
    /// <summary>The platform whose files carry the <c>*_s</c> specular companion of a <c>*_n</c> normal map.</summary>
    public const string SpecularCompanionPlatform = "x360";

    /// <summary>The probe's half-ulp boundary for rounding a falloff value to four decimals.</summary>
    private const double FourDecimalHalfStep = 0.00005;

    private static readonly string[] TexDescFields =
    [
        "Base Texture", "Dark Texture", "Detail Texture", "Gloss Texture", "Glow Texture", "Bump Map Texture",
        "Normal Texture", "Parallax Texture", "Decal 0 Texture", "Decal 1 Texture", "Decal 2 Texture",
        "Decal 3 Texture"
    ];

    /// <summary>Tags every non-opaque property block.</summary>
    /// <param name="file">The NIF read.</param>
    public static void Tag(NifCensusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var tags = file.Tags;
        foreach (var block in file.Blocks)
        {
            if (block.IsOpaque)
            {
                continue;
            }

            switch (block.Type)
            {
                case "NiAlphaProperty":
                    AlphaTags(tags, block);
                    break;
                case "NiStencilProperty" when block.Int("Flags") is { } stencil:
                    tags.Add("stencil=enable:" + Bit(stencil, 0) + "/draw:" +
                             NifCensusVocabulary.NameOf(NifCensusVocabulary.StencilDraw, (stencil >> 10) & 3) +
                             "/test:" + NifCensusVocabulary.NameOf(NifCensusVocabulary.StencilTest, (stencil >> 12) & 7));
                    break;
                case "NiZBufferProperty" when block.Int("Flags") is { } depth:
                    tags.Add("zbuf=test:" + Bit(depth, 0) + "/write:" + Bit(depth, 1) + "/func:" +
                             NifCensusVocabulary.NameOf(NifCensusVocabulary.TestFunction, (depth >> 2) & 7));
                    break;
                case "NiMaterialProperty":
                    MaterialTags(tags, block);
                    break;
                case "NiVertexColorProperty" when block.Int("Flags") is { } color:
                    tags.Add("vcolor=src:" +
                             NifCensusVocabulary.NameOf(NifCensusVocabulary.SourceVertexMode, (color >> 4) & 3) +
                             "/light:" + NifCensusVocabulary.NameOf(NifCensusVocabulary.LightingMode, (color >> 3) & 1));
                    break;
                case "NiTexturingProperty":
                    TexturingTags(tags, block);
                    break;
                case "NiTextureEffect" when block.Int("Texture Clamping") is { } clamp &&
                                            block.Int("Texture Type") is { } textureType:
                    tags.Add("texeffect=clamp:" + NifCensusVocabulary.NameOf(NifCensusVocabulary.ClampMode, clamp) +
                             "/type:" + textureType.ToString(CultureInfo.InvariantCulture));
                    break;
            }

            if (block.Has("Shader Flags") && block.Has("Shader Type") && file.Inherits(block.Type, "BSShaderProperty"))
            {
                ShaderTags(file, block);
            }
        }
    }

    /// <summary>
    ///     The probe's falloff test: the four NoLighting falloff floats, each rounded to four decimals, differ from the
    ///     exporter default (1, 0, 1, 0). A finite float rounds to a value exactly when it lies within half a step of it
    ///     (no float32 lies on a four-decimal half step); NaN and infinity never do.
    /// </summary>
    /// <param name="falloff">Start angle, stop angle, start opacity, stop opacity, as stored.</param>
    /// <returns>Whether the falloff is authored.</returns>
    public static bool IsAuthoredFalloff(IReadOnlyList<float> falloff)
    {
        ArgumentNullException.ThrowIfNull(falloff);
        double[] defaults = [1.0, 0.0, 1.0, 0.0];
        for (var k = 0; k < defaults.Length; k++)
        {
            double value = falloff[k];
            if (!(Math.Abs(value - defaults[k]) < FourDecimalHalfStep))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     True when a texture path's stem (the path without the extension Python's Windows <c>os.path.splitext</c>
    ///     removes) ends in <c>_n</c>, ignoring case.
    /// </summary>
    /// <param name="path">The texture path as stored.</param>
    /// <returns>Whether the stem follows the normal-map naming convention.</returns>
    public static bool StemEndsWithNormalSuffix(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var separator = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
        var dot = path.LastIndexOf('.');
        var stem = path;
        if (dot > separator)
        {
            var leadingDots = true;
            for (var k = separator + 1; k < dot; k++)
            {
                if (path[k] != '.')
                {
                    leadingDots = false;
                    break;
                }
            }

            if (!leadingDots)
            {
                stem = path[..dot];
            }
        }

        return stem.EndsWith("_n", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>NiAlphaProperty: <c>blend=SRC/DST</c>, <c>alphatest=FUNC/T</c>, <c>blend+test=1</c>, <c>nosorter=1</c>.</summary>
    private static void AlphaTags(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (block.Int("Flags") is not { } flags || block.Int("Threshold") is not { } threshold)
        {
            tags.MarkUndecidable("blend", "alphatest", "blend+test", "nosorter");
            return;
        }

        var blend = (flags & 1) != 0;
        var test = (flags & 0x200) != 0;
        if (blend)
        {
            tags.Add("blend=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, (flags >> 1) & 15) + "/" +
                     NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, (flags >> 5) & 15));
        }

        if (test)
        {
            tags.Add("alphatest=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.TestFunction, (flags >> 10) & 7) +
                     "/" + threshold.ToString(CultureInfo.InvariantCulture));
        }

        if (blend && test)
        {
            tags.Add("blend+test=1");
        }

        if ((flags & 0x2000) != 0)
        {
            tags.Add("nosorter=1");
        }
    }

    /// <summary>
    ///     NiMaterialProperty: <c>emitmult!=1</c> (Emissive Mult, BS above 21), <c>emissive=1</c> (a non-zero Emissive
    ///     Color component, NaN counting as non-zero as in Python), <c>alpha!=1</c>.
    /// </summary>
    private static void MaterialTags(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (block.Has("Emissive Mult"))
        {
            if (block.Float("Emissive Mult") is not { } multiplier)
            {
                tags.MarkUndecidable("emitmult!");
            }
            else if (multiplier != 1f)
            {
                tags.Add("emitmult!=1");
            }
        }

        var emissive = block.Struct("Emissive Color");
        if (NifCensusBlockFields.Float(emissive, "r") is { } r && NifCensusBlockFields.Float(emissive, "g") is { } g &&
            NifCensusBlockFields.Float(emissive, "b") is { } b)
        {
            if (r != 0f || g != 0f || b != 0f)
            {
                tags.Add("emissive=1");
            }
        }
        else
        {
            tags.MarkUndecidable("emissive");
        }

        if (block.Float("Alpha") is not { } alpha)
        {
            tags.MarkUndecidable("alpha!");
        }
        else if (alpha != 1f)
        {
            tags.Add("alpha!=1");
        }
    }

    /// <summary>NiTexturingProperty: <c>apply=MODE</c>, then per present map <c>texclamp=MODE</c> and <c>uvxform=1</c>.</summary>
    private static void TexturingTags(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (block.Int("Flags") is { } flags)
        {
            tags.Add("apply=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.ApplyMode, (flags >> 1) & 7));
        }
        else
        {
            tags.MarkUndecidable("apply");
        }

        foreach (var name in TexDescFields)
        {
            if (!block.Has(name))
            {
                continue;
            }

            var map = block.Struct(name);
            if (NifCensusBlockFields.Int(map, "Flags") is not { } mapFlags)
            {
                tags.MarkUndecidable("texclamp", "uvxform");
                continue;
            }

            tags.Add("texclamp=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.ClampMode, (mapFlags >> 12) & 3));
            if ((NifCensusBlockFields.Int(map, "Has Texture Transform") ?? 0) != 0)
            {
                tags.Add("uvxform=1");
            }
        }
    }

    /// <summary>The BSShader*Property tags (see the type summary).</summary>
    private static void ShaderTags(NifCensusFile file, NifCensusBlock block)
    {
        var tags = file.Tags;
        if (block.Int("Shader Type") is not { } shaderType || block.Int("Shader Flags") is not { } flags1 ||
            block.Int("Shader Flags 2") is not { } flags2)
        {
            tags.MarkUndecidable("shadertype", "sf1", "sf2", "shaderzbuf", "normalalpha");
            return;
        }

        tags.Add("shadertype=" + shaderType.ToString(CultureInfo.InvariantCulture));
        for (var bit = 0; bit < 32; bit++)
        {
            if ((flags1 & (1L << bit)) != 0)
            {
                tags.Add("sf1=" + NifCensusVocabulary.ShaderFlags1[bit]);
            }

            if ((flags2 & (1L << bit)) != 0)
            {
                tags.Add("sf2=" + NifCensusVocabulary.ShaderFlags2[bit]);
            }
        }

        tags.Add("shaderzbuf=test:" + ((flags1 & (1L << 31)) != 0 ? "1" : "0") + "/write:" + Bit(flags2, 0));
        if (block.Float("Environment Map Scale") is not { } scale)
        {
            tags.MarkUndecidable("envscale!");
        }
        else if (scale != 1f)
        {
            tags.Add("envscale!=1");
        }

        if (block.Int("Texture Clamp Mode") is { } clamp)
        {
            var family = NifCensusVocabulary.ShaderFamily.TryGetValue(block.Type, out var known) ? known : block.Type;
            tags.Add("clamp=" + family + "/" + NifCensusVocabulary.NameOf(NifCensusVocabulary.ClampMode, clamp));
        }

        if (string.Equals(block.Type, "BSShaderNoLightingProperty", StringComparison.Ordinal) &&
            block.Has("Falloff Start Angle"))
        {
            FalloffTag(tags, block);
        }

        if (block.Has("Refraction Strength"))
        {
            if (block.Float("Refraction Strength") is not { } refraction)
            {
                tags.MarkUndecidable("refraction");
            }
            else if (refraction != 0f)
            {
                tags.Add("refraction=1");
            }
        }

        if (block.Has("Texture Set"))
        {
            TextureSetTags(file, block.Ref("Texture Set"), (flags1 & 1) != 0);
        }
    }

    /// <summary>The <c>falloff=1</c> tag from the four NoLighting falloff floats.</summary>
    private static void FalloffTag(MeshCensusTagSet tags, NifCensusBlock block)
    {
        string[] names = ["Falloff Start Angle", "Falloff Stop Angle", "Falloff Start Opacity", "Falloff Stop Opacity"];
        var falloff = new float[names.Length];
        for (var k = 0; k < names.Length; k++)
        {
            if (block.Float(names[k]) is not { } value)
            {
                tags.MarkUndecidable("falloff");
                return;
            }

            falloff[k] = value;
        }

        if (IsAuthoredFalloff(falloff))
        {
            tags.Add("falloff=1");
        }
    }

    /// <summary>
    ///     The texture-set tags of a shader's Texture Set reference: <c>texslots=</c> the non-empty slot indices (or
    ///     <c>none</c>), <c>normalalpha=1</c> for a Specular shader with a slot-1 normal map, and <c>speccompanion=1</c> when
    ///     the census platform is X360 and the slot-1 stem ends in <c>_n</c>.
    /// </summary>
    private static void TextureSetTags(NifCensusFile file, long? reference, bool specular)
    {
        var tags = file.Tags;
        var set = file.Block(reference);
        if (set is null || !string.Equals(set.Type, "BSShaderTextureSet", StringComparison.Ordinal))
        {
            return;
        }

        if (set.IsOpaque ||
            !NifCensusBlockFields.TryArray(set.Fields, "Textures", out var textures, out _) || textures is null)
        {
            tags.MarkUndecidable("texslots", "normalalpha", "speccompanion");
            return;
        }

        var names = new List<string>(textures.Count);
        foreach (var texture in textures)
        {
            if (!NifCensusBlockFields.TryTextValue(texture, out var text))
            {
                tags.MarkUndecidable("texslots", "normalalpha", "speccompanion");
                return;
            }

            names.Add(text ?? string.Empty);
        }

        var used = new List<string>();
        for (var k = 0; k < names.Count; k++)
        {
            if (names[k].Length > 0)
            {
                used.Add(k.ToString(CultureInfo.InvariantCulture));
            }
        }

        tags.Add("texslots=" + (used.Count == 0 ? "none" : string.Join(",", used)));
        var normal = names.Count > 1 ? names[1] : string.Empty;
        if (normal.Length == 0)
        {
            return;
        }

        if (specular)
        {
            tags.Add("normalalpha=1");
        }

        if (StemEndsWithNormalSuffix(normal) &&
            string.Equals(file.Platform, SpecularCompanionPlatform, StringComparison.Ordinal))
        {
            tags.Add("speccompanion=1");
        }
    }

    /// <summary>One flag bit as the probe prints a Python bool with <c>%d</c>: <c>1</c> or <c>0</c>.</summary>
    private static string Bit(long flags, int bit)
    {
        return ((flags >> bit) & 1) != 0 ? "1" : "0";
    }
}

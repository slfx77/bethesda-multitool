using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The NIF tagger (plan sections 5.1, 5.2 and 5.4): the static vocabulary of the independent probe's
///     <c>extract_tags</c> on every read (the cut-2 camera tags included, <see cref="NifCensusCameraTags" />), and its
///     <c>animation_tags</c> vocabulary (<c>anim:animated</c> and the <c>anim:</c> items) on a file whose header lists a
///     controller or NiControllerSequence. The census always emits both; it has no scope switch. Every tag is derived from the reader's <c>bmt.nif.*</c> rows, and every tag family an
///     opaque block row would have fed is undecidable for the file.
/// </summary>
internal static class NifCensusTags
{
    /// <summary>The marker every file of the animation vocabulary carries.</summary>
    public const string AnimatedTag = "anim:animated";

    private static readonly string[] AvFamilies = ["hidden", "rot", "billboard"];

    private static readonly string[] AdditiveFamilies =
        ["additive+nonuniformvcolor", "additive+psys", "additive+lit"];

    private static readonly string[] ControllerFamilies =
    [
        "ctrl", "ctrlcycle", "ctrlinactive", "interp", "uvctrl", "flip", "matcolor", "morph", "anim:ctrl",
        "anim:clock", "anim:morph:embedded"
    ];

    private static readonly string[] SequenceFamilies =
    [
        "cycle", "seqctrl", "interp", "anim:seq:cycle", "anim:seq:cb", "anim:seq:ctrlId", "anim:seq:dupTarget",
        "anim:seq:morph"
    ];

    private static readonly string[] KeyDataFamilies =
    [
        "anim:key", "anim:key:negTime", "anim:tbc", "anim:tbc:cneb", "anim:quad:fneb", "anim:quat", "anim:state",
        "anim:morph:embedded", "anim:seq:morph"
    ];

    private static readonly string[] ShaderFamilies =
    [
        "shadertype", "sf1", "sf2", "shaderzbuf", "envscale!", "clamp", "falloff", "refraction", "texslots",
        "normalalpha", "speccompanion", "additive+lit"
    ];

    /// <summary>Tags one NIF read.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="coverage">The read's coverage (its block census).</param>
    /// <param name="platform">The census platform (<c>x360</c>, <c>ps3</c> or null).</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet Tag(ModelDocument document, ModelSourceCoverage? coverage, string? platform)
    {
        ArgumentNullException.ThrowIfNull(document);
        var tags = new MeshCensusTagSet();
        var file = new NifCensusFile(document, coverage, platform, tags);
        NifCensusNodeTags.Tag(file);
        NifCensusPropertyTags.Tag(file);
        NifCensusCameraTags.Tag(file);
        NifCensusControllerTags.Tag(file);
        if (file.IsAnimated)
        {
            tags.Add(AnimatedTag);
            NifCensusKeyTags.Tag(file);
            NifCensusControllerTags.TagAnimation(file);
        }

        foreach (var block in file.Blocks)
        {
            if (block.IsOpaque)
            {
                tags.MarkUndecidable(OpaqueFamilies(file, block.Type));
            }
        }

        return tags;
    }

    /// <summary>
    ///     The tag families a block of this type feeds from its fields, all undecidable when its row is opaque (the
    ///     type-only tags, such as <c>skin=1</c> or <c>unlit=1</c>, stay derivable from the header block table).
    /// </summary>
    /// <param name="file">The NIF read (for type inheritance).</param>
    /// <param name="type">The block type.</param>
    /// <returns>The families.</returns>
    public static string[] OpaqueFamilies(NifCensusFile file, string type)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(type);
        var families = new List<string>();
        if (file.Inherits(type, "NiAVObject"))
        {
            families.AddRange(AvFamilies);
            if (file.Inherits(type, "NiGeometry"))
            {
                families.AddRange(AdditiveFamilies);
            }

            if (string.Equals(type, "NiTextureEffect", StringComparison.Ordinal))
            {
                families.Add("texeffect");
            }
        }

        switch (type)
        {
            case "NiAlphaProperty":
                families.AddRange(["blend", "alphatest", "blend+test", "nosorter", .. AdditiveFamilies]);
                break;
            case "NiStencilProperty":
                families.Add("stencil");
                break;
            case "NiZBufferProperty":
                families.Add("zbuf");
                break;
            case "NiMaterialProperty":
                families.AddRange(["emitmult!", "emissive", "alpha!"]);
                break;
            case "NiVertexColorProperty":
                families.Add("vcolor");
                break;
            case "NiTexturingProperty":
                families.AddRange(["apply", "texclamp", "uvxform"]);
                break;
            case "BSShaderTextureSet":
                families.AddRange(["texslots", "normalalpha", "speccompanion"]);
                break;
            case "NiTriShapeData":
            case "NiTriStripsData":
                families.AddRange(["vcolors", "uvsets", "normals", "tangents", "additive+nonuniformvcolor"]);
                break;
            case "NiPSysData":
            case "BSStripPSysData":
                families.Add("additive+psys");
                break;
            case "NiSkinInstance":
            case "BSDismemberSkinInstance":
            case "NiSkinPartition":
                families.Add("partitions");
                break;
            case "BSFurnitureMarker":
                families.Add("furniture");
                break;
            case "NiControllerSequence":
                families.AddRange(SequenceFamilies);
                break;
            case "NiLookAtInterpolator":
                families.Add("interp");
                break;
            case "NiTransformData":
            case "NiKeyframeData":
            case "NiFloatData":
            case "NiPosData":
            case "NiBoolData":
            case "NiColorData":
            case "NiVisData":
            case "NiUVData":
                families.AddRange(KeyDataFamilies);
                break;
            case "NiTransformInterpolator":
            case "BSRotAccumTransfInterpolator":
                families.Add("anim:state");
                break;
            case "NiBSplineTransformInterpolator":
            case "NiBSplineCompTransformInterpolator":
            case "NiBSplineCompFloatInterpolator":
            case "NiBSplineCompPoint3Interpolator":
                families.AddRange(["anim:bspline", "anim:state"]);
                break;
            case "NiFloatInterpolator":
                families.AddRange(["anim:morph:embedded", "anim:seq:morph"]);
                break;
            case "NiTextKeyExtraData":
                families.Add("anim:text");
                break;
            case NifCensusCameraTags.CameraType:
                families.AddRange(NifCensusCameraTags.Families);
                break;
            case NifCensusCameraTags.FovControllerType:
                families.Add("camera:fovctrl");
                break;
        }

        if (file.Inherits(type, "BSShaderProperty"))
        {
            families.AddRange(ShaderFamilies);
        }

        if (file.Inherits(type, "NiTimeController"))
        {
            families.AddRange(ControllerFamilies);
        }

        if (file.Inherits(type, "NiBlendInterpolator"))
        {
            families.Add("interp");
        }

        return [.. families.Distinct(StringComparer.Ordinal)];
    }
}

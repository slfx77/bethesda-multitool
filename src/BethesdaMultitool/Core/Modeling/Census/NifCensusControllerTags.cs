using System.Globalization;
using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Plan section 5.1 rows 38 to 46 and the controller and sequence rows of section 5.2: <c>ctrl=Type-&gt;TargetType</c>,
///     <c>ctrlcycle=</c>, <c>ctrlinactive=1</c>, <c>interp=Type</c> (from controllers, sequences, morphers, look-at and
///     blend interpolators), <c>seqctrl=</c>, <c>cycle=</c>, <c>uvctrl=</c>, <c>matcolor=</c>, <c>flip=</c>, <c>morph=</c>;
///     and <c>anim:ctrl:</c>, <c>anim:clock:</c>, <c>anim:morph:embedded=</c> and the <c>anim:seq:</c> items. A controller
///     is a block with NiTimeController's fields (Flags, Frequency, Phase, Start Time, Stop Time, Target), the probe's
///     <c>time_controller</c> parse; an NiControllerSequence has no Phase or Target and is not one.
/// </summary>
internal static class NifCensusControllerTags
{
    private const string SequenceType = "NiControllerSequence";
    private const string TransformControllerType = "NiTransformController";
    private const string MorpherControllerType = "NiGeomMorpherController";

    private static readonly string[] ControllerFields = ["Flags", "Frequency", "Phase", "Start Time", "Stop Time", "Target"];

    private static readonly string[] SequenceFamilies =
        ["anim:seq:cb", "anim:seq:ctrlId", "anim:seq:dupTarget", "anim:seq:morph"];

    /// <summary>True when the block carries NiTimeController's fields (the probe's controller parse).</summary>
    /// <param name="block">A non-opaque block.</param>
    /// <returns>Whether the block is a controller.</returns>
    public static bool IsController(NifCensusBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return !block.IsOpaque && ControllerFields.All(block.Has);
    }

    /// <summary>Tags the static controller, sequence and interpolator rows (38 to 46).</summary>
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

            if (IsController(block))
            {
                ControllerTags(file, block);
            }
            else if (string.Equals(block.Type, SequenceType, StringComparison.Ordinal))
            {
                if (block.Int("Cycle Type") is { } cycle)
                {
                    tags.Add("cycle=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.CycleType, cycle));
                }

                var controlled = file.ControlledBlocks(block);
                if (controlled is null)
                {
                    tags.MarkUndecidable("interp", "seqctrl");
                    continue;
                }

                foreach (var item in controlled)
                {
                    file.InterpolatorTag(item.InterpolatorRef);
                    var controllerType = file.TypeOf(item.ControllerRef);
                    if (controllerType is not ("none" or "invalid"))
                    {
                        tags.Add("seqctrl=" + controllerType);
                    }
                }
            }
            else if (string.Equals(block.Type, "NiLookAtInterpolator", StringComparison.Ordinal))
            {
                file.InterpolatorTag(block.Ref("Interpolator: Translation"));
                file.InterpolatorTag(block.Ref("Interpolator: Roll"));
                file.InterpolatorTag(block.Ref("Interpolator: Scale"));
            }
            else if (block.Has("Interp Array Items") && block.Has("Weight Threshold"))
            {
                if (!NifCensusBlockFields.TryArray(block.Fields, "Interp Array Items", out var items, out _) ||
                    items is null)
                {
                    tags.MarkUndecidable("interp");
                    continue;
                }

                foreach (var item in items)
                {
                    file.InterpolatorTag(NifCensusBlockFields.Int(item, "Interpolator"));
                }
            }
        }
    }

    /// <summary>Tags the animation controller and sequence rows of section 5.2.</summary>
    /// <param name="file">The NIF read (animated).</param>
    public static void TagAnimation(NifCensusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var sequences = 0;
        foreach (var block in file.Blocks)
        {
            if (string.Equals(block.Type, SequenceType, StringComparison.Ordinal))
            {
                sequences++;
            }

            if (block.IsOpaque)
            {
                continue;
            }

            if (IsController(block))
            {
                ControllerAnimationItems(file, block);
            }
            else if (string.Equals(block.Type, SequenceType, StringComparison.Ordinal))
            {
                SequenceAnimationItems(file, block);
            }
        }

        if (sequences > 1)
        {
            file.Tags.Add("anim:seq:multi");
        }
    }

    /// <summary>
    ///     The probe's <c>_morph_shape</c>: how the non-Base weights of one target set share their keys (<c>none</c>,
    ///     <c>other:&lt;types&gt;</c>, <c>allConst</c>, <c>keyedPlusConst</c>, <c>same</c> or <c>differ</c>).
    /// </summary>
    /// <param name="signatures">The weight signatures, Base excluded.</param>
    /// <returns>The shape name.</returns>
    public static string MorphShape(IReadOnlyList<NifCensusWeightSignature> signatures)
    {
        ArgumentNullException.ThrowIfNull(signatures);
        if (signatures.Count == 0)
        {
            return "none";
        }

        var other = signatures.Where(static s => s.Kind == NifCensusWeightSignatureKind.Type)
            .Select(static s => s.TypeName ?? "none").Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .ToList();
        if (other.Count > 0)
        {
            return "other:" + string.Join(",", other);
        }

        var keyed = signatures.Where(static s => s.Kind == NifCensusWeightSignatureKind.Keyed).ToList();
        if (keyed.Count == 0)
        {
            return "allConst";
        }

        if (signatures.Any(static s => s.Kind == NifCensusWeightSignatureKind.Constant))
        {
            return "keyedPlusConst";
        }

        return keyed.Distinct().Count() == 1 ? "same" : "differ";
    }

    /// <summary>
    ///     The probe's <c>_controller_id_class</c>: <c>null</c> for none; a <c>N-N-TT_</c> particle id keeps only its
    ///     tail (its leading two digit runs become <c>N-N-</c>); otherwise the id itself when shorter than 24 characters,
    ///     else <c>other</c>.
    /// </summary>
    /// <param name="id">The Controller ID text, or null.</param>
    /// <returns>The class.</returns>
    public static string ControllerIdClass(string? id)
    {
        if (id is null)
        {
            return "null";
        }

        var position = 0;
        if (SkipDigits(id, ref position) && position < id.Length && id[position] == '-')
        {
            position++;
            if (SkipDigits(id, ref position) && position < id.Length && id[position] == '-' &&
                id.AsSpan(position + 1).StartsWith("TT_", StringComparison.Ordinal))
            {
                return "N-N-" + id[(position + 1)..];
            }
        }

        return id.Length < 24 ? id : "other";
    }

    /// <summary>The static tags of one controller block.</summary>
    private static void ControllerTags(NifCensusFile file, NifCensusBlock block)
    {
        var tags = file.Tags;
        var flags = block.Int("Flags") ?? 0;
        var targetType = file.TypeOf(block.Ref("Target"));
        tags.Add("ctrl=" + block.Type + "->" + targetType);
        if (string.Equals(block.Type, NifCensusCameraTags.FovControllerType, StringComparison.Ordinal) &&
            string.Equals(targetType, NifCensusCameraTags.CameraType, StringComparison.Ordinal))
        {
            tags.Add(NifCensusCameraTags.FovControllerTag);
        }

        tags.Add("ctrlcycle=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.CycleType, (flags >> 1) & 3));
        if ((flags & 8) == 0)
        {
            tags.Add("ctrlinactive=1");
        }

        if (block.Has("Interpolator"))
        {
            file.InterpolatorTag(block.Ref("Interpolator"));
        }

        if (block.Has("Visibility Interpolator"))
        {
            file.InterpolatorTag(block.Ref("Visibility Interpolator"));
        }

        switch (block.Type)
        {
            case MorpherControllerType:
                if (block.Int("Num Interpolators") is { } count)
                {
                    tags.Add(string.Create(CultureInfo.InvariantCulture, $"morph={count}"));
                }

                if (MorphWeights(block) is not { } weights)
                {
                    tags.MarkUndecidable("interp");
                    break;
                }

                foreach (var weight in weights)
                {
                    file.InterpolatorTag(NifCensusBlockFields.Int(weight, "Interpolator"));
                }

                break;
            case "NiTextureTransformController" when block.Int("Operation") is { } operation:
                tags.Add("uvctrl=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.TransformMember, operation));
                break;
            case "NiFlipController" when block.Int("Num Sources") is { } sources:
                tags.Add(string.Create(CultureInfo.InvariantCulture, $"flip={sources}"));
                break;
            case "NiMaterialColorController" when block.Int("Target Color") is { } color:
                tags.Add("matcolor=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.MaterialColor, color));
                break;
        }
    }

    /// <summary>
    ///     <c>anim:ctrl:&lt;type&gt;|cycle=&lt;c&gt;|active=&lt;0|1&gt;|mgr=&lt;0|1&gt;</c>, the clock classes and an embedded
    ///     morpher's weight shape.
    /// </summary>
    private static void ControllerAnimationItems(NifCensusFile file, NifCensusBlock block)
    {
        var tags = file.Tags;
        var flags = block.Int("Flags") ?? 0;
        tags.Add("anim:ctrl:" + block.Type + "|cycle=" +
                 NifCensusVocabulary.NameOf(NifCensusVocabulary.CycleType, (flags >> 1) & 3) + "|active=" +
                 ((flags & 8) != 0 ? "1" : "0") + "|mgr=" + ((flags & 32) != 0 ? "1" : "0"));
        if (block.Float("Phase") is not { } phase || block.Float("Start Time") is not { } start ||
            block.Float("Stop Time") is not { } stop)
        {
            tags.MarkUndecidable("anim:clock");
        }
        else
        {
            if (phase != 0f)
            {
                tags.Add("anim:clock:phase!=0");
            }

            if (start == float.MaxValue && stop == -float.MaxValue)
            {
                tags.Add("anim:clock:sentinel");
            }
            else
            {
                if (start < 0f)
                {
                    tags.Add("anim:clock:negStart");
                }

                if (start == stop)
                {
                    tags.Add("anim:clock:zeroLen");
                }
            }
        }

        if (!string.Equals(block.Type, MorpherControllerType, StringComparison.Ordinal))
        {
            return;
        }

        if (MorphWeights(block) is not { } weights)
        {
            tags.MarkUndecidable("anim:morph:embedded");
            return;
        }

        var signatures = new List<NifCensusWeightSignature>();
        for (var k = 1; k < weights.Count; k++)
        {
            if (file.WeightSignature(NifCensusBlockFields.Int(weights[k], "Interpolator")) is not { } signature)
            {
                tags.MarkUndecidable("anim:morph:embedded");
                return;
            }

            signatures.Add(signature);
        }

        tags.Add("anim:morph:embedded=" + MorphShape(signatures));
    }

    /// <summary>The probe's <c>_sequence_items</c> for one NiControllerSequence.</summary>
    private static void SequenceAnimationItems(NifCensusFile file, NifCensusBlock block)
    {
        var tags = file.Tags;
        if (block.Int("Cycle Type") is { } cycle)
        {
            tags.Add("anim:seq:cycle=" + NifCensusVocabulary.NameOf(NifCensusVocabulary.CycleType, cycle));
        }
        else
        {
            tags.MarkUndecidable("anim:seq:cycle");
        }

        var controlled = file.ControlledBlocks(block);
        if (controlled is null || controlled.Any(static item => !item.HasStrings))
        {
            tags.MarkUndecidable(SequenceFamilies);
            return;
        }

        var targets = new Dictionary<string, int>(StringComparer.Ordinal);
        var morphs = new Dictionary<string, List<NifCensusControlledBlock>>(StringComparer.Ordinal);
        foreach (var item in controlled)
        {
            var interpolator = file.Block(item.InterpolatorRef);
            tags.Add("anim:seq:cb=" + (item.ControllerType ?? "None") + "|" + (interpolator?.Type ?? "none") +
                     "|ctrlRef=" + (item.ControllerRef >= 0 ? "y" : "n"));
            if (item.ControllerRef < 0 &&
                !string.Equals(item.ControllerType, TransformControllerType, StringComparison.Ordinal))
            {
                tags.Add("anim:seq:ctrlId=" + (item.ControllerType ?? "None") + "|" +
                         ControllerIdClass(item.ControllerId));
            }

            var node = NodeKey(item.NodeName);
            if (string.Equals(item.ControllerType, TransformControllerType, StringComparison.Ordinal))
            {
                targets[node] = targets.GetValueOrDefault(node) + 1;
            }

            if (string.Equals(item.ControllerType, MorpherControllerType, StringComparison.Ordinal))
            {
                if (!morphs.TryGetValue(node, out var list))
                {
                    list = [];
                    morphs[node] = list;
                }

                list.Add(item);
            }
        }

        if (targets.Values.Any(static count => count > 1))
        {
            tags.Add("anim:seq:dupTarget");
        }

        foreach (var list in morphs.Values)
        {
            var signatures = new List<NifCensusWeightSignature>();
            var decidable = true;
            foreach (var item in list)
            {
                if (string.Equals(item.InterpolatorId, "Base", StringComparison.Ordinal))
                {
                    continue;
                }

                if (file.WeightSignature(item.InterpolatorRef) is not { } signature)
                {
                    tags.MarkUndecidable("anim:seq:morph");
                    decidable = false;
                    break;
                }

                signatures.Add(signature);
            }

            if (decidable)
            {
                tags.Add("anim:seq:morph=" + MorphShape(signatures));
            }
        }
    }

    /// <summary>A morpher's Interpolator Weights items, or null when the array was summarized or is missing.</summary>
    private static JsonArray? MorphWeights(NifCensusBlock block)
    {
        return NifCensusBlockFields.TryArray(block.Fields, "Interpolator Weights", out var items, out _) ? items : null;
    }

    /// <summary>A dictionary key for a node name, keeping a none name apart from every text (Python keys by None).</summary>
    private static string NodeKey(string? name)
    {
        return name is null ? "\u0000none" : "=" + name;
    }

    /// <summary>Advances past one or more ASCII digits; false when there is none.</summary>
    private static bool SkipDigits(string text, ref int position)
    {
        var start = position;
        while (position < text.Length && char.IsAsciiDigit(text[position]))
        {
            position++;
        }

        return position > start;
    }
}

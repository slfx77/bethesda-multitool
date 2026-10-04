using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     One NIF read as the census taggers see it: its <c>bmt.nif.block</c> rows by block index, its
///     <c>bmt.nif.header</c> row, its <c>bmt.nif.animation.clip</c> rows by sequence block, its <c>bmt.nif.primitive</c>
///     rows by data block, the platform the census was given and the tag set being filled. It answers the probe's
///     shared questions the same way the probe does: <see cref="TypeOf" /> is <c>type_of</c>, <see cref="IsAnimated" />
///     is <c>is_animated</c>, <see cref="WeightSignature" /> is <c>_float_signature</c>.
/// </summary>
internal sealed class NifCensusFile
{
    /// <summary>The <c>bmt.nif.block</c> row kind.</summary>
    public const string BlockKind = NifModelNativeState.BlockKind;

    /// <summary>The <c>bmt.nif.header</c> row kind.</summary>
    public const string HeaderKind = NifModelNativeState.HeaderKind;

    /// <summary>The <c>bmt.nif.animation.clip</c> row kind.</summary>
    public const string ClipKind = NifModelAnimationNativeState.Kind;

    /// <summary>The <c>bmt.nif.primitive</c> row kind.</summary>
    public const string PrimitiveKind = NifModelGeometryReader.PrimitiveKind;

    /// <summary>The primary vertex-color attribute of a NIF primitive (finite colors, Float32 x4).</summary>
    public const string ColorAttribute = NifModelGeometryData.VertexColorAttribute;

    /// <summary>The raw vertex-color attribute of a NIF primitive holding a non-finite color (UInt32 x4 bits).</summary>
    public const string RawColorAttribute = NifModelGeometryData.RawVertexColorAttribute;

    private const int ColorBytes = 16;

    private readonly Dictionary<int, JsonObject> _clips = new();
    private readonly Dictionary<int, (int Mesh, int Primitive)> _primitives = new();

    /// <summary>Reads the rows of one NIF document.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="coverage">The read's coverage (the block census: one element per header block, its kind the type).</param>
    /// <param name="platform">The census platform (<c>x360</c>, <c>ps3</c> or null).</param>
    /// <param name="tags">The tag set the taggers fill.</param>
    public NifCensusFile(ModelDocument document, ModelSourceCoverage? coverage, string? platform,
        MeshCensusTagSet tags)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(tags);
        Document = document;
        Platform = platform;
        Tags = tags;
        Schema = NifSchema.LoadEmbedded();
        Header = MeshCensusJson.FirstRow(document, HeaderKind);

        var byIndex = new Dictionary<int, NifCensusBlock>();
        foreach (var row in MeshCensusJson.Rows(document, BlockKind))
        {
            if (NifCensusBlock.FromRow(row) is { } block)
            {
                byIndex[block.Index] = block;
            }
        }

        var count = coverage?.Elements.Count ?? (byIndex.Count == 0 ? 0 : byIndex.Keys.Max() + 1);
        var blocks = new NifCensusBlock[count];
        for (var i = 0; i < blocks.Length; i++)
        {
            blocks[i] = byIndex.TryGetValue(i, out var block)
                ? block
                : NifCensusBlock.Missing(i, coverage is null ? "" : coverage.Elements[i].Kind);
        }

        Blocks = blocks;
        foreach (var clip in MeshCensusJson.Rows(document, ClipKind))
        {
            if (MeshCensusJson.Int64(clip, "block") is { } sequence && sequence >= 0 && sequence < count)
            {
                _clips.TryAdd((int)sequence, clip);
            }
        }

        foreach (var row in document.NativeStates)
        {
            if (!string.Equals(row.Kind, PrimitiveKind, StringComparison.Ordinal) ||
                row.Target.Index is not { } mesh || JsonNode.Parse(row.PayloadJson) is not JsonObject payload ||
                payload.ContainsKey("packed") || MeshCensusJson.Int64(payload, "dataBlock") is not { } data)
            {
                continue;
            }

            _primitives.TryAdd((int)data, (mesh, row.Target.PrimitiveIndex ?? 0));
        }

        HeaderTypeNames = ReadHeaderTypeNames(Header, blocks);
        IsAnimated = HeaderTypeNames.Any(static type =>
            IsControllerKind(type) || string.Equals(type, "NiControllerSequence", StringComparison.Ordinal));
    }

    /// <summary>The read's document.</summary>
    public ModelDocument Document { get; }

    /// <summary>The census platform (<c>x360</c>, <c>ps3</c> or null), the only source of <c>speccompanion=1</c>.</summary>
    public string? Platform { get; }

    /// <summary>The tag set the taggers fill.</summary>
    public MeshCensusTagSet Tags { get; }

    /// <summary>The nif.xml definitions, for type inheritance.</summary>
    public NifSchema Schema { get; }

    /// <summary>The header row, or null.</summary>
    public JsonObject? Header { get; }

    /// <summary>Every block by index (opaque placeholders where no row reads).</summary>
    public IReadOnlyList<NifCensusBlock> Blocks { get; }

    /// <summary>
    ///     The header's block type names (the whole type table, as the probe's <c>typeNames</c>), or every block's type
    ///     when the header row summarized the table.
    /// </summary>
    public IReadOnlyList<string> HeaderTypeNames { get; }

    /// <summary>
    ///     The probe's <c>is_animated</c>: the header lists a controller type or NiControllerSequence, so the file carries
    ///     the <c>anim:</c> vocabulary.
    /// </summary>
    public bool IsAnimated { get; }

    /// <summary>
    ///     The probe's <c>kind_of(t) == 'controller'</c> at scope cut1b: <c>NiControllerManager</c> or a name ending in
    ///     <c>Controller</c> or <c>Ctlr</c>, unless the name is one of the probe's non-controller kinds.
    /// </summary>
    /// <param name="type">A block type name.</param>
    /// <returns>Whether the probe classes it as a controller.</returns>
    public static bool IsControllerKind(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (type.EndsWith("ExtraData", StringComparison.Ordinal))
        {
            return false;
        }

        return string.Equals(type, "NiControllerManager", StringComparison.Ordinal) ||
               type.EndsWith("Controller", StringComparison.Ordinal) ||
               type.EndsWith("Ctlr", StringComparison.Ordinal);
    }

    /// <summary>True when <paramref name="type" /> is <paramref name="ancestor" /> or inherits it in nif.xml.</summary>
    /// <param name="type">A block type name.</param>
    /// <param name="ancestor">The ancestor type name.</param>
    /// <returns>Whether the type inherits the ancestor.</returns>
    public bool Inherits(string type, string ancestor)
    {
        return type.Length > 0 && Schema.Inherits(type, ancestor);
    }

    /// <summary>The block a reference names, or null for none (negative) or an index outside the file.</summary>
    /// <param name="reference">The stored reference.</param>
    /// <returns>The block, or null.</returns>
    public NifCensusBlock? Block(long? reference)
    {
        return reference is { } index && index >= 0 && index < Blocks.Count ? Blocks[(int)index] : null;
    }

    /// <summary>The probe's <c>type_of</c>: <c>none</c> for a negative reference, <c>invalid</c> past the last block.</summary>
    /// <param name="reference">The stored reference.</param>
    /// <returns>The type name, <c>none</c> or <c>invalid</c>.</returns>
    public string TypeOf(long? reference)
    {
        if (reference is not { } index || index < 0)
        {
            return "none";
        }

        return index >= Blocks.Count ? "invalid" : Blocks[(int)index].Type;
    }

    /// <summary>The probe's <c>interp_tag</c>: <c>interp=&lt;type&gt;</c> for a reference that names a block.</summary>
    /// <param name="reference">The interpolator reference.</param>
    public void InterpolatorTag(long? reference)
    {
        var type = TypeOf(reference);
        if (type is not ("none" or "invalid"))
        {
            Tags.Add("interp=" + type);
        }
    }

    /// <summary>
    ///     The controlled blocks of an NiControllerSequence: from its clip row when the reader produced one, else from its
    ///     inline <c>Controlled Blocks</c> field; null when neither can be read (the row or the array was summarized).
    /// </summary>
    /// <param name="sequence">The sequence block (not opaque).</param>
    /// <returns>The controlled blocks, or null.</returns>
    public IReadOnlyList<NifCensusControlledBlock>? ControlledBlocks(NifCensusBlock sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (_clips.TryGetValue(sequence.Index, out var clip) && !clip.ContainsKey("summarized") &&
            clip["clip"] is JsonObject extras && extras["controlledBlocks"] is JsonArray fromClip)
        {
            var list = new List<NifCensusControlledBlock>(fromClip.Count);
            foreach (var item in fromClip)
            {
                list.Add(new NifCensusControlledBlock(
                    MeshCensusJson.Int64(item, "interpolatorRef") ?? -1, MeshCensusJson.Int64(item, "controllerRef") ?? -1,
                    MeshCensusJson.String(item, "nodeName"), MeshCensusJson.String(item, "controllerType"),
                    MeshCensusJson.String(item, "controllerId"), MeshCensusJson.String(item, "interpolatorId"), true));
            }

            return list;
        }

        if (!NifCensusBlockFields.TryArray(sequence.Fields, "Controlled Blocks", out var items, out _) ||
            items is null)
        {
            return null;
        }

        var blocks = new List<NifCensusControlledBlock>(items.Count);
        foreach (var item in items)
        {
            var hasStrings = NifCensusBlockFields.TryText(item, "Node Name", out var node) &
                             NifCensusBlockFields.TryText(item, "Controller Type", out var controllerType) &
                             NifCensusBlockFields.TryText(item, "Controller ID", out var controllerId) &
                             NifCensusBlockFields.TryText(item, "Interpolator ID", out var interpolatorId);
            blocks.Add(new NifCensusControlledBlock(NifCensusBlockFields.Int(item, "Interpolator") ?? -1,
                NifCensusBlockFields.Int(item, "Controller") ?? -1, node, controllerType, controllerId,
                interpolatorId, hasStrings));
        }

        return blocks;
    }

    /// <summary>
    ///     The probe's <c>_float_signature</c> of a morph weight interpolator (see <see cref="NifCensusWeightSignature" />),
    ///     or null when a row it needs is opaque or its key times were summarized.
    /// </summary>
    /// <param name="reference">The interpolator reference.</param>
    /// <returns>The signature, or null when undecidable.</returns>
    public NifCensusWeightSignature? WeightSignature(long? reference)
    {
        var interpolator = Block(reference);
        if (interpolator is null)
        {
            return NifCensusWeightSignature.None;
        }

        if (!string.Equals(interpolator.Type, "NiFloatInterpolator", StringComparison.Ordinal))
        {
            return new NifCensusWeightSignature(NifCensusWeightSignatureKind.Type, interpolator.Type, null, "");
        }

        if (interpolator.IsOpaque)
        {
            return null;
        }

        var data = Block(interpolator.Ref("Data"));
        if (data is null || !NifCensusKeyTags.IsSingleGroupType(data.Type))
        {
            return NifCensusWeightSignature.Constant;
        }

        if (data.IsOpaque || NifCensusKeyTags.SingleGroup(data) is not { } group)
        {
            return null;
        }

        if (group.NumKeys == 0)
        {
            return new NifCensusWeightSignature(NifCensusWeightSignatureKind.Keyed, null, null, "");
        }

        if (group.Keys is null)
        {
            return null;
        }

        var times = new StringBuilder();
        foreach (var key in group.Keys)
        {
            if (NifCensusBlockFields.Float(key, "Time") is not { } time)
            {
                return null;
            }

            if (times.Length > 0)
            {
                times.Append(',');
            }

            times.Append(BitConverter.SingleToUInt32Bits(time).ToString("X8", CultureInfo.InvariantCulture));
        }

        return new NifCensusWeightSignature(NifCensusWeightSignatureKind.Keyed, null,
            NifCensusVocabulary.KeyTypeName(group.KeyType ?? 0), times.ToString());
    }

    /// <summary>
    ///     Whether a geometry data block's stored vertex colors are all equal (the probe's byte comparison, made on the
    ///     colors' float bits, which equal bytes compare the same way in either byte order): true or false, or null when it
    ///     cannot be measured (the array was summarized and no typed primitive keeps the block's colors).
    /// </summary>
    /// <param name="data">An NiTriShapeData or NiTriStripsData block (not opaque) with Has Vertex Colors set.</param>
    /// <returns>True when uniform, false when not, null when undecidable.</returns>
    public bool? ColorsUniform(NifCensusBlock data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (NifCensusBlockFields.TryArray(data.Fields, "Vertex Colors", out var colors, out _) && colors is not null)
        {
            return InlineColorsUniform(colors);
        }

        if (!_primitives.TryGetValue(data.Index, out var location) || location.Mesh >= Document.Meshes.Count ||
            location.Primitive >= Document.Meshes[location.Mesh].Primitives.Count)
        {
            return null;
        }

        var primitive = Document.Meshes[location.Mesh].Primitives[location.Primitive];
        var attribute = primitive.Attributes.FirstOrDefault(static a =>
            string.Equals(a.Name, ColorAttribute, StringComparison.Ordinal) ||
            string.Equals(a.Name, RawColorAttribute, StringComparison.Ordinal));
        if (attribute is null || attribute.ByteLength % ColorBytes != 0)
        {
            return null;
        }

        var content = attribute.CopyContent();
        for (var offset = ColorBytes; offset < content.Length; offset += ColorBytes)
        {
            if (!content.AsSpan(offset, ColorBytes).SequenceEqual(content.AsSpan(0, ColorBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Compares every inline color's four float bits with the first color's. A color is a bulk element (four
    ///     components in an array) or a Color4 struct (<c>r</c>, <c>g</c>, <c>b</c>, <c>a</c>).
    /// </summary>
    private static bool? InlineColorsUniform(JsonArray colors)
    {
        string[] channels = ["r", "g", "b", "a"];
        uint[]? first = null;
        foreach (var color in colors)
        {
            var bits = new uint[4];
            for (var c = 0; c < 4; c++)
            {
                var component = color switch
                {
                    JsonArray { Count: 4 } components => components[c],
                    JsonObject structure => structure[channels[c]],
                    _ => null
                };
                if (!MeshCensusJson.TryGetSingle(component, out var value))
                {
                    return null;
                }

                bits[c] = BitConverter.SingleToUInt32Bits(value);
            }

            if (first is null)
            {
                first = bits;
            }
            else if (!bits.AsSpan().SequenceEqual(first))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The header's type table, or every block's type when the table was summarized.</summary>
    private static IReadOnlyList<string> ReadHeaderTypeNames(JsonObject? header, IReadOnlyList<NifCensusBlock> blocks)
    {
        if (header?["blockTypes"] is JsonArray names)
        {
            var list = new List<string>(names.Count);
            foreach (var name in names)
            {
                if (MeshCensusJson.TryGetString(name, out var text) && text is not null)
                {
                    list.Add(text);
                }
            }

            return list;
        }

        return blocks.Select(static block => block.Type).Distinct(StringComparer.Ordinal).ToList();
    }
}

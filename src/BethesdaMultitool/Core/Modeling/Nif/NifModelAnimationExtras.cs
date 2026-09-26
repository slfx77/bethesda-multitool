using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The clip ExtrasJson <see cref="NifModelAnimationReader" /> writes (owner ruling D11: the sequence fields are copied
///     into the clip's extras as well as kept native). The shape is stable and versioned; every value is the stored one.
/// </summary>
/// <remarks>
///     <para>Both clip kinds write one object under the key <see cref="Key" />, with <c>version</c> = <see cref="Version" />.</para>
///     <para>
///         A sequence clip (<c>"source": "sequence"</c>): <c>block</c> (the NiControllerSequence), <c>nameIndex</c>,
///         <c>weightBits</c> (the stored bits, uint) and <c>weight</c> (the float), <c>accumRootName</c> and
///         <c>accumRootNameIndex</c>, <c>managerRef</c>, <c>textKeysRef</c>, <c>cycleType</c> (the stored word, so a REVERSE
///         sequence that plays as Clamp keeps its 1), <c>frequencyBits</c>, <c>startTimeBits</c>, <c>stopTimeBits</c>,
///         <c>arrayGrowBy</c>, then <c>controlledBlocks</c> (every controlled block in file order: <c>ordinal</c>,
///         <c>interpolatorRef</c>, <c>controllerRef</c>, <c>priority</c> (null when the stream stores none), and the five
///         strings <c>nodeName</c>, <c>propertyType</c>, <c>controllerType</c>, <c>controllerId</c>,
///         <c>interpolatorId</c>, each beside its <c>*Index</c>), then <c>tracks</c>.
///     </para>
///     <para>
///         The <c>(controllers)</c> clip (<c>"source": "(controllers)"</c>): <c>controllers</c> (each typed controller in
///         block order: <c>block</c>, <c>interpolatorRef</c>, <c>targetRef</c>, <c>flags</c> (the stored word, so the anim
///         type bit 0 stays), <c>frequencyBits</c>, <c>phaseBits</c>, <c>startTimeBits</c>, <c>stopTimeBits</c>), then
///         <c>tracks</c>.
///     </para>
///     <para>
///         <c>tracks</c> maps track i of the clip to its source, because Shared cannot target a single track (SA10): one
///         object per track, in track order, with <c>controlledBlock</c> (the ordinal) or <c>controller</c> (the block),
///         <c>interpolator</c>, <c>property</c> (<c>translation</c>, <c>rotation</c> or <c>scale</c>) and <c>node</c>.
///     </para>
///     <para>
///         Strings are the Latin-1 text of the stored bytes (one character per byte, so the text is exact), and null for the
///         NULL string or an index outside the table; the index beside each keeps the difference.
///     </para>
/// </remarks>
internal static class NifModelAnimationExtras
{
    /// <summary>The key the clip object is written under.</summary>
    public const string Key = "bmt.nif.animation.clip";

    /// <summary>The shape version.</summary>
    public const int Version = 1;

    /// <summary>The <c>source</c> of a sequence clip.</summary>
    public const string SequenceSource = "sequence";

    /// <summary>The ExtrasJson of a sequence clip.</summary>
    /// <param name="sequenceBlock">The NiControllerSequence block.</param>
    /// <param name="view">Its lossless view.</param>
    /// <param name="strings">The file's raw header string table.</param>
    /// <param name="tracks">One source entry per clip track, in track order.</param>
    /// <returns>The JSON object text.</returns>
    public static string ForSequence(
        int sequenceBlock,
        NifControllerSequenceView view,
        NifHeaderStringTable strings,
        IReadOnlyList<(int Source, int Interpolator, SceneTransformProperty Property, int Node)> tracks)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(tracks);
        var controlledBlocks = new JsonArray();
        for (var ordinal = 0; ordinal < view.ControlledBlocks.Length; ordinal++)
        {
            var block = view.ControlledBlocks[ordinal];
            JsonNode? priority = block.Priority is { } stored ? JsonValue.Create((int)stored) : null;
            controlledBlocks.Add(new JsonObject
            {
                ["ordinal"] = ordinal,
                ["interpolatorRef"] = block.InterpolatorRef,
                ["controllerRef"] = block.ControllerRef,
                ["priority"] = priority,
                ["nodeName"] = Text(strings, block.NodeNameIndex),
                ["nodeNameIndex"] = block.NodeNameIndex,
                ["propertyType"] = Text(strings, block.PropertyTypeIndex),
                ["propertyTypeIndex"] = block.PropertyTypeIndex,
                ["controllerType"] = Text(strings, block.ControllerTypeIndex),
                ["controllerTypeIndex"] = block.ControllerTypeIndex,
                ["controllerId"] = Text(strings, block.ControllerIdIndex),
                ["controllerIdIndex"] = block.ControllerIdIndex,
                ["interpolatorId"] = Text(strings, block.InterpolatorIdIndex),
                ["interpolatorIdIndex"] = block.InterpolatorIdIndex
            });
        }

        var clip = new JsonObject
        {
            ["version"] = Version,
            ["source"] = SequenceSource,
            ["block"] = sequenceBlock,
            ["nameIndex"] = view.NameIndex,
            ["weightBits"] = view.WeightBits,
            ["weight"] = NifModelNativeValues.Float(BitConverter.UInt32BitsToSingle(view.WeightBits)),
            ["accumRootName"] = Text(strings, view.AccumRootNameIndex),
            ["accumRootNameIndex"] = view.AccumRootNameIndex,
            ["managerRef"] = view.ManagerRef,
            ["textKeysRef"] = view.TextKeysRef,
            ["cycleType"] = view.RawCycle,
            ["frequencyBits"] = view.FrequencyBits,
            ["startTimeBits"] = view.StartTimeBits,
            ["stopTimeBits"] = view.StopTimeBits,
            ["arrayGrowBy"] = view.ArrayGrowBy,
            ["controlledBlocks"] = controlledBlocks,
            ["tracks"] = Tracks(tracks, "controlledBlock")
        };
        return new JsonObject { [Key] = clip }.ToJsonString();
    }

    /// <summary>The ExtrasJson of the <c>(controllers)</c> clip.</summary>
    /// <param name="controllers">Each typed controller: its block, NiTimeController header and Interpolator ref, in block order.</param>
    /// <param name="tracks">One source entry per clip track, in track order.</param>
    /// <returns>The JSON object text.</returns>
    public static string ForControllers(
        IReadOnlyList<(int Block, NifTimeControllerHeader Header, int Interpolator)> controllers,
        IReadOnlyList<(int Source, int Interpolator, SceneTransformProperty Property, int Node)> tracks)
    {
        ArgumentNullException.ThrowIfNull(controllers);
        ArgumentNullException.ThrowIfNull(tracks);
        var list = new JsonArray();
        foreach (var (block, header, interpolator) in controllers)
        {
            list.Add(new JsonObject
            {
                ["block"] = block,
                ["interpolatorRef"] = interpolator,
                ["targetRef"] = header.TargetRef,
                ["flags"] = header.Flags,
                ["frequencyBits"] = header.FrequencyBits,
                ["phaseBits"] = header.PhaseBits,
                ["startTimeBits"] = header.StartTimeBits,
                ["stopTimeBits"] = header.StopTimeBits
            });
        }

        var clip = new JsonObject
        {
            ["version"] = Version,
            ["source"] = NifModelAnimationReader.ControllersClipName,
            ["controllers"] = list,
            ["tracks"] = Tracks(tracks, "controller")
        };
        return new JsonObject { [Key] = clip }.ToJsonString();
    }

    /// <summary>The <c>property</c> text of a channel.</summary>
    /// <param name="property">The channel.</param>
    /// <returns><c>translation</c>, <c>rotation</c> or <c>scale</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The property is undefined.</exception>
    public static string PropertyName(SceneTransformProperty property)
    {
        return property switch
        {
            SceneTransformProperty.Translation => "translation",
            SceneTransformProperty.Rotation => "rotation",
            SceneTransformProperty.Scale => "scale",
            _ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unknown transform property.")
        };
    }

    private static JsonArray Tracks(
        IReadOnlyList<(int Source, int Interpolator, SceneTransformProperty Property, int Node)> tracks,
        string sourceField)
    {
        var array = new JsonArray();
        foreach (var (source, interpolator, property, node) in tracks)
        {
            array.Add(new JsonObject
            {
                [sourceField] = source,
                ["interpolator"] = interpolator,
                ["property"] = PropertyName(property),
                ["node"] = node
            });
        }

        return array;
    }

    private static string? Text(NifHeaderStringTable strings, int index)
    {
        return NifAnimationStrings.TryGetLatin1(strings, index, out var text) ? text : null;
    }
}

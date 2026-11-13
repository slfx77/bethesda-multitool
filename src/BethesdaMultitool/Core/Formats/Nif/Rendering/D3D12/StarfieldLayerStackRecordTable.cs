using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>What a submesh that may carry a Starfield layer stack draws this frame (SF-LAYERS Part B, B16, B17).</summary>
internal enum StarfieldLayerDrawChoice
{
    /// <summary>B17's base-layer fallback (pixel-identical to today's draw), or the ordinary draw of a submesh with no stack.</summary>
    Fallback = 0,

    /// <summary>The stack, through its record index.</summary>
    Stack = 1,

    /// <summary>Nothing: a stack-only submesh (a material that names no color, owner choice 7) whose stack cannot draw.</summary>
    Nothing = 2
}

/// <summary>
///     The platform-neutral half of the frame's Starfield layer-stack table (SF-LAYERS Part B, N5): record indices in
///     first-draw order, the frame's record bytes, the readiness rule, the record writer and the stack-or-fallback
///     choice. No device and no Vortice type: its D3D wrapper (N3, <c>StarfieldLayerStackFrameTable12</c>) binds what
///     this writes to root slot 13 (<see cref="GpuRootSignature12.Slots.StarfieldLayerStacksSrv" />).
/// </summary>
/// <remarks>
///     <para>
///         Index mapping: record 0 is a 448-byte zero record and is never a stack; the s distinct
///         ready bindings of a frame get the indices 1..s in first-call order, the same binding always the same index
///         until <see cref="Reset" />, and index i reads record i at byte offset i x 448.
///     </para>
///     <para>
///         <see cref="WriteRecord" />'s span convention (one for every span): layer 0 is passed on its own (its color
///         and normal indices, whether it samples a normal, its normal decode mode, its stored-sRGB flag); the
///         upper-layer spans hold n - 1 entries, entry j for layer j + 1; the mask spans hold one entry per drawn
///         blender, entry j for blender j. A span of another length throws <see cref="ArgumentException" />. A slot
///         that is a constant reads none of its span entries: its texel goes into its index field with its flag bit,
///         and it never gets a stored-sRGB bit.
///     </para>
/// </remarks>
internal sealed class StarfieldLayerStackRecordTable
{
    private readonly Dictionary<object, int> _indices = new(ReferenceEqualityComparer.Instance);
    private readonly List<object> _order = [];

    /// <summary>s, the number of distinct ready bindings given an index since <see cref="Reset" />.</summary>
    internal int Count => _order.Count;

    /// <summary>The bytes <see cref="WriteRecords" /> fills: the zero record and one record per indexed binding.</summary>
    internal int RequiredBytes => (Count + 1) * StarfieldLayerStackRecordGpu.RecordBytes;

    /// <summary>Forgets every index (call at the start of each frame).</summary>
    internal void Reset()
    {
        _indices.Clear();
        _order.Clear();
    }

    /// <summary>
    ///     The record index of <paramref name="binding" /> this frame: 0 when not ready (the draw then takes
    ///     <see cref="Choose" />'s fallback and needs no record), else 1, 2, ... in first-call order, the same binding
    ///     (by reference) always the same index.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="binding" /> is null.</exception>
    internal int IndexFor(object binding, bool ready)
    {
        ArgumentNullException.ThrowIfNull(binding);
        if (!ready)
        {
            return 0;
        }

        if (_indices.TryGetValue(binding, out var index))
        {
            return index;
        }

        _order.Add(binding);
        index = _order.Count;
        _indices.Add(binding, index);
        return index;
    }

    /// <summary>
    ///     Writes the frame's records: record 0 zeroed, record i (1..s) the record <paramref name="write" /> returns for
    ///     the binding that got index i, at byte offset i x 448. Bytes past <see cref="RequiredBytes" /> are untouched.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="write" /> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination" /> is shorter than <see cref="RequiredBytes" />.</exception>
    internal void WriteRecords(Span<byte> destination, Func<object, StarfieldLayerStackRecordGpu> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (destination.Length < RequiredBytes)
        {
            throw new ArgumentException(
                $"The frame's {Count} records need {RequiredBytes} bytes; the destination holds {destination.Length}.",
                nameof(destination));
        }

        const int size = StarfieldLayerStackRecordGpu.RecordBytes;
        destination[..size].Clear();
        for (var i = 0; i < _order.Count; i++)
        {
            var record = write(_order[i]);
            MemoryMarshal.Write(destination.Slice((i + 1) * size, size), in record);
        }
    }

    /// <summary>True when every acquired path entry is ready (constants need no entry; an empty span is ready).</summary>
    internal static bool IsReady(ReadOnlySpan<bool> entryReady)
    {
        foreach (var ready in entryReady)
        {
            if (!ready)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     What a submesh draws this frame (B16, B17, owner choice 7). The stack draws when the submesh has one, every
    ///     acquired entry is ready and the frame draws stacks (<paramref name="frameDrawsStacks" /> is false in heatmap
    ///     and mirror-replay frames and in the opt-in static packet). Otherwise a stack-only submesh draws nothing,
    ///     never the fallback, and every other submesh draws B17's fallback (its ordinary draw when it has no stack).
    /// </summary>
    /// <param name="hasStack">The submesh carries a stack binding (false when it has none or the budget refused it).</param>
    /// <param name="stackReady">The binding's entries are ready (ignored without a stack).</param>
    /// <param name="frameDrawsStacks">The frame draws stacks.</param>
    /// <param name="stackOnly">The submesh is drawn only as its stack (a material that names no color).</param>
    internal static StarfieldLayerDrawChoice Choose(bool hasStack, bool stackReady, bool frameDrawsStacks, bool stackOnly)
    {
        if (hasStack && stackReady && frameDrawsStacks)
        {
            return StarfieldLayerDrawChoice.Stack;
        }

        // RESOLUTIONS U12: a stack-only submesh without a stack (its stack refused by the budget) draws nothing too.
        return stackOnly ? StarfieldLayerDrawChoice.Nothing : StarfieldLayerDrawChoice.Fallback;
    }

    /// <summary>
    ///     The whole record of <paramref name="draw" />: count, per-layer indices, flags, normal intensity, tint and UV
    ///     transform, per-blender merge fields, mask index, word and mask UV transform (N2's layout). Layers n..4 and
    ///     blenders n - 1..3 stay zero.
    /// </summary>
    /// <param name="draw">The accepted draw (2 to 5 layers, n - 1 blenders).</param>
    /// <param name="baseDiffuse">Layer 0's color bindless index (the submesh's Diffuse), unread when its color is a constant.</param>
    /// <param name="baseNormal">Layer 0's normal bindless index (the submesh's Normal), unread when its normal is a constant.</param>
    /// <param name="baseHasNormal">True when the submesh samples its normal map; without it a path normal draws flat (0, 0).</param>
    /// <param name="layerColor">n - 1 entries, entry j layer j + 1's color index.</param>
    /// <param name="layerNormal">n - 1 entries, entry j layer j + 1's normal index.</param>
    /// <param name="mask">n - 1 entries, entry j blender j's mask index.</param>
    /// <param name="baseNormalDecode">Layer 0's normal decode mode (the submesh Normal entry's).</param>
    /// <param name="layerNormalDecode">n - 1 entries, entry j layer j + 1's normal decode mode.</param>
    /// <param name="baseColorSrgb">Layer 0's color file is stored sRGB.</param>
    /// <param name="layerColorSrgb">n - 1 entries, entry j: layer j + 1's color file is stored sRGB.</param>
    /// <param name="maskSrgb">n - 1 entries, entry j: blender j's mask file is stored sRGB.</param>
    /// <exception cref="ArgumentNullException"><paramref name="draw" /> is null.</exception>
    /// <exception cref="ArgumentException">The draw is not 2 to 5 layers with n - 1 blenders, or a span is not n - 1 long.</exception>
    internal static StarfieldLayerStackRecordGpu WriteRecord(
        StarfieldLayerStackDraw draw,
        uint baseDiffuse,
        uint baseNormal,
        bool baseHasNormal,
        ReadOnlySpan<uint> layerColor,
        ReadOnlySpan<uint> layerNormal,
        ReadOnlySpan<uint> mask,
        GpuNormalDecodeMode baseNormalDecode,
        ReadOnlySpan<GpuNormalDecodeMode> layerNormalDecode,
        bool baseColorSrgb,
        ReadOnlySpan<bool> layerColorSrgb,
        ReadOnlySpan<bool> maskSrgb)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ValidateDraw(draw);
        var n = draw.DrawnCount;
        RequireSpan(layerColor.Length, n - 1, nameof(layerColor));
        RequireSpan(layerNormal.Length, n - 1, nameof(layerNormal));
        RequireSpan(mask.Length, n - 1, nameof(mask));
        RequireSpan(layerNormalDecode.Length, n - 1, nameof(layerNormalDecode));
        RequireSpan(layerColorSrgb.Length, n - 1, nameof(layerColorSrgb));
        RequireSpan(maskSrgb.Length, n - 1, nameof(maskSrgb));

        var record = new StarfieldLayerStackRecordGpu { Count = (uint)n };
        for (var i = 0; i < n; i++)
        {
            var isBase = i == 0;
            ref var target = ref StarfieldLayerStackRecordGpu.Layer(ref record, i);
            target = WriteLayer(
                draw.Layers[i],
                isBase ? baseDiffuse : layerColor[i - 1],
                isBase ? baseNormal : layerNormal[i - 1],
                !isBase || baseHasNormal,
                isBase ? baseNormalDecode : layerNormalDecode[i - 1],
                isBase ? baseColorSrgb : layerColorSrgb[i - 1]);
        }

        for (var j = 0; j < n - 1; j++)
        {
            ref var target = ref StarfieldLayerStackRecordGpu.Blender(ref record, j);
            target = WriteBlender(draw.Blenders[j], mask[j], maskSrgb[j]);
        }

        return record;
    }

    /// <summary>Checks that <paramref name="draw" /> fits a record: 2 to 5 layers, n layers and n - 1 blenders.</summary>
    /// <exception cref="ArgumentException">It does not.</exception>
    internal static void ValidateDraw(StarfieldLayerStackDraw draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var n = draw.DrawnCount;
        if (n is < 2 or > StarfieldLayerStackRecordGpu.MaxLayers ||
            draw.Layers.Count != n ||
            draw.Blenders.Count != n - 1)
        {
            throw new ArgumentException(
                $"A record holds 2 to 5 layers with one blender fewer; the draw counts {n} with {draw.Layers.Count} " +
                $"layers and {draw.Blenders.Count} blenders.",
                nameof(draw));
        }
    }

    private static StarfieldLayerStackLayerGpu WriteLayer(
        StarfieldDrawLayer layer,
        uint colorIndex,
        uint normalIndex,
        bool samplesNormal,
        GpuNormalDecodeMode normalDecode,
        bool colorSrgb)
    {
        var flags = 0u;
        if (layer.TintLerp)
        {
            flags |= StarfieldLayerStackRecordGpu.LayerTintLerp;
        }

        if (layer.TintFromVertex)
        {
            flags |= StarfieldLayerStackRecordGpu.LayerTintFromVertex;
        }

        if (layer.Clamp)
        {
            flags |= StarfieldLayerStackRecordGpu.LayerClamp;
        }

        if (layer.SamplesSecondUv)
        {
            flags |= StarfieldLayerStackRecordGpu.LayerSamplesSecondUv;
        }

        uint color;
        if (layer.ColorConstant is { } colorConstant)
        {
            color = colorConstant;
            flags |= StarfieldLayerStackRecordGpu.LayerColorConstant;
        }
        else
        {
            color = colorIndex;
            if (colorSrgb)
            {
                flags |= StarfieldLayerStackRecordGpu.LayerColorStoredSrgb;
            }
        }

        var normal = 0u;
        if (layer.NormalConstant is { } normalConstant)
        {
            normal = normalConstant;
            flags |= StarfieldLayerStackRecordGpu.LayerNormalConstant;
        }
        else if (samplesNormal)
        {
            normal = normalIndex;
            flags |= StarfieldLayerStackRecordGpu.LayerHasNormal |
                     (((uint)normalDecode << StarfieldLayerStackRecordGpu.LayerNormalDecodeShift) &
                      StarfieldLayerStackRecordGpu.LayerNormalDecodeMask);
        }

        return new StarfieldLayerStackLayerGpu
        {
            ColorIndex = color,
            NormalIndex = normal,
            Flags = flags,
            NormalIntensity = layer.NormalIntensity,
            Tint = StarfieldBlenderParameterMap.UnpackRgba8(layer.TintRgba8),
            UvTransform = layer.UvTransform
        };
    }

    private static StarfieldLayerStackBlenderGpu WriteBlender(StarfieldDrawBlender blender, uint maskIndex, bool maskSrgb)
    {
        var input = blender.Input;
        var word = (uint)input.VertexChannel & StarfieldLayerStackRecordGpu.BlenderVertexChannelMask;
        if (blender.Clamp)
        {
            word |= StarfieldLayerStackRecordGpu.BlenderClamp;
        }

        if (blender.SamplesSecondUv)
        {
            word |= StarfieldLayerStackRecordGpu.BlenderSamplesSecondUv;
        }

        uint mask;
        if (blender.MaskConstant is { } maskConstant)
        {
            mask = maskConstant;
            word |= StarfieldLayerStackRecordGpu.BlenderMaskConstant;
        }
        else
        {
            mask = maskIndex;
            if (maskSrgb)
            {
                word |= StarfieldLayerStackRecordGpu.BlenderMaskStoredSrgb;
            }
        }

        return new StarfieldLayerStackBlenderGpu
        {
            Op = (uint)input.Operator,
            Flags = input.Flags,
            MaskIndex = mask,
            Intensity = input.Intensity,
            Channels = input.Channels,
            Position = input.Position,
            Contrast = input.Contrast,
            Word = word,
            MaskUvTransform = blender.UvTransform
        };
    }

    private static void RequireSpan(int length, int expected, string name)
    {
        if (length != expected)
        {
            throw new ArgumentException(
                $"The span holds {length} entries; the draw needs {expected} (entry j is layer j + 1 or blender j).",
                name);
        }
    }
}

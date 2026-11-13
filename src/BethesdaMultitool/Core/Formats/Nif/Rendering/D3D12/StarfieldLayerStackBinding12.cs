using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     One drawn layer of a <see cref="StarfieldLayerStackRecordGpu" /> (48 bytes; BMT's own layout, not the engine's).
///     Field order and names match <c>SfStackLayerGpu</c> in <c>starfield_layer_stack_draw.hlsli</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct StarfieldLayerStackLayerGpu
{
    /// <summary>The color texture's bindless index, or the RGBA8 texel itself under flags bit 7.</summary>
    public uint ColorIndex;

    /// <summary>The normal texture's bindless index, or the two SNORM bytes under flags bit 8.</summary>
    public uint NormalIndex;

    /// <summary>The layer flags (<see cref="StarfieldLayerStackRecordGpu.LayerTintLerp" /> and the bits after it).</summary>
    public uint Flags;

    /// <summary>The layer's normal intensity, clamped to [0, 1] (B11).</summary>
    public float NormalIntensity;

    /// <summary>The constant tint as the shader reads it (the CPU's bytes / 255); zero for a vertex tint (B10).</summary>
    public Vector4 Tint;

    /// <summary>(h(scale.x), h(scale.y), h(offset.x), h(offset.y)), h the binary16 rounding (B14).</summary>
    public Vector4 UvTransform;
}

/// <summary>
///     One drawn descriptor of a <see cref="StarfieldLayerStackRecordGpu" /> (48 bytes): the merge input of Part A's
///     <c>SfBlenderInput</c> without its mask value (the shader samples or decodes it) plus the mask's slot and stream.
///     Field order and names match <c>SfStackBlenderGpu</c> in <c>starfield_layer_stack_draw.hlsli</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct StarfieldLayerStackBlenderGpu
{
    /// <summary>The merge operator (<see cref="StarfieldMergeOperator" />'s value, the shader's switch value).</summary>
    public uint Op;

    /// <summary>The merge flags: bit 0 vertex color, bit 1 detail mask.</summary>
    public uint Flags;

    /// <summary>The mask texture's bindless index, or the RGBA8 texel itself under word bit 3.</summary>
    public uint MaskIndex;

    /// <summary>The mask intensity.</summary>
    public float Intensity;

    /// <summary>The channel bits.</summary>
    public uint Channels;

    /// <summary>The PositionContrast position P.</summary>
    public float Position;

    /// <summary>The PositionContrast contrast C.</summary>
    public float Contrast;

    /// <summary>Bits 0..1 the vertex channel, bit 2 clamp, bit 3 mask constant, bit 4 mask stored sRGB.</summary>
    public uint Word;

    /// <summary>The mask's stream (the blender's), binary16-rounded as <see cref="StarfieldLayerStackLayerGpu.UvTransform" />.</summary>
    public Vector4 MaskUvTransform;
}

/// <summary>
///     The GPU record of one drawn Starfield layer stack (SF-LAYERS Part B, N2): 448 bytes, read by
///     <c>StructuredBuffer&lt;SfStackRecordGpu&gt; uStarfieldLayerStacks : register(t11, space0)</c>
///     (<see cref="GpuRootSignature12.Slots.StarfieldLayerStacksSrv" />). BMT's own layout, not the engine's: u32
///     count, three u32 of padding, five layers of 48 bytes, four blenders of 48 bytes.
/// </summary>
/// <remarks>
///     <para>
///         Layer flags: bit 0 Lerp tint, bit 1 vertex tint, bit 2 clamp, bits 4..5 the normal decode mode
///         (<see cref="GpuNormalDecodeMode" />), bit 6 a sampled normal, bit 7 color constant (ColorIndex holds the
///         RGBA8 texel), bit 8 normal constant (NormalIndex holds the two SNORM bytes), bit 9 color stored sRGB (set
///         only for a SAMPLED color file stored sRGB, never for a constant; the shader reads it only when bit 7 is
///         clear).
///     </para>
///     <para>
///         Blender word: bits 0..1 the vertex channel, bit 2 clamp, bit 3 mask constant (MaskIndex holds the RGBA8
///         texel, white 0xFFFFFFFF; the shader reads its byte 0), bit 4 mask stored sRGB (only for a sampled mask file,
///         read only when bit 3 is clear).
///     </para>
///     <para>
///         The struct holds no array (a <c>Marshal.SizeOf</c>-measurable layout needs none): the five layers and four
///         blenders are named fields, reached by index through <see cref="Layer" /> and <see cref="Blender" />.
///     </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
internal struct StarfieldLayerStackRecordGpu
{
    /// <summary>The record's size in bytes; record i sits at i x 448 in the frame's allocation.</summary>
    internal const int RecordBytes = 448;

    /// <summary>The bytes of one layer and of one blender.</summary>
    internal const int EntryBytes = 48;

    /// <summary>The layers a record holds (Part A's opaque cap).</summary>
    internal const int MaxLayers = 5;

    /// <summary>The blenders a record holds.</summary>
    internal const int MaxBlenders = 4;

    /// <summary>Layer flags bit 0: the Lerp tint mode (Multiply when clear).</summary>
    internal const uint LayerTintLerp = 1u << 0;

    /// <summary>Layer flags bit 1: the tint is the vertex color, decoded by C11 in the shader.</summary>
    internal const uint LayerTintFromVertex = 1u << 1;

    /// <summary>Layer flags bit 2: the layer's stream addresses Clamp (the s6 clamp sampler).</summary>
    internal const uint LayerClamp = 1u << 2;

    /// <summary>Layer flags bits 4..5: the shift of the normal decode mode.</summary>
    internal const int LayerNormalDecodeShift = 4;

    /// <summary>Layer flags bits 4..5: the normal decode mode.</summary>
    internal const uint LayerNormalDecodeMask = 3u << LayerNormalDecodeShift;

    /// <summary>Layer flags bit 6: the layer samples a normal texture.</summary>
    internal const uint LayerHasNormal = 1u << 6;

    /// <summary>Layer flags bit 7: ColorIndex holds the RGBA8 color texel (B16), no color sample.</summary>
    internal const uint LayerColorConstant = 1u << 7;

    /// <summary>Layer flags bit 8: NormalIndex holds the two SNORM bytes (B16), no normal sample.</summary>
    internal const uint LayerNormalConstant = 1u << 8;

    /// <summary>Layer flags bit 9: the sampled color file is stored sRGB (B23); never set with bit 7.</summary>
    internal const uint LayerColorStoredSrgb = 1u << 9;

    /// <summary>
    ///     Layer flags bit 10: the layer samples UV channel Two (part-b2). On a mesh without the second set the shader
    ///     reads the game's default (0, 1) through the layer's transform.
    /// </summary>
    internal const uint LayerSamplesSecondUv = 1u << 10;

    /// <summary>Blender word bits 0..1: the vertex channel (Red 0 .. Alpha 3).</summary>
    internal const uint BlenderVertexChannelMask = 3u;

    /// <summary>Blender word bit 2: the mask's stream addresses Clamp.</summary>
    internal const uint BlenderClamp = 1u << 2;

    /// <summary>Blender word bit 3: MaskIndex holds the RGBA8 mask texel (B8), no mask sample.</summary>
    internal const uint BlenderMaskConstant = 1u << 3;

    /// <summary>Blender word bit 4: the sampled mask file is stored sRGB (B23); never set with bit 3.</summary>
    internal const uint BlenderMaskStoredSrgb = 1u << 4;

    /// <summary>
    ///     Blender word bit 5: the mask samples UV channel Two (part-b2). On a mesh without the second set the shader
    ///     reads the game's default (0, 1) through the mask's transform.
    /// </summary>
    internal const uint BlenderSamplesSecondUv = 1u << 5;

    /// <summary>n, the drawn count (0 for the zero record).</summary>
    public uint Count;

    /// <summary>Padding to 16 bytes.</summary>
    public uint Pad0;

    /// <summary>Padding to 16 bytes.</summary>
    public uint Pad1;

    /// <summary>Padding to 16 bytes.</summary>
    public uint Pad2;

    /// <summary>Layer 0, the base.</summary>
    public StarfieldLayerStackLayerGpu Layer0;

    /// <summary>Layer 1.</summary>
    public StarfieldLayerStackLayerGpu Layer1;

    /// <summary>Layer 2.</summary>
    public StarfieldLayerStackLayerGpu Layer2;

    /// <summary>Layer 3.</summary>
    public StarfieldLayerStackLayerGpu Layer3;

    /// <summary>Layer 4.</summary>
    public StarfieldLayerStackLayerGpu Layer4;

    /// <summary>Descriptor 0, which mixes layer 1.</summary>
    public StarfieldLayerStackBlenderGpu Blender0;

    /// <summary>Descriptor 1, which mixes layer 2.</summary>
    public StarfieldLayerStackBlenderGpu Blender1;

    /// <summary>Descriptor 2, which mixes layer 3.</summary>
    public StarfieldLayerStackBlenderGpu Blender2;

    /// <summary>Descriptor 3, which mixes layer 4.</summary>
    public StarfieldLayerStackBlenderGpu Blender3;

    /// <summary>Layer <paramref name="index" /> (0..4) of <paramref name="record" />, by reference.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> is outside 0..4.</exception>
    internal static ref StarfieldLayerStackLayerGpu Layer(ref StarfieldLayerStackRecordGpu record, int index)
    {
        switch (index)
        {
            case 0:
                return ref record.Layer0;
            case 1:
                return ref record.Layer1;
            case 2:
                return ref record.Layer2;
            case 3:
                return ref record.Layer3;
            case 4:
                return ref record.Layer4;
            default:
                throw new ArgumentOutOfRangeException(nameof(index), index, "A record holds layers 0 to 4.");
        }
    }

    /// <summary>Blender <paramref name="index" /> (0..3) of <paramref name="record" />, by reference.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> is outside 0..3.</exception>
    internal static ref StarfieldLayerStackBlenderGpu Blender(ref StarfieldLayerStackRecordGpu record, int index)
    {
        switch (index)
        {
            case 0:
                return ref record.Blender0;
            case 1:
                return ref record.Blender1;
            case 2:
                return ref record.Blender2;
            case 3:
                return ref record.Blender3;
            default:
                throw new ArgumentOutOfRangeException(nameof(index), index, "A record holds blenders 0 to 3.");
        }
    }
}

/// <summary>
///     Per CachedSubmesh12, a drawn Starfield layer stack (SF-LAYERS Part B, N2): the draw
///     <see cref="StarfieldBlenderParameterMap.TryBuild" /> accepted plus the texture entries the submesh build acquired
///     for it (upper-layer colors and normals, masks; real paths only). It holds no record logic:
///     <see cref="WriteRecord" /> only gathers each entry's bindless index, stored-sRGB flag and normal decode mode and
///     calls <see cref="StarfieldLayerStackRecordTable.WriteRecord" />.
/// </summary>
/// <remarks>
///     <para>
///         Every list follows <see cref="StarfieldLayerStackRecordTable" />'s span convention: layer 0 is not in them
///         (the submesh's own Diffuse and Normal entries stand for it); <c>layerColors</c> and <c>layerNormals</c> hold
///         n - 1 entries, entry j for layer j + 1; <c>masks</c> holds one entry per drawn blender, entry j for blender
///         j. An entry is null exactly where the draw carries a constant (<see cref="StarfieldDrawLayer.ColorConstant" />,
///         <see cref="StarfieldDrawLayer.NormalConstant" />, <see cref="StarfieldDrawBlender.MaskConstant" />): a
///         constant needs no texture (B16), so no <c>GetOrCreateSynthetic</c> and no <c>WhitePixel</c> stands in.
///     </para>
///     <para>
///         The binding does not own its entries: the submesh build acquires them through its mesh resources, which
///         release them with the submesh. <see cref="AcquiredEntries" /> names them for that bookkeeping.
///     </para>
/// </remarks>
internal sealed class StarfieldLayerStackBinding12
{
    private readonly GpuTextureCache12.Entry?[] _layerColors;
    private readonly GpuTextureCache12.Entry?[] _layerNormals;
    private readonly GpuTextureCache12.Entry?[] _masks;
    private readonly GpuTextureCache12.Entry[] _acquired;

    /// <summary>Binds <paramref name="draw" /> to the entries acquired for its texture paths.</summary>
    /// <param name="draw">The accepted draw (2 to 5 layers).</param>
    /// <param name="layerColors">n - 1 entries, entry j the color of layer j + 1; null exactly where the layer's color is a constant.</param>
    /// <param name="layerNormals">n - 1 entries, entry j the normal of layer j + 1; null exactly where the layer's normal is a constant.</param>
    /// <param name="masks">n - 1 entries, entry j the mask of blender j; null exactly where the mask is a constant.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">A list has another length, the draw's lists disagree with its count, or an entry's presence disagrees with its slot's constant.</exception>
    internal StarfieldLayerStackBinding12(
        StarfieldLayerStackDraw draw,
        IReadOnlyList<GpuTextureCache12.Entry?> layerColors,
        IReadOnlyList<GpuTextureCache12.Entry?> layerNormals,
        IReadOnlyList<GpuTextureCache12.Entry?> masks)
    {
        ArgumentNullException.ThrowIfNull(draw);
        ArgumentNullException.ThrowIfNull(layerColors);
        ArgumentNullException.ThrowIfNull(layerNormals);
        ArgumentNullException.ThrowIfNull(masks);
        StarfieldLayerStackRecordTable.ValidateDraw(draw);
        var upper = draw.DrawnCount - 1;
        RequireLength(layerColors, upper, nameof(layerColors));
        RequireLength(layerNormals, upper, nameof(layerNormals));
        RequireLength(masks, upper, nameof(masks));

        _layerColors = new GpuTextureCache12.Entry?[upper];
        _layerNormals = new GpuTextureCache12.Entry?[upper];
        _masks = new GpuTextureCache12.Entry?[upper];
        var acquired = new List<GpuTextureCache12.Entry>(upper * 3);
        for (var j = 0; j < upper; j++)
        {
            var layer = draw.Layers[j + 1];
            _layerColors[j] = Take(layerColors[j], layer.ColorConstant.HasValue, $"layer {j + 1} color", acquired);
            _layerNormals[j] = Take(layerNormals[j], layer.NormalConstant.HasValue, $"layer {j + 1} normal", acquired);
            _masks[j] = Take(masks[j], draw.Blenders[j].MaskConstant.HasValue, $"blender {j} mask", acquired);
        }

        Draw = draw;
        _acquired = acquired.ToArray();
    }

    /// <summary>The accepted draw this binding records.</summary>
    internal StarfieldLayerStackDraw Draw { get; }

    /// <summary>The entries this stack acquired (paths only), colors, normals and masks per upper slot in layer order.</summary>
    internal IReadOnlyList<GpuTextureCache12.Entry> AcquiredEntries => _acquired;

    /// <summary>
    ///     True when every acquired entry is ready (B16, SA-B17): until then the submesh draws B17's fallback, or
    ///     nothing when it is stack-only (<see cref="StarfieldLayerStackRecordTable.Choose" />). Layer 0's entries are
    ///     the submesh's own and are covered by its TexturesReady.
    /// </summary>
    internal bool IsReady
    {
        get
        {
            Span<bool> ready = stackalloc bool[_acquired.Length];
            for (var i = 0; i < _acquired.Length; i++)
            {
                ready[i] = _acquired[i].IsReady;
            }

            return StarfieldLayerStackRecordTable.IsReady(ready);
        }
    }

    /// <summary>
    ///     The number of texture entries the stack of <paramref name="draw" /> acquires: every upper-layer color and
    ///     normal and every mask that is not a constant (B21's own entry count, at most 12).
    /// </summary>
    internal static int CountPathEntries(StarfieldLayerStackDraw draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var count = 0;
        for (var i = 1; i < draw.Layers.Count; i++)
        {
            count += draw.Layers[i].ColorConstant.HasValue ? 0 : 1;
            count += draw.Layers[i].NormalConstant.HasValue ? 0 : 1;
        }

        foreach (var blender in draw.Blenders)
        {
            count += blender.MaskConstant.HasValue ? 0 : 1;
        }

        return count;
    }

    /// <summary>
    ///     Writes this stack's record: gathers the bindless index, the stored-sRGB flag and the normal decode mode of
    ///     the submesh's base entries and of every acquired entry (a constant slot passes 0, false and None, which
    ///     <see cref="StarfieldLayerStackRecordTable.WriteRecord" /> never reads) and lets the record table write it.
    /// </summary>
    /// <param name="record">The record to fill (overwritten whole).</param>
    /// <param name="baseDiffuse">The submesh's Diffuse entry, layer 0's color when its own slot has a path.</param>
    /// <param name="baseNormal">The submesh's Normal entry, layer 0's normal when its own slot has a path.</param>
    /// <param name="baseHasNormal">True when the submesh samples its normal map (HasBump).</param>
    internal void WriteRecord(
        ref StarfieldLayerStackRecordGpu record,
        GpuTextureCache12.Entry baseDiffuse,
        GpuTextureCache12.Entry baseNormal,
        bool baseHasNormal)
    {
        ArgumentNullException.ThrowIfNull(baseDiffuse);
        ArgumentNullException.ThrowIfNull(baseNormal);
        var upper = _layerColors.Length;
        Span<uint> layerColor = stackalloc uint[upper];
        Span<uint> layerNormal = stackalloc uint[upper];
        Span<uint> mask = stackalloc uint[upper];
        Span<GpuNormalDecodeMode> layerNormalDecode = stackalloc GpuNormalDecodeMode[upper];
        Span<bool> layerColorSrgb = stackalloc bool[upper];
        Span<bool> maskSrgb = stackalloc bool[upper];
        for (var j = 0; j < upper; j++)
        {
            var color = _layerColors[j];
            var normal = _layerNormals[j];
            var maskEntry = _masks[j];
            layerColor[j] = color?.BindlessIndex ?? 0u;
            layerColorSrgb[j] = color?.StoredSrgb ?? false;
            layerNormal[j] = normal?.BindlessIndex ?? 0u;
            layerNormalDecode[j] = normal?.NormalDecodeMode ?? GpuNormalDecodeMode.None;
            mask[j] = maskEntry?.BindlessIndex ?? 0u;
            maskSrgb[j] = maskEntry?.StoredSrgb ?? false;
        }

        record = StarfieldLayerStackRecordTable.WriteRecord(
            Draw,
            baseDiffuse.BindlessIndex,
            baseNormal.BindlessIndex,
            baseHasNormal,
            layerColor,
            layerNormal,
            mask,
            baseNormal.NormalDecodeMode,
            layerNormalDecode,
            baseDiffuse.StoredSrgb,
            layerColorSrgb,
            maskSrgb);
    }

    private static void RequireLength(IReadOnlyList<GpuTextureCache12.Entry?> entries, int expected, string name)
    {
        if (entries.Count != expected)
        {
            throw new ArgumentException(
                $"The list holds {entries.Count} entries; the draw needs {expected}, one per upper layer or blender.",
                name);
        }
    }

    private static GpuTextureCache12.Entry? Take(
        GpuTextureCache12.Entry? entry,
        bool isConstant,
        string slot,
        List<GpuTextureCache12.Entry> acquired)
    {
        if (isConstant)
        {
            if (entry is not null)
            {
                throw new ArgumentException($"The draw's {slot} is a constant and takes no texture entry.");
            }

            return null;
        }

        if (entry is null)
        {
            throw new ArgumentException($"The draw's {slot} has a texture path and needs its acquired entry.");
        }

        acquired.Add(entry);
        return entry;
    }
}

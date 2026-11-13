using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Xunit;
using RecordGpu = BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.StarfieldLayerStackRecordGpu;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The platform-neutral layer-stack record table (SF-LAYERS Part B, N5) and the binding that gathers its inputs
///     (N2): record indices in first-draw order with record 0 the zero record (tests 26, 27, 29), every field at its
///     offset (test 28), the base layer's own transform and clamp, the constants and the stored-sRGB bits under the
///     span convention (test 33), and the stack-or-fallback choice (test 55). The binding is exercised over texture
///     entries built without a device (their only state is what the record reads: bindless index, readiness, stored
///     sRGB, normal decode mode).
/// </summary>
public sealed class StarfieldLayerStackRecordTableTests
{
    private const int RecordBytes = 448;
    private const uint ColorBits = RecordGpu.LayerColorConstant | RecordGpu.LayerColorStoredSrgb;
    private const uint MaskBits = RecordGpu.BlenderMaskConstant | RecordGpu.BlenderMaskStoredSrgb;

    /// <summary>A mesh with raw UVs, no base loop, a complete COLOR stream and no second UV set.</summary>
    private static readonly StarfieldLayerStackBaseFacts Raw = new(
        MeshUvTransformed: false,
        BaseUvAnimated: false,
        HasCompleteOrNoVertexColors: true,
        HasSecondUvSet: false);

    /// <summary>
    ///     Test 26: bindings A, B, A, C get 1, 2, 1, 3; after <c>WriteRecords</c> record i (at i x 448) holds its own
    ///     binding's marker and record 0 is all zero although the buffer was dirty. Near misses (asserted): reading index
    ///     k at (k + 1) x 448 or (k - 1) x 448 yields another binding's marker or the zero record.
    /// </summary>
    [Fact]
    public void Index_IsAssignedInFirstDrawOrderAndReadsItsOwnRecord()
    {
        var table = new StarfieldLayerStackRecordTable();
        object a = new();
        object b = new();
        object c = new();
        var markers = new Dictionary<object, uint> { [a] = 0xA1A1A1A1u, [b] = 0xB2B2B2B2u, [c] = 0xC3C3C3C3u };

        var indices = new[]
        {
            table.IndexFor(a, true), table.IndexFor(b, true), table.IndexFor(a, true), table.IndexFor(c, true)
        };

        Assert.Equal(new[] { 1, 2, 1, 3 }, indices);
        Assert.Equal(3, table.Count);
        Assert.Equal(4 * RecordBytes, table.RequiredBytes);
        var bytes = new byte[table.RequiredBytes];
        bytes.AsSpan().Fill(0x5A);
        var written = new List<object>();
        table.WriteRecords(bytes, binding =>
        {
            written.Add(binding);
            return Marked(markers[binding]);
        });

        Assert.Equal(new[] { a, b, c }, written);
        Assert.All(bytes[..RecordBytes], value => Assert.Equal(0, value));
        Assert.Equal(markers[a], Marker(bytes, 1));
        Assert.Equal(markers[b], Marker(bytes, 2));
        Assert.Equal(markers[c], Marker(bytes, 3));
        Assert.NotEqual(markers[a], Marker(bytes, 2));
        Assert.NotEqual(markers[a], Marker(bytes, 0));
        Assert.NotEqual(markers[b], Marker(bytes, 3));
        Assert.NotEqual(markers[b], Marker(bytes, 1));
        Assert.NotEqual(markers[c], Marker(bytes, 2));
        Assert.Throws<ArgumentException>(() => table.WriteRecords(new byte[3 * RecordBytes], _ => default));
    }

    /// <summary>
    ///     Test 27: a binding with one non-ready mask entry gets index 0 and <c>Count</c> stays 0; once every entry is
    ///     ready it gets 1. Near miss (asserted): readiness over the color entries only admits it early, both in the
    ///     table's rule and in the binding, whose mask entry is the only one not ready.
    /// </summary>
    [Fact]
    public void NotReady_GetsIndexZeroAndNoRecord()
    {
        var table = new StarfieldLayerStackRecordTable();
        var binding = new object();
        bool[] entries = [true, true, false];

        Assert.False(StarfieldLayerStackRecordTable.IsReady(entries));
        Assert.Equal(0, table.IndexFor(binding, StarfieldLayerStackRecordTable.IsReady(entries)));
        Assert.Equal(0, table.Count);
        Assert.Equal(RecordBytes, table.RequiredBytes);
        Assert.True(StarfieldLayerStackRecordTable.IsReady(entries.AsSpan(0, 1)));
        Assert.True(StarfieldLayerStackRecordTable.IsReady(ReadOnlySpan<bool>.Empty));

        entries[2] = true;
        Assert.True(StarfieldLayerStackRecordTable.IsReady(entries));
        Assert.Equal(1, table.IndexFor(binding, StarfieldLayerStackRecordTable.IsReady(entries)));
        Assert.Equal(1, table.Count);

        var color = Entry(20, ready: true);
        var normal = Entry(21, ready: true);
        var mask = Entry(30, ready: false);
        var stack = new StarfieldLayerStackBinding12(SampledDraw(), [color], [normal], [mask]);
        Assert.Equal(new[] { color, normal, mask }, stack.AcquiredEntries);
        Assert.False(stack.IsReady);
        mask.MarkUnavailable();
        Assert.True(stack.IsReady);
    }

    /// <summary>
    ///     Test 28: a two-layer draw with known bindless indices, tint word, UV transforms and blender fields, written by
    ///     <c>WriteRecord</c> under N5's span convention and read back through <c>MemoryMarshal</c> at test 16's offsets.
    ///     Near miss (asserted): a swapped colorIndex / normalIndex (101 and 102 are distinct and pinned in place).
    /// </summary>
    [Fact]
    public void WriteRecord_PlacesEveryFieldAtItsOffset()
    {
        var record = StarfieldLayerStackRecordTable.WriteRecord(
            FieldDraw(),
            101,
            102,
            true,
            [201u],
            [202u],
            [301u],
            GpuNormalDecodeMode.Bc5SignedReconstructZ,
            [GpuNormalDecodeMode.Bc5ReconstructZ],
            false,
            [false],
            [false]);
        var bytes = Bytes(record);

        Assert.Equal(2u, U32(bytes, 0));
        Assert.Equal(0u, U32(bytes, 4) | U32(bytes, 8) | U32(bytes, 12));

        // Layer 0 at 16: Lerp (1) | a sampled normal (64) | decode mode 2 << 4 (32) = 97.
        Assert.Equal(101u, U32(bytes, 16));
        Assert.Equal(102u, U32(bytes, 20));
        Assert.Equal(97u, U32(bytes, 24));
        Assert.Equal(0.75f, F32(bytes, 28));
        Assert.Equal(new Vector4(11f / 255f, 31f / 255f, 55f / 255f, 128f / 255f), V4(bytes, 32));
        Assert.Equal(new Vector4(2f, 3f, 0.25f, 0.5f), V4(bytes, 48));

        // Layer 1 at 64: vertex tint (2) | clamp (4) | a sampled normal (64) | decode mode 1 << 4 (16) = 86.
        Assert.Equal(201u, U32(bytes, 64));
        Assert.Equal(202u, U32(bytes, 68));
        Assert.Equal(86u, U32(bytes, 72));
        Assert.Equal(0.5f, F32(bytes, 76));
        Assert.Equal(Vector4.Zero, V4(bytes, 80));
        Assert.Equal(new Vector4(4f, 4f, 0.5f, 0.5f), V4(bytes, 96));

        // Blender 0 at 256: PositionContrast, flags 3, mask 301, intensity, channels, P, C, word 2 | clamp 4 = 6.
        Assert.Equal((uint)StarfieldMergeOperator.PositionContrast, U32(bytes, 256));
        Assert.Equal(3u, U32(bytes, 260));
        Assert.Equal(301u, U32(bytes, 264));
        Assert.Equal(0.6875f, F32(bytes, 268));
        Assert.Equal(0x3Bu, U32(bytes, 272));
        Assert.Equal(0.33f, F32(bytes, 276));
        Assert.Equal(0.44f, F32(bytes, 280));
        Assert.Equal(6u, U32(bytes, 284));
        Assert.Equal(new Vector4(1f, 1f, 0f, 0.25f), V4(bytes, 288));

        Assert.All(bytes[112..256], value => Assert.Equal(0, value));
        Assert.All(bytes[304..], value => Assert.Equal(0, value));
        Assert.NotEqual(102u, U32(bytes, 16));
    }

    /// <summary>
    ///     Test 28 through the binding: <see cref="StarfieldLayerStackBinding12.WriteRecord" /> gathers each entry's
    ///     bindless index, stored-sRGB flag and normal decode mode (the base from the submesh's own entries) and writes
    ///     the same record as the table given those values. Near misses (asserted): a binding that read the base's
    ///     stored-sRGB flag from the layer-1 entry, or a decode mode from the wrong entry, changes a flags word.
    /// </summary>
    [Fact]
    public void Binding_GathersEachEntrysIndexSrgbAndDecodeMode()
    {
        var baseDiffuse = Entry(101, ready: true, storedSrgb: true);
        var baseNormal = Entry(102, ready: true, decode: GpuNormalDecodeMode.Bc5SignedReconstructZ);
        var color = Entry(201, ready: true, storedSrgb: false);
        var normal = Entry(202, ready: true, decode: GpuNormalDecodeMode.Bc5ReconstructZ);
        var mask = Entry(301, ready: true, storedSrgb: true);
        var stack = new StarfieldLayerStackBinding12(FieldDraw(), [color], [normal], [mask]);
        var record = default(RecordGpu);

        stack.WriteRecord(ref record, baseDiffuse, baseNormal, true);

        var expected = StarfieldLayerStackRecordTable.WriteRecord(
            FieldDraw(), 101, 102, true, [201u], [202u], [301u], GpuNormalDecodeMode.Bc5SignedReconstructZ,
            [GpuNormalDecodeMode.Bc5ReconstructZ], true, [false], [true]);
        Assert.Equal(Bytes(expected), Bytes(record));
        Assert.Equal(97u | RecordGpu.LayerColorStoredSrgb, record.Layer0.Flags);
        Assert.Equal(86u, record.Layer1.Flags);
        Assert.Equal(6u | RecordGpu.BlenderMaskStoredSrgb, record.Blender0.Word);
        Assert.Equal(201u, record.Layer1.ColorIndex);
        Assert.Equal(202u, record.Layer1.NormalIndex);
        Assert.Equal(301u, record.Blender0.MaskIndex);
        Assert.Equal(3, StarfieldLayerStackBinding12.CountPathEntries(FieldDraw()));
    }

    /// <summary>
    ///     The binding takes an entry exactly where the draw has a path: an entry for a constant slot, a missing entry for
    ///     a path, or a list of another length is refused, so a submesh build cannot bind a synthetic stand-in (B16).
    /// </summary>
    [Fact]
    public void Binding_RefusesEntriesThatDisagreeWithTheDrawsConstants()
    {
        var draw = ConstantDraw();
        var normal = Entry(21, ready: true);

        var stack = new StarfieldLayerStackBinding12(draw, [null], [normal], [null]);

        Assert.Equal(new[] { normal }, stack.AcquiredEntries);
        Assert.Equal(1, StarfieldLayerStackBinding12.CountPathEntries(draw));
        Assert.Throws<ArgumentException>(() => new StarfieldLayerStackBinding12(draw, [Entry(20, true)], [normal], [null]));
        Assert.Throws<ArgumentException>(() => new StarfieldLayerStackBinding12(draw, [null], [null], [null]));
        Assert.Throws<ArgumentException>(() => new StarfieldLayerStackBinding12(draw, [null], [normal], [Entry(30, true)]));
        Assert.Throws<ArgumentException>(() => new StarfieldLayerStackBinding12(draw, [null, null], [normal], [null]));
    }

    /// <summary>Test 29: <c>Reset()</c> then <c>WriteRecords</c> into 448 dirty bytes leaves 448 zero bytes and <c>Count</c> 0.</summary>
    [Fact]
    public void Frame_WithNoStack_StillHasTheZeroRecord()
    {
        var table = new StarfieldLayerStackRecordTable();
        Assert.Equal(1, table.IndexFor(new object(), true));

        table.Reset();
        var bytes = new byte[RecordBytes];
        bytes.AsSpan().Fill(0xEE);
        table.WriteRecords(bytes, _ => throw new InvalidOperationException("No binding has an index."));

        Assert.Equal(0, table.Count);
        Assert.Equal(RecordBytes, table.RequiredBytes);
        Assert.All(bytes, value => Assert.Equal(0, value));
    }

    /// <summary>
    ///     Test 33: from a <c>TryBuild</c> draw, layer 0's uvTransform is (2, 2, h(0.1), h(0.1)) with its clamp bit set; a
    ///     color constant (flags bit 7, the texel in colorIndex) and a mask constant (word bit 3) are placed; the
    ///     stored-sRGB bits follow N5's span convention: (a) baseColorSrgb true, layerColorSrgb (false) set bit 9 on layer
    ///     0 only; (b) baseColorSrgb false, layerColorSrgb (true) set it on layer 1 only; maskSrgb (true) on a sampled mask
    ///     sets word bit 4; a constant never gets bit 9 or bit 4 with its flag true. Near misses (asserted): today's
    ///     identity transform with clamp clear for layer 0; the bindless index read as the constant; every flag false
    ///     leaves bits 9 and 4 clear (so a writer that ignores the flags fails (a)); an off-by-one reading of
    ///     layerColorSrgb puts the bit on layer 0 in (b); a layerColorSrgb of length 2 throws.
    /// </summary>
    [Fact]
    public void StackRecord_CarriesTheBaseLayersOwnTransformAndClamp()
    {
        var sampled = Draw(SampledStack());
        Assert.Null(sampled.Layers[1].ColorConstant);
        Assert.Null(sampled.Blenders[0].MaskConstant);

        var a = Write(sampled, baseColorSrgb: true, layerColorSrgb: false, maskSrgb: true);
        Assert.Equal(new Vector4(2f, 2f, 0.0999755859375f, 0.0999755859375f), a.Layer0.UvTransform);
        Assert.NotEqual(new Vector4(1f, 1f, 0f, 0f), a.Layer0.UvTransform);
        Assert.Equal(RecordGpu.LayerClamp, a.Layer0.Flags & RecordGpu.LayerClamp);
        Assert.Equal(0u, a.Layer1.Flags & RecordGpu.LayerClamp);
        Assert.Equal(10u, a.Layer0.ColorIndex);
        Assert.Equal(20u, a.Layer1.ColorIndex);
        Assert.Equal(RecordGpu.LayerColorStoredSrgb, a.Layer0.Flags & RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(0u, a.Layer1.Flags & RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(30u, a.Blender0.MaskIndex);
        Assert.Equal(RecordGpu.BlenderMaskStoredSrgb, a.Blender0.Word & MaskBits);

        var b = Write(sampled, baseColorSrgb: false, layerColorSrgb: true, maskSrgb: false);
        Assert.Equal(0u, b.Layer0.Flags & RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(RecordGpu.LayerColorStoredSrgb, b.Layer1.Flags & RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(0u, b.Blender0.Word & RecordGpu.BlenderMaskStoredSrgb);

        var none = Write(sampled, baseColorSrgb: false, layerColorSrgb: false, maskSrgb: false);
        Assert.Equal(0u, (none.Layer0.Flags | none.Layer1.Flags) & RecordGpu.LayerColorStoredSrgb);
        Assert.Equal(0u, none.Blender0.Word & RecordGpu.BlenderMaskStoredSrgb);
        Assert.NotEqual(none.Layer0.Flags, a.Layer0.Flags);
        Assert.Throws<ArgumentException>(() => StarfieldLayerStackRecordTable.WriteRecord(
            sampled, 10, 11, true, [20u], [21u], [30u], GpuNormalDecodeMode.None, [GpuNormalDecodeMode.None], false,
            [false, true], [false]));

        var constants = Draw(ConstantStack());
        Assert.Equal(0xFF000000u, constants.Layers[1].ColorConstant);
        Assert.Equal(0xFFBF4080u, constants.Blenders[0].MaskConstant);
        var c = Write(constants, baseColorSrgb: true, layerColorSrgb: true, maskSrgb: true);
        Assert.Equal(0xFF000000u, c.Layer1.ColorIndex);
        Assert.NotEqual(20u, c.Layer1.ColorIndex);
        Assert.Equal(RecordGpu.LayerColorConstant, c.Layer1.Flags & ColorBits);
        Assert.Equal(0xFFBF4080u, c.Blender0.MaskIndex);
        Assert.NotEqual(30u, c.Blender0.MaskIndex);
        Assert.Equal(RecordGpu.BlenderMaskConstant, c.Blender0.Word & MaskBits);
        Assert.Equal(RecordGpu.LayerColorStoredSrgb, c.Layer0.Flags & ColorBits);
    }

    /// <summary>
    ///     part-b2 test 10: from a <c>TryBuild</c> draw on a mesh without the second UV set, layer 1 and mask 0 on UV
    ///     channel Two write layer flags bit 10 (1024) on layer 1 and blender word bit 5 (32) on blender 0; layer 0 has
    ///     neither, and the same stack on channel One sets neither bit (the near miss: a writer that set them always or
    ///     never). On a mesh WITH the set the same stack is refused (<c>uv-second-set:</c>) and has no draw, so no record.
    ///     The record stays 448 bytes.
    /// </summary>
    [Fact]
    public void StackRecord_CarriesTheChannelTwoBits()
    {
        var onTwo = StarfieldMaterialUvStream.Identity with { Channel = StarfieldMaterialUvChannel.Two };
        var twoStack = Stack(
            StackLayer(0),
            StackLayer(1) with { Uv = onTwo },
            StackBlender() with { Mask = new StarfieldMaterialSlot(@"textures\test\m0_mask.dds", null), Uv = onTwo });

        var two = Write(Draw(twoStack), baseColorSrgb: false, layerColorSrgb: false, maskSrgb: false);
        Assert.Equal(1024u, RecordGpu.LayerSamplesSecondUv);
        Assert.Equal(32u, RecordGpu.BlenderSamplesSecondUv);
        Assert.Equal(1024u, two.Layer1.Flags & 1024u);
        Assert.Equal(32u, two.Blender0.Word & 32u);
        Assert.Equal(0u, two.Layer0.Flags & 1024u);

        var one = Write(Draw(SampledStack()), baseColorSrgb: false, layerColorSrgb: false, maskSrgb: false);
        Assert.Equal(0u, (one.Layer0.Flags | one.Layer1.Flags) & 1024u);
        Assert.Equal(0u, one.Blender0.Word & 32u);
        Assert.Equal(RecordBytes, Marshal.SizeOf<RecordGpu>());

        var accepted = StarfieldBlenderParameterMap.TryBuild(
            twoStack, Raw with { HasSecondUvSet = true }, out var noDraw, out var refusal);
        Assert.False(accepted);
        Assert.Null(noDraw);
        Assert.Equal(
            "uv-second-set: layer 1 samples the mesh's second UV set, which BMT does not carry yet",
            refusal);
    }

    /// <summary>
    ///     Test 55: the choice table: (hasStack, ready, frame, stackOnly) = (true, true, true, true) Stack; (true, false,
    ///     true, true) Nothing; (true, true, false, true) Nothing; (true, false, true, false) Fallback; (false, false,
    ///     true, false) Fallback. RESOLUTIONS U12: a stack-only submesh without a stack (its stack refused by the budget)
    ///     draws nothing. Near miss (asserted): a stack-only submesh never gets Fallback in any of the 8 (hasStack, ready,
    ///     frame) combinations; the white fallback drawn for the U12 row is that near miss.
    /// </summary>
    [Fact]
    public void NoColorStack_DrawsOnlyAsItsStack()
    {
        Assert.Equal(StarfieldLayerDrawChoice.Stack, StarfieldLayerStackRecordTable.Choose(true, true, true, true));
        Assert.Equal(StarfieldLayerDrawChoice.Nothing, StarfieldLayerStackRecordTable.Choose(true, false, true, true));
        Assert.Equal(StarfieldLayerDrawChoice.Nothing, StarfieldLayerStackRecordTable.Choose(true, true, false, true));
        Assert.Equal(StarfieldLayerDrawChoice.Fallback, StarfieldLayerStackRecordTable.Choose(true, false, true, false));
        Assert.Equal(StarfieldLayerDrawChoice.Fallback, StarfieldLayerStackRecordTable.Choose(false, false, true, false));
        Assert.Equal(StarfieldLayerDrawChoice.Nothing, StarfieldLayerStackRecordTable.Choose(false, false, true, true));
        Assert.Equal(StarfieldLayerDrawChoice.Nothing, StarfieldLayerStackRecordTable.Choose(false, true, true, true));

        for (var combination = 0; combination < 8; combination++)
        {
            var hasStack = (combination & 1) != 0;
            var ready = (combination & 2) != 0;
            var frame = (combination & 4) != 0;
            var expected = hasStack && ready && frame ? StarfieldLayerDrawChoice.Stack : StarfieldLayerDrawChoice.Nothing;
            Assert.Equal(expected, StarfieldLayerStackRecordTable.Choose(hasStack, ready, frame, true));
            var stackOnly = StarfieldLayerStackRecordTable.Choose(hasStack, ready, frame, true);
            Assert.NotEqual(StarfieldLayerDrawChoice.Fallback, stackOnly);
            var ordinary = hasStack && ready && frame ? StarfieldLayerDrawChoice.Stack : StarfieldLayerDrawChoice.Fallback;
            Assert.Equal(ordinary, StarfieldLayerStackRecordTable.Choose(hasStack, ready, frame, false));
        }
    }

    private static RecordGpu Write(StarfieldLayerStackDraw draw, bool baseColorSrgb, bool layerColorSrgb, bool maskSrgb)
    {
        return StarfieldLayerStackRecordTable.WriteRecord(
            draw, 10, 11, true, [20u], [21u], [30u], GpuNormalDecodeMode.None, [GpuNormalDecodeMode.None],
            baseColorSrgb, [layerColorSrgb], [maskSrgb]);
    }

    private static StarfieldLayerStackDraw Draw(StarfieldLayerStack stack)
    {
        var accepted = StarfieldBlenderParameterMap.TryBuild(stack, Raw, out var draw, out var refusal);
        Assert.True(accepted, refusal);
        Assert.NotNull(draw);
        Assert.Equal(2, draw.DrawnCount);
        return draw;
    }

    /// <summary>A 2LayerStandard stack whose base streams at (2, 2) / (0.1, 0.1) Clamp, every slot a path.</summary>
    private static StarfieldLayerStack SampledStack()
    {
        var baseLayer = StackLayer(0) with
        {
            Uv = new StarfieldMaterialUvStream(
                new Vector2(2f, 2f),
                new Vector2(0.1f, 0.1f),
                StarfieldMaterialUvChannel.One,
                StarfieldMaterialTextureAddressMode.Clamp)
        };
        var blender = StackBlender() with { Mask = new StarfieldMaterialSlot(@"textures\test\m0_mask.dds", null) };
        return Stack(baseLayer, StackLayer(1), blender);
    }

    /// <summary>The same stack with layer 1's color absent on a texture set and a replacement mask (0.5, 0.25, 0.75, 1).</summary>
    private static StarfieldLayerStack ConstantStack()
    {
        var upper = StackLayer(1) with { Color = default };
        var blender = StackBlender() with { Mask = new StarfieldMaterialSlot(null, 0xFFBF4080u) };
        return Stack(StackLayer(0), upper, blender);
    }

    private static StarfieldLayerStack Stack(
        StarfieldStackLayer layer0,
        StarfieldStackLayer layer1,
        StarfieldStackBlender blender)
    {
        return new StarfieldLayerStack(
            true,
            [layer0, layer1],
            [blender],
            2,
            2,
            [],
            BlenderSlotMask: 0b1,
            ShaderModel: "2LayerStandard",
            MaterialLayerSlotMask: 0b11);
    }

    private static StarfieldStackLayer StackLayer(int slot)
    {
        return new StarfieldStackLayer(
            slot,
            (uint)(100 + slot),
            new StarfieldMaterialSlot($@"textures\test\l{slot}_color.dds", null),
            new StarfieldMaterialSlot($@"textures\test\l{slot}_normal.dds", null),
            default,
            default,
            default,
            default,
            new StarfieldMaterialColorPolicy(
                true,
                false,
                StarfieldMaterialColorOverrideMode.Lerp,
                new Vector4(1f, 1f, 1f, 0f)),
            false,
            StarfieldMaterialUvStream.Identity,
            HasTextureSet: true);
    }

    private static StarfieldStackBlender StackBlender()
    {
        return new StarfieldStackBlender(
            0,
            200,
            null,
            new float?[StarfieldLayerStack.BlenderFloatCount],
            new bool?[StarfieldLayerStack.BlenderBoolCount],
            default,
            null,
            StarfieldMaterialUvStream.Identity);
    }

    /// <summary>Test 28's draw, built directly: every slot a path, distinct values in every field.</summary>
    private static StarfieldLayerStackDraw FieldDraw()
    {
        var layer0 = new StarfieldDrawLayer(
            new StarfieldMaterialSlot(@"textures\test\l0_color.dds", null),
            new StarfieldMaterialSlot(@"textures\test\l0_normal.dds", null),
            true,
            false,
            0x80371F0Bu,
            0.75f,
            new Vector4(2f, 3f, 0.25f, 0.5f),
            false,
            null,
            null);
        var layer1 = new StarfieldDrawLayer(
            new StarfieldMaterialSlot(@"textures\test\l1_color.dds", null),
            new StarfieldMaterialSlot(@"textures\test\l1_normal.dds", null),
            false,
            true,
            0u,
            0.5f,
            new Vector4(4f, 4f, 0.5f, 0.5f),
            true,
            null,
            null);
        var blender = new StarfieldDrawBlender(
            new StarfieldMergeBlenderInput(StarfieldMergeOperator.PositionContrast, 3u, 1f, 0.6875f, 0x3Bu, 0.33f, 0.44f, 2),
            new StarfieldMaterialSlot(@"textures\test\m0_mask.dds", null),
            null,
            new Vector4(1f, 1f, 0f, 0.25f),
            true);
        return new StarfieldLayerStackDraw(2, [layer0, layer1], [blender], []);
    }

    /// <summary>A two-layer draw whose layer 1 color and mask are constants and whose layer 1 normal is a path.</summary>
    private static StarfieldLayerStackDraw ConstantDraw()
    {
        var draw = FieldDraw();
        var layer1 = draw.Layers[1] with { Color = default, ColorConstant = 0xFF000000u };
        var blender = draw.Blenders[0] with { Mask = new StarfieldMaterialSlot(null, 0xFFBF4080u), MaskConstant = 0xFFBF4080u };
        return draw with { Layers = [draw.Layers[0], layer1], Blenders = [blender] };
    }

    /// <summary>The two-layer draw of test 27: every upper slot a path.</summary>
    private static StarfieldLayerStackDraw SampledDraw() => FieldDraw();

    /// <summary>
    ///     A texture entry built without a device: its texture is never touched by the record path, which reads only the
    ///     bindless index, readiness, stored-sRGB flag and normal decode mode.
    /// </summary>
    private static GpuTextureCache12.Entry Entry(
        uint bindlessIndex,
        bool ready,
        bool storedSrgb = false,
        GpuNormalDecodeMode decode = GpuNormalDecodeMode.None)
    {
        var entry = new GpuTextureCache12.Entry(
            null!, default, default, bindlessIndex, GpuTexturePayloadFormat.BC1, GpuNormalDecodeMode.None, false,
            $"test-{bindlessIndex}");
        if (ready)
        {
            entry.ReplaceTexture(null!, default, GpuTexturePayloadFormat.BC1, decode, 0, storedSrgb);
        }

        return entry;
    }

    /// <summary>A record whose layer 0 colorIndex holds <paramref name="marker" /> (offset 16 of the record).</summary>
    private static RecordGpu Marked(uint marker)
    {
        return new RecordGpu { Count = 2, Layer0 = new StarfieldLayerStackLayerGpu { ColorIndex = marker } };
    }

    private static uint Marker(byte[] bytes, int index) => U32(bytes, index * RecordBytes + 16);

    private static byte[] Bytes(RecordGpu record)
    {
        var bytes = new byte[RecordBytes];
        MemoryMarshal.Write(bytes.AsSpan(), in record);
        return bytes;
    }

    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));

    private static float F32(byte[] bytes, int offset) => BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset));

    private static Vector4 V4(byte[] bytes, int offset)
    {
        return new Vector4(F32(bytes, offset), F32(bytes, offset + 4), F32(bytes, offset + 8), F32(bytes, offset + 12));
    }
}

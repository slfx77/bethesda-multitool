#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The D3D12 wrapper of the frame's Starfield layer-stack table (SF-LAYERS Part B, N3; the platform-neutral half is
///     <see cref="StarfieldLayerStackRecordTable" />, N5). One instance per renderer (the world view's
///     <c>ReferenceRenderer12</c> and the viewer's <c>BethesdaViewerStaticRenderer12</c>).
/// </summary>
/// <remarks>
///     <para>
///         Every frame, before the first opaque draw and whether or not any stack is drawn, the renderer calls
///         <see cref="Begin" />, then <see cref="Add" /> for each submesh it draws through the Starfield diffuse-lit
///         family in first-draw order, then <see cref="Bind" />. <see cref="Bind" /> binds root slot 13
///         (<see cref="GpuRootSignature12.Slots.StarfieldLayerStacksSrv" />) to one ring allocation whose record 0 is
///         the 448-byte zero record; the s stack records follow it (record i at byte offset i x 448) when the ring
///         holds (1 + s) x 448 bytes at 16-byte alignment. Otherwise the zero record alone is bound, every stack
///         draws index 0 (B17's fallback; a stack-only submesh draws nothing) and <see cref="LastTruncatedCount" />
///         counts the stacks that lost their record. When the ring cannot hold even the zero record, slot 13 is bound
///         to the frame's per-frame constant buffer instead, which no draw reads (every index is 0 then), so the slot
///         is bound on every frame.
///     </para>
///     <para>
///         A draw reads its index through <see cref="IndexOf" /> (0 when the submesh has no record this frame) into
///         <c>uSoftParticle.y</c>; a draw without an index takes <see cref="ChoiceWithoutStack" />, which is
///         <see cref="StarfieldLayerDrawChoice.Nothing" /> for a stack-only submesh and
///         <see cref="StarfieldLayerDrawChoice.Fallback" /> for every other one.
///     </para>
/// </remarks>
internal sealed class StarfieldLayerStackFrameTable12
{
    /// <summary>The ring alignment of the frame's record allocation (a structured buffer behind a root SRV).</summary>
    internal const uint RecordAlignment = 16;

    // A record is written at Bind time from the submesh's own entries: layer 0 from its Diffuse and Normal (read
    // only where layer 0's slot has a path, N2), the upper layers and masks from the stack binding.
    private static readonly Func<object, StarfieldLayerStackRecordGpu> WriteSubmeshRecord = static binding =>
    {
        var submesh = (CachedSubmesh12)binding;
        var record = default(StarfieldLayerStackRecordGpu);
        submesh.StarfieldLayers!.WriteRecord(ref record, submesh.Diffuse, submesh.Normal, submesh.HasBump);
        return record;
    };

    private readonly Dictionary<CachedSubmesh12, int> _indices = new(ReferenceEqualityComparer.Instance);
    private readonly StarfieldLayerStackRecordTable _table = new();
    private bool _bound;
    private int _frameIndex = -1;

    /// <summary>The stacks bound with a record this frame (s; 0 when none drew or the frame truncated).</summary>
    internal int LastStackCount { get; private set; }

    /// <summary>The stacks of this frame that lost their record because the ring could not hold the table.</summary>
    internal int LastTruncatedCount { get; private set; }

    /// <summary>
    ///     What <paramref name="submesh" /> draws when the frame gives it no stack index: the heatmap and mirror-replay
    ///     frames, the opt-in static packet, a route other than the Starfield diffuse-lit family, a stack that is not
    ///     ready, a truncated frame. A stack-only submesh draws nothing then; every other one draws B17's fallback (its
    ///     ordinary draw when it has no stack).
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="submesh" /> is null.</exception>
    internal static StarfieldLayerDrawChoice ChoiceWithoutStack(CachedSubmesh12 submesh)
    {
        return Choose(submesh, frameDrawsStacks: false);
    }

    /// <summary>N5's <see cref="StarfieldLayerStackRecordTable.Choose" /> over the submesh's own state.</summary>
    /// <param name="submesh">The cached submesh.</param>
    /// <param name="frameDrawsStacks">
    ///     The draw goes through the Starfield diffuse-lit family in a frame that draws stacks.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="submesh" /> is null.</exception>
    internal static StarfieldLayerDrawChoice Choose(CachedSubmesh12 submesh, bool frameDrawsStacks)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        return StarfieldLayerStackRecordTable.Choose(
            hasStack: submesh.StarfieldLayers is not null,
            stackReady: submesh.TexturesReady,
            frameDrawsStacks: frameDrawsStacks,
            stackOnly: submesh.StarfieldStackOnly);
    }

    /// <summary>Starts a frame: forgets every index of the previous frame and its counts.</summary>
    /// <param name="frameIndex">The ring's frame slot of this frame.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frameIndex" /> is negative.</exception>
    internal void Begin(int frameIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        _table.Reset();
        _indices.Clear();
        _frameIndex = frameIndex;
        _bound = false;
        LastStackCount = 0;
        LastTruncatedCount = 0;
    }

    /// <summary>
    ///     Gives <paramref name="submesh" /> its record index when it draws its stack this frame (N5 <c>Choose</c>
    ///     returns <see cref="StarfieldLayerDrawChoice.Stack" />): 1, 2, ... in first-call order, the same submesh
    ///     always the same index. Returns 0 otherwise. Call only between <see cref="Begin" /> and <see cref="Bind" />,
    ///     and only for a draw that goes through the Starfield diffuse-lit family.
    /// </summary>
    /// <param name="submesh">The cached submesh about to be drawn.</param>
    /// <param name="frameDrawsStacks">False in heatmap frames (and any frame that draws no stack).</param>
    /// <exception cref="ArgumentNullException"><paramref name="submesh" /> is null.</exception>
    /// <exception cref="InvalidOperationException">Called before Begin or after Bind.</exception>
    internal int Add(CachedSubmesh12 submesh, bool frameDrawsStacks)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        if (_frameIndex < 0 || _bound)
        {
            throw new InvalidOperationException("A stack index is given only between Begin and Bind of a frame.");
        }

        if (_indices.TryGetValue(submesh, out var existing))
        {
            return existing;
        }

        if (Choose(submesh, frameDrawsStacks) != StarfieldLayerDrawChoice.Stack)
        {
            return 0;
        }

        var index = _table.IndexFor(submesh, ready: true);
        _indices.Add(submesh, index);
        return index;
    }

    /// <summary>The record index <paramref name="submesh" /> draws with this frame; 0 when it has none.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="submesh" /> is null.</exception>
    internal int IndexOf(CachedSubmesh12 submesh)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        return _indices.TryGetValue(submesh, out var index) ? index : 0;
    }

    /// <summary>
    ///     Writes the frame's records into one ring allocation and binds it to root slot 13: the zero record and the
    ///     stack records when the ring holds them, else the zero record alone (the stacks' indices are dropped and
    ///     counted in <see cref="LastTruncatedCount" />). When the ring cannot hold even the zero record, every stack is
    ///     counted as truncated and the slot is bound to <paramref name="frameConstantsGpuAddress" /> (a root SRV that
    ///     no draw reads needs only a valid address; every index is 0 then, and index 0 never reads t11). Call once
    ///     per frame, after the last <see cref="Add" /> and before the first draw that can use the reference root
    ///     signature.
    /// </summary>
    /// <param name="commandList">The open command list, its reference root signature bound.</param>
    /// <param name="ringBuffer">The renderer's frame ring.</param>
    /// <param name="frameConstantsGpuAddress">
    ///     The GPU address of this frame's per-frame constant buffer, already bound to <c>PerFrameCbv</c>.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frameConstantsGpuAddress" /> is 0.</exception>
    /// <exception cref="InvalidOperationException">Called twice in a frame or before <see cref="Begin" />.</exception>
    internal void Bind(
        ID3D12GraphicsCommandList commandList,
        GpuRingBuffer12 ringBuffer,
        ulong frameConstantsGpuAddress)
    {
        ArgumentNullException.ThrowIfNull(commandList);
        ArgumentNullException.ThrowIfNull(ringBuffer);
        ArgumentOutOfRangeException.ThrowIfZero(frameConstantsGpuAddress);
        if (_frameIndex < 0 || _bound)
        {
            throw new InvalidOperationException("Bind runs once per frame, after Begin.");
        }

        _bound = true;
        var stacks = _table.Count;
        GpuRingBuffer12.RingAllocation allocation;
        if (stacks == 0 ||
            !ringBuffer.TryAllocate(_frameIndex, (uint)_table.RequiredBytes, out allocation, RecordAlignment))
        {
            if (stacks > 0)
            {
                // The ring cannot hold the table: every stack of this frame draws index 0 (its fallback, or nothing
                // for a stack-only submesh). The indices handed out are dropped so no draw reads past record 0.
                LastTruncatedCount = stacks;
                _table.Reset();
                _indices.Clear();
            }

            if (!ringBuffer.TryAllocate(
                    _frameIndex,
                    (uint)StarfieldLayerStackRecordGpu.RecordBytes,
                    out allocation,
                    RecordAlignment))
            {
                // The frame slot cannot hold even the zero record: the frame degrades instead of throwing, as the
                // opaque pass does on a full ring. No draw holds an index above 0 now, and a draw with index 0
                // never reads t11, but root slot 13 stays bound (the opt-in static packet can draw this frame
                // without the ring): to the frame's constant buffer, a valid address no draw reads.
                LastStackCount = 0;
                commandList.SetGraphicsRootShaderResourceView(
                    (uint)GpuRootSignature12.Slots.StarfieldLayerStacksSrv,
                    frameConstantsGpuAddress);
                return;
            }
        }

        unsafe
        {
            var destination = new Span<byte>((void*)allocation.CpuPtr, checked((int)allocation.Size));
            _table.WriteRecords(destination, WriteSubmeshRecord);
        }

        LastStackCount = _table.Count;
        commandList.SetGraphicsRootShaderResourceView(
            (uint)GpuRootSignature12.Slots.StarfieldLayerStacksSrv,
            allocation.GpuAddress);
    }
}
#endif

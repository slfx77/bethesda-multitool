#if WINDOWS_GUI
using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Keeps the 256-byte constant block of each static transparent draw across frames and batch publishes, so
///     a static draw costs one indirect command copy a frame instead of a rebuilt block. A static draw's block
///     depends only on its identity, its material lanes and the render origin, so a block written once stays
///     valid until one of those changes. The renderer owns the decisions that need its state (whether a draw is
///     drawable, its material lanes, its pipeline state) and asks this class for everything else.
/// </summary>
/// <remarks>
///     Only the buffer of the frame slot being recorded is ever written, inside an open recording, after
///     BeginFrame waited for that slot's fence. Mapped upload memory is never read: stamps, origins,
///     translations and commands live in ordinary arrays.
/// </remarks>
internal sealed class BlendedStaticConstants12(
    GpuCommandRecorder12 recorder,
    BlendedIndirectSubmission12 indirect,
    WorldRenderStats stats)
{
    /// <summary>The draw builds its constants in the per-frame ring, as every transparent draw did before.</summary>
    internal const byte Dynamic = 0;

    /// <summary>The draw's persistent block is written and current in this frame slot.</summary>
    internal const byte Current = 1;

    /// <summary>The draw has a persistent block that must be written again in this frame slot.</summary>
    internal const byte Stale = 2;

    private const int BlockBytes = 256;

    // PerDrawConstants.World is the first field; Matrix4x4.Translation is M41..M43, bytes 48..59.
    private const int TranslationOffset = 48;

    // A capture, an export or the top-down map publishes its own batch on the same renderer between two frames
    // of the live view. Keeping what one assignment did not acquire lets the live view find its blocks again.
    private const int AssignmentsKept = 2;

    private readonly BlendedStaticConstantSlots _slots = new(GpuCommandRecorder12.FramesInFlight, AssignmentsKept);
    private readonly BlendedStaticMaterialTable _materials = new(AssignmentsKept);

    // The render origin the written blocks of each frame slot hold, and the recording that last used the slot.
    private readonly Vector3[] _origins = new Vector3[GpuCommandRecorder12.FramesInFlight];
    private readonly bool[] _originKnown = new bool[GpuCommandRecorder12.FramesInFlight];
    private readonly ulong[] _recordings = new ulong[GpuCommandRecorder12.FramesInFlight];

    // The indirect command of each slot's draw. Its views and index count are init-only for a static-class
    // submesh, so the command stays valid while the slot lives; only the constant address is set per frame slot.
    private OpaqueIndirectCommand12[] _commands = [];
    private byte[] _classes = [];
    private ID3D12PipelineState?[] _psos = [];
    private int[] _passSlots = [];
    private int[] _passMaterials = [];

    // Grows at every publish and every clear of the published list; 0 is never used, so a batch set whose
    // ordinal is 0 is always assigned before its slots are trusted.
    private ulong _publication = 1;

    // Grows at every Clear of both tables. A batch set assigned before a clear names slots and material entries
    // that no longer exist, so its stamp no longer matches and it is no hint source.
    private ulong _tableGeneration;

    // One counter for material versions and block stamps: the two batch sets swap back and forth, so nothing
    // here may be counted per batch set.
    private ulong _sequence;
    private ulong _passSerial;
    private int _frameSlot;
    private IntPtr _cpuBase;
    private ulong _gpuBase;

    /// <summary>
    ///     The class of each draw of the pass in progress (<see cref="Dynamic" />, <see cref="Current" /> or
    ///     <see cref="Stale" />), indexed like the published list. Read it after <see cref="BeginPass" />, which
    ///     may replace the array; only the draws the pass selected are meaningful.
    /// </summary>
    internal byte[] Classes => _classes;

    /// <summary>Advances the publication ordinal so the next pass assigns slots for the new published list.</summary>
    internal void AdvancePublication()
    {
        unchecked
        {
            _publication++;
        }

        if (_publication == 0)
        {
            _publication = 1;
        }
    }

    /// <summary>
    ///     Frees every slot and material entry, which drops their submesh references, and forgets every block.
    ///     Called wherever the published list is cleared without a publish, and when the renderer is disposed.
    /// </summary>
    internal void Clear()
    {
        _slots.Clear();
        _materials.Clear();
        unchecked
        {
            _tableGeneration++;
        }

        Array.Clear(_originKnown);
        Array.Clear(_psos);
        AdvancePublication();
    }

    /// <summary>
    ///     Decides whether this transparent pass may use persistent blocks, assigns slots after a publication,
    ///     prepares this frame slot's buffer and patches its blocks for a new render origin. False means every
    ///     draw of the pass takes the per-frame path. Fails closed.
    /// </summary>
    /// <param name="frameIndex">The frame slot the pass records into.</param>
    /// <param name="batch">The published batch whose transparent list the pass draws.</param>
    /// <param name="previous">
    ///     The batch set the publication replaced (the renderer's staging set), whose slots and material entries
    ///     an assignment may copy for the draws both lists share; null or any set that no longer qualifies leaves
    ///     the assignment to the lookup alone.
    /// </param>
    /// <returns>True when the pass may classify and draw static draws through this class.</returns>
    internal bool BeginPass(int frameIndex, ReferenceBatchSet batch, ReferenceBatchSet? previous)
    {
        if (!recorder.IsRecording || frameIndex != recorder.FrameIndex)
        {
            return false;
        }

        var frameSlot = frameIndex;
        var recording = recorder.RecordingGeneration;
        var usedInRecording = _recordings[frameSlot] == recording;
        // The origin baked into every published draw.World, which is what the per-frame path writes.
        var origin = batch.BlendedRenderOrigin;
        if (usedInRecording && (!_originKnown[frameSlot] || !SameOrigin(_origins[frameSlot], origin)))
        {
            // Commands already recorded read this buffer; patching or rewriting it would change them.
            return false;
        }

        if (batch.BlendedStaticPublication != _publication)
        {
            if (usedInRecording)
            {
                // Reassigned slots would overwrite blocks that earlier commands of this recording read.
                return false;
            }

            AssignSlots(batch, previous);
        }

        stats.ReferenceBlendedStaticLiveSlots = _slots.LiveCount;
        var requiredBlocks = _slots.HighWater;
        if (requiredBlocks == 0)
        {
            return false;
        }

        if (!indirect.TryPrepareStaticConstants(requiredBlocks, out var cpuBase, out var gpuBase, out var replaced))
        {
            return false;
        }

        if (replaced)
        {
            _slots.ForgetFrameSlot(frameSlot);
            _originKnown[frameSlot] = false;
        }

        if (!_originKnown[frameSlot])
        {
            // No block of this frame slot is written yet, so there is nothing to patch.
            _origins[frameSlot] = origin;
            _originKnown[frameSlot] = true;
        }
        else if (!SameOrigin(_origins[frameSlot], origin))
        {
            PatchOrigin(frameSlot, cpuBase, origin);
            _origins[frameSlot] = origin;
        }

        _recordings[frameSlot] = recording;
        _frameSlot = frameSlot;
        _cpuBase = cpuBase;
        _gpuBase = gpuBase;
        _passSlots = batch.BlendedStaticSlots;
        _passMaterials = batch.BlendedStaticMaterials;
        unchecked
        {
            _passSerial++;
        }

        var drawCount = batch.BlendedDraws.Count;
        if (_classes.Length < drawCount)
        {
            var capacity = Math.Max(drawCount, _classes.Length * 2);
            _classes = new byte[capacity];
            _psos = new ID3D12PipelineState?[capacity];
        }

        return true;
    }

    /// <summary>
    ///     P1, first step: true when the draw has a persistent slot. Every draw starts the pass as
    ///     <see cref="Dynamic" />; only <see cref="Classify" /> changes that.
    /// </summary>
    internal bool HasSlot(int drawIndex)
    {
        _classes[drawIndex] = Dynamic;
        return _passSlots[drawIndex] != BlendedStaticConstantSlots.NoSlot;
    }

    /// <summary>True when the draw's material was already evaluated in this pass; then its version and eligibility.</summary>
    internal bool TryGetMaterial(int drawIndex, out ulong version, out bool eligible) =>
        _materials.TryGetEvaluated(_passMaterials[drawIndex], _passSerial, out version, out eligible);

    /// <summary>
    ///     Records the lanes the renderer computed for the draw's material in this pass. Lanes that differ bit for
    ///     bit from the stored ones give the material a new version, which makes its draws' blocks stale.
    /// </summary>
    /// <returns>The material's version.</returns>
    internal ulong SetMaterial(int drawIndex, in BlendedMaterialPass12.Material lanes, bool eligible) =>
        _materials.Evaluate(_passMaterials[drawIndex], _passSerial, in lanes, eligible, ref _sequence);

    /// <summary>
    ///     P1, last step, for a drawable draw with a slot and an eligible material: current when its block in
    ///     this frame slot is not older than its material, else stale. Keeps the pipeline state for the draw.
    /// </summary>
    internal void Classify(int drawIndex, ulong materialVersion, ID3D12PipelineState pso)
    {
        var stamp = _slots.Stamp(_frameSlot, _passSlots[drawIndex]);
        _classes[drawIndex] = stamp != 0 && stamp >= materialVersion ? Current : Stale;
        _psos[drawIndex] = pso;
    }

    /// <summary>
    ///     Draws a current draw from its persistent block: one command copy into the ordered indirect run. A
    ///     refused append is flushed and drawn directly with the same address and views, so it never vanishes.
    /// </summary>
    internal void DrawCurrent(ID3D12GraphicsCommandList cmd, int drawIndex, ref ID3D12PipelineState? currentPso)
    {
        var slot = _passSlots[drawIndex];
        var pso = _psos[drawIndex]!;
        var command = _commands[slot];
        command.PerDrawCbAddress = _gpuBase + ((ulong)slot * BlockBytes);
        if (!indirect.TryAppend(cmd, pso, in command, ref currentPso))
        {
            indirect.Flush(cmd, ref currentPso);
            if (!ReferenceEquals(currentPso, pso))
            {
                cmd.SetPipelineState(pso);
                currentPso = pso;
            }

            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, command.PerDrawCbAddress);
            cmd.IASetVertexBuffers(0, command.VertexBufferView);
            cmd.IASetIndexBuffer(command.IndexBufferView);
            cmd.DrawIndexedInstanced(command.Draw.IndexCountPerInstance, 1, 0, 0, 0);
        }

        stats.ReferenceBlendedStaticServedDraws++;
    }

    /// <summary>
    ///     Where a stale draw's constants are written: its persistent block in this frame slot, in the form the
    ///     per-frame path takes its ring allocation, with the pipeline state kept for the draw.
    /// </summary>
    internal GpuRingBuffer12.RingAllocation BeginRewrite(int drawIndex, out ID3D12PipelineState pso)
    {
        pso = _psos[drawIndex]!;
        var blockOffset = (long)_passSlots[drawIndex] * BlockBytes;
        return new GpuRingBuffer12.RingAllocation(
            (IntPtr)((nint)_cpuBase + (nint)blockOffset), _gpuBase + (ulong)blockOffset, BlockBytes, 0);
    }

    /// <summary>Stores the command of a draw whose block the renderer has just written, and stamps the block.</summary>
    internal void EndRewrite(int drawIndex, in BlendedReferenceDraw draw)
    {
        var slot = _passSlots[drawIndex];
        _commands[slot] = new OpaqueIndirectCommand12
        {
            PerDrawCbAddress = _gpuBase + ((ulong)slot * BlockBytes),
            VertexBufferView = draw.Submesh.EffectiveVertexBufferView,
            IndexBufferView = draw.Submesh.EffectiveIndexBufferView,
            Draw = new OpaqueIndirectDrawIndexedArguments
            {
                IndexCountPerInstance = (uint)draw.Submesh.EffectiveIndexCount,
                InstanceCount = 1,
            },
        };
        _slots.SetStamp(_frameSlot, slot, _sequence);
        stats.ReferenceBlendedStaticRewrittenBlocks++;
    }

    /// <summary>
    ///     Gives every static-class draw of the published list its slot and material entry, in list order, and
    ///     frees the slots and entries that two assignments in a row did not acquire. Runs at the first pass
    ///     after a publication, so an abandoned build never touches the tables. A draw whose identity equals
    ///     the previously published set's draw at the walking cursor renews that draw's slot and material entry;
    ///     the lemma in the design notes (D14, section 2) says why they are still live with that identity. The
    ///     tables end as the plain lookup would leave them.
    /// </summary>
    private void AssignSlots(ReferenceBatchSet batch, ReferenceBatchSet? previous)
    {
        var started = Stopwatch.GetTimestamp();
        var count = batch.BlendedDraws.Count;
        batch.EnsureBlendedStaticCapacity(count);
        _slots.BeginAssignment();
        _materials.BeginAssignment();
        // A slot handed out by this assignment is below the high water before it plus the draws that can add one.
        batch.EnsureBlendedStaticIndexCapacity(_slots.HighWater + count);
        var hintable = previous is not null && !ReferenceEquals(previous, batch)
            && BlendedStaticConstantsPolicy.CanHintFrom(previous.BlendedStaticAssignedAt, _slots.Assignment,
                AssignmentsKept, _tableGeneration, previous.BlendedDraws.Count);
        var before = hintable
            ? new BlendedStaticPreviousAssignment(previous!.BlendedStaticSlots, previous.BlendedStaticMaterials,
                previous.BlendedStaticIndexBySlot, previous.BlendedDraws.Count)
            : BlendedStaticPreviousAssignment.None;
        // With no hint source the previous list is never read (its count is 0), so the batch's own list stands in.
        BlendedStaticAssignment.Run(_slots, _materials, new ReferenceBlendedStaticDraws(batch.BlendedDraws),
            batch.BlendedStaticSlots, batch.BlendedStaticMaterials, batch.BlendedStaticIndexBySlot,
            new ReferenceBlendedStaticDraws(hintable ? previous!.BlendedDraws : batch.BlendedDraws), in before,
            out var hinted, out var lookedUp);
        _slots.EndAssignment();
        _materials.EndAssignment();
        batch.BlendedStaticPublication = _publication;
        batch.BlendedStaticAssignedAt = new BlendedStaticAssignmentStamp(_slots.Assignment, _tableGeneration, count);
        if (_commands.Length < _slots.HighWater)
        {
            Array.Resize(ref _commands, Math.Max(_slots.HighWater, _commands.Length * 2));
        }

        stats.ReferenceBlendedStaticAssignmentMilliseconds += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        stats.ReferenceBlendedStaticHintedDraws += hinted;
        stats.ReferenceBlendedStaticLookedUpDraws += lookedUp;
    }

    /// <summary>
    ///     The fixed properties that make a draw's constants change from frame to frame. A function of the
    ///     submesh object, whose facts are init-only, and of <see cref="BlendedReferenceDraw.IsGrass" /> alone, so
    ///     a draw with the same submesh and grass flag as a draw assigned earlier has the same class.
    /// </summary>
    internal static bool IsStaticClass(in BlendedReferenceDraw draw)
    {
        var submesh = draw.Submesh;
        var facts = new BlendedStaticDrawFacts(
            IsBillboard: submesh.IsBillboard,
            HasRigidNodeAnimation: submesh.RigidNodeAnimation is not null,
            HasPhysicsLiteSway: submesh.PhysicsLiteSway is not null,
            HasMaterialAlphaController: submesh.MaterialAlphaController is not null,
            HasMaterialGlow: submesh.MaterialGlow is not null,
            IsGrass: draw.IsGrass,
            IsTallGrass: submesh.IsTallGrass,
            HasLiveParticles: submesh.LiveParticles is not null,
            HasParticleCenters: submesh.EffectiveParticleCenters is not null || submesh.ParticleCenters is not null,
            HasFlipbook: submesh.Flipbook is not null || submesh.FlipFrames is not null,
            IsLeafBillboard: submesh.IsLeafBillboard,
            SoftParticleEnabled: submesh.SoftParticle.Enabled,
            HasSkin: submesh.Skin is not null);
        return BlendedStaticConstantsPolicy.IsStaticClass(in facts);
    }

    // Rewrites only the three translation floats of every block this frame slot holds. Never reads the block.
    private unsafe void PatchOrigin(int frameSlot, IntPtr cpuBase, Vector3 origin)
    {
        var patches = 0;
        var highWater = _slots.HighWater;
        for (var slot = 0; slot < highWater; slot++)
        {
            if (!_slots.IsLive(slot) || _slots.Stamp(frameSlot, slot) == 0)
            {
                continue;
            }

            // The same Vector3 subtraction RefreshBlendedDrawList applies to draw.World.
            var translation = _slots.SourceTranslation(slot) - origin;
            var destination = (byte*)cpuBase + ((long)slot * BlockBytes) + TranslationOffset;
            *(Vector3*)destination = translation;
            patches++;
        }

        stats.ReferenceBlendedStaticOriginPatches += patches;
    }

    // Value equality, as RefreshBlendedDraws compares origins: an origin that changes only in the sign of a zero
    // is no change to it, and the blocks are not patched for it either. Until the next full refresh a block and
    // draw.World then agree; after it they can differ in the sign of a zero translation, which no shader sees.
    private static bool SameOrigin(Vector3 left, Vector3 right) => left == right;
}
#endif

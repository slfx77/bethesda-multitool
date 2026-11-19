#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.WorldData;
using Slfx77.Multitool.Core.Lifetime;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// Optional ordered transparent submission using the existing CBV/VB/IB/draw signature.
/// Each recorder slot owns at most 4 MiB of upload arguments, independently of the draw-CB ring.
/// </summary>
internal sealed unsafe class BlendedIndirectSubmission12(
    GpuDevice12 gpu,
    GpuCommandRecorder12 recorder,
    ID3D12CommandSignature signature,
    WorldRenderStats stats) : IDisposable
{
    private const int CommandCapacity = 65536;
    private const int SlotBytes = CommandCapacity * OpaqueIndirectCommand12.ByteStride;
    private readonly ID3D12Resource?[] _buffers = new ID3D12Resource?[GpuCommandRecorder12.FramesInFlight];
    private readonly IntPtr[] _pointers = new IntPtr[GpuCommandRecorder12.FramesInFlight];
    private readonly IDisposable?[] _footprints = new IDisposable?[GpuCommandRecorder12.FramesInFlight];
    private readonly OrderedIndirectRun<ID3D12PipelineState> _run = new(CommandCapacity);
    private OpaqueIndirectCommand12 _firstCommand;
    private bool _unavailable;
    private RetiredResourceDisposal? _retiredResources;

    /// <summary>
    /// Appends exactly the next draw, flushing an incompatible run first. False leaves that draw
    /// to the ordinary direct path; buffer failure or exhaustion never removes a drawable.
    /// </summary>
    internal bool TryAppend(
        ID3D12GraphicsCommandList cmd,
        ID3D12PipelineState pso,
        in OpaqueIndirectCommand12 command,
        ref ID3D12PipelineState? currentPso)
    {
        if (!TryPrepareRecording())
        {
            return false;
        }
        if (!_run.TryAppend(pso, out var index))
        {
            Flush(cmd, ref currentPso);
            if (!_run.TryAppend(pso, out index))
            {
                return false;
            }
        }
        if (_run.Count == 1)
        {
            _firstCommand = command;
        }
        var destination = (byte*)_pointers[recorder.FrameIndex] + index * OpaqueIndirectCommand12.ByteStride;
        *(OpaqueIndirectCommand12*)destination = command;
        return true;
    }

    /// <summary>Flushes before water, particles, incompatible state and pass exit; a singleton stays direct.</summary>
    internal void Flush(ID3D12GraphicsCommandList cmd, ref ID3D12PipelineState? currentPso)
    {
        if (_run.Count == 0)
        {
            return;
        }
        var pso = _run.State!;
        if (!ReferenceEquals(currentPso, pso))
        {
            cmd.SetPipelineState(pso);
            currentPso = pso;
        }
        if (_run.Count == 1)
        {
            cmd.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, _firstCommand.PerDrawCbAddress);
            cmd.IASetVertexBuffers(0, _firstCommand.VertexBufferView);
            cmd.IASetIndexBuffer(_firstCommand.IndexBufferView);
            var draw = _firstCommand.Draw;
            cmd.DrawIndexedInstanced(draw.IndexCountPerInstance, draw.InstanceCount,
                draw.StartIndexLocation, draw.BaseVertexLocation, draw.StartInstanceLocation);
        }
        else
        {
            cmd.ExecuteIndirect(signature, (uint)_run.Count, _buffers[recorder.FrameIndex]!,
                (ulong)_run.Start * OpaqueIndirectCommand12.ByteStride, null, 0);
            stats.ReferenceBlendedIndirectDraws += _run.Count;
            stats.ReferenceBlendedIndirectExecuteCalls++;
        }
        _run.CompleteRun();
    }

    /// <summary>Abandons only unrecorded pending draws when the enclosing pass exits exceptionally.</summary>
    internal void DiscardPending() => _run.CompleteRun();

    private bool TryPrepareRecording()
    {
        if (_unavailable || _retiredResources is not null || !recorder.IsRecording)
        {
            return false;
        }
        // BeginFrame waited for this exact slot before publishing the new recording generation.
        // Multiple transparent partitions in that generation append; they never reset each other.
        _run.BeginRecording(recorder.RecordingGeneration, recorder.FrameIndex);
        var slot = recorder.FrameIndex;
        if (_buffers[slot] is not null)
        {
            return true;
        }
        try
        {
            // Retain ownership before mapping so even partial initialization is retired normally.
            var buffer = gpu.Device.CreateCommittedResource<ID3D12Resource>(
                HeapProperties.UploadHeapProperties, HeapFlags.None,
                ResourceDescription.Buffer(SlotBytes), ResourceStates.GenericRead);
            _buffers[slot] = buffer;
            _footprints[slot] = GpuFixedFootprintTracker12.NonLocalInstance.Add(
                "blended-indirect-arguments", SlotBytes);
            void* pointer = null;
            buffer.Map(0, &pointer).CheckError();
            _pointers[slot] = (IntPtr)pointer;
            return true;
        }
        catch (Exception error) when (BlendedIndirectAllocationPolicy.CanFallback(error))
        {
            _unavailable = true;
            try
            {
                // No command has referenced this newly initialized slot. Release immediately;
                // a cleanup failure remains owned in the arrays and is retried during retirement.
                ReleaseSlot(slot);
                _footprints[slot]?.Dispose();
                _footprints[slot] = null;
            }
            catch (Exception cleanupFailure)
            {
                throw new AggregateException("Optional transparent upload cleanup failed.", error, cleanupFailure);
            }
            Core.Diagnostics.Logger.Instance.Warn(
                "ReferenceRenderer12: transparent indirect upload unavailable; retaining direct draws: {0}",
                error.Message);
            return false;
        }
    }

    /// <summary>The enclosing renderer establishes GPU retirement before disposal, as for its pipelines.</summary>
    public void Dispose()
    {
        if (_retiredResources is null)
        {
            _retiredResources = new RetiredResourceDisposal();
            for (var index = 0; index < _buffers.Length; index++)
            {
                var slot = index;
                _retiredResources.Add(() => ReleaseSlot(slot), "transparent indirect upload slot");
                _retiredResources.Add(_footprints[slot], "transparent indirect accounting", stage: 1);
            }
        }
        _retiredResources.Dispose();
    }

    private void ReleaseSlot(int slot)
    {
        if (_buffers[slot] is not { } buffer)
        {
            return;
        }
        if (_pointers[slot] != IntPtr.Zero)
        {
            buffer.Unmap(0);
            _pointers[slot] = IntPtr.Zero;
        }
        buffer.Dispose();
        _buffers[slot] = null;
    }
}
#endif

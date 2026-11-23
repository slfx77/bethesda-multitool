#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     One-shot readback of the World tab's swap-chain back buffer: the profiler's live-frame pixel instrument
///     (BethesdaRendererProfiler <c>--profile-end-backbuffer</c>). A host arms a request; the next live frame records
///     a copy of its back buffer after the last draw into it (the tonemap and every LDR overlay) and before Present,
///     so the bytes are exactly the image the panel presents. A worker then waits for that frame's fence and unpacks
///     the rows.
///     <para>
///         Ownership follows the native viewer capture (<c>BethesdaSceneViewerControl.Capture.cs</c>): the request
///         holds its own AddRef'd fence and readback references, and the open frame's recorder holds a second readback
///         reference until that submission retires. Abandoning the request with a failed frame therefore never
///         releases a buffer the GPU may still write. The readback lives in a READBACK heap: no descriptor, no ring
///         allocation and no shader-visible slot is consumed.
///     </para>
///     <para>
///         <see cref="TryRecordCopy" />, <see cref="Submit" />, <see cref="Abandon" /> and <see cref="TryCancel" />
///         run on the recorder's thread (the UI thread). The worker that <see cref="Submit" /> starts touches nothing
///         but this object, and waits without pumping messages (<see cref="D3D12FenceWaiter" />).
///     </para>
/// </summary>
internal sealed class GpuBackBufferReadback12 : IDisposable
{
    private const int BytesPerPixel = 4;

    private readonly TaskCompletionSource<GpuBackBufferReadbackResult> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private IReadOnlyDictionary<string, object?>? _annotations;
    private int _disposed;
    private ID3D12Fence? _fence;
    private PlacedSubresourceFootPrint _footprint;
    private long _frameNumber;
    private int _height;
    private ID3D12Resource? _readback;
    private ID3D12Resource? _unsubmittedFrameReference;
    private bool _submitted;
    private int _width;

    /// <summary>Completes after the worker's native-release attempt, preserving failure; faulted requests still require disposal.</summary>
    internal Task<GpuBackBufferReadbackResult> Completion => _completion.Task;

    /// <summary>True once a frame holds GPU work for this request (its copy has been recorded into that frame).</summary>
    internal bool IsRecorded { get; private set; }

    /// <summary>
    ///     Allocates the readback, then records RENDER_TARGET to COPY_SOURCE, the copy, and COPY_SOURCE to PRESENT for
    ///     <paramref name="backBuffer" />. Call exactly where <c>GpuSwapChainSurface12.FinishBackBuffer</c> would run.
    ///     True: the back buffer is already in PRESENT and the caller must not finish it again. False: the readback
    ///     could not be allocated, <see cref="Completion" /> has faulted, nothing was recorded, and the caller finishes
    ///     the frame as usual.
    /// </summary>
    /// <param name="recorder">The live frame's recorder, with the frame open.</param>
    /// <param name="device">The device the swap chain belongs to.</param>
    /// <param name="frameFence">The recorder's frame fence; the request keeps its own reference.</param>
    /// <param name="backBuffer">The current back buffer, in RENDER_TARGET after every draw into it.</param>
    /// <param name="width">Back-buffer width in physical pixels.</param>
    /// <param name="height">Back-buffer height in physical pixels.</param>
    /// <param name="frameNumber">The host's number for this frame, returned with the pixels.</param>
    /// <param name="annotations">Host facts about this frame, returned with the pixels; may be null.</param>
    internal bool TryRecordCopy(
        GpuCommandRecorder12 recorder,
        ID3D12Device device,
        ID3D12Fence frameFence,
        ID3D12Resource backBuffer,
        uint width,
        uint height,
        long frameNumber,
        IReadOnlyDictionary<string, object?>? annotations)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(frameFence);
        ArgumentNullException.ThrowIfNull(backBuffer);
        if (IsRecorded || Volatile.Read(ref _disposed) != 0)
        {
            throw new InvalidOperationException("A back-buffer readback records into exactly one live frame.");
        }

        if (!TryAllocate(recorder, device, frameFence, width, height))
        {
            return false;
        }

        _frameNumber = frameNumber;
        _annotations = annotations;
        IsRecorded = true;

        // The copy only READS the back buffer; the presented image is unchanged. The final barrier supplies the
        // PRESENT state FinishBackBuffer would have, so the frame's remaining commands are identical.
        var commandList = recorder.CommandList;
        commandList.ResourceBarrierTransition(backBuffer, ResourceStates.RenderTarget, ResourceStates.CopySource);
        commandList.CopyTextureRegion(
            new TextureCopyLocation(_readback!, _footprint), 0, 0, 0, new TextureCopyLocation(backBuffer));
        commandList.ResourceBarrierTransition(backBuffer, ResourceStates.CopySource, ResourceStates.Present);
        return true;
    }

    /// <summary>
    ///     Hands the recorded request to a worker once its frame was submitted with <paramref name="fenceValue" />.
    ///     The worker waits for the fence without pumping messages, unpacks the rows and completes
    ///     <see cref="Completion" />; the UI thread never waits on the GPU here.
    /// </summary>
    internal void Submit(ulong fenceValue)
    {
        if (!IsRecorded || _submitted)
        {
            throw new InvalidOperationException("Only a recorded, unsubmitted back-buffer readback can be submitted.");
        }

        _submitted = true;
        _ = Task.Run(() => CompleteAfterFence(fenceValue));
    }

    /// <summary>
    ///     Fails a recorded request whose frame did not submit (the frame body threw after <see cref="TryRecordCopy" />)
    ///     and releases this request's references. The abandoned recording keeps its own buffer reference until it
    ///     retires, so nothing the GPU may still write is released here.
    /// </summary>
    internal void Abandon(Exception reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (_submitted)
        {
            return;
        }

        CompleteAfterRelease(failure: new InvalidOperationException(
            "The live frame that recorded the back-buffer copy failed before it was submitted.", reason));
    }

    /// <summary>Cancels a request no frame has recorded yet. False once a frame holds its GPU work.</summary>
    internal bool TryCancel()
    {
        if (IsRecorded)
        {
            return false;
        }

        CompleteAfterRelease(canceled: true);
        return true;
    }

    /// <summary>Releases this request's references and faults <see cref="Completion" /> if it never completed.</summary>
    public void Dispose()
    {
        var releaseFailure = CompleteAfterRelease(failure: new ObjectDisposedException(nameof(GpuBackBufferReadback12)));
        if (releaseFailure is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(releaseFailure).Throw();
        }
    }

    /// <summary>Releases native references before publishing any completion, preserving both failure causes.</summary>
    private Exception? CompleteAfterRelease(GpuBackBufferReadbackResult? result = null,
        Exception? failure = null, bool canceled = false)
    {
        Exception? releaseFailure = null;
        try
        {
            ReleaseNativeReferences();
        }
        catch (Exception exception)
        {
            releaseFailure = exception;
            failure = failure is null ? exception : new AggregateException(failure, exception);
        }

        if (failure is not null)
        {
            _completion.TrySetException(failure);
        }
        else if (canceled)
        {
            _completion.TrySetCanceled();
        }
        else
        {
            _completion.TrySetResult(result!);
        }
        return releaseFailure;
    }

    private void ReleaseNativeReferences()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        List<Exception> failures = [];
        try { _unsubmittedFrameReference?.Dispose(); _unsubmittedFrameReference = null; }
        catch (Exception exception) { failures.Add(exception); }
        try { _readback?.Dispose(); _readback = null; }
        catch (Exception exception) { failures.Add(exception); }
        try { _fence?.Dispose(); _fence = null; }
        catch (Exception exception) { failures.Add(exception); }
        if (failures.Count > 0)
        {
            Volatile.Write(ref _disposed, 0);
            throw new AggregateException("Back-buffer readback release failed.", failures);
        }
    }

    private bool TryAllocate(
        GpuCommandRecorder12 recorder,
        ID3D12Device device,
        ID3D12Fence frameFence,
        uint width,
        uint height)
    {
        ID3D12Resource? readback = null;
        ID3D12Resource? frameReference = null;
        ID3D12Fence? fence = null;
        try
        {
            var footprints = new PlacedSubresourceFootPrint[1];
            var rowCounts = new uint[1];
            var rowSizes = new ulong[1];
            device.GetCopyableFootprints(
                ResourceDescription.Texture2D(GpuSwapChainSurface12.BackBufferFormat, width, height, 1, 1),
                0, 1, 0, footprints, rowCounts, rowSizes, out var readbackBytes);
            readback = device.CreateCommittedResource<ID3D12Resource>(
                HeapProperties.ReadbackHeapProperties,
                HeapFlags.None,
                ResourceDescription.Buffer(readbackBytes),
                ResourceStates.CopyDest);
            readback.Name = "World View Back-Buffer Readback (profiler)";
            fence = frameFence.QueryInterface<ID3D12Fence>();

            // The open frame keeps its own reference until its submission retires, so a frame that fails after this
            // point, even one whose command list may have reached the queue, lets the request drop its references.
            frameReference = readback.QueryInterface<ID3D12Resource>();
            recorder.EnqueueDisposeAfterCurrentFrame(frameReference);
            frameReference = null;

            _width = checked((int)width);
            _height = checked((int)height);
            _footprint = footprints[0];
            _readback = readback;
            _fence = fence;
            return true;
        }
        catch (Exception ex)
        {
            // Failed transfer to the recorder leaves its extra AddRef owned here too. Every reference remains
            // reachable on this request if the common completion path cannot release it on the first attempt.
            _unsubmittedFrameReference = frameReference;
            _readback = readback;
            _fence = fence;
            CompleteAfterRelease(failure: ex);
            return false;
        }
    }

    private void CompleteAfterFence(ulong fenceValue)
    {
        GpuBackBufferReadbackResult? result = null;
        Exception? failure = null;
        try
        {
            using var waitEvent = new AutoResetEvent(false);
            D3D12FenceWaiter.WaitForFence(
                _fence ?? throw new InvalidOperationException("The back-buffer readback has no fence."),
                fenceValue,
                waitEvent);
            result = new GpuBackBufferReadbackResult(
                ReadPixels(), _width, _height, _frameNumber, fenceValue, _annotations);
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            CompleteAfterRelease(result, failure);
        }
    }

    private byte[] ReadPixels()
    {
        var readback = _readback ??
                       throw new InvalidOperationException("The back-buffer readback has no buffer.");
        var rowBytes = checked(_width * BytesPerPixel);
        var rowPitch = checked((int)_footprint.Footprint.RowPitch);
        var mappedBytes = checked(((_height - 1) * rowPitch) + rowBytes);
        var mapped = readback.Map<byte>(0, mappedBytes);
        try
        {
            return ReadbackRowPacker.Pack(mapped, rowBytes, rowPitch, _height);
        }
        finally
        {
            readback.Unmap(0);
        }
    }
}
#endif

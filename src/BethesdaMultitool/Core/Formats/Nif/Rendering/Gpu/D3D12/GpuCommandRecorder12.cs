using Slfx77.Multitool.Core.Lifetime;
using System.Diagnostics;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     v3 Pass 4 — D3D12 per-frame command list + allocator pool + fence-based CPU↔GPU sync.
///     The D3D12 analog of D3D11's immediate context — but the command-list reset cadence is
///     CPU-controlled, so we maintain N <see cref="ID3D12CommandAllocator" />s (one per
///     frame-in-flight slot) plus a single reusable command list.
///     <para>
///         Frame loop:
///     </para>
///     <code>
///         recorder.BeginFrame();         // WaitForFence + Reset(allocator) + Reset(commandList)
///         // ... record draw calls via recorder.CommandList ...
///         recorder.EndFrame();           // Close + ExecuteCommandList + Signal(fence) + advance frame
///     </code>
///     <para>
///         <see cref="FrameIndex" /> rotates 0..<see cref="FramesInFlight" />-1 each frame.
///         Resources keyed on frame index (ring buffer, descriptor heap allocator) MUST use
///         that index so the GPU isn't reading slot N's data while the CPU writes slot N+1.
///     </para>
/// </summary>
internal sealed class GpuCommandRecorder12 : IDisposable
{
    /// <summary>
    ///     Two frames in flight matches the swap-chain back-buffer count. Three would allow
    ///     more CPU/GPU overlap at the cost of additional per-slot upload and descriptor storage.
    /// </summary>
    public const int FramesInFlight = 2;

    private readonly ID3D12CommandAllocator[] _allocators = new ID3D12CommandAllocator[FramesInFlight];
    // Registration counts, not byte budgets; one disposable upload bundle consumes one slot.
    // Rejected transfers stay caller-owned, so bounded bookkeeping cannot orphan a GPU resource.
    private readonly SubmissionResourceRetirement _submissionResources = new(65_536);
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
    private readonly AutoResetEvent _fenceEvent = new(false);
    private readonly ulong[] _frameFenceValues = new ulong[FramesInFlight];

    private readonly GpuDevice12 _gpu;
    private bool _disposed;
    private RetiredResourceDisposal? _retiredResources;

    // True once this frame slot's wait counters have been reset, so a wait split across
    // WaitForFrameSlot + BeginFrame reports one total rather than only the second half.
    private bool _fenceWaitAccumulating;
    private bool _frameOpen;
    private ulong _nextFenceValue = 1;
    private bool _submissionPoisoned;
    private bool _lifetimeCallbackActive;

    /// <summary>Creates native frame allocators and Shared retirement ownership on the current thread.</summary>
    /// <param name="gpu">Borrowed device and direct queue retained by the enclosing graphics context.</param>
    public GpuCommandRecorder12(GpuDevice12 gpu)
    {
        _gpu = gpu;
        for (var i = 0; i < FramesInFlight; i++)
        {
            _allocators[i] = gpu.Device.CreateCommandAllocator<ID3D12CommandAllocator>(CommandListType.Direct);
        }

        // Command lists are born in the Open state; Close immediately so BeginFrame can Reset.
        CommandList = gpu.Device.CreateCommandList<ID3D12GraphicsCommandList>(
            0,
            CommandListType.Direct,
            _allocators[0]);
        CommandList.Close();
    }

    /// <summary>
    ///     The current frame's command list. Begin/end the frame via the recorder; the
    ///     list itself is exposed for renderers to record commands into.
    /// </summary>
    public ID3D12GraphicsCommandList CommandList { get; }

    /// <summary>
    ///     0..<see cref="FramesInFlight" />-1 — frame-keyed accumulators (ring buffer
    ///     offset, descriptor heap slot, etc.) index off this.
    /// </summary>
    public int FrameIndex { get; private set; }

    /// <summary>Gets whether the current list can accept commands and retirement ownership.</summary>
    internal bool IsRecording { get { VerifyAccess(); return _frameOpen && !_disposed; } }

    /// <summary>Gets the non-repeating identity of the most recently opened recording, independent of frame slots.</summary>
    internal ulong RecordingGeneration { get; private set; }

    /// <summary>
    ///     True when the most recent <see cref="BeginFrame" /> blocked on the GPU fence
    ///     because the CPU was ahead of the GPU. This exposes pressure on the configured
    ///     <see cref="FramesInFlight" /> allocation slots.
    /// </summary>
    public bool LastFrameWaitedOnFence { get; private set; }

    /// <summary>
    ///     Milliseconds the most recent <see cref="BeginFrame" /> spent blocked on the fence
    ///     (0 when it did not wait). Surfaced so the bump decision is measured, not guessed.
    /// </summary>
    public double LastFrameFenceWaitMilliseconds { get; private set; }

    /// <summary>Fence value signaled by the most recent <see cref="EndFrame" /> submission.</summary>
    public ulong LastSubmittedFenceValue { get; private set; }

    /// <summary>Proves GPU retirement, then releases retained children before native recording resources.</summary>
    /// <exception cref="AggregateException">One or more releases remain owned for an explicit retry.</exception>
    public void Dispose()
    {
        DisposeCore(true);
    }

    /// <summary>
    ///     Releases recorder-owned objects after the enclosing owner proved queue retirement or
    ///     actual device removal. This avoids a second queue signal during terminal-device teardown
    ///     while preserving <see cref="Dispose()" /> as the standalone retirement API.
    /// </summary>
    internal void DisposeAfterGpuIdleAttempt()
    {
        DisposeCore(false);
    }

    /// <summary>Retires recorder ownership after proven queue completion or actual device removal.</summary>
    /// <param name="waitForGpuIdle">False only when the enclosing graphics owner already proved retirement.</param>
    private void DisposeCore(bool waitForGpuIdle)
    {
        VerifyAccess();
        if (_retiredResources is null)
        {
            if (waitForGpuIdle)
            {
                try { WaitForGpuIdle(); }
                catch
                {
                    if (!_gpu.TryForceDeviceRemoval("command-recorder-teardown")) { throw; }
                }
            }
            var retired = new RetiredResourceDisposal();
            retired.Add(() => { if (_frameOpen) { AbortFrame(); } }, "abandoned frame");
            // RetireAllFenceResources retains failed resources and is safe after the proof above.
            retired.Add(() => RetireAllFenceResources(), "fence-owned resources");
            retired.Add(CommandList, "command list", 1);
            foreach (var allocator in _allocators) { retired.Add(allocator, "command allocator", 1); }
            retired.Add(_fenceEvent, "fence event", 1);
            _retiredResources = retired;
        }
        _disposed = true;
        _retiredResources.Dispose();
    }

    /// <summary>
    ///     Defers disposal of a short-lived resource used by the currently open command list
    ///     until the fence value signaled for that submission has completed. Upload staging
    ///     resources should use this instead of a frame-count hold so they are released as
    ///     soon as the GPU is actually done with the copy.
    /// </summary>
    /// <param name="resource">Owned input whose transfer occurs only after registration succeeds.</param>
    /// <exception cref="InvalidOperationException">The caller thread, callback phase or bounded capacity rejects registration.</exception>
    public void EnqueueDisposeAfterCurrentFrame(IDisposable resource)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(resource);
        if (_disposed)
        {
            resource.Dispose();
            return;
        }

        if (!_frameOpen)
        {
            resource.Dispose();
            return;
        }

        _submissionResources.Retain(resource, "current-frame GPU resource");
    }

    /// <summary>
    ///     Enlists a transaction participant in the currently open command list. A participant is
    ///     notified exactly once when that list is submitted, possibly submitted, or abandoned, and
    ///     duplicate enlistment of the same instance in one frame is ignored. This is the commit
    ///     boundary for CPU cache state whose backing data exists only as commands in the open list.
    /// </summary>
    /// <param name="participant">Borrowed identity notified once for this recording; no resource ownership transfers.</param>
    /// <exception cref="InvalidOperationException">No recording is active, access is invalid, or the participant budget is exhausted.</exception>
    public void EnlistCurrentFrame(ISubmissionParticipant participant)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        _submissionResources.Enlist(participant);
    }

    /// <summary>
    ///     Blocks until the GPU has finished with this frame slot, WITHOUT touching any D3D12 state.
    ///     <para>
    ///         Exists so the host can pay the wait BEFORE it samples input and integrates the camera.
    ///         The wait is the dominant term in a GPU-bound frame (measured at 46 ms of a 70 ms frame),
    ///         and anything sampled ahead of it is already that stale by the time recording starts —
    ///         which reads as the camera lagging the mouse. Waiting first makes the pose as fresh as
    ///         the frame can possibly deliver. Idempotent: <see cref="BeginFrame" /> re-checks the
    ///         fence and finds it already satisfied.
    ///     </para>
    /// </summary>
    public void WaitForFrameSlot()
    {
        ThrowIfSubmissionPoisoned();
        if (_frameOpen)
        {
            return;
        }

        WaitForFrameSlotFence();
    }

    /// <summary>
    ///     Blocks until the GPU is done with this frame slot's resources, then resets the
    ///     allocator and command list ready for fresh recording. Call once at the top of
    ///     every frame before any other D3D12 work.
    /// </summary>
    public void BeginFrame()
    {
        ThrowIfSubmissionPoisoned();
        if (_frameOpen) { throw new InvalidOperationException("BeginFrame called twice without EndFrame."); }
        if (RecordingGeneration == ulong.MaxValue)
            throw new InvalidOperationException("Command recording identities are exhausted.");

        WaitForFrameSlotFence();
        RetireCompletedFenceResources();
        _allocators[FrameIndex].Reset();
        CommandList.Reset(_allocators[FrameIndex], null);
        _submissionResources.BeginRecording();
        RecordingGeneration++;
        _frameOpen = true;
    }

    /// <summary>
    ///     The fence wait itself. Accumulates into <see cref="LastFrameFenceWaitMilliseconds" /> so the
    ///     reported figure stays whole no matter how the wait is split between
    ///     <see cref="WaitForFrameSlot" /> and <see cref="BeginFrame" />; the pair is reset by whichever
    ///     runs first for this frame slot.
    /// </summary>
    private void WaitForFrameSlotFence()
    {
        if (!_fenceWaitAccumulating)
        {
            LastFrameWaitedOnFence = false;
            LastFrameFenceWaitMilliseconds = 0;
            _fenceWaitAccumulating = true;
        }

        var waitFor = _frameFenceValues[FrameIndex];
        if (waitFor > 0 && _gpu.FrameFence.CompletedValue < waitFor)
        {
            var waitStarted = Stopwatch.GetTimestamp();
            D3D12FenceWaiter.WaitForFence(_gpu.FrameFence, waitFor, _fenceEvent);
            LastFrameWaitedOnFence = true;
            LastFrameFenceWaitMilliseconds += Stopwatch.GetElapsedTime(waitStarted).TotalMilliseconds;
        }
    }

    /// <summary>
    ///     Closes and discards the currently recorded command list without submitting it. This is the
    ///     recovery path for a CPU-side recording failure: because none of the recorded barriers or
    ///     draws reach the queue, GPU resources retain the states established by the preceding
    ///     successfully submitted frame. The frame slot still advances so the next BeginFrame waits
    ///     the other slot's prior fence; this preserves the frame-count deletion queue's safety proof.
    /// </summary>
    /// <remarks>
    ///     Call only before <see cref="EndFrame" /> starts submission. Resources whose disposal was
    ///     tied to the abandoned list are released immediately because the GPU can never reference
    ///     them.
    /// </remarks>
    /// <returns>True when an open frame was abandoned; false when no frame was open.</returns>
    public bool AbortFrame()
    {
        VerifyAccess();
        if (!_frameOpen) { return false; }
        try
        {
            CommandList.Close();
        }
        finally
        {
            try
            {
                ReportOutcomeNoThrow(SubmissionOutcome.DefinitelyAbandoned);
                ReleaseAbandonedResourcesNoThrow();
            }
            finally { AdvanceFrame(); }
        }
        return true;
    }

    /// <summary>
    ///     Closes the command list, submits it to the device's direct queue, signals the
    ///     frame fence so <see cref="BeginFrame" /> on this slot N frames hence can detect
    ///     completion, then rotates <see cref="FrameIndex" /> to the next slot.
    /// </summary>
    public void EndFrame()
    {
        EndFrameWithOutcome().ThrowIfFailed();
    }

    /// <summary>
    ///     Ends a frame while preserving whether the command list may already be executing when a
    ///     queue signal fails. The optional lifetime is transferred to the recorder only in that
    ///     unfenced case; on success or a pre-execute failure it remains caller-owned.
    /// </summary>
    /// <param name="retainIfUnfenced">Optional capture or staging owner borrowed until uncertain execution requires retention.</param>
    /// <returns>Actual native outcome, retaining the original submission error for the caller.</returns>
    internal GpuCommandSubmissionOutcome12 EndFrameWithOutcome(IDisposable? retainIfUnfenced = null)
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_frameOpen) { throw new InvalidOperationException("EndFrame called without BeginFrame."); }

        GpuConditionalSubmissionLifetime12? conditionalLifetime = null;
        ulong signalValue;
        try
        {
            signalValue = ReserveSignalValue();
            CommandList.Close();
            if (retainIfUnfenced is not null)
            {
                // Admit bookkeeping before Execute. The caller still owns this borrowed lifetime
                // unless a later native call leaves execution uncertain.
                conditionalLifetime = new GpuConditionalSubmissionLifetime12(retainIfUnfenced);
                _submissionResources.Retain(conditionalLifetime, "conditional unfenced lifetime");
            }
            _submissionResources.MarkSubmissionPossible();
        }
        catch (Exception error)
        {
            return FinalizeFailedSubmission(error, false, conditionalLifetime);
        }

        try
        {
            _gpu.DirectQueue.ExecuteCommandList(CommandList);
        }
        catch (Exception error)
        {
            // Execute has no HRESULT. A projection failure cannot prove that the queue saw nothing.
            return FinalizeFailedSubmission(error, true, conditionalLifetime);
        }

        try
        {
            _gpu.DirectQueue.Signal(_gpu.FrameFence, signalValue).CheckError();
        }
        catch (Exception error)
        {
            return FinalizeFailedSubmission(error, true, conditionalLifetime);
        }

        conditionalLifetime?.KeepCallerOwnership();
        _frameFenceValues[FrameIndex] = signalValue;
        LastSubmittedFenceValue = signalValue;
        try
        {
            // Water participants read LastSubmittedFenceValue, so publication remains after Signal.
            ReportOutcomeNoThrow(SubmissionOutcome.Submitted);
            _submissionResources.AssociateUnfenced(signalValue);
        }
        finally { AdvanceFrame(); }
        return GpuCommandSubmissionOutcome12.Success(signalValue);
    }

    /// <summary>
    ///     Blocks until all queued GPU work completes. Required before destroying resources
    ///     the GPU may still reference (swap-chain resize, app shutdown, backend switch).
    /// </summary>
    public void WaitForGpuIdle()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        var signalValue = ReserveSignalValue();
        _gpu.DirectQueue.Signal(_gpu.FrameFence, signalValue).CheckError();
        D3D12FenceWaiter.WaitForFence(_gpu.FrameFence, signalValue, _fenceEvent);
        var completed = _gpu.FrameFence.CompletedValue;
        if (completed == ulong.MaxValue || completed < signalValue)
        {
            throw new InvalidOperationException("The direct queue did not establish ordinary completion for the requested fence.");
        }
        Array.Clear(_frameFenceValues);
        _submissionResources.AssociateUnfenced(signalValue);
        RetireResourcesAfterProvenIdle(completed);
    }

    /// <summary>Contains child cleanup errors after proven idle so callers do not mistake them for fence failure.</summary>
    /// <param name="completed">Actual fence value observed after the successful idle signal.</param>
    /// <remarks>Every failed action remains owned; actual recorder disposal reports any unfinished release.</remarks>
    private void RetireResourcesAfterProvenIdle(ulong completed)
    {
        // A not-yet-submitted open list remains active until its explicit submit or abort.
        try { ReleaseCompletedResources(completed); }
        catch (Exception exception)
        {
            try { Debug.WriteLine($"GpuCommandRecorder12: proven-idle retirement remains pending: {exception}"); }
#pragma warning disable RCS1075 // Diagnostic sinks cannot invalidate established ownership or GPU retirement proof.
            catch (Exception) { /* Diagnostics cannot invalidate an already-established GPU fence. */ }
#pragma warning restore RCS1075
        }
    }

    /// <summary>Releases only abandoned resources and submissions covered by the observed native fence.</summary>
    private void RetireCompletedFenceResources() => ReleaseCompletedResources(_gpu.FrameFence.CompletedValue);

    /// <summary>Runs release callbacks without allowing them to reenter native recorder operations.</summary>
    /// <param name="completed">Observed queue completion value, or zero for definitely abandoned resources.</param>
    private void ReleaseCompletedResources(ulong completed)
    {
        _lifetimeCallbackActive = true;
        try { _submissionResources.ReleaseCompleted(completed); }
        finally { _lifetimeCallbackActive = false; }
    }

    /// <summary>Releases retained resources after the caller has proved queue idle or terminal device retirement.</summary>
    private void RetireAllFenceResources()
    {
        _lifetimeCallbackActive = true;
        try { _submissionResources.ReleaseAllAfterRetirement(); }
        finally { _lifetimeCallbackActive = false; }
    }

    /// <summary>Preserves uncertain ownership and poisoning while closing the failed frame exactly once.</summary>
    /// <param name="error">Original native or pre-submission admission failure.</param>
    /// <param name="commandListMayHaveReachedQueue">True only after the possible-execution boundary.</param>
    /// <param name="conditionalLifetime">Already registered holder that takes ownership only for uncertainty.</param>
    /// <returns>The existing caller-visible submission outcome.</returns>
    private GpuCommandSubmissionOutcome12 FinalizeFailedSubmission(
        Exception error, bool commandListMayHaveReachedQueue,
        GpuConditionalSubmissionLifetime12? conditionalLifetime)
    {
        try
        {
            if (commandListMayHaveReachedQueue)
            {
                conditionalLifetime?.TakeOwnership();
                ReportOutcomeNoThrow(SubmissionOutcome.SubmissionUncertain);
            }
            else
            {
                conditionalLifetime?.KeepCallerOwnership();
                ReportOutcomeNoThrow(SubmissionOutcome.DefinitelyAbandoned);
                ReleaseAbandonedResourcesNoThrow();
            }
        }
        finally
        {
            _submissionPoisoned = true;
            AdvanceFrame();
        }
        return GpuCommandSubmissionOutcome12.Failure(commandListMayHaveReachedQueue, error);
    }

    /// <summary>Rejects stopped, foreign-thread and failed-submission recording before native reset.</summary>
    private void ThrowIfSubmissionPoisoned()
    {
        VerifyAccess();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_submissionPoisoned)
        {
            throw new InvalidOperationException(
                "The D3D12 command recorder cannot begin another frame after an unfenced or failed submission.");
        }
    }

    /// <summary>Reports one Shared outcome while retaining the legacy no-throw participant boundary.</summary>
    /// <param name="outcome">Submission classification established by the native recorder.</param>
    private void ReportOutcomeNoThrow(SubmissionOutcome outcome)
    {
        _lifetimeCallbackActive = true;
        try
        {
            if (outcome == SubmissionOutcome.DefinitelyAbandoned) { _submissionResources.AbandonRecording(); }
            else { _submissionResources.ReportSubmission(outcome); }
        }
        catch (AggregateException error)
        {
            WriteLifetimeDiagnostic("submission participant notification", error);
        }
        finally { _lifetimeCallbackActive = false; }
    }

    /// <summary>Attempts abandoned releases immediately and retains failures for the next safe release pass.</summary>
    private void ReleaseAbandonedResourcesNoThrow()
    {
        try { ReleaseCompletedResources(0); }
        catch (AggregateException error) { WriteLifetimeDiagnostic("abandoned recording retirement", error); }
    }

    /// <summary>Contains diagnostic sink failures so proven submission and retirement state cannot be reversed.</summary>
    /// <param name="operation">Ownership operation whose remaining error is diagnostic.</param>
    /// <param name="error">Failure retained or independently reported by the Shared owner.</param>
    private static void WriteLifetimeDiagnostic(string operation, Exception error)
    {
        try { Debug.WriteLine($"GpuCommandRecorder12: {operation}: {error}"); }
#pragma warning disable RCS1075 // Diagnostic sinks cannot change established submission or retirement state.
        catch (Exception) { /* Preserve the already-established native outcome. */ }
#pragma warning restore RCS1075
    }

    /// <summary>Reserves an ordinary monotonic fence value before any possible queue execution.</summary>
    /// <returns>A nonzero value distinct from the device-removal sentinel.</returns>
    /// <exception cref="InvalidOperationException">The recorder has exhausted ordinary fence values.</exception>
    private ulong ReserveSignalValue()
    {
        if (_nextFenceValue == ulong.MaxValue)
        {
            throw new InvalidOperationException("The D3D12 recorder has exhausted ordinary fence values.");
        }
        return _nextFenceValue++;
    }

    /// <summary>Closes the current frame and rotates its fence-protected allocation slot.</summary>
    private void AdvanceFrame()
    {
        FrameIndex = (FrameIndex + 1) % FramesInFlight;
        _frameOpen = false;
        _fenceWaitAccumulating = false;
    }

    /// <summary>Rejects foreign-thread access and reentrant native operations from lifetime callbacks.</summary>
    private void VerifyAccess()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            throw new InvalidOperationException("D3D12 command recording belongs to its creating thread.");
        }
        if (_lifetimeCallbackActive)
        {
            throw new InvalidOperationException("D3D12 lifetime callbacks cannot reenter the native recorder.");
        }
    }
}

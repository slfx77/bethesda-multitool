// SPDX-License-Identifier: 0BSD

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Orchestration;
using Slfx77.Multitool.Media.Processes;

namespace BethesdaMultitool;

/// <summary>
///     Prepares, once per GUI process and on one background thread, what the first native viewer of any
///     tab otherwise builds on the UI thread: the shipped DXBC pack, the process-wide viewer device, and the
///     driver's copy of the window-independent pipelines. The first
///     <see cref="BethesdaSceneViewerGraphicsContext12.TryAcquire" /> adopts the device, so the process still has one
///     viewer device; whatever goes wrong leaves one log line and the unchanged on-demand path.
/// </summary>
/// <remarks>
///     <para>
///         Only the main window starts it. Profilers, the CLI and captures never do, and
///         <see cref="BethesdaSceneViewerGraphicsContext12.CreateIndependent" /> never adopts, so their devices,
///         shaders and timings are unchanged. The device comes from
///         <see cref="BethesdaSceneViewerGraphicsContext12.CreateSharedDevice" />, the method the on-demand path calls,
///         so an adopted device has the same adapter, debug layer and MSAA count, and every picture is unchanged.
///     </para>
///     <para>
///         Thread safety. The warm thread publishes the device through <see cref="BethesdaViewerWarmupSlot{T}" />;
///         its compare-exchange gives the device to exactly one owner: the first acquisition, the window close, the
///         removal callback, or the warm thread itself when the slot closed first. The acquisition claims it before
///         taking SharedGate, so SharedGate is never held while it waits; SharedGate then publishes one context, and
///         an acquisition that loses that race releases its device. A viewer that arrives while the thread still runs
///         stops the remaining pipeline steps and waits without pumping for at most
///         <see cref="ViewerWaitLimit" />; after that it closes the slot and creates its own device as before.
///     </para>
///     <para>
///         While parked, the device is watched by <see cref="BethesdaViewerParkedDeviceWatch" /> (its own fence and
///         event, armed before publishing), so a removed device is released at once instead of pinning the removed
///         adapter for other GPU users until a viewer opens. The watch is owned with the device: whoever owns the
///         device disposes the watch before handing the device on or releasing it.
///     </para>
///     <para>
///         Not a disk cache: the pack is the shipped file read as before, and everything else lives in RAM and VRAM
///         of this process, or in the display driver's own pipeline cache, which the viewer fills either way.
///     </para>
/// </remarks>
internal static class BethesdaViewerGraphicsWarmup
{
    /// <summary>
    ///     Commit headroom (current commit limit minus commitment, so paging space counts) required before the device
    ///     is made. Estimated, not measured: the device, queue and driver take about 50-250 MB, the throwaway
    ///     pipelines are transient; the rest is room left for the work the user starts.
    /// </summary>
    private const long RequiredCommitHeadroomBytes = 1L << 30;

    private const double BytesPerMegabyte = 1024d * 1024d;

    /// <summary>Longest a first viewer waits for a running warm thread: one cold device and pipeline step.</summary>
    private static readonly TimeSpan ViewerWaitLimit = TimeSpan.FromSeconds(2);

    /// <summary>Longest the closing window waits for the warm thread to stop and release its device.</summary>
    private static readonly TimeSpan ShutdownWaitLimit = TimeSpan.FromSeconds(2);

    private static readonly Logger Log = Logger.Instance;
    private static readonly BethesdaViewerWarmupSlot<GpuDevice12> Slot = new();

    /// <summary>Stops the remaining pipeline steps: set by a waiting viewer and by the closing window.</summary>
    private static readonly CancellationTokenSource StopPipelines = new();

    /// <summary>Completes when the warm thread has finished, or when it could not be started.</summary>
    private static readonly TaskCompletionSource Finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Thread? _thread;

    /// <summary>
    ///     The removal watch of the device the warm thread made; armed before publishing and owned with the device, so
    ///     whoever owns the device disposes it first. Null when none is armed or it was disposed.
    /// </summary>
    private static BethesdaViewerParkedDeviceWatch? _parkedWatch;

    /// <summary>
    ///     Starts the warm thread. Called once, on the UI thread, by the main window's constructor; later calls and
    ///     calls after a viewer already acquired its device do nothing. Never throws.
    /// </summary>
    internal static void Start()
    {
        if (Slot.State != BethesdaViewerWarmupState.NotStarted)
        {
            return;
        }

        try
        {
            RunTypeInitializersOnCallingThread();
            var thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "Viewer graphics warm-up"
            };
            thread.SetApartmentState(ApartmentState.MTA);
            // Stored before the slot says Running (TryBegin's compare-exchange is a full fence).
            Volatile.Write(ref _thread, thread);
            if (!Slot.TryBegin())
            {
                Volatile.Write(ref _thread, null);
                return;
            }

            thread.Start();
        }
        catch (Exception exception)
        {
            Slot.EndRun();
            Finished.TrySetResult();
            Log.Warn("BethesdaViewerGraphicsWarmup: not started ({0}: {1}); viewers create their device on demand.",
                exception.GetType().Name, exception.Message);
        }
    }

    /// <summary>
    ///     Hands the app-start device to the first acquisition and ends the warm-up, whatever state it is in, so it
    ///     never starts a device after this (a device creation already running cannot be cancelled; the warm thread
    ///     releases that device when it cannot publish it). Called by
    ///     <see cref="BethesdaSceneViewerGraphicsContext12.TryAcquire" /> before SharedGate. Returns null at once when
    ///     the warm-up never started (CLI, profilers) or already ended.
    /// </summary>
    /// <returns>A device the caller now owns, or null for the on-demand path.</returns>
    internal static GpuDevice12? TakeDevice()
    {
        if (Slot.State == BethesdaViewerWarmupState.Running)
        {
            WaitForWarmThread();
        }

        var gpu = Slot.TakeOrClose();
        if (gpu is null)
        {
            // A removal callback that won the slot, or a warm thread that could not publish, owns the device and
            // its watch, and releases both.
            return null;
        }

        // The watch is owned with the device: disposed before the device is handed on or released.
        DisposeParkedWatch();
        if (IsRemoved(gpu))
        {
            Release(gpu, "the device was removed before the first viewer");
            return null;
        }

        Log.Info("BethesdaViewerGraphicsWarmup: the first viewer adopts the app-start device ({0}).", gpu.DeviceName);
        return gpu;
    }

    /// <summary>
    ///     Ends the warm-up for the closing window: stops the remaining steps, releases a device no viewer took (with
    ///     its removal watch), and waits (asynchronously, at most <see cref="ShutdownWaitLimit" />) for a running
    ///     thread to release its own. Everything before that wait runs synchronously in the call. Never throws.
    /// </summary>
    /// <returns>Completion once nothing of the warm-up is left, or the wait limit passed.</returns>
    internal static async Task RetireAsync()
    {
        StopWarmPipelines();
        var unused = Slot.TakeOrClose();
        if (unused is not null)
        {
            DisposeParkedWatch();
            Release(unused, "the window closed before a viewer used it");
        }

        if (Volatile.Read(ref _thread) is null || Finished.Task.IsCompleted)
        {
            return;
        }

        // Only a log line follows, so the continuation needs no UI thread.
        var first = await Task.WhenAny(Finished.Task, Task.Delay(ShutdownWaitLimit)).ConfigureAwait(false);
        if (!ReferenceEquals(first, Finished.Task))
        {
            Log.Warn(
                "BethesdaViewerGraphicsWarmup: still running at close; its background thread ends with the process.");
        }
    }

    /// <summary>Releases a device nobody will use, on the calling thread (the device has no thread affinity).</summary>
    /// <param name="gpu">A device the caller owns and no context references.</param>
    /// <param name="reason">Why it is released, for the log line.</param>
    internal static void Release(GpuDevice12 gpu, string reason)
    {
        try
        {
            gpu.Dispose();
            Log.Info("BethesdaViewerGraphicsWarmup: released the app-start device: {0}.", reason);
        }
        catch (Exception exception)
        {
            Log.Warn("BethesdaViewerGraphicsWarmup: releasing the app-start device ({0}) failed: {1}",
                reason, exception.Message);
        }
    }

    /// <summary>
    ///     Runs, on the UI thread, the type initializers the warm thread would otherwise run first. A UI thread that
    ///     needs a type while another thread runs its initializer waits on the runtime's class-init lock, which pumps
    ///     messages on an STA thread (the 0xc000027b reentrancy fail-fast); WorldView3DControl.Device forces its
    ///     footprint trackers for the same reason. Each initializer only builds tables and reads the environment.
    /// </summary>
    private static void RunTypeInitializersOnCallingThread()
    {
        RuntimeHelpers.RunClassConstructor(typeof(GpuShaderCompiler12).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(ShaderPermutations).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(ShadowComparisonPcf12).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(GpuDevice12).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(GpuTonemapPass12).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(GpuRootSignature12).TypeHandle);
        RuntimeHelpers.RunClassConstructor(typeof(ReferencePipelineFactory12).TypeHandle);
    }

    /// <summary>The warm thread: one pass, no retries; its outcome is one log line.</summary>
    private static void Run()
    {
        var started = Stopwatch.GetTimestamp();
        GpuDevice12? gpu = null;
        try
        {
            gpu = Prepare(out var outcome);
            if (gpu is not null)
            {
                // Armed while this thread still owns the device; a failure here releases it in the finally block.
                Volatile.Write(ref _parkedWatch, BethesdaViewerParkedDeviceWatch.Arm(gpu, OnParkedDeviceRemoved));
            }

            if (gpu is not null && Slot.TryPublish(gpu))
            {
                gpu = null;
                Log.Info("BethesdaViewerGraphicsWarmup: ready after {0:F0} ms ({1}); the first viewer adopts it.",
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds, outcome);
            }
            else
            {
                Log.Info("BethesdaViewerGraphicsWarmup: {0} after {1:F0} ms; viewers create their device on demand.",
                    gpu is null ? outcome : "a viewer, the closing window or a device removal ended the warm-up first",
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
        catch (Exception exception)
        {
            Log.Warn(
                "BethesdaViewerGraphicsWarmup: failed after {0:F0} ms ({1}: {2}); " +
                "viewers create their device on demand.",
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, exception.GetType().Name, exception.Message);
        }
        finally
        {
            if (gpu is not null)
            {
                // Still this thread's device (not published, or the warm-up failed): its watch goes first.
                DisposeParkedWatch();
                Release(gpu, "it was not published");
            }

            Slot.EndRun();
            Finished.TrySetResult();
        }
    }

    /// <summary>
    ///     The watch's callback, on a thread-pool thread (the device has no thread checks): releases a parked device
    ///     that was removed, so other GPU users can recreate theirs instead of it pinning the removed device until a
    ///     viewer opens. The slot's compare-exchange gives the device to one owner: only a callback that wins
    ///     TakeOrClose releases it, one that loses does nothing, and the closed slot sends the next viewer down the
    ///     on-demand path on a fresh device. Never throws.
    /// </summary>
    /// <param name="state">Unused.</param>
    /// <param name="timedOut">Always false: the wait has no timeout.</param>
    private static void OnParkedDeviceRemoved(object? state, bool timedOut)
    {
        if (Slot.TakeOrClose() is { } parked)
        {
            DisposeParkedWatch();
            Release(parked, "the device was removed while parked");
        }
    }

    /// <summary>
    ///     Disposes the parked device's watch, at most once (Interlocked.Exchange). Called only by the device's current
    ///     owner, before it hands the device on or releases it, because the watch fence is a child of the device.
    ///     Never throws.
    /// </summary>
    private static void DisposeParkedWatch()
    {
        try
        {
            Interlocked.Exchange(ref _parkedWatch, null)?.Dispose();
        }
        catch (Exception exception)
        {
            Log.Warn("BethesdaViewerGraphicsWarmup: disposing the device removal watch failed ({0}).",
                exception.Message);
        }
    }

    /// <summary>Admission, pack, device and pipelines, in that order.</summary>
    /// <param name="outcome">Step timings for the ready line, or why nothing was made.</param>
    /// <returns>A device this thread owns, or null.</returns>
    private static GpuDevice12? Prepare(out string outcome)
    {
        if (!HasCommitHeadroom(out outcome))
        {
            return null;
        }

        if (Slot.State != BethesdaViewerWarmupState.Running)
        {
            outcome = "skipped: a viewer or the closing window ended the warm-up before the pack";
            return null;
        }

        var step = Stopwatch.GetTimestamp();
        var packLoaded = GpuShaderCompiler12.PreloadShippedPack();
        var packMilliseconds = Stopwatch.GetElapsedTime(step).TotalMilliseconds;

        // The pack load can outlast a viewer's bounded wait or the window close; the slot is final once closed,
        // so a device made now could never be published.
        if (Slot.State != BethesdaViewerWarmupState.Running)
        {
            outcome = "skipped: a viewer or the closing window ended the warm-up after the pack, before the device";
            return null;
        }

        step = Stopwatch.GetTimestamp();
        var gpu = BethesdaSceneViewerGraphicsContext12.CreateSharedDevice();
        var deviceMilliseconds = Stopwatch.GetElapsedTime(step).TotalMilliseconds;
        if (gpu is null)
        {
            outcome = "no Direct3D 12 device could be created";
            return null;
        }

        try
        {
            step = Stopwatch.GetTimestamp();
            // WARP compiles every pipeline in software on the CPU: leave those to the viewer that needs them.
            var completed = gpu.IsSoftwareAdapter
                ? 0
                : BethesdaViewerDriverPipelineWarmer.Warm(gpu, StopPipelines.Token);
            var pipelineMilliseconds = Stopwatch.GetElapsedTime(step).TotalMilliseconds;
            if (IsRemoved(gpu))
            {
                Release(gpu, "the device was removed during the warm-up");
                outcome = "the device was removed during the warm-up";
                return null;
            }

            outcome = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"pack {(packLoaded ? "loaded" : "absent, source compilation")} {packMilliseconds:F0} ms, " +
                $"device {deviceMilliseconds:F0} ms on {gpu.DeviceName}, " +
                $"pipelines {completed}/{BethesdaViewerDriverPipelineWarmer.StepCount} steps " +
                $"{pipelineMilliseconds:F0} ms");
            return gpu;
        }
        catch
        {
            Release(gpu, "the pipeline warm-up failed");
            throw;
        }
    }

    /// <summary>Checks commit headroom, so paging space counts as the app's memory floor requires.</summary>
    /// <param name="outcome">Why the warm-up is skipped, or empty.</param>
    /// <returns>True when the headroom is at least <see cref="RequiredCommitHeadroomBytes" />.</returns>
    private static bool HasCommitHeadroom(out string outcome)
    {
        try
        {
            var capacity = SystemAvailableMemory.CaptureCapacity();
            if (capacity.MeetsRequirement(RequiredCommitHeadroomBytes))
            {
                outcome = string.Empty;
                return true;
            }

            var available = capacity.AvailableCommitBytes ?? capacity.AvailablePhysicalBytes;
            outcome = string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"skipped: {available / BytesPerMegabyte:F0} MB available ({capacity.PolicyId}), " +
                $"{RequiredCommitHeadroomBytes / BytesPerMegabyte:F0} MB required");
            return false;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or PlatformNotSupportedException)
        {
            outcome = $"skipped: memory could not be read ({exception.Message})";
            return false;
        }
    }

    /// <summary>
    ///     Stops the remaining pipeline steps, so a waiter's bounded wait is spent only on the step already running.
    ///     Both callers run on the UI thread, as <see cref="Start" /> does.
    /// </summary>
    private static void StopWarmPipelines()
    {
        StopPipelines.Cancel();
    }

    /// <summary>A viewer waits for the running warm thread: stops its remaining steps, then waits without pumping.
    /// </summary>
    private static void WaitForWarmThread()
    {
        StopWarmPipelines();

        var started = Stopwatch.GetTimestamp();
        // non-pumping: NonPumpingWait polls completion with a native sleep, so the STA thread never pumps here.
        var finished = NonPumpingWait.Wait(Finished.Task, ViewerWaitLimit);
        Log.Info("BethesdaViewerGraphicsWarmup: the first viewer waited {0:F0} ms for the warm thread ({1}).",
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            finished ? "finished" : "wait limit reached; creating the device on demand");
    }

    /// <summary>True when the device was removed (driver reset, update or hang), or its state cannot be read.</summary>
    /// <param name="gpu">A device this thread owns.</param>
    /// <returns>True when the device must not be handed to a viewer.</returns>
    private static bool IsRemoved(GpuDevice12 gpu)
    {
        try
        {
            return gpu.Device.DeviceRemovedReason.Failure;
        }
        catch (Exception exception)
        {
            Log.Warn("BethesdaViewerGraphicsWarmup: could not read the device state ({0}).", exception.Message);
            return true;
        }
    }
}

// SPDX-License-Identifier: 0BSD

using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Orchestration;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Calls back once, on a thread-pool thread, when a parked device is removed (driver reset, update or hang). A
///     removed device reports every fence at <see cref="ulong.MaxValue" />, which signals the event registered here;
///     nothing ever signals this fence, so a live device never reaches that value.
/// </summary>
/// <remarks>
///     The fence is the watch's own, not <see cref="GpuDevice12.FrameFence" />: the adopted context's recorder uses
///     that fence, and a registration on it would outlive the hand-over. The owner disposes the watch before the
///     device, because the fence is a child of the device. Dispose order (registration, fence, event) drops the
///     fence's pending signal before the event handle is closed, so no late signal reaches a closed, possibly reused,
///     handle.
/// </remarks>
internal sealed class BethesdaViewerParkedDeviceWatch : IDisposable
{
    private readonly ID3D12Fence _fence;
    private readonly AutoResetEvent _removedEvent;
    private readonly RegisteredWaitHandle _registeredWait;
    private int _disposed;

    private BethesdaViewerParkedDeviceWatch(
        ID3D12Fence fence,
        AutoResetEvent removedEvent,
        RegisteredWaitHandle registeredWait)
    {
        _fence = fence;
        _removedEvent = removedEvent;
        _registeredWait = registeredWait;
    }

    /// <summary>Arms a watch on a device the calling thread owns.</summary>
    /// <param name="gpu">The parked device; borrowed, never released here.</param>
    /// <param name="onRemoved">Runs once, on a pool thread, after the device is removed; must not throw.</param>
    /// <returns>The armed watch, which the device's owner disposes before the device.</returns>
    /// <exception cref="Exception">The fence or the registration failed; nothing is left armed.</exception>
    internal static BethesdaViewerParkedDeviceWatch Arm(GpuDevice12 gpu, WaitOrTimerCallback onRemoved)
    {
        ArgumentNullException.ThrowIfNull(gpu);
        ArgumentNullException.ThrowIfNull(onRemoved);
        ID3D12Fence? fence = null;
        AutoResetEvent? removedEvent = null;
        try
        {
            fence = gpu.Device.CreateFence<ID3D12Fence>();
            removedEvent = new AutoResetEvent(false);
            SignalOnRemoval(fence, removedEvent);
            var registeredWait = ThreadPool.RegisterWaitForSingleObject(
                removedEvent, onRemoved, null, Timeout.Infinite, executeOnlyOnce: true);
            return new BethesdaViewerParkedDeviceWatch(fence, removedEvent, registeredWait);
        }
        catch
        {
            // Same order as Dispose: the fence drops its pending signal before the event closes.
            fence?.Dispose();
            removedEvent?.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Unregisters the wait, then releases the fence, then the event; later calls do nothing. The unregistration
    ///     blocks until the pool's wait thread drops the registration, so it runs on its own thread and the caller
    ///     (the UI thread, for a viewer or the closing window) waits for it without pumping.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // non-pumping: on the portable thread pool Unregister blocks in a managed WaitOne until the wait thread drops
        // the registration, which would pump on the STA UI thread; it runs on its own thread and is polled from here.
        NonPumpingWait.Wait(Task.Factory.StartNew(
            static state => ((RegisteredWaitHandle)state!).Unregister(null), _registeredWait, CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default));
        _fence.Dispose();
        _removedEvent.Dispose();
    }

    /// <summary>Has the fence signal the event at <see cref="ulong.MaxValue" />, a removed device's value.</summary>
    /// <param name="fence">The watch's own fence.</param>
    /// <param name="removedEvent">The event the pool waits on.</param>
    private static void SignalOnRemoval(ID3D12Fence fence, AutoResetEvent removedEvent)
    {
        var safeHandle = removedEvent.SafeWaitHandle;
        var refAdded = false;
        try
        {
            safeHandle.DangerousAddRef(ref refAdded);
            // The native call takes a raw HANDLE; the AddRef above pins it for the call, as in D3D12FenceWaiter.
            // The event then outlives the fence, because Dispose releases the fence first.
#pragma warning disable S3869
            fence.SetEventOnCompletion(ulong.MaxValue, safeHandle.DangerousGetHandle()).CheckError();
#pragma warning restore S3869
        }
        finally
        {
            if (refAdded)
            {
                safeHandle.DangerousRelease();
            }
        }
    }
}

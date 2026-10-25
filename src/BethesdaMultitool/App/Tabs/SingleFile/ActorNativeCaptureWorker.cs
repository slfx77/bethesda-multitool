using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

namespace BethesdaMultitool;

/// <summary>Keeps actor capture and retryable native retirement on one fixed thread.</summary>
/// <remarks>
/// The gallery's existing workers and scheduler remain the callers. One operation enters this owner at a time,
/// and its one-slot channel never accumulates actor requests. A failed retirement keeps this thread and its
/// callbacks alive; a later disposal retries cleanup there before stopping the thread.
/// </remarks>
internal sealed class ActorNativeCaptureWorker : IAsyncDisposable
{
    [SuppressMessage("Usage", "CA2213", Justification =
        "This managed-only semaphore does not expose AvailableWaitHandle. It remains valid for concurrent disposal callers and failed-cleanup retries.")]
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly BlockingCollection<Action> _work = new(1);
    private readonly object _disposalGate = new();
    private readonly Thread _thread;
    private readonly Func<NpcListItem, CancellationToken, ActorTileResult> _render;
    private readonly Action _retire;
    private volatile bool _stopping;
    private bool _disposed;
    private Task? _disposal;

    /// <summary>Starts the actor owner without allocating a device or opening source assets.</summary>
    /// <param name="render">The producer's source composition and native capture body.</param>
    /// <param name="retire">Retries this thread's retained native capture, without replaying a failed render.</param>
    internal ActorNativeCaptureWorker(Func<NpcListItem, CancellationToken, ActorTileResult> render, Action retire)
    {
        ArgumentNullException.ThrowIfNull(render);
        ArgumentNullException.ThrowIfNull(retire);
        _render = render;
        _retire = retire;
        _thread = new Thread(Pump) { IsBackground = true, Name = "Actor thumbnail capture" };
        _thread.Start();
    }

    /// <summary>Waits for this exact capture and its native retirement before returning to the gallery worker.</summary>
    internal ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        VerifyCaller();
        cancellationToken.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_stopping, this);
        _gate.Wait(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_stopping, this);
            return InvokeAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return _render(actor, cancellationToken);
            }).GetAwaiter().GetResult();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Refuses new actors, drains the current capture, and retries cleanup on its owning thread.</summary>
    /// <returns>Completion only after successful native retirement and thread shutdown.</returns>
    public ValueTask DisposeAsync()
    {
        VerifyCaller();
        _stopping = true;
        lock (_disposalGate)
        {
            if (_disposal is null || _disposal.IsFaulted || _disposal.IsCanceled)
            {
                _disposal = DisposeCoreAsync();
            }
            return new ValueTask(_disposal);
        }
    }

    private async Task DisposeCoreAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed)
            {
                return;
            }
            await InvokeAsync(() =>
            {
                _retire();
                return true;
            }).ConfigureAwait(false);
            _work.CompleteAdding();
            await Task.Run(_thread.Join).ConfigureAwait(false);
            _work.Dispose();
            _disposed = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private Task<TResult> InvokeAsync<TResult>(Func<TResult> work)
    {
        var completion = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Add(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    private void Pump()
    {
        foreach (var work in _work.GetConsumingEnumerable())
        {
            work();
        }
    }

    private void VerifyCaller()
    {
        if (Environment.CurrentManagedThreadId == _thread.ManagedThreadId)
        {
            throw new InvalidOperationException("Actor capture callbacks cannot reenter their owning worker.");
        }
    }
}

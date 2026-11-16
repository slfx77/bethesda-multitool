// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Retains a failed terrain-capture source release for retry on its creating thread.</summary>
/// <remarks>
///     Construct this lease before the caller relinquishes its source. The lease itself is the pending-list node,
///     so failure retention allocates nothing. Native children still retire through the capture's existing stages;
///     this lease is released only at the final source stage, or when capture admission fails before native work.
/// </remarks>
internal sealed class WorldTerrainCaptureSourceLease : IDisposable
{
    private static readonly object PendingGate = new();
    private static WorldTerrainCaptureSourceLease? _pendingHead;
    [ThreadStatic] private static int _sourceDisposalDepth;
    private readonly int _threadId = Environment.CurrentManagedThreadId;
    private IDisposable? _source;
    private WorldTerrainCaptureSourceLease? _nextPending;
    private bool _pending;
    private bool _disposing;

    /// <summary>Preallocates the retry node without invoking source code; ownership transfers when construction succeeds.</summary>
    /// <param name="source">The source whose release must remain retryable.</param>
    internal WorldTerrainCaptureSourceLease(IDisposable source) => _source = source;

    /// <summary>Retries this thread's failed releases, stopping at the first failure and retaining every unfinished lease.</summary>
    /// <exception cref="InvalidOperationException">A source callback recursively attempts a drain.</exception>
    internal static void RetryPendingOnCurrentThread()
    {
        if (_sourceDisposalDepth != 0)
        {
            throw new InvalidOperationException("Terrain source retirement cannot be retried from a source disposal callback.");
        }

        var threadId = Environment.CurrentManagedThreadId;
        while (true)
        {
            WorldTerrainCaptureSourceLease? pending;
            lock (PendingGate)
            {
                pending = _pendingHead;
                while (pending is not null && pending._threadId != threadId)
                {
                    pending = pending._nextPending;
                }
            }

            if (pending is null)
            {
                return;
            }

            pending.Dispose();
        }
    }

    /// <summary>Releases the source outside the list lock and clears ownership only after successful disposal.</summary>
    /// <exception cref="InvalidOperationException">Disposal changes thread or recursively disposes this lease.</exception>
    public void Dispose()
    {
        if (_threadId != Environment.CurrentManagedThreadId)
        {
            throw new InvalidOperationException("Terrain source retirement must stay on its creating thread.");
        }

        if (_disposing)
        {
            throw new InvalidOperationException("Terrain source retirement cannot recursively dispose the same lease.");
        }

        if (_source is not { } source)
        {
            return;
        }

        _disposing = true;
        _sourceDisposalDepth++;
        try
        {
            source.Dispose();
            lock (PendingGate)
            {
                _source = null;
                RemovePending();
            }
        }
        catch
        {
            lock (PendingGate)
            {
                if (!_pending)
                {
                    _nextPending = _pendingHead;
                    _pendingHead = this;
                    _pending = true;
                }
            }

            throw;
        }
        finally
        {
            _sourceDisposalDepth--;
            _disposing = false;
        }
    }

    /// <summary>Unlinks this successfully released lease while the pending-list lock is held.</summary>
    private void RemovePending()
    {
        if (!_pending)
        {
            return;
        }

        WorldTerrainCaptureSourceLease? previous = null;
        var current = _pendingHead;
        while (current is not null && !ReferenceEquals(current, this))
        {
            previous = current;
            current = current._nextPending;
        }

        if (previous is null)
        {
            _pendingHead = _nextPending;
        }
        else
        {
            previous._nextPending = _nextPending;
        }

        _nextPending = null;
        _pending = false;
    }
}

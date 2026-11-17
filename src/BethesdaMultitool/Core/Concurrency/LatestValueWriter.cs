namespace BethesdaMultitool.Core.Concurrency;

/// <summary>
///     Keeps a stored preference equal to the last value chosen: each chosen value that differs from the last one
///     QUEUED (not the last one written) is written after every earlier write has ended, so an older value is never
///     written after a newer one, and a value chosen while a write is still running is not lost.
///     <para>
///         A failed write is reported to the failure callback and does not stop the next one; after a failure the same
///         value can be queued again. <see cref="Tail" /> completes when every queued write has ended and never faults.
///         One owner calls <see cref="Queue" /> and <see cref="SetStored" /> (the GUI dispatcher); the writes continue
///         on the caller's context. The failure callback must not throw.
///     </para>
/// </summary>
/// <typeparam name="T">The preference's value.</typeparam>
internal sealed class LatestValueWriter<T>
{
    private readonly IEqualityComparer<T> _comparer;
    private readonly Action<Exception> _failed;
    private readonly Func<T, Task> _write;
    private bool _hasLast;
    private T? _last;

    /// <summary>Writes through <paramref name="write" /> and reports failures to <paramref name="failed" />.</summary>
    /// <param name="write">Writes one value, usually off the UI thread; a fault is a failed write.</param>
    /// <param name="failed">Told of each failed write; must not throw.</param>
    /// <param name="comparer">Decides whether two values are the same choice; the default comparer when null.</param>
    internal LatestValueWriter(Func<T, Task> write, Action<Exception> failed, IEqualityComparer<T>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(failed);
        _write = write;
        _failed = failed;
        _comparer = comparer ?? EqualityComparer<T>.Default;
    }

    /// <summary>Completes when every write queued so far has ended; never faults.</summary>
    internal Task Tail { get; private set; } = Task.CompletedTask;

    /// <summary>
    ///     Records what the store already holds, read when the preference was restored, so choosing that value again
    ///     writes nothing. Ignored once a value has been queued: the queued write is the newer choice.
    /// </summary>
    /// <param name="stored">The stored value.</param>
    internal void SetStored(T stored)
    {
        if (_hasLast)
        {
            return;
        }

        _last = stored;
        _hasLast = true;
    }

    /// <summary>Queues a write of <paramref name="value" /> unless it is the last value queued (or stored).</summary>
    /// <param name="value">The chosen value.</param>
    /// <returns>Whether a write was queued.</returns>
    internal bool Queue(T value)
    {
        if (_hasLast && _comparer.Equals(_last!, value))
        {
            return false;
        }

        _last = value;
        _hasLast = true;
        Tail = WriteAfterAsync(Tail, value);
        return true;
    }

    /// <summary>Writes one value after the preceding write has ended; never faults.</summary>
    /// <param name="previous">The preceding write, which never faults.</param>
    /// <param name="value">The value captured when the write was queued.</param>
    /// <returns>Completion of this write.</returns>
    private async Task WriteAfterAsync(Task previous, T value)
    {
        await previous;
        try
        {
            await _write(value);
        }
        catch (Exception failure)
        {
            // The store may not hold this value: let the same choice be written again.
            if (_hasLast && _comparer.Equals(_last!, value))
            {
                _hasLast = false;
            }

            _failed(failure);
        }
    }
}

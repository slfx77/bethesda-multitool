// SPDX-License-Identifier: 0BSD

namespace BethesdaMultitool;

/// <summary>Where the one app-start warm-up of a process stands.</summary>
internal enum BethesdaViewerWarmupState
{
    /// <summary>Nothing has started it; a viewer that arrives now ends it before it can begin.</summary>
    NotStarted = 0,

    /// <summary>The warm thread is preparing the item.</summary>
    Running = 1,

    /// <summary>The item waits for the first viewer, which takes it.</summary>
    Ready = 2,

    /// <summary>Taken, abandoned, failed or retired. Final: the slot never holds an item again.</summary>
    Closed = 3
}

/// <summary>
///     Hands one item, made by one producer thread, to exactly one owner: the first consumer that takes it, or the
///     producer itself when the slot closed before it could publish. Lock-free; every change is one compare-exchange
///     on the state, which only moves forward (NotStarted, Running, Ready, Closed; any state can go to Closed).
/// </summary>
/// <typeparam name="T">The item handed over; the slot never disposes or uses it.</typeparam>
/// <remarks>
///     Ownership rules: <see cref="TryPublish" /> returning false leaves the item with the producer;
///     <see cref="TakeOrClose" /> returning an item makes the caller its owner. No other path reads the item, so an
///     item is never owned twice and never lost. Holds no GPU or UI type, so the portable tests run it.
/// </remarks>
internal sealed class BethesdaViewerWarmupSlot<T>
    where T : class
{
    private int _state;
    private T? _item;

    /// <summary>The current state, for waiting decisions and diagnostics; it may move on just after the read.</summary>
    internal BethesdaViewerWarmupState State => (BethesdaViewerWarmupState)Volatile.Read(ref _state);

    /// <summary>Claims the slot for the producer. False when it already started or a consumer ended it first.</summary>
    /// <returns>True for the single caller that moved the slot from NotStarted to Running.</returns>
    internal bool TryBegin()
    {
        return Transition(BethesdaViewerWarmupState.NotStarted, BethesdaViewerWarmupState.Running);
    }

    /// <summary>Publishes the producer's item for the first consumer.</summary>
    /// <param name="item">The prepared item; the slot owns it only when this returns true.</param>
    /// <returns>False when the slot closed while the producer worked: the producer still owns the item.</returns>
    internal bool TryPublish(T item)
    {
        ArgumentNullException.ThrowIfNull(item);
        // Written before the state says Ready; the compare-exchange below is a full fence.
        Volatile.Write(ref _item, item);
        if (Transition(BethesdaViewerWarmupState.Running, BethesdaViewerWarmupState.Ready))
        {
            return true;
        }

        // Never visible to a consumer: only a successful Ready-to-Closed change reads the item.
        Volatile.Write(ref _item, null);
        return false;
    }

    /// <summary>Ends a run that published nothing; no effect once the item is published or the slot closed.</summary>
    internal void EndRun()
    {
        Transition(BethesdaViewerWarmupState.Running, BethesdaViewerWarmupState.Closed);
    }

    /// <summary>Closes the slot from any state and takes the item when one was published.</summary>
    /// <returns>The published item, now owned by the caller, or null.</returns>
    internal T? TakeOrClose()
    {
        while (true)
        {
            var observed = Volatile.Read(ref _state);
            if (observed == (int)BethesdaViewerWarmupState.Closed)
            {
                return null;
            }

            if (Interlocked.CompareExchange(ref _state, (int)BethesdaViewerWarmupState.Closed, observed) != observed)
            {
                // The producer moved it (Running to Ready, or Running to Closed) between the read and the change.
                continue;
            }

            return observed == (int)BethesdaViewerWarmupState.Ready ? Interlocked.Exchange(ref _item, null) : null;
        }
    }

    private bool Transition(BethesdaViewerWarmupState from, BethesdaViewerWarmupState to)
    {
        return Interlocked.CompareExchange(ref _state, (int)to, (int)from) == (int)from;
    }
}

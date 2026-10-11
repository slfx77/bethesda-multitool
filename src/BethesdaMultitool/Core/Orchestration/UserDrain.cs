namespace BethesdaMultitool.Core.Orchestration;

/// <summary>
///     Counts the users of a lent resource so its owner releases it only after the last one has left (plan slice A9: the
///     Assets pane's tile draws and scene builds through the Actors tab's actor service).
///     <para>
///         Users enter and leave from any thread. Once retirement has started no user may enter, and the retirement
///         completes when the last user in flight has left. Retirement cancels nothing: each user's own owner stops it
///         (the Assets pane cancels its tile worker and its preview job when the source it borrowed retires), so this
///         type owns no cancellation source and needs no disposal.
///     </para>
/// </summary>
internal sealed class UserDrain
{
    private readonly TaskCompletionSource _drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Lock _gate = new();
    private bool _retiring;
    private int _users;

    /// <summary>Whether retirement has started; no user may enter once it has.</summary>
    internal bool IsRetired
    {
        get
        {
            lock (_gate)
            {
                return _retiring;
            }
        }
    }

    /// <summary>The users in flight.</summary>
    internal int Users
    {
        get
        {
            lock (_gate)
            {
                return _users;
            }
        }
    }

    /// <summary>Enters as one user, unless retirement has started.</summary>
    /// <returns>True when entered; the caller must call <see cref="Exit" /> exactly once afterwards.</returns>
    internal bool TryEnter()
    {
        lock (_gate)
        {
            if (_retiring)
            {
                return false;
            }

            _users++;
            return true;
        }
    }

    /// <summary>Leaves as one user; the last to leave a retiring resource completes its retirement.</summary>
    /// <exception cref="InvalidOperationException">No user is in flight.</exception>
    internal void Exit()
    {
        bool drained;
        lock (_gate)
        {
            if (_users == 0)
            {
                throw new InvalidOperationException("No user of this resource has entered.");
            }

            _users--;
            drained = _retiring && _users == 0;
        }

        if (drained)
        {
            _drained.TrySetResult();
        }
    }

    /// <summary>Refuses new users and waits for the ones in flight; every call returns the same task.</summary>
    /// <returns>Completes once no user is in flight; it never faults.</returns>
    internal Task RetireAsync()
    {
        bool drained;
        lock (_gate)
        {
            _retiring = true;
            drained = _users == 0;
        }

        if (drained)
        {
            _drained.TrySetResult();
        }

        return _drained.Task;
    }
}

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Retains the accepted native session until its replacement has actually presented.</summary>
internal sealed class BethesdaSceneReplacement(
    IDisposable previous,
    IDisposable candidate,
    Func<bool> operationActive,
    Action restorePrevious) : IDisposable
{
    private readonly TaskCompletionSource<BethesdaSceneReplacementOutcome> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IDisposable? _retiring;
    private TaskCompletionSource? _rollback;
    private bool _presented;
    private bool _rollbackRequested;
    private bool _settled;
    private bool _committed;

    internal Task<BethesdaSceneReplacementOutcome> Completion => _completion.Task;
    internal bool IsSettled => _settled;
    internal bool RollbackRequested => _rollbackRequested;
    internal bool HasPendingRetirement => _retiring is not null;
    internal Exception? RetirementFailure { get; private set; }

    /// <summary>Called only for this candidate's successful Present after its native operation ends.</summary>
    internal void Presented()
    {
        if (_settled || _rollbackRequested || operationActive())
        {
            return;
        }

        _presented = true;
        _completion.TrySetResult(new BethesdaSceneReplacementOutcome(true, null));
    }

    /// <summary>Records a candidate refusal without publishing a fault for the retained session.</summary>
    internal void Reject(string message)
    {
        if (_settled)
        {
            return;
        }

        _rollbackRequested = true;
        _completion.TrySetResult(new BethesdaSceneReplacementOutcome(false, message));
    }

    /// <summary>Transfers the candidate to the viewer only after a successful native presentation.</summary>
    internal bool TryCommit()
    {
        if (_settled || _rollbackRequested || !_presented || operationActive())
        {
            return false;
        }

        _committed = true;
        Settle(previous);
        Advance();
        return true;
    }

    /// <summary>Invalidates this choice without restoring an old scene over a newer source or terminal fault.</summary>
    internal void Abandon(string message)
    {
        if (_settled)
        {
            return;
        }

        _completion.TrySetResult(new BethesdaSceneReplacementOutcome(false, message));
        Settle(previous);
        Advance();
    }

    /// <summary>Restores the accepted owner, then awaits retirement of the refused candidate.</summary>
    internal Task RollbackAsync()
    {
        if (_committed)
        {
            return Task.CompletedTask;
        }

        if (!_settled)
        {
            Reject("The native scene replacement was canceled.");
        }

        if (_rollback is null || _rollback.Task.IsFaulted)
        {
            _rollback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        Advance();
        return _rollback.Task;
    }

    /// <summary>Runs after the actual initialization/frame boundary, never while GPU work is being recorded.</summary>
    internal void Advance()
    {
        if (operationActive())
        {
            return;
        }

        if (_rollbackRequested && !_settled)
        {
            // Restore the exact session/evaluator before releasing the rejected session. A failed
            // release must retain its owner, but must not discard the accepted camera or transport.
            restorePrevious();
            Settle(candidate);
        }

        if (_retiring is not null)
        {
            try
            {
                _retiring.Dispose();
                _retiring = null;
                RetirementFailure = null;
            }
            catch (Exception error)
            {
                RetirementFailure = error;
                _rollback?.TrySetException(error);
                return;
            }
        }

        if (_settled)
        {
            _rollback?.TrySetResult();
        }
    }

    private void Settle(IDisposable retiring)
    {
        _settled = true;
        _retiring = retiring;
    }

    /// <summary>Retires only this handle's retained owner; the current session remains with its viewer.</summary>
    public void Dispose()
    {
        Abandon("The native scene replacement owner was retired.");
        Advance();
        if (_retiring is not null)
        {
            throw new InvalidOperationException("A native scene session remains owned for retirement retry.", RetirementFailure);
        }
    }
}

/// <summary>The exact candidate's first-presentation outcome, independent of global viewer events.</summary>
internal readonly record struct BethesdaSceneReplacementOutcome(bool Ready, string? Message);

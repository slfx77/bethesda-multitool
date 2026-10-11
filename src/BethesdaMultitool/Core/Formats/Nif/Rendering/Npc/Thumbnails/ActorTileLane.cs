namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     One gallery's share of an <see cref="ActorTileScheduler{TRequest}" /> (plan slice A9): the tiles it draws, which only
///     it pauses and abandons, while every foreground hold of the scheduler still keeps them from starting and interrupts
///     the one in flight. The Actors tab's thumbnail view draws in the scheduler's
///     <see cref="ActorTileScheduler{TRequest}.DefaultLane" />; the Assets pane's actor nodes draw in a lane of their own,
///     so a hidden Actors-tab gallery does not stall them, and neither gallery abandons the other's tiles.
/// </summary>
/// <typeparam name="TRequest">What one tile worker is drawing.</typeparam>
internal sealed class ActorTileLane<TRequest> where TRequest : notnull
{
    private readonly ActorTileScheduler<TRequest> _scheduler;

    /// <summary>Opens a lane on a scheduler; only the scheduler creates lanes.</summary>
    /// <param name="scheduler">The scheduler whose foreground holds this lane obeys.</param>
    internal ActorTileLane(ActorTileScheduler<TRequest> scheduler)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _scheduler = scheduler;
    }

    /// <summary>The pauses in effect on this lane; read and written only under the scheduler's lock.</summary>
    internal int PauseCount { get; set; }

    /// <summary>Stops this lane's tiles from starting without interrupting the one in flight, while its gallery is hidden.</summary>
    /// <returns>The pause; disposing it more than once releases it once.</returns>
    internal IDisposable Pause()
    {
        return _scheduler.PauseLane(this);
    }

    /// <summary>Stops every waiting or running tile of this lane whose request the owner no longer wants.</summary>
    /// <param name="isUnwanted">Evaluated under the scheduler's lock; it must be quick and must not block.</param>
    /// <returns>The requests stopped by this call; other lanes' tiles are never offered to the predicate.</returns>
    internal TRequest[] AbandonWhere(Func<TRequest, bool> isUnwanted)
    {
        return _scheduler.AbandonInLane(this, isUnwanted);
    }

    /// <summary>Draws one tile of this lane on the calling worker, as <see cref="ActorTileScheduler{TRequest}.Run{TResult}" /> does.</summary>
    /// <typeparam name="TResult">The producer's result.</typeparam>
    /// <param name="request">What is being drawn.</param>
    /// <param name="render">The producer; it observes the token it is given and lets cancellation leave.</param>
    /// <param name="sessionToken">The worker's source-retirement token.</param>
    /// <returns>The producer's result from the first attempt no hold interrupted.</returns>
    internal TResult Run<TResult>(TRequest request, Func<CancellationToken, TResult> render,
        CancellationToken sessionToken)
    {
        return _scheduler.RunInLane(this, request, render, sessionToken);
    }
}

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Keeps background actor tiles behind the selected actor's 3D view.
///     <para>
///         Tiles and the viewer compose through one <see cref="NpcBrowserService" />, and every composition holds its
///         <see cref="NpcBrowserOperationGate" />, whose Enter is a blocking Monitor.Enter: a tile in flight holds
///         BuildViewerScene for its whole composition, and a queue of tiles could take the monitor again and again ahead
///         of it. This scheduler sits in front of that gate and never touches it:
///     </para>
///     <list type="bullet">
///         <item>
///             <see cref="HoldForForeground" /> (the viewer load, a single export, a batch) stops every tile from starting
///             and cancels the token of every tile in flight. RenderSprite observes that token right after it enters the
///             gate and between its plan, build and rasterize phases, so the foreground waits at most for the rest of
///             one phase of one tile, whatever the queue holds. The interrupted tile waits for the holds to clear and
///             composes again from the start; nothing is published or cached for the interrupted attempt.
///         </item>
///         <item><see cref="Pause" /> (the gallery is hidden) stops tiles from starting and lets the one in flight end.</item>
///         <item>
///             <see cref="AbandonWhere" /> stops a tile its owner no longer shows, waiting or in flight, with an
///             <see cref="OperationCanceledException" /> that carries the tile's own token instead of the session's.
///         </item>
///     </list>
///     <para>
///         Every tile is drawn in a lane (<see cref="ActorTileLane{TRequest}" />, plan slice A9). Foreground holds stop and
///         interrupt the tiles of every lane, because every lane composes through the same service; a pause and an
///         abandonment reach only their own lane's tiles, because only the gallery that shows them may judge them hidden
///         or unwanted. <see cref="Pause" />, <see cref="AbandonWhere" /> and <see cref="Run{TResult}" /> act on
///         <see cref="DefaultLane" />, the owning gallery's; the Assets pane's actor nodes draw in a lane of their own.
///     </para>
///     <para>
///         Holds and abandonment may be requested from any thread, including the UI thread: under the lock they only
///         count, snapshot and cancel, and the only callbacks registered on the tokens they cancel are this scheduler's
///         own linked sources (producers poll), so nothing blocks there. <see cref="Run{TResult}" /> blocks only its
///         caller, a background tile worker. Several workers may run at once, as when a retiring loader drains beside its
///         replacement.
///     </para>
/// </summary>
/// <typeparam name="TRequest">What one tile worker is drawing, handed back by <see cref="AbandonWhere" />.</typeparam>
internal sealed class ActorTileScheduler<TRequest> where TRequest : notnull
{
    private readonly List<Attempt> _attempts = [];
    private readonly object _gate = new();
    private long _abandonments;
    private int _foregroundHolds;
    private long _preemptions;

    /// <summary>Creates the scheduler and the lane of the gallery that owns it.</summary>
    internal ActorTileScheduler()
    {
        DefaultLane = new ActorTileLane<TRequest>(this);
    }

    /// <summary>
    ///     The owning gallery's lane: the one <see cref="Pause" />, <see cref="AbandonWhere" /> and
    ///     <see cref="Run{TResult}" /> act on.
    /// </summary>
    internal ActorTileLane<TRequest> DefaultLane { get; }

    /// <summary>Whether any foreground hold, or a pause of <see cref="DefaultLane" />, is in effect.</summary>
    internal bool IsHeld
    {
        get
        {
            lock (_gate)
            {
                return _foregroundHolds + DefaultLane.PauseCount > 0;
            }
        }
    }

    /// <summary>Tile attempts a foreground hold interrupted; each such tile composes again once the holds clear.</summary>
    internal long Preemptions => Interlocked.Read(ref _preemptions);

    /// <summary>Tiles stopped because their owner abandoned them.</summary>
    internal long Abandonments => Interlocked.Read(ref _abandonments);

    /// <summary>
    ///     Opens another lane: tiles its own gallery pauses and abandons, held back by this scheduler's foreground holds
    ///     like every other lane's (plan slice A9).
    /// </summary>
    /// <returns>The new lane.</returns>
    internal ActorTileLane<TRequest> CreateLane()
    {
        return new ActorTileLane<TRequest>(this);
    }

    /// <summary>
    ///     Gives the caller's composition priority over every tile of every lane: none starts until the hold is disposed,
    ///     and each tile in flight is cancelled at its producer's next check.
    /// </summary>
    /// <returns>The hold; disposing it more than once releases it once.</returns>
    internal IDisposable HoldForForeground()
    {
        lock (_gate)
        {
            _foregroundHolds++;

            // Cancelled under the gate, so a turn cannot be released and disposed while it is being cancelled.
            foreach (var attempt in _attempts)
            {
                if (attempt.Turn is { } turn)
                {
                    CancelAll(turn);
                }
            }
        }

        return new Hold(this, null);
    }

    /// <summary>
    ///     Stops <see cref="DefaultLane" />'s tiles from starting without interrupting the one in flight, while the gallery
    ///     is not shown.
    /// </summary>
    /// <returns>The pause; disposing it more than once releases it once.</returns>
    internal IDisposable Pause()
    {
        return DefaultLane.Pause();
    }

    /// <summary>Stops every waiting or running tile of <see cref="DefaultLane" /> whose request the owner no longer wants.</summary>
    /// <param name="isUnwanted">Evaluated under the scheduler's lock; it must be quick and must not block.</param>
    /// <returns>The requests stopped by this call.</returns>
    internal TRequest[] AbandonWhere(Func<TRequest, bool> isUnwanted)
    {
        return DefaultLane.AbandonWhere(isUnwanted);
    }

    /// <summary>
    ///     Draws one tile of <see cref="DefaultLane" /> on the calling worker once no hold is in effect, composing again
    ///     after each preemption.
    /// </summary>
    /// <typeparam name="TResult">The producer's result.</typeparam>
    /// <param name="request">What is being drawn.</param>
    /// <param name="render">The producer; it observes the token it is given and lets cancellation leave.</param>
    /// <param name="sessionToken">The worker's source-retirement token.</param>
    /// <returns>The producer's result from the first attempt no hold interrupted.</returns>
    /// <exception cref="OperationCanceledException">
    ///     The source retired (the exception's token is then the session's, which Shared's loader expects), or the tile
    ///     was abandoned (the exception's token is then the tile's own, so the session's handler does not claim it).
    /// </exception>
    internal TResult Run<TResult>(TRequest request, Func<CancellationToken, TResult> render,
        CancellationToken sessionToken)
    {
        return DefaultLane.Run(request, render, sessionToken);
    }

    /// <summary>Counts one pause of a lane.</summary>
    /// <param name="lane">A lane of this scheduler.</param>
    /// <returns>The pause; disposing it more than once releases it once.</returns>
    internal IDisposable PauseLane(ActorTileLane<TRequest> lane)
    {
        ArgumentNullException.ThrowIfNull(lane);
        lock (_gate)
        {
            lane.PauseCount++;
        }

        return new Hold(this, lane);
    }

    /// <summary>Stops every waiting or running tile of one lane whose request its owner no longer wants.</summary>
    /// <param name="lane">A lane of this scheduler.</param>
    /// <param name="isUnwanted">Evaluated under the scheduler's lock; it must be quick and must not block.</param>
    /// <returns>The requests stopped by this call.</returns>
    internal TRequest[] AbandonInLane(ActorTileLane<TRequest> lane, Func<TRequest, bool> isUnwanted)
    {
        ArgumentNullException.ThrowIfNull(lane);
        ArgumentNullException.ThrowIfNull(isUnwanted);
        var abandoned = new List<TRequest>();
        lock (_gate)
        {
            foreach (var attempt in _attempts)
            {
                if (!ReferenceEquals(attempt.Lane, lane) || attempt.IsAbandoned || !isUnwanted(attempt.Request))
                {
                    continue;
                }

                attempt.Abandon();
                abandoned.Add(attempt.Request);
            }
        }

        return [.. abandoned];
    }

    /// <summary>Draws one tile of one lane on the calling worker once no hold is in effect, composing again after each preemption.</summary>
    /// <typeparam name="TResult">The producer's result.</typeparam>
    /// <param name="lane">A lane of this scheduler.</param>
    /// <param name="request">What is being drawn.</param>
    /// <param name="render">The producer; it observes the token it is given and lets cancellation leave.</param>
    /// <param name="sessionToken">The worker's source-retirement token.</param>
    /// <returns>The producer's result from the first attempt no hold interrupted.</returns>
    /// <exception cref="OperationCanceledException">The source retired, or the tile was abandoned (see <see cref="Run{TResult}" />).</exception>
    internal TResult RunInLane<TResult>(ActorTileLane<TRequest> lane, TRequest request,
        Func<CancellationToken, TResult> render, CancellationToken sessionToken)
    {
        ArgumentNullException.ThrowIfNull(lane);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(render);
        var attempt = new Attempt(request, lane);
        try
        {
            lock (_gate)
            {
                _attempts.Add(attempt);
            }

            // Monitor.Wait observes no token: a retiring source or an abandoned tile wakes the waiting worker itself.
            using var wake = CancellationTokenSource.CreateLinkedTokenSource(sessionToken, attempt.AbandonToken);
            using var wakeRegistration = wake.Token.Register(WakeWaiters);
            while (true)
            {
                var turn = WaitForTurn(attempt, sessionToken);
                try
                {
                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                        sessionToken, attempt.AbandonToken, turn.Token);
                    return render(linked.Token);
                }
                catch (OperationCanceledException) when (!sessionToken.IsCancellationRequested && attempt.IsAbandoned)
                {
                    throw Abandoned(attempt);
                }
                catch (OperationCanceledException) when (!sessionToken.IsCancellationRequested &&
                                                         turn.IsCancellationRequested)
                {
                    // A foreground hold interrupted this attempt: wait until the holds clear, then compose again.
                    Interlocked.Increment(ref _preemptions);
                }
                finally
                {
                    EndTurn(attempt, turn);
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _attempts.Remove(attempt);
            }

            attempt.Dispose();
        }
    }

    /// <summary>Blocks the worker until no foreground hold and no pause of its lane is in effect, then opens one cancellable turn.</summary>
    /// <param name="attempt">The waiting attempt.</param>
    /// <param name="sessionToken">The worker's source-retirement token.</param>
    /// <returns>The turn's preemption source, owned by the caller until <see cref="EndTurn" />.</returns>
    private CancellationTokenSource WaitForTurn(Attempt attempt, CancellationToken sessionToken)
    {
        lock (_gate)
        {
            while (true)
            {
                sessionToken.ThrowIfCancellationRequested();
                if (attempt.IsAbandoned)
                {
                    throw Abandoned(attempt);
                }

                if (_foregroundHolds == 0 && attempt.Lane.PauseCount == 0)
                {
                    return attempt.BeginTurn();
                }

                Monitor.Wait(_gate);
            }
        }
    }

    /// <summary>Withdraws a turn under the lock before releasing its source, so no hold can cancel a released source.</summary>
    /// <param name="attempt">The attempt that owned the turn.</param>
    /// <param name="turn">The turn's preemption source.</param>
    private void EndTurn(Attempt attempt, CancellationTokenSource turn)
    {
        lock (_gate)
        {
            attempt.EndTurn(turn);
        }

        turn.Dispose();
    }

    /// <summary>Releases one foreground hold, or one pause of a lane, and wakes the waiting workers to look again.</summary>
    /// <param name="pausedLane">The lane whose pause is released, or null for a foreground hold.</param>
    private void Release(ActorTileLane<TRequest>? pausedLane)
    {
        lock (_gate)
        {
            if (pausedLane is null)
            {
                _foregroundHolds--;
            }
            else
            {
                pausedLane.PauseCount--;
            }

            // A release can let one lane run while another stays paused, so every waiter checks its own lane again.
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>
    ///     Cancels a source and runs every callback even if one throws. The only callbacks this scheduler registers are
    ///     its own linked sources; a failing callback a producer added must not leave a hold counted without its owner.
    /// </summary>
    /// <param name="source">The turn or abandonment source to cancel.</param>
    private static void CancelAll(CancellationTokenSource source)
    {
        try
        {
            source.Cancel(throwOnFirstException: false);
        }
        catch (AggregateException)
        {
            // Every callback has already run and the source is cancelled; the producer observes it at its next check.
        }
    }

    /// <summary>Wakes waiting workers so they observe a retired source or an abandoned tile.</summary>
    private void WakeWaiters()
    {
        lock (_gate)
        {
            Monitor.PulseAll(_gate);
        }
    }

    /// <summary>Counts and describes one abandonment, carrying the tile's own token rather than the session's.</summary>
    /// <param name="attempt">The abandoned attempt.</param>
    /// <returns>The exception to throw.</returns>
    private OperationCanceledException Abandoned(Attempt attempt)
    {
        Interlocked.Increment(ref _abandonments);
        return new OperationCanceledException(
            "The actor tile is no longer shown; it was stopped without a result.", attempt.AbandonToken);
    }

    /// <summary>One request on one worker: its lane, its abandonment source and, while it composes, its turn's preemption source.</summary>
    /// <param name="request">What is being drawn.</param>
    /// <param name="lane">The lane the request is drawn in.</param>
    private sealed class Attempt(TRequest request, ActorTileLane<TRequest> lane) : IDisposable
    {
        private readonly CancellationTokenSource _abandon = new();

        /// <summary>What is being drawn.</summary>
        internal TRequest Request { get; } = request;

        /// <summary>The lane the request is drawn in; only its owner pauses or abandons it.</summary>
        internal ActorTileLane<TRequest> Lane { get; } = lane;

        /// <summary>Cancelled when the owner abandons the tile.</summary>
        internal CancellationToken AbandonToken => _abandon.Token;

        /// <summary>Whether the owner abandoned the tile.</summary>
        internal bool IsAbandoned => _abandon.IsCancellationRequested;

        /// <summary>The preemption source of the turn in flight; read, cancelled and replaced only under the gate.</summary>
        internal CancellationTokenSource? Turn { get; private set; }

        /// <summary>Opens a turn; called under the gate.</summary>
        /// <returns>The turn's preemption source.</returns>
        internal CancellationTokenSource BeginTurn()
        {
            Turn = new CancellationTokenSource();
            return Turn;
        }

        /// <summary>Closes the given turn; called under the gate.</summary>
        /// <param name="turn">The turn being closed.</param>
        internal void EndTurn(CancellationTokenSource turn)
        {
            if (ReferenceEquals(Turn, turn))
            {
                Turn = null;
            }
        }

        /// <summary>Requests abandonment; called under the gate while the attempt is registered.</summary>
        internal void Abandon()
        {
            CancelAll(_abandon);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _abandon.Dispose();
        }
    }

    /// <summary>One foreground hold or lane pause; releases its count once.</summary>
    /// <param name="owner">The scheduler that counted it.</param>
    /// <param name="pausedLane">The paused lane, or null for a foreground hold.</param>
    private sealed class Hold(ActorTileScheduler<TRequest> owner, ActorTileLane<TRequest>? pausedLane) : IDisposable
    {
        private int _released;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                owner.Release(pausedLane);
            }
        }
    }
}

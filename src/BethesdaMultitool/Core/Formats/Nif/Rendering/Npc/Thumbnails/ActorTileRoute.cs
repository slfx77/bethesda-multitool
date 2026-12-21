using BethesdaMultitool.Core.Orchestration;
using Slfx77.Multitool.Core.Caching;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     One actor service's tile route, shared by every gallery that shows its actors (plan slice A9): the Actors tab's
///     thumbnail view and the Assets pane's actor nodes draw through the same producer (and so the same disk cache, plan
///     slice A4), under the same <see cref="ActorThumbnailKey" />, and through one in-memory tile cache in front of the
///     producer, so a tile composed for one gallery is shown by the other and no tile is composed twice.
///     <list type="bullet">
///         <item>
///             Every result, drawn or declined, is kept in a bounded LRU keyed by the full tile identity. A cached tile is
///             served at once, without waiting for a turn, even while a foreground hold keeps compositions back. The
///             galleries' own Shared caches wrap the same pixel buffers, so a tile's pixels are held once.
///         </item>
///         <item>
///             One composition per key at a time. A gallery that finds the other composing the same tile waits for it
///             inside its own turn of the scheduler, so a foreground hold, its abandonment or its session still ends the
///             wait; when the composing attempt ends without a result (interrupted, abandoned, failed) the waiter composes
///             it itself.
///         </item>
///         <item>
///             A composition that throws is not cached here; the gallery that asked shows its failure, as before.
///         </item>
///         <item>
///             Each gallery draws in its own <see cref="ActorTileLane{TRequest}" /> of the Actors tab's scheduler, so the
///             selected actor's 3D view, in either pane, still comes first.
///         </item>
///     </list>
///     <para>
///         The Actors tab's tile loader owns the route with its actor service. Retiring it (<see cref="RetireAsync" />)
///         refuses new compositions and completes once the ones in flight have returned; the loader retires it after its
///         own worker has drained and before it disposes the disk cache, so the service is released only after the Assets
///         pane has stopped composing through it.
///     </para>
/// </summary>
internal sealed class ActorTileRoute
{
    /// <summary>The cached tiles: the Actors tab's own bound, about 512 tiles of 96 x 96 RGBA.</summary>
    internal const int MaximumCachedTiles = 512;

    /// <summary>The cached bytes, independent of either gallery's Shared cache.</summary>
    internal const long MaximumCachedBytes = 32L * 1024 * 1024;

    /// <summary>How often a waiting gallery looks at its token while the other composes the same tile.</summary>
    private static readonly TimeSpan FlightPoll = TimeSpan.FromMilliseconds(50);

    private readonly Dictionary<ActorThumbnailKey, object> _flights = [];
    private readonly object _gate = new();
    private readonly IActorTileProducer _producer;
    private readonly ActorTileScheduler<ActorThumbnailRequest> _scheduler;
    private readonly BoundedLruCache<ActorThumbnailKey, ActorTileResult> _tiles;
    private readonly UserDrain _users = new();
    private long _compositions;

    /// <summary>Opens the route of one actor service.</summary>
    /// <param name="producer">The Actors tab's tile producer for the service.</param>
    /// <param name="source">The stated sources every key of this route carries.</param>
    /// <param name="scheduler">The Actors tab's scheduler, whose foreground holds every lane obeys.</param>
    /// <param name="maximumCachedTiles">The cached tiles, positive.</param>
    /// <param name="maximumCachedBytes">The cached pixel bytes, positive.</param>
    internal ActorTileRoute(IActorTileProducer producer, ActorThumbnailSourceIdentity source,
        ActorTileScheduler<ActorThumbnailRequest> scheduler, int maximumCachedTiles = MaximumCachedTiles,
        long maximumCachedBytes = MaximumCachedBytes)
    {
        ArgumentNullException.ThrowIfNull(producer);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scheduler);
        _producer = producer;
        _scheduler = scheduler;
        Source = source;
        _tiles = new BoundedLruCache<ActorThumbnailKey, ActorTileResult>(maximumCachedTiles, maximumCachedBytes,
            static result => result.Image?.Pixels.Length ?? 0);
    }

    /// <summary>The stated sources every tile of this route is composed from.</summary>
    internal ActorThumbnailSourceIdentity Source { get; }

    /// <summary>How every tile of this route is drawn.</summary>
    internal ActorThumbnailRecipe Recipe => _producer.Recipe;

    /// <summary>Compositions started, interrupted ones included; a tile served from the cache starts none.</summary>
    internal long Compositions => Interlocked.Read(ref _compositions);

    /// <summary>The cache's resident totals and lifetime counters, for the diagnostics row and memory pressure.</summary>
    internal CacheStatistics CacheStatistics => _tiles.Statistics;

    /// <summary>Whether the route has been retired with its actor service.</summary>
    internal bool IsRetired => _users.IsRetired;

    /// <summary>The request a gallery hands its loader for one actor: equal to the other gallery's for the same actor.</summary>
    /// <param name="actor">A row of the route's actor service.</param>
    /// <returns>The request, keyed by this route's sources and recipe and the row's FormID.</returns>
    /// <param name="preview">The selected appearance, if the inspector has applied one.</param>
    internal ActorThumbnailRequest CreateRequest(NpcListItem actor, ActorPortraitPreview? preview = null)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return new ActorThumbnailRequest(new ActorThumbnailKey(Source, actor.FormId, Recipe, preview), actor);
    }

    /// <summary>Opens a lane for another gallery on the Actors tab's scheduler.</summary>
    /// <returns>The lane; only that gallery pauses or abandons its tiles.</returns>
    internal ActorTileLane<ActorThumbnailRequest> CreateLane()
    {
        return _scheduler.CreateLane();
    }

    /// <summary>
    ///     Serves a cached tile at once, or composes it on the calling worker in the caller's lane, once per key across
    ///     every gallery, and caches the result.
    /// </summary>
    /// <param name="request">A request of this route (<see cref="CreateRequest" />, or one equal to it).</param>
    /// <param name="lane">The calling gallery's lane of the Actors tab's scheduler.</param>
    /// <param name="sessionToken">The calling worker's source-retirement token.</param>
    /// <returns>The drawn tile, or the reason it cannot be drawn.</returns>
    /// <exception cref="ArgumentException">The request names another source or recipe.</exception>
    /// <exception cref="OperationCanceledException">
    ///     The worker's source retired, the tile was abandoned in its lane, or the route has retired and the tile is not
    ///     cached.
    /// </exception>
    internal ActorTileResult Draw(ActorThumbnailRequest request, ActorTileLane<ActorThumbnailRequest> lane,
        CancellationToken sessionToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lane);
        if (!Source.Equals(request.Key.Source) || !Recipe.Equals(request.Key.Recipe))
        {
            throw new ArgumentException("The request names a tile of another actor source or recipe.", nameof(request));
        }

        if (_tiles.TryGet(request.Key, out var cached))
        {
            return cached;
        }

        if (!_users.TryEnter())
        {
            throw new OperationCanceledException("The actor tile route retired with its actor service.");
        }

        try
        {
            return lane.Run(request, token => Compose(request, token), sessionToken);
        }
        finally
        {
            _users.Exit();
        }
    }

    /// <summary>Refuses new compositions and completes once the ones in flight have returned; it never faults.</summary>
    /// <returns>The retirement, the same task on every call.</returns>
    internal Task RetireAsync()
    {
        return _users.RetireAsync();
    }

    /// <summary>Drops every cached tile toward a byte target, for memory pressure; the galleries keep what they show.</summary>
    /// <param name="targetBytes">The resident bytes to keep at most.</param>
    /// <returns>The bytes released.</returns>
    internal long TrimToBytes(long targetBytes)
    {
        return _tiles.TrimToBytes(targetBytes);
    }

    /// <summary>Drops every cached tile; the loader calls it once the route has retired.</summary>
    internal void ClearCache()
    {
        _tiles.Clear();
    }

    /// <summary>Composes the tile once per key inside the caller's turn, or waits for the gallery already composing it.</summary>
    /// <param name="request">The tile.</param>
    /// <param name="token">The caller's turn, abandonment and session, linked.</param>
    /// <returns>The result.</returns>
    private ActorTileResult Compose(ActorThumbnailRequest request, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (_tiles.TryGet(request.Key, out var cached))
            {
                return cached;
            }

            var flight = new object();
            object? running;
            lock (_gate)
            {
                if (!_flights.TryGetValue(request.Key, out running))
                {
                    _flights.Add(request.Key, flight);
                }
            }

            if (running is not null)
            {
                // The other gallery is composing this tile: its result is cached when it returns, and when it ends
                // without one this caller composes it on the next pass.
                WaitForFlight(request.Key, running, token);
                continue;
            }

            try
            {
                Interlocked.Increment(ref _compositions);
                var result = request.Key.Preview is { } preview
                    ? _producer.RenderPreview(preview, token)
                    : _producer.Render(request.Actor, token);
                _tiles.Set(request.Key, result);
                return result;
            }
            finally
            {
                lock (_gate)
                {
                    _flights.Remove(request.Key);
                    Monitor.PulseAll(_gate);
                }
            }
        }
    }

    /// <summary>Waits until a composition of the key has ended, observing the caller's token between short waits.</summary>
    /// <param name="key">The tile.</param>
    /// <param name="flight">The composition being waited for.</param>
    /// <param name="token">The caller's turn, abandonment and session, linked.</param>
    private void WaitForFlight(ActorThumbnailKey key, object flight, CancellationToken token)
    {
        lock (_gate)
        {
            while (_flights.TryGetValue(key, out var running) && ReferenceEquals(running, flight))
            {
                token.ThrowIfCancellationRequested();
                Monitor.Wait(_gate, FlightPoll);
            }
        }
    }
}

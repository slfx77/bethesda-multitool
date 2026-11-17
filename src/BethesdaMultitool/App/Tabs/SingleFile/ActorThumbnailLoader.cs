using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Microsoft.UI.Dispatching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Connects one actor service's tile producer to Shared's bounded thumbnail worker and in-memory cache (plan slice
///     A3), modeled on <see cref="AssetThumbnailLoader" />.
///     <para>
///         Shared runs one dedicated newest-first worker per session (NewestFirstWorker: the newest request is taken
///         first, the oldest waiting request is dropped past 512), skips a tile that is no longer realized when its turn
///         comes (ThumbnailLoader.Work), and keys its byte-bounded cache by the stable actor row within this immutable
///         source/recipe session. The route and disk caches retain the full <see cref="ActorThumbnailKey" />. Both galleries retain their existing workers and scheduler
///         lanes. Their producer serializes native captures on one fixed owner thread so failed native retirement can
///         be retried safely. Every composition goes through <see cref="ActorTileScheduler{TRequest}" />, which keeps
///         tiles behind the selected actor.
///     </para>
///     <para>
///         Each loader registers its own cache observation and completes it when it has drained, so a replacement loader
///         never waits for its predecessor; while both exist the diagnostics show two rows.
///     </para>
///     <para>
///         Each loader also owns its open's <see cref="ActorTilePersistence" /> (plan slice A4). Qualified native tiles
///         state composition and GPU texture dependencies after capture retirement. Unsupported games or presentation
///         profiles remain memory-only. Persistence is disposed after the route and native producer have drained.
///     </para>
///     <para>
///         The producer is reached through the service's <see cref="ActorTileRoute" /> (plan slice A9), which the Assets
///         pane's actor nodes draw through as well: one in-memory tile cache in front of the producer, one composition per
///         tile across both panes, each pane in its own lane of the scheduler (this gallery's is the scheduler's default
///         lane). The route is retired after this worker has drained and before the persistence is disposed, so the
///         Assets pane's compositions have returned before the service can be released.
///     </para>
/// </summary>
internal sealed class ActorThumbnailLoader : IAsyncDisposable
{
    private readonly TaskCompletionSource _retirementCompleted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    [SuppressMessage("Usage", "CA2213", Justification =
        "DisposeAsync awaits the captured producer alias after route drain; a failure retains it and all source prerequisites for retry.")]
    private NativeActorTileProducer? _nativeProducer;

    /// <summary>Completes only after every tile user and owned capture resource has successfully retired.</summary>
    internal Task RetirementCompleted => _retirementCompleted.Task;

    /// <summary>The bounded physical extent shared by BMT's ordinary and actor gallery artwork.</summary>
    internal static int CellPixelsForScale(double scale) => (int)Math.Clamp(
        Math.Ceiling(ThumbnailGallery.ThumbnailCellDips * (double.IsFinite(scale) && scale > 0 ? scale : 1)), 1, 1024);

    /// <summary>The diagnostics row this loader's cache reports under.</summary>
    internal const string ResourceName = "ActorGalleryThumbnails";

    /// <summary>The diagnostics row the tile route's shared cache reports under (plan slice A9).</summary>
    internal const string RouteResourceName = "ActorTileRoute";

    /// <summary>About 512 tiles of 96 x 96 RGBA (36 KiB each) fit well inside the byte bound.</summary>
    private const int MaximumCacheEntries = 512;

    /// <summary>The per-source resident bound Shared enforces, independent of any disk cache.</summary>
    private const long MaximumCacheBytes = 32L * 1024 * 1024;

    /// <summary>Shown under a tile whose composition failed; the exception type is the argument.</summary>
    private const string RenderFailedReason = "ActorGallery_RenderFailed";

    private readonly ThumbnailLoader<NpcListItem> _loader;
    private readonly ThumbnailCacheObservation _observation;
    private readonly ThumbnailCacheObservation _routeObservation;
    private readonly ActorTileScheduler<ActorThumbnailRequest> _scheduler;
    [SuppressMessage("Usage", "CA2213", Justification =
        "DisposeAsync disposes the captured persistence alias only after the route and native producer have retired successfully.")]
    private ActorTilePersistence? _persistence;
    private ActorTileRoute? _route;
    private bool _started;

    /// <summary>Registers the worker's cache with the memory-pressure registry before any composition can start.</summary>
    /// <param name="dispatcher">The Actors tab's dispatcher, used only to publish finished tiles.</param>
    /// <param name="deviceScale">The display scale the tiles are presented at.</param>
    /// <param name="scheduler">The tab's scheduler, shared with the 3D view's foreground holds.</param>
    internal ActorThumbnailLoader(DispatcherQueue dispatcher, double deviceScale,
        ActorTileScheduler<ActorThumbnailRequest> scheduler)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _loader = new ThumbnailLoader<NpcListItem>(dispatcher, CellPixelsForScale(deviceScale), deviceScale,
            MaximumCacheEntries, MaximumCacheBytes);
        _scheduler = scheduler;
        _observation = new ThumbnailCacheObservation(ResourceRegistry.Instance, ResourceName);
        _observation.Attach(this, () => _loader.CacheStatistics, _loader.TrimCacheToBytes);
        _routeObservation = new ThumbnailCacheObservation(ResourceRegistry.Instance, RouteResourceName);
    }

    /// <summary>
    ///     The tile route of this loader's session, which the Assets pane's actor nodes draw through (plan slice A9); null
    ///     before <see cref="BeginSession" />.
    /// </summary>
    internal ActorTileRoute? Route => _route;

    /// <summary>
    ///     Starts the one session this loader serves: the full-actor native producer over the actor service and its
    ///     bounded in-memory tile route. The service must outlive the loader's successful drain.
    /// </summary>
    /// <param name="service">The Actors tab's actor service.</param>
    /// <param name="source">The stated sources of that service, which every tile key of the route carries.</param>
    /// <param name="recipe">How every tile of this session is drawn.</param>
    /// <param name="records">The record files the service was built from, as stated when it was attached.</param>
    internal void BeginSession(NpcBrowserService service, ActorThumbnailSourceIdentity source,
        ActorThumbnailRecipe recipe, ActorRecordSources records)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(records);
        if (_started)
        {
            throw new InvalidOperationException("An actor thumbnail loader serves exactly one actor service.");
        }

        _started = true;
        _persistence = ActorTilePersistence.Begin(records, service.TileDependencyRefusal, recipe,
            ApplicationThumbnailStorage.Thumbnails, ApplicationThumbnailStorage.ActorTileManifests);
        var producer = new NativeActorTileProducer(service, recipe, _persistence);
        _nativeProducer = producer;
        var route = new ActorTileRoute(producer, source, _scheduler);
        _routeObservation.Attach(route, () => route.CacheStatistics, route.TrimToBytes);
        _route = route;

        // Disposal cancels the session itself (ThumbnailSession.DisposeAsync), so no separate retirement token is needed.
        _loader.BeginContentSession((actor, _, token) => Decode(route, route.CreateRequest(actor), token), CancellationToken.None);
    }

    /// <summary>Queues one realized current tile; Shared drops duplicates and tiles that already have artwork.</summary>
    /// <param name="item">The tile the gallery realized.</param>
    internal void Request(ActorGalleryItem item)
    {
        _loader.Request(item);
    }

    /// <summary>Stops the waiting or running tiles whose requests the gallery no longer shows.</summary>
    /// <param name="isUnwanted">Evaluated on the calling (UI) thread under the scheduler's lock.</param>
    /// <returns>The requests stopped; the Assets pane's tiles, in their own lane, are never offered.</returns>
    internal ActorThumbnailRequest[] AbandonWhere(Func<ActorThumbnailRequest, bool> isUnwanted)
    {
        return _scheduler.AbandonWhere(isUnwanted);
    }

    /// <summary>
    ///     Cancels and drains the worker, retires the tile route (the Assets pane's compositions return first), retires
    ///     the native producer on its fixed thread, then stops hashing and completes the cache observations. Only then
    ///     does the stable success gate permit the actor service to be released.
    /// </summary>
    /// <returns>
    ///     Completion of the drain, resumed on the caller's context as the asset browser's loader does. A failed drain
    ///     leaves the observation registered and rethrows.
    /// </returns>
    public async ValueTask DisposeAsync()
    {
        try
        {
            await _loader.DisposeAsync();
        }
        finally
        {
            if (_route is { } route)
            {
                await route.RetireAsync();
            }

            if (_nativeProducer is { } producer)
            {
                // Failure retains the fixed thread and its borrowed source before any prerequisite is released.
                await producer.DisposeAsync();
            }

            if (_route is { } retiredRoute)
            {
                retiredRoute.ClearCache();
                _routeObservation.CompleteRetirement(retiredRoute);
                Logger.Instance.Info("[ActorGallery] tile route retired; compositions={0}.", retiredRoute.Compositions);
            }

            if (_persistence is { } persistence)
            {
                persistence.Dispose();
                Logger.Instance.Info("[ActorGallery] tile disk cache {0}.", persistence.Describe());
            }
        }

        _observation.CompleteRetirement(this);
        _observation.CompleteBrowserRetirement();
        _routeObservation.CompleteBrowserRetirement();
        _retirementCompleted.TrySetResult();
    }

    /// <summary>Draws one tile on Shared's worker through the route, in this gallery's lane of the scheduler.</summary>
    /// <param name="route">The service's tile route.</param>
    /// <param name="request">The tile's identity and row.</param>
    /// <param name="sessionToken">Shared's session token; cancelled when this loader retires.</param>
    /// <returns>
    ///     The pixels, or a declined result with its reason. Either is cached for the session, so a composition that failed
    ///     is not repeated on every realization. Cancellation leaves as an exception and is never cached: a retired
    ///     session's is handled by Shared, and an abandoned tile's (carrying the tile's own token) reaches the worker's
    ///     fault handler, which discards the request so the tile is asked for again when it is realized again.
    /// </returns>
    private ThumbnailContent Decode(ActorTileRoute route, ActorThumbnailRequest request,
        CancellationToken sessionToken)
    {
        ActorTileResult result;
        try
        {
            result = route.Draw(request, _scheduler.DefaultLane, sessionToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Logger.Instance.Warn("[ActorGallery] tile composition failed formId=0x{0:X8}: {1}",
                request.Actor.FormId, error.Message);
            return new ThumbnailContent(null, [DocumentText.Resource(RenderFailedReason, error.GetType().Name)]);
        }

        return result.Image is { } image
            ? new ThumbnailContent(image)
            : new ThumbnailContent(null,
                [DocumentText.Resource(result.ReasonKey ?? NpcSpriteActorTileProducer.NoGeometryReason)]);
    }
}

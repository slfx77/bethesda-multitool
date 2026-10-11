using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Microsoft.UI.Dispatching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Connects one actor service's tile producer to Shared's bounded thumbnail worker and in-memory cache (plan slice
///     A3), modeled on <see cref="AssetThumbnailLoader" />.
///     <para>
///         Shared runs one dedicated newest-first worker per session (NewestFirstWorker: the newest request is taken
///         first, the oldest waiting request is dropped past 512), skips a tile that is no longer realized when its turn
///         comes (ThumbnailLoader.Work), and keys its byte-bounded cache by <see cref="ActorThumbnailRequest" /> equality,
///         which is the full <see cref="ActorThumbnailKey" />. One worker is also the concurrency cap: every composition
///         serializes on the actor service's operation gate anyway, so a second worker would only queue on that monitor
///         beside the 3D view. Every composition goes through <see cref="ActorTileScheduler{TRequest}" />, which keeps
///         tiles behind the selected actor.
///     </para>
///     <para>
///         Each loader registers its own cache observation and completes it when it has drained, so a replacement loader
///         never waits for its predecessor; while both exist the diagnostics show two rows.
///     </para>
///     <para>
///         Each loader also owns its open's <see cref="ActorTilePersistence" /> (plan slice A4): tiles are stored in, and
///         served from, the application's shared thumbnail storage (<see cref="ApplicationThumbnailStorage" />, the owner
///         the asset browser's loader uses too) under their full identity. The persistence is disposed after the worker
///         has drained.
///     </para>
/// </summary>
internal sealed class ActorThumbnailLoader : IAsyncDisposable
{
    /// <summary>The decoded edge in device pixels: the asset browser's cell (AssetBrowserTab.ThumbnailCellPixels).</summary>
    internal const int CellPixels = 96;

    /// <summary>The diagnostics row this loader's cache reports under.</summary>
    internal const string ResourceName = "ActorGalleryThumbnails";

    /// <summary>About 512 tiles of 96 x 96 RGBA (36 KiB each) fit well inside the byte bound.</summary>
    private const int MaximumCacheEntries = 512;

    /// <summary>The per-source resident bound Shared enforces, independent of any disk cache.</summary>
    private const long MaximumCacheBytes = 32L * 1024 * 1024;

    /// <summary>Shown under a tile whose composition failed; the exception type is the argument.</summary>
    private const string RenderFailedReason = "ActorGallery_RenderFailed";

    private readonly ThumbnailLoader<ActorThumbnailRequest> _loader;
    private readonly ThumbnailCacheObservation _observation;
    private readonly ActorTileScheduler<ActorThumbnailRequest> _scheduler;
    private ActorTilePersistence? _persistence;
    private bool _started;

    /// <summary>Registers the worker's cache with the memory-pressure registry before any composition can start.</summary>
    /// <param name="dispatcher">The Actors tab's dispatcher, used only to publish finished tiles.</param>
    /// <param name="deviceScale">The display scale the tiles are presented at.</param>
    /// <param name="scheduler">The tab's scheduler, shared with the 3D view's foreground holds.</param>
    internal ActorThumbnailLoader(DispatcherQueue dispatcher, double deviceScale,
        ActorTileScheduler<ActorThumbnailRequest> scheduler)
    {
        ArgumentNullException.ThrowIfNull(scheduler);
        _loader = new ThumbnailLoader<ActorThumbnailRequest>(dispatcher, CellPixels, deviceScale,
            MaximumCacheEntries, MaximumCacheBytes);
        _scheduler = scheduler;
        _observation = new ThumbnailCacheObservation(ResourceRegistry.Instance, ResourceName);
        _observation.Attach(this, () => _loader.CacheStatistics, _loader.TrimCacheToBytes);
    }

    /// <summary>
    ///     Starts the one session this loader serves: the CPU producer over the actor service, through the open's disk
    ///     cache. The service must outlive the loader's drain.
    /// </summary>
    /// <param name="service">The Actors tab's actor service.</param>
    /// <param name="recipe">How every tile of this session is drawn.</param>
    /// <param name="records">The record files the service was built from, as stated when it was attached.</param>
    internal void BeginSession(NpcBrowserService service, ActorThumbnailRecipe recipe, ActorRecordSources records)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(records);
        if (_started)
        {
            throw new InvalidOperationException("An actor thumbnail loader serves exactly one actor service.");
        }

        _started = true;
        var composer = new NpcBrowserSpriteComposer(service);
        _persistence = ActorTilePersistence.Begin(records, composer.DependencyRefusal, recipe,
            ApplicationThumbnailStorage.Thumbnails, ApplicationThumbnailStorage.ActorTileManifests);
        var producer = new NpcSpriteActorTileProducer(composer, recipe, _persistence);

        // Disposal cancels the session itself (ThumbnailSession.DisposeAsync), so no separate retirement token is needed.
        _loader.BeginContentSession((request, _, token) => Decode(producer, request, token), CancellationToken.None);
    }

    /// <summary>Queues one realized current tile; Shared drops duplicates and tiles that already have artwork.</summary>
    /// <param name="item">The tile the gallery realized.</param>
    internal void Request(ActorGalleryItem item)
    {
        _loader.Request(item);
    }

    /// <summary>Stops the waiting or running tiles whose requests the gallery no longer shows.</summary>
    /// <param name="isUnwanted">Evaluated on the calling (UI) thread under the scheduler's lock.</param>
    /// <returns>The requests stopped.</returns>
    internal ActorThumbnailRequest[] AbandonWhere(Func<ActorThumbnailRequest, bool> isUnwanted)
    {
        return _scheduler.AbandonWhere(isUnwanted);
    }

    /// <summary>
    ///     Cancels and drains the worker, stops the open's background hashing, then completes the cache observation; the
    ///     service may be released after.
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
            if (_persistence is { } persistence)
            {
                persistence.Dispose();
                Logger.Instance.Info("[ActorGallery] tile disk cache {0}.", persistence.Describe());
            }
        }

        _observation.CompleteRetirement(this);
        _observation.CompleteBrowserRetirement();
    }

    /// <summary>Draws one tile on Shared's worker through the scheduler.</summary>
    /// <param name="producer">The tile producer.</param>
    /// <param name="request">The tile's identity and row.</param>
    /// <param name="sessionToken">Shared's session token; cancelled when this loader retires.</param>
    /// <returns>
    ///     The pixels, or a declined result with its reason. Either is cached for the session, so a composition that failed
    ///     is not repeated on every realization. Cancellation leaves as an exception and is never cached: a retired
    ///     session's is handled by Shared, and an abandoned tile's (carrying the tile's own token) reaches the worker's
    ///     fault handler, which discards the request so the tile is asked for again when it is realized again.
    /// </returns>
    private ThumbnailContent Decode(IActorTileProducer producer, ActorThumbnailRequest request,
        CancellationToken sessionToken)
    {
        ActorTileResult result;
        try
        {
            result = _scheduler.Run(request, token => producer.Render(request.Actor, token), sessionToken);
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

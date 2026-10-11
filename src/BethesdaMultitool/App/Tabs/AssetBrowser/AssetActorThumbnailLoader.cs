using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Microsoft.UI.Dispatching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     Draws the Assets pane's actor tiles (plan slice A9) through the Actors tab's tile route: the same in-memory tile
///     cache, keys, producer and disk cache as that tab's thumbnail view (<see cref="ActorTileRoute" />), so a tile drawn in
///     one pane shows in the other and none is composed twice.
///     <para>
///         The tiles are asset gallery items, so Shared's worker and session cache here are the asset browser's kind
///         (<c>ThumbnailLoader&lt;AssetNode&gt;</c>), separate from the file thumbnails' loader so an actor composition
///         never holds a texture back. Each request is the one the Actors tab would make for the same actor
///         (<see cref="ActorTileRoute.CreateRequest" />), drawn in a lane of its own on the Actors tab's scheduler: the
///         selected actor's 3D view in either pane still comes first, and a hidden Actors-tab gallery does not stall these
///         tiles. A tile the gallery no longer shows is skipped by Shared's worker; the one in flight finishes or is stopped
///         by <see cref="AbandonAll" /> when the gallery leaves the plugin's actors.
///     </para>
///     <para>
///         One loader serves one branch of actors. The Assets pane disposes it when the branch goes; the route's own
///         retirement, which the Actors tab's loader performs before its actor service is released, waits for any draw
///         still in flight.
///     </para>
/// </summary>
internal sealed class AssetActorThumbnailLoader : IAsyncDisposable
{
    /// <summary>The diagnostics row this loader's cache reports under.</summary>
    internal const string ResourceName = "AssetBrowserActorThumbnails";

    /// <summary>About 512 tiles of 96 x 96 RGBA (36 KiB each) fit well inside the byte bound, as in the Actors tab.</summary>
    private const int MaximumCacheEntries = 512;

    /// <summary>The per-branch resident bound Shared enforces; the pixels are the route's, shared, not copied.</summary>
    private const long MaximumCacheBytes = 32L * 1024 * 1024;

    /// <summary>Shown under a tile whose composition failed; the exception type is the argument.</summary>
    private const string RenderFailedReason = "ActorGallery_RenderFailed";

    private readonly ActorTileLane<ActorThumbnailRequest> _lane;
    private readonly ThumbnailLoader<AssetNode> _loader;
    private readonly ThumbnailCacheObservation _observation;
    private readonly Dictionary<AssetNode, ActorThumbnailRequest> _requests;
    private readonly ActorTileRoute _route;

    /// <summary>Starts drawing one branch's tiles; the requests are made here, on the UI thread, and only read by the worker.</summary>
    /// <param name="dispatcher">The Assets pane's dispatcher, used only to publish finished tiles.</param>
    /// <param name="deviceScale">The display scale the tiles are presented at.</param>
    /// <param name="route">The Actors tab's tile route for the branch's record source.</param>
    /// <param name="branch">The actors the plugin node lists.</param>
    internal AssetActorThumbnailLoader(DispatcherQueue dispatcher, double deviceScale, ActorTileRoute route,
        AssetActorBranch branch)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(branch);
        _route = route;
        _lane = route.CreateLane();
        _requests = new Dictionary<AssetNode, ActorThumbnailRequest>(branch.Actors.Count,
            ReferenceEqualityComparer.Instance);
        foreach (var node in branch.Actors)
        {
            if (branch.TryGetActor(node, out var actor))
            {
                _requests.Add(node, route.CreateRequest(actor));
            }
        }

        _loader = new ThumbnailLoader<AssetNode>(dispatcher, route.Recipe.CellPixels, deviceScale,
            MaximumCacheEntries, MaximumCacheBytes);
        _observation = new ThumbnailCacheObservation(ResourceRegistry.Instance, ResourceName);
        _observation.Attach(this, () => _loader.CacheStatistics, _loader.TrimCacheToBytes);

        // Disposal cancels the session itself (ThumbnailSession.DisposeAsync), so no separate retirement token is needed.
        _loader.BeginContentSession((node, _, token) => Decode(node, token), CancellationToken.None);
    }

    /// <summary>Queues one realized current actor tile; Shared drops duplicates and tiles that already have artwork.</summary>
    /// <param name="item">The actor tile the gallery realized.</param>
    internal void Request(AssetGalleryItem item)
    {
        _loader.Request(item);
    }

    /// <summary>Stops this pane's actor tiles waiting or composing, when the gallery leaves the plugin's actors.</summary>
    internal void AbandonAll()
    {
        _lane.AbandonWhere(static _ => true);
    }

    /// <summary>Cancels and drains the worker, then completes the cache observation.</summary>
    /// <returns>Completion of the drain; a failed drain leaves the observation registered and rethrows.</returns>
    public async ValueTask DisposeAsync()
    {
        await _loader.DisposeAsync();
        _observation.CompleteRetirement(this);
        _observation.CompleteBrowserRetirement();
    }

    /// <summary>Draws one actor's tile on Shared's worker through the route.</summary>
    /// <param name="node">The tile's actor node.</param>
    /// <param name="sessionToken">Shared's session token; cancelled when this loader retires.</param>
    /// <returns>
    ///     The pixels, or a declined result with its reason; either is cached for the session. Cancellation leaves as an
    ///     exception and is never cached, as in the Actors tab's loader.
    /// </returns>
    private ThumbnailContent Decode(AssetNode node, CancellationToken sessionToken)
    {
        if (!_requests.TryGetValue(node, out var request))
        {
            // Only this branch's actors are routed here; anything else gets no artwork.
            return new ThumbnailContent(null);
        }

        ActorTileResult result;
        try
        {
            result = _route.Draw(request, _lane, sessionToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Logger.Instance.Warn("[AssetBrowser] actor tile composition failed formId=0x{0:X8}: {1}",
                request.Actor.FormId, error.Message);
            return new ThumbnailContent(null, [DocumentText.Resource(RenderFailedReason, error.GetType().Name)]);
        }

        return result.Image is { } image
            ? new ThumbnailContent(image)
            : new ThumbnailContent(null,
                [DocumentText.Resource(result.ReasonKey ?? NpcSpriteActorTileProducer.NoGeometryReason)]);
    }
}

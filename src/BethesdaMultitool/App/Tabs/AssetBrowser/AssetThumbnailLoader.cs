using BethesdaMultitool.Core.AssetBrowse;
using Microsoft.UI.Dispatching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.WinUI.Images;
using Slfx77.Multitool.WinUI.Browsing;

namespace BethesdaMultitool;

/// <summary>Connects Bethesda image/movie decoders and native NIF capture to Shared's bounded thumbnail worker and cache.</summary>
/// <remarks>The browser must await disposal before releasing its source lease. Each attachment creates one loader;
/// source replacement never changes the decoder captured by an in-flight request. DDS/DDX thumbnails and movie
/// posters persist through the application's one owner, <see cref="ApplicationThumbnailStorage" /> (shared with the
/// Actors tab's tiles), under distinct recipes, and each poster's description is stored beside it, so a stored poster
/// shows its tile without opening the movie. A movie above the poster ceiling is declined,
/// not failed: its tile keeps the movie glyph and shows the reason; so is a texture this build has no exact reader for,
/// under the declined picture glyph. NIF model tiles use the same source adapter as the selected preview and
/// persist self-contained geometry, its first embedded clip at display time zero included, with verified texture
/// dependencies; other NIFs retain session artwork. Daggerfall, Battlespire and Redguard meshes take the same
/// producer with the preview's classic scene and persist under the digest of that scene.</remarks>
internal sealed class AssetThumbnailLoader : IAsyncDisposable
{
    private readonly ThumbnailLoader<AssetNode> _loader;
    private readonly DdsThumbnailProducer _persistentDds;
    private readonly VideoPosterProducer _videoPosters;
    private readonly double _deviceScale;
    private readonly int _cellPixels;
    private readonly ThumbnailCacheObservation _observation;
    private AssetModelThumbnailProducer? _models;
    private bool _started;

    /// <summary>
    ///     Clears stored thumbnails, posters (with their descriptions) and actor tiles (with their manifests) through the
    ///     application's one owner, leaving previews and memory caches intact.
    /// </summary>
    /// <param name="cancellationToken">Cancels admission and clearing between storage operations.</param>
    /// <returns>Whether clearing completed; ongoing producers may subsequently store new thumbnails.</returns>
    internal static bool ClearPersistentThumbnailCache(CancellationToken cancellationToken) =>
        ApplicationThumbnailStorage.Clear(cancellationToken);

    /// <summary>Registers a new shared loader before any decoder work can start, preserving BMT's memory limits.</summary>
    /// <param name="dispatcher">The owning native presentation dispatcher.</param>
    /// <param name="cellPixels">The existing model capture and movie poster edge in device pixels.</param>
    /// <param name="deviceScale">The current display scale used for device-correct image layout.</param>
    /// <param name="observation">The browser-lifetime resource observer; it owns no second image cache.</param>
    internal AssetThumbnailLoader(DispatcherQueue dispatcher, int cellPixels,
        double deviceScale, ThumbnailCacheObservation observation)
    {
        // File pictures need a bounded decode large enough for the largest Files slider step. The model and movie
        // routes retain their existing capture/poster extent and the cache charges each returned image's actual bytes.
        var pictureCellPixels = (int)Math.Clamp(Math.Ceiling(ThumbnailGallery.MaximumFileArtworkDips * deviceScale), 1, 1024);
        _loader = new ThumbnailLoader<AssetNode>(dispatcher, pictureCellPixels, deviceScale,
            maximumCacheEntries: 2048, maximumCacheBytes: 64L * 1024 * 1024);
        _persistentDds = new DdsThumbnailProducer(ApplicationThumbnailStorage.Thumbnails);
        _videoPosters = new VideoPosterProducer(ApplicationThumbnailStorage.Thumbnails,
            ApplicationThumbnailStorage.VideoPosterDescriptions);
        _deviceScale = deviceScale;
        _cellPixels = cellPixels;
        _observation = observation;
        _observation.Attach(this, () => _loader.CacheStatistics, _loader.TrimCacheToBytes);
    }

    /// <summary>Captures an exact source only after the browser owns this loader and its retirement path.</summary>
    /// <param name="source">The source retained by the browser's existing lease until this loader drains.</param>
    /// <param name="cancellationToken">The exact source snapshot's retirement token.</param>
    internal void BeginSession(AssetBrowseSession source, CancellationToken cancellationToken)
    {
        if (_started) throw new InvalidOperationException("A thumbnail attachment cannot substitute its source.");
        _started = true;
        _models = new AssetModelThumbnailProducer(source, _cellPixels, _deviceScale);
        _loader.BeginContentSession((node, pixels, token) =>
        {
            var result = AssetModelThumbnailProducer.IsCandidate(node)
                ? _models.Render(node, token)
                : AssetThumbnailSource.Render(source, node, AssetThumbnailSource.IsPicture(node) ? pixels : _cellPixels,
                    _persistentDds, _videoPosters, _deviceScale, token, preserveNativePicturePixels: true);
            // Published before the artwork crosses to the dispatcher, so the tile's caption can read it on arrival.
            node.ImageInfo = result.ImageInfo;
            // A movie's metadata travels with the content: Shared keeps it on the tile, which captions its duration.
            // A picture's diagnostic (an approximate Xbox 360 DDX conversion's label) travels with it into the tile's
            // tooltip and accessibility help text.
            if (result.Thumbnail is { } image)
            {
                return new ThumbnailContent(new DecodedImage(image.Width, image.Height, image.Rgba),
                    result.Diagnostic is { } note ? new[] { note } : null, result.Media);
            }

            // A declined asset shows its reason: a movie keeps its kind glyph (Shared's default declined glyph is the
            // tile's no-artwork glyph), a declined picture its own (AssetGalleryItem.DeclinedGlyph). Any other asset
            // without a picture shows the failure marker, with its stated reason when the decode gave one.
            return result is { Declined: true, Diagnostic: { } reason }
                ? ThumbnailContent.Declined(reason, mediaMetadata: result.Media)
                : new ThumbnailContent(null,
                    [result.Diagnostic ?? DocumentText.Resource("AssetGallery_NoPreview")], result.Media);
        }, cancellationToken);
    }

    /// <summary>Queues one admitted realized occurrence; Shared owns recycling and late-publication checks.</summary>
    /// <param name="item">The exact current-source tile admitted by the UI owner.</param>
    internal void Request(AssetGalleryItem item) => _loader.Request(item);

    /// <summary>Returns the retained asynchronous drain, including failure, before the borrowed source can close.</summary>
    /// <returns>Completion of all detached worker activity and cache retirement.</returns>
    public async ValueTask DisposeAsync()
    {
        await _loader.DisposeAsync();
        if (_models is not null) await _models.DisposeAsync();
        _observation.CompleteRetirement(this);
    }
}

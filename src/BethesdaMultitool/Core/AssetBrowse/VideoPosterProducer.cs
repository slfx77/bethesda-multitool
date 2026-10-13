using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Produces a movie's gallery poster: the frame the player shows at Shared's default poster position, decoded
///     by <see cref="AssetVideoPosterSource" /> through the player's own strict decoder, scaled by
///     <see cref="ThumbnailScaler" />, and optionally persisted through the application's shared thumbnail cache under
///     <see cref="PersistentThumbnailKey" />'s exact source identity, modeled on <see cref="DdsThumbnailProducer" />.
/// </summary>
/// <remarks>
///     The caller retains its source lease and runs this synchronous producer on a worker. A movie above
///     <see cref="MaximumSourceBytes" /> is declined with its reason, and never read when its listed size already
///     says so; a movie the strict decoder declines is declined with the decoder's reason. A hit still reads, hashes
///     and opens the movie, because its duration and size describe the tile, but decodes no frame. No source payload
///     is persisted. Cancellation is observed between steps and never becomes a miss or a stored entry.
/// </remarks>
internal sealed class VideoPosterProducer
{
    /// <summary>
    ///     The largest movie a poster decodes, in bytes. Every decoder needs the whole file in memory, so this
    ///     bounds what one gallery tile can cost: Redguard's three longest cutscenes and New Vegas's intro Bink
    ///     (353 MB) keep their glyph and explain why.
    /// </summary>
    internal const int MaximumSourceBytes = 64 * 1024 * 1024;

    /// <summary>
    ///     The versioned recipe in every poster identity. Bump the version whenever a decoder's output, the
    ///     position rule or the scaler changes, or stored posters would outlive the pixels they stand for.
    /// </summary>
    /// <remarks>
    ///     v2 (P58b): every frame comes from the player's strict decoder at its own timestamps
    ///     (<see cref="ClassicDecodedMediaDecoders" />), so Daggerfall VID posters move off the millisecond reading of
    ///     the header delay onto the 185-sample clock, and the other formats' positions follow their exact timelines.
    /// </remarks>
    internal const string Recipe =
        "bmt-video-poster/v2;VideoPosterPosition(tenth,cap-1s,frame-at-position);" +
        "ClassicDecodedMediaDecoders(FlicDecodedMediaDecoder,DaggerfallVidDecodedMediaDecoder,SmackerDecodedMediaDecoder," +
        "BinkDecodedMediaDecoder,InterplayMveDecodedMediaDecoder);seek-then-read;rgba8;whole-nearest-up;" +
        "alpha-weighted-box-down";

    /// <summary>The localization key of the reason a movie above the ceiling is declined; its argument is the ceiling in MiB.</summary>
    internal const string TooLargeKey = "AssetGallery_VideoPosterTooLarge";

    private readonly ApplicationThumbnailCache? _cache;
    private readonly long _maximumSourceBytes;

    /// <summary>Retains optional shared storage without opening, creating or reading a directory.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache)
        : this(cache, MaximumSourceBytes)
    {
    }

    /// <summary>Retains optional shared storage and an explicit source ceiling, so tests need no 64 MiB fixture.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    /// <param name="maximumSourceBytes">The largest movie this producer decodes, in bytes.</param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache, long maximumSourceBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSourceBytes);
        _cache = cache;
        _maximumSourceBytes = maximumSourceBytes;
    }

    /// <summary>A producer that never persists, for callers with no application cache.</summary>
    internal static VideoPosterProducer Uncached { get; } = new(null);

    /// <summary>Reads the actual winning bytes once, then loads or produces their exact poster.</summary>
    /// <param name="session">The exact session retained by the browser until this worker drains.</param>
    /// <param name="node">A movie occurrence from that session's tree that <see cref="AssetVideoPosterSource.CanRender" /> admits.</param>
    /// <param name="cellPixels">The existing maximum pixel edge passed to <see cref="ThumbnailScaler" />.</param>
    /// <param name="deviceScale">Captured finite positive presentation scale, included in the recipe identity.</param>
    /// <param name="cancellationToken">The caller/source lifetime; cancellation never becomes a cache miss.</param>
    /// <returns>
    ///     The fitted poster with the movie's description and metadata; a decline whose diagnostic names the
    ///     ceiling above it, or the strict decoder's reason for declining the movie; the description alone when the
    ///     poster frame will not decode; or an empty result when the bytes cannot be read or are not a movie of the
    ///     format their name selects.
    /// </returns>
    internal AssetThumbnailResult TryRender(AssetBrowseSession session, AssetNode node, int cellPixels,
        double deviceScale, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellPixels);
        if (!double.IsFinite(deviceScale) || deviceScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deviceScale));
        }
        cancellationToken.ThrowIfCancellationRequested();
        var root = node;
        while (root.Parent is not null)
        {
            root = root.Parent;
        }
        if (!ReferenceEquals(root, session.Root) || !AssetVideoPosterSource.CanRender(node))
        {
            throw new ArgumentException("The poster is not a movie occurrence from this source tree.", nameof(node));
        }

        // The listed size settles most refusals without reading a byte. It is the stat-first layer's size, so a
        // large unreadable override refuses even if a smaller lower copy would have played: a refusal, never a
        // poster of the wrong file.
        if (node.Size > _maximumSourceBytes)
        {
            return TooLarge();
        }

        var read = TryRead(session.FileSystem, node.VirtualPath);
        cancellationToken.ThrowIfCancellationRequested();
        if (read is null)
        {
            return AssetThumbnailResult.None;
        }

        // A listed size can understate the payload (a BSA lists the stored, possibly compressed size).
        if (read.Data.LongLength > _maximumSourceBytes)
        {
            return TooLarge();
        }

        using var movie = AssetVideoPosterSource.TryOpen(read.Data, node.Name, cancellationToken, out var declined);
        cancellationToken.ThrowIfCancellationRequested();
        if (movie is null)
        {
            return declined is null ? AssetThumbnailResult.None : Declined(DocumentText.Raw(declined));
        }

        var key = _cache is null
            ? null
            : PersistentThumbnailKey.TryCreate(Recipe, session.SourcePath, node.VirtualPath, read, cellPixels,
                deviceScale);
        cancellationToken.ThrowIfCancellationRequested();
        var storage = key is not null && _cache is not null ? _cache.TryOpen(cancellationToken) : null;
        if (storage is not null && key is not null && storage.TryRead(key, cancellationToken) is { } cached)
        {
            var hit = new RgbaThumbnail(cached.Width, cached.Height, cached.Pixels.ToArray());
            cancellationToken.ThrowIfCancellationRequested();
            return new AssetThumbnailResult(hit, movie.ImageInfo, movie.Metadata, null, CacheHit: true);
        }

        var poster = movie.TryDecodePoster(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (poster is not { Width: > 0, Height: > 0 } frame)
        {
            // Described but undecodable: the caption still has a size and a duration to show.
            return new AssetThumbnailResult(null, movie.ImageInfo, movie.Metadata, null, CacheHit: false);
        }

        var thumbnail = ThumbnailScaler.Fit(frame, cellPixels);
        cancellationToken.ThrowIfCancellationRequested();
        if (storage is not null && key is not null)
        {
            storage.TryStore(key, new DecodedImage(thumbnail.Width, thumbnail.Height, thumbnail.Rgba),
                cancellationToken);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new AssetThumbnailResult(thumbnail, movie.ImageInfo, movie.Metadata, null, CacheHit: false);
    }

    /// <summary>
    ///     The decline above the ceiling: no picture, no metadata, and a reason naming the ceiling in MiB. Declined, not
    ///     failed: the tile keeps the movie's glyph and shows the reason.
    /// </summary>
    private AssetThumbnailResult TooLarge() =>
        Declined(DocumentText.Resource(TooLargeKey, _maximumSourceBytes / (1024.0 * 1024.0)));

    /// <summary>A decline: no picture, no metadata, and the reason the tile shows beside the movie's own glyph.</summary>
    private static AssetThumbnailResult Declined(DocumentText reason) =>
        new(null, null, null, reason, CacheHit: false) { Declined = true };

    /// <summary>Preserves first-readable VFS resolution without substituting stat metadata or a second payload read.</summary>
    /// <param name="fileSystem">The retained source filesystem.</param>
    /// <param name="path">The original requested occurrence path.</param>
    /// <returns>Detached bytes with actual winning-layer metadata, or null under the existing read-failure policy.</returns>
    private static GameFileReadResult? TryRead(IGameFileSystem fileSystem, string path)
    {
        try
        {
            // The representable byte-array ceiling, as DdsThumbnailProducer reads: a smaller read cap would let a
            // large upper override fall through to another layer's copy and poster the wrong file.
            return fileSystem.TryReadAllBytesBounded(path, int.MaxValue);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException or ArgumentException)
        {
            return null;
        }
    }
}

using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Produces a movie's gallery poster: a bounded selection beginning at Shared's default poster position, decoded
///     by <see cref="AssetVideoPosterSource" /> through the player's own strict decoder, scaled by
///     <see cref="ThumbnailScaler" />, and optionally persisted through the application's shared thumbnail cache under
///     <see cref="PersistentThumbnailKey" />'s exact source identity, modeled on <see cref="DdsThumbnailProducer" />, with
///     the movie's <see cref="VideoPosterDescription" /> stored beside it in <see cref="VideoPosterDescriptionStore" />
///     under the same identity.
/// </summary>
/// <remarks>
///     The caller retains its source lease and runs this synchronous producer on a worker. A movie above
///     <see cref="MaximumSourceBytes" /> is declined with its reason, and never read when its listed size already
///     says so; a movie the strict decoder declines is declined with the decoder's reason. A hit reads and hashes the
///     movie, because its bytes are part of the identity, and opens nothing when the description is stored too: the
///     poster and the description are the whole tile. A poster stored without its description (by a producer with no
///     description store, or after the description was pruned) opens the movie once to describe it, decodes no frame,
///     and stores the description. No source payload is persisted. Cancellation is observed between steps and never
///     becomes a miss or a stored entry.
/// </remarks>
internal sealed class VideoPosterProducer
{
    /// <summary>
    ///     The largest movie a poster decodes, in bytes. Every decoder needs the whole file in memory, so this
    ///     limits admitted source bytes, not decoded memory or preparation costs. Redguard's longest movies fit;
    ///     New Vegas's intro Bink (353 MB) keeps its glyph and explains why. An understated listing is checked after read.
    /// </summary>
    internal const int MaximumSourceBytes = 256 * 1024 * 1024;

    /// <summary>
    ///     The versioned recipe in every poster identity. Bump the version whenever a decoder's output, the
    ///     position rule or the scaler changes, or stored posters would outlive the pixels they stand for.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         v2 (P58b): every frame comes from the player's strict decoder at its own timestamps
    ///         (<see cref="ClassicDecodedMediaDecoders" />), so Daggerfall VID posters move off the millisecond reading
    ///         of the header delay onto the 185-sample clock, and the other formats' positions follow their exact
    ///         timelines. The description stored beside a poster is keyed by the same identity, so a decoder change that
    ///         alters only a movie's running time, size, frame count or audio tracks still needs a new version here.
    ///     </para>
    ///     <para>
    ///         v3 (2026-10-13): a FLC/CEL poster is drawn as the player of the game its source declares draws it
    ///         (<see cref="FlicPlaybackRouting" />). An Arena install's own movies take Arena's repeat-pair fill, which
    ///         changes 5 of the 20 retail posters (AFLC2.FLC, CHAOSVSN.FLC, SCROLL.FLC, STAFF.FLC and VISION.FLC), and
    ///         the playback is part of each poster's identity (<see cref="RecipeFor" />), so one movie read under two
    ///         playbacks never shares an entry.
    ///     </para>
    ///     <para>
    ///         v4 (2026-10-16): a Smacker poster is drawn as its game shows the movie (<see cref="SmackerPresentation" />,
    ///         the player <see cref="SmackerPlaybackRouting" /> finds from the source, the source's own entries included
    ///         when it is a disc image): Redguard's RG.EXE by its install's SYSTEM.INI SMK_interlace (black lines between
    ///         the rows on the retail install, every row twice on Steam, RG.EXE's missing-key default for the Play disc
    ///         with no install in reach), Battlespire's GAME.EXE line-doubled for both Y flags and as stored without one,
    ///         and RAD's header rule elsewhere, under which header flag 0x2 now means Y-interlaced (its name and 0x4's
    ///         were swapped, and every movie was line-doubled). The resolved mode, the player and, for Redguard, the
    ///         setting and the SYSTEM.INI path (or that none was found) are part of each poster's identity.
    ///     </para>
    ///     <para>
    ///         v5: the owner-selected 256 MiB admission ceiling and bounded near-black search. Read at most 32 frames
    ///         after the initial seek, through two seconds after the initial position; retain the original frame when
    ///         no useful candidate is found. Only mean luma at most 2 together with range at most 24 is skipped.
    ///     </para>
    ///     <para>
    ///         v6 (2026-12-16): the sound of Bink movies is decoded, which their stored descriptions did not say, and
    ///         Bink 2 movies have posters.
    ///     </para>
    /// </remarks>
    internal const string Recipe =
        "bmt-video-poster/v6;VideoPosterPosition(tenth,cap-1s);source-cap-256MiB;" +
        "poster-search(reads-32,lookahead-2s-inclusive,mean-le2-and-range-le24,luma54-183-19,alpha-over-black,original-fallback);" +
        "ClassicDecodedMediaDecoders(FlicDecodedMediaDecoder,DaggerfallVidDecodedMediaDecoder,SmackerDecodedMediaDecoder," +
        "BinkDecodedMediaDecoder,Bink2DecodedMediaDecoder,InterplayMveDecodedMediaDecoder);" +
        "FlicPlaybackRouting(source-game,root-entry);" +
        "SmackerPlaybackRouting(source-game,holding-install,disc-contents,same-game-search);" +
        "SmackerPresentation(as-stored,line-doubled,black-line-interlaced);" +
        "seek-then-read;rgba8;whole-nearest-up;alpha-weighted-box-down";

    /// <summary>The localization key of the reason a movie above the ceiling is declined; its argument is the ceiling in MiB.</summary>
    internal const string TooLargeKey = "AssetGallery_VideoPosterTooLarge";

    /// <summary>
    ///     The recipe one poster's identity carries: <see cref="Recipe" />, the FLIC playback its source chose and, for a
    ///     Smacker movie, its resolved presentation, so the same bytes at the same path posted under two playbacks or shown
    ///     two ways are two entries.
    /// </summary>
    /// <param name="flicPlayback">The playback the poster's movie decodes with.</param>
    /// <param name="smacker">A Smacker movie's presentation, or null for every other movie.</param>
    /// <returns>The recipe text for <see cref="PersistentThumbnailKey" />.</returns>
    internal static string RecipeFor(FlicPlayback flicPlayback, SmackerPresentation? smacker)
    {
        var recipe = Recipe + (flicPlayback == FlicPlayback.ArenaAcd ? ";flic-playback=arena-acd" : ";flic-playback=format");
        return smacker is null ? recipe : recipe + ";" + smacker.Identity;
    }

    private readonly ApplicationThumbnailCache? _cache;
    private readonly VideoPosterDescriptionStore? _descriptions;
    private readonly long _maximumSourceBytes;
    private readonly VideoPosterOpener _open;

    /// <summary>Retains optional shared pixel storage, with no description store, without touching a directory.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache)
        : this(cache, null)
    {
    }

    /// <summary>Retains optional pixel storage and an explicit source ceiling, so tests need no large movie fixture.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    /// <param name="maximumSourceBytes">The largest movie this producer decodes, in bytes.</param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache, long maximumSourceBytes)
        : this(cache, null, maximumSourceBytes, AssetVideoPosterSource.TryOpen)
    {
    }

    /// <summary>Retains optional pixel and description storage without opening, creating or reading a directory.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    /// <param name="descriptions">
    ///     The store that keeps each poster's description beside it, or null, in which case a hit opens the movie to
    ///     describe the tile.
    /// </param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache, VideoPosterDescriptionStore? descriptions)
        : this(cache, descriptions, MaximumSourceBytes, AssetVideoPosterSource.TryOpen)
    {
    }

    /// <summary>Retains every collaborator explicitly; tests pass an opener that counts the movies it opens.</summary>
    /// <param name="cache">The application's shared thumbnail owner, or null to render without persistence.</param>
    /// <param name="descriptions">The store that keeps each poster's description beside it, or null.</param>
    /// <param name="maximumSourceBytes">The largest movie this producer decodes, in bytes.</param>
    /// <param name="open">
    ///     Opens a movie for its poster;
    ///     <see cref="AssetVideoPosterSource.TryOpen(byte[], string, FlicPlayback, SmackerPlayback, CancellationToken, out string)" />
    ///     in production.
    /// </param>
    internal VideoPosterProducer(ApplicationThumbnailCache? cache, VideoPosterDescriptionStore? descriptions,
        long maximumSourceBytes, VideoPosterOpener open)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSourceBytes);
        ArgumentNullException.ThrowIfNull(open);
        _cache = cache;
        _descriptions = descriptions;
        _maximumSourceBytes = maximumSourceBytes;
        _open = open;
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

        // The player the browser uses for this occurrence decides a FLIC's pixels and a Smacker movie's rows, so the
        // poster takes the same ones; a Smacker movie's resolved presentation is part of the identity.
        var playback = FlicPlaybackRouting.Select(session.Profile?.Game, node.VirtualPath);
        var smackerPlayback = ClassicDecodedMediaDecoders.IsSmackerName(node.Name)
            ? SmackerPlaybackRouting.Select(session.Profile, session.SourcePath, node.VirtualPath, session.FileSystem)
            : SmackerPlayback.Format;
        var smacker = ClassicDecodedMediaDecoders.IsSmackerName(node.Name) && SmackerFile.IsSmacker(read.Data)
            ? SmackerPresentation.Resolve(smackerPlayback, SmackerFile.ReadFlags(read.Data))
            : null;
        var key = _cache is null
            ? null
            : PersistentThumbnailKey.TryCreate(RecipeFor(playback, smacker), session.SourcePath, node.VirtualPath,
                read, cellPixels, deviceScale, _maximumSourceBytes);
        cancellationToken.ThrowIfCancellationRequested();

        // The description is looked up first: a miss there touches no directory, so a movie that never had a poster
        // stored opens no storage before it is opened itself. Found, it makes a stored poster the whole tile, and the
        // movie is never opened.
        ThumbnailDiskCache? storage = null;
        var pixelsLookedUp = false;
        if (key is not null && _descriptions?.TryLoad(key) is { } stored)
        {
            storage = OpenStorage(key, cancellationToken);
            pixelsLookedUp = true;
            if (TryReadPoster(storage, key, cancellationToken) is { } hit)
            {
                return new AssetThumbnailResult(hit, stored.ImageInfo, stored.Metadata, null, CacheHit: true);
            }
        }

        using var movie = _open(read.Data, node.Name, playback, smackerPlayback, cancellationToken, out var declined);
        cancellationToken.ThrowIfCancellationRequested();
        if (movie is null)
        {
            return declined is null ? AssetThumbnailResult.None : Declined(DocumentText.Raw(declined));
        }

        var description = movie.Description;
        if (!pixelsLookedUp)
        {
            storage = OpenStorage(key, cancellationToken);
            if (key is not null && TryReadPoster(storage, key, cancellationToken) is { } cached)
            {
                // A poster stored without its description: describe it now, so the next visit opens nothing.
                _descriptions?.Store(key, description);
                return new AssetThumbnailResult(cached, description.ImageInfo, description.Metadata, null,
                    CacheHit: true);
            }
        }

        var poster = movie.TryDecodePoster(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (poster is not { Width: > 0, Height: > 0 } frame)
        {
            // Described but undecodable: the caption still has a size and a duration to show.
            return new AssetThumbnailResult(null, description.ImageInfo, description.Metadata, null, CacheHit: false);
        }

        var thumbnail = ThumbnailScaler.Fit(frame, cellPixels);
        cancellationToken.ThrowIfCancellationRequested();
        if (storage is not null && key is not null &&
            storage.TryStore(key, new DecodedImage(thumbnail.Width, thumbnail.Height, thumbnail.Rgba),
                cancellationToken))
        {
            // The pixels first, then the description: a description is only ever useful beside its poster.
            cancellationToken.ThrowIfCancellationRequested();
            _descriptions?.Store(key, description);
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new AssetThumbnailResult(thumbnail, description.ImageInfo, description.Metadata, null, CacheHit: false);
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

    /// <summary>Opens the shared pixel storage for a persistent identity, or returns null when nothing persists.</summary>
    /// <param name="key">The poster identity, or null when this poster has none.</param>
    /// <param name="cancellationToken">Cancels admission and initialization.</param>
    /// <returns>The storage, or null without an identity, without an owner, or when the owner cannot open it.</returns>
    private ThumbnailDiskCache? OpenStorage(ThumbnailCacheKey? key, CancellationToken cancellationToken) =>
        key is not null && _cache is not null ? _cache.TryOpen(cancellationToken) : null;

    /// <summary>Reads stored poster pixels into an independent picture, or returns null on a miss.</summary>
    /// <param name="storage">The opened pixel storage, or null when there is none.</param>
    /// <param name="key">The poster identity.</param>
    /// <param name="cancellationToken">Cancels the bounded read.</param>
    /// <returns>Fresh pixels the caller owns, or null.</returns>
    private static RgbaThumbnail? TryReadPoster(ThumbnailDiskCache? storage, ThumbnailCacheKey key,
        CancellationToken cancellationToken)
    {
        if (storage?.TryRead(key, cancellationToken) is not { } cached)
        {
            return null;
        }

        var poster = new RgbaThumbnail(cached.Width, cached.Height, cached.Pixels.ToArray());
        cancellationToken.ThrowIfCancellationRequested();
        return poster;
    }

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

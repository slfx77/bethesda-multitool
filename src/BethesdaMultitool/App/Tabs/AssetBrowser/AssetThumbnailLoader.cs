// LIFO-stack scheduling, the session model and the three-way staleness guard are ported from
// JimmyPCTool / AweMultitool (https://github.com/slfx77/JimmyPCTool, MIT licence) —
// src/AweMultitool/App/Tabs/ThumbnailLoader.cs. Retargeted onto AssetBrowseSession + ThumbnailCache.

using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Imaging;
using Microsoft.UI.Dispatching;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>
///     Decodes gallery thumbnails in the background, <b>newest request first</b>, one source at a time.
///     <para>
///         A retail install holds tens of thousands of assets, so decoding them up front is out of
///         the question — and decoding them in list order is worse than useless, because after a
///         fling-scroll the tiles the user is actually looking at are the ones requested LAST.
///         Requests therefore go on a stack, not a queue.
///     </para>
///     <para>
///         Three guards stop the wrong image appearing. Opening a source starts a new
///         <i>session</i> and cancels the old one; the worker only touches its own session's state;
///         and the dispatcher callback that finally attaches a bitmap re-checks both that its
///         session is current and that the tile is still realized. That last check is the one that
///         matters — cancelling a token does nothing to a callback already queued on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetThumbnailLoader : IDisposable
{
    private readonly ThumbnailCache _cache;
    private readonly int _cellPixels;
    private readonly double _deviceScale;
    private readonly DispatcherQueue _dispatcher;
    private bool _disposed;
    private Session? _session;

    /// <summary>Creates a UI-dispatched thumbnail loader using the caller's bounded cache and target cell dimensions.</summary>
    public AssetThumbnailLoader(DispatcherQueue dispatcher, ThumbnailCache cache, int cellPixels, double deviceScale)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(cache);

        _dispatcher = dispatcher;
        _cache = cache;
        _cellPixels = cellPixels;
        _deviceScale = deviceScale;
    }

    /// <summary>Cancels and drains the active worker before clearing cached payloads; repeated calls are harmless.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Interlocked.Exchange(ref _session, null)?.Dispose();
        _cache.Clear();
    }

    /// <summary>Abandons the previous session and starts one reading through <paramref name="source" />.</summary>
    public void BeginSession(AssetBrowseSession source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var session = new Session(source, this, cancellationToken);

        // Publish before cancelling, so a worker checking whether it is current cannot see the old
        // session as the live one.
        var previous = Interlocked.Exchange(ref _session, session);
        previous?.Dispose();
        _cache.Clear();
    }

    /// <summary>Queues a realized tile. UI thread only.</summary>
    public void Request(AssetGalleryItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.IsRequested || item.Thumbnail is not null)
        {
            return;
        }

        var session = Volatile.Read(ref _session);
        if (session is null)
        {
            return;
        }

        item.IsRequested = true;
        if (!session.Worker.Enqueue(item)) item.IsRequested = false;
    }

    /// <summary>Skips tiles that were unrealized before decoding and renders the remaining request within its source session.</summary>
    private void Work(Session session, AssetGalleryItem item)
    {
        // A tile may scroll away before its request reaches the worker.
        if (!item.IsRealized)
        {
            item.IsRequested = false;
            return;
        }
        Render(session, item);
    }

    /// <summary>Uses positive or negative cached results, then attaches a bitmap only if the source and realized tile remain current.</summary>
    private void Render(Session session, AssetGalleryItem item)
    {
        byte[]? bgra = null;
        var width = 0;
        var height = 0;

        try
        {
            var key = new ThumbnailKey(session.Id, item.Node.VirtualPath, _cellPixels);
            var fitted = _cache.GetOrAdd(key, () =>
            {
                try { return AssetThumbnailSource.TryRender(session.Source, item.Node, _cellPixels, session.Token); }
                catch (Exception exception) when (exception is InvalidDataException or ArgumentException
                    or OverflowException or IOException or IndexOutOfRangeException)
                {
                    // Remember unreadable assets too; scrolling should not repeatedly decode them.
                    return null;
                }
            });

            if (fitted is { Rgba: not null } thumbnail)
            {
                width = thumbnail.Width;
                height = thumbnail.Height;
                bgra = PremultipliedBgra.FromRgba(thumbnail.Rgba);
            }
        }
        catch (OperationCanceledException)
        {
            item.IsRequested = false;
            return;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or OverflowException
                                      or IOException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            // One unreadable asset must not end the session; the tile shows a broken marker. Over a
            // retail install some formats are simply not decoded yet, so this is expected traffic.
        }

        if (session.Token.IsCancellationRequested)
        {
            item.IsRequested = false;
            return;
        }

        var caption = bgra is null ? "no preview" : $"{width}×{height}";
        if (!_dispatcher.TryEnqueue(() =>
        {
            // Both checks are required: the session may have been replaced, and the tile may have
            // been recycled, since this callback was queued.
            if (session.Token.IsCancellationRequested || !ReferenceEquals(Volatile.Read(ref _session), session) || !item.IsRealized)
            {
                item.IsRequested = false;
                return;
            }

            item.SetCaption(caption);
            item.SetThumbnail(bgra is null ? null : AssetBitmapFactory.FromPremultipliedBgra(width, height, bgra),
                _deviceScale);
        })) item.IsRequested = false;
    }

    /// <summary>One source's worth of decoding, cancelled as a unit.</summary>
    private sealed class Session : IDisposable
    {
        private readonly CancellationTokenRegistration _sourceCancellation;

        /// <summary>Creates a bounded worker and connects browser retirement to cancellation of its pending thumbnail requests.</summary>
        public Session(AssetBrowseSession source, AssetThumbnailLoader owner, CancellationToken cancellationToken)
        {
            Source = source;
            Worker = new NewestFirstWorker<AssetGalleryItem>((item, _) => owner.Work(this, item),
                capacity: 512, discard: static item => item.IsRequested = false);
            _sourceCancellation = cancellationToken.Register(Worker.Cancel);
        }

        /// <summary>Gets the fresh thumbnail identity that prevents cache reuse after a same-path source reload.</summary>
        public Guid Id { get; } = Guid.NewGuid();

        /// <summary>Gets the borrowed native source, whose owner must outlive this worker's drain.</summary>
        public AssetBrowseSession Source { get; }

        /// <summary>Gets the newest-first worker owning this session's pending requests and cancellation state.</summary>
        public NewestFirstWorker<AssetGalleryItem> Worker { get; }

        /// <summary>Returns the retained cancellation token, which remains readable after the worker is disposed.</summary>
        public CancellationToken Token => Worker.CancellationToken;

        /// <summary>Detaches browser cancellation, drains decoding, and reports isolated worker failures before the borrowed source can close.</summary>
        public void Dispose()
        {
            // Source ownership stays with the browser. No decoder may survive its lease.
            _sourceCancellation.Dispose();
            Worker.Dispose();
            if (Worker.Failures > 0)
            {
                Logger.Instance.Warn("[AssetBrowser] Thumbnail worker isolated {0} failure(s): {1}",
                    Worker.Failures, Worker.LastError);
            }
        }
    }
}

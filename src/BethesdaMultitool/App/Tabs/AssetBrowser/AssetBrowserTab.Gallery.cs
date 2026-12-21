using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.WinUI.Images;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Composes Shared gallery/search presentation with Bethesda's exact source and export-check ownership. The List
///     view is the Details table (<see cref="AssetGalleryTable" />): its sort orders the gallery source, so both views
///     show it, and it persists beside the view mode. The gallery's items source is a LazyTileCollection: a tile is
///     made only when the item view reads its row. The gallery lists the selected folder with its subfolders unless
///     Include subfolders, beside the count, is off (<see cref="AssetGalleryProjection.Recursive" />); the choice is
///     on by default and persists beside the view mode too. A search or sort of a listing above
///     <see cref="AssetGalleryRequest.SynchronousRows" /> rows runs off the UI thread
///     (<see cref="SynchronizeGallery" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly Dictionary<AssetNode, AssetGalleryItem> _galleryTiles = new(ReferenceEqualityComparer.Instance);
    private readonly LatestOnlyJob _galleryRequests = new();
    private Task<AssetGalleryOrderIndex>? _galleryOrderIndex;
    private AssetGalleryOrderState? _galleryPublishedState;
    private IReadOnlyList<AssetNode>? _galleryOrderListing;
    private bool _galleryRecursive = true;
    private IReadOnlyList<AssetGalleryColumn> _sourceColumns = AssetGalleryColumns.Always;
    private long _recursionRevision;
    private LatestValueWriter<bool>? _recursionWrites;
    private bool _galleryRetired;
    private AssetGalleryContextMenu? _galleryContextMenu;
    private AssetGalleryTable? _galleryTable;
    private AssetConsoleFormatPresenter? _consoleFormats;
    private AssetGalleryThumbnailViewport? _thumbnailViewport;
    private AssetGalleryProjection? _galleryProjection;
    private DisplayLanguage? _galleryLanguage;
    private Task _galleryInitialization = Task.CompletedTask;
    private bool _updatingGallery;
    private bool _gallerySettingsFailed;
    private double _thumbnailScale;
    private BrowserSnapshot? _thumbnailScaleSnapshot;
    private Task _thumbnailScaleRefresh = Task.CompletedTask;
    private Task _galleryLoaderRetirement = Task.CompletedTask;

    /// <summary>
    ///     The file a reveal focused in the gallery until its tile is selected and brought into view; it waits while a
    ///     request still makes its folder's order off the UI thread (<see cref="BringGalleryRevealIntoView" />).
    /// </summary>
    private AssetNode? _galleryReveal;

    /// <summary>Preserves source and window prerequisites until both scene and thumbnail owners have drained.</summary>
    /// <remarks>A failed loader retains its source, gallery and observation. Native scene proof alone cannot release them.
    /// The native movie preview's flag is false until its own DisposeAsync succeeds (unlike the Shadowkey flag, which
    /// defaults to true), so this must only ever be read after the tab's DisposeAsync. The Maps world viewer's flag is
    /// false from its host's creation until the host and its 3D presenter have retired.
    /// The independent export action must also have drained and retired its output-before-source prerequisites.</remarks>
    internal bool WindowResourcesRetired => NativeResourcesRetired && _loader is null &&
                                            _thumbnailScaleRefresh.IsCompletedSuccessfully &&
                                            _levelPreviewWork.IsCompletedSuccessfully && Level2dMap.SourcesRetired &&
                                            _flic.NativeResourcesRetired && _worldMaps.NativeResourcesRetired &&
                                            _assetExportRetirement.IsCompletedSuccessfully;

    /// <summary>Connects retained native controls once using the window's existing localization owner.</summary>
    /// <param name="localization">The borrowed window controller, retained through gallery shutdown.</param>
    private void InitializeGallery(LocalizationController localization)
    {
        _galleryLanguage = localization.Language;
        _galleryLanguage.Changed += GalleryLanguageChanged;
        GalleryLocation.Initialize(localization);
        GalleryLocation.UpRequested += (_, _) => GoUpOneLevel();
        GalleryLocation.SelectFolderContentsRequested += (_, _) => SelectGalleryFolderContents();
        // Use the same responsive file cards as the other Explore galleries. Details keeps the
        // Bethesda column schema and both views share the same lazy source and check state.
        AssetGalleryView.UseExploreTiles();
        AssetGalleryView.ItemsView.ItemsSource = _gallery;
        // Shared's fit reads the source only for a header with a SortProperty (none here); the opt-out keeps it from
        // enumerating the lazy source if one is ever added.
        AssetGalleryView.MeasuresUnrealizedRows = false;
        AssetGalleryView.ItemsView.SelectionChanged += GallerySelectionChanged;
        AssetGalleryView.ItemsView.KeyDown += GalleryFolderKeyDown;
        _thumbnailViewport = new AssetGalleryThumbnailViewport(AssetGalleryView, GalleryThumbnailRequested);
        AssetGalleryView.ThumbnailScaleChanged += GalleryThumbnailScaleChanged;
        AssetGalleryFilter.SearchChanged += GallerySearchChanged;
        AssetGalleryFilter.SettingsFailed += GallerySettingsFailed;
        _galleryTable = new AssetGalleryTable(AssetGalleryHost, AssetDetailsHeader, AssetGalleryView);
        _galleryTable.SortChanged += GallerySortChanged;
        _galleryTable.SettingsFailed += GallerySettingsFailed;
        // The header census behind the Format column and the default console checks; AttachGallerySource and
        // ClearGallerySource hand it each source.
        _consoleFormats = new AssetConsoleFormatPresenter(() => _galleryTiles.Values);
        _consoleFormats.Published += ConsoleFormatsPublished;
        _consoleChecks = CreateConsoleChecks(_consoleFormats);
        // The menu offers Open in Map Viewer for a tile whose file has a map, without selecting or previewing the tile.
        _galleryContextMenu = new AssetGalleryContextMenu(AssetGalleryView, IsCurrentGalleryTile,
            () => _galleryLanguage?.Catalog, _mapCommand.Resolve, OpenTileInMaps,
            GetDumpOffset, ViewDumpOffset);
        _galleryInitialization = InitializeGallerySettingsAsync(localization);
    }

    /// <summary>Opens a gallery tile's map in the Map Viewer (its menu's Open in Map Viewer).</summary>
    /// <param name="node">The tile's file.</param>
    private void OpenTileInMaps(AssetNode node)
    {
        if (!_disposed)
        {
            _mapCommand.Invoke(node);
        }
    }

    /// <summary>
    ///     Restores only this browser's view preference, preserving Thumbnail mode for a first launch, then its Details
    ///     sort, its Include subfolders choice and the extraction's kept destination folder from the same workflow store.
    /// </summary>
    /// <param name="localization">The borrowed window controller.</param>
    /// <returns>Observed initialization; persistence failure leaves browsing available.</returns>
    private async Task InitializeGallerySettingsAsync(LocalizationController localization)
    {
        BrowserViewSettings? settings = null;
        WorkflowSettingsStore? store = null;
        try
        {
            var preferences = SettingsLocation.ForApplication("BethesdaMultitool");
            store = new WorkflowSettingsStore(Path.Combine(Path.GetDirectoryName(preferences)!, "workflows.json"));
            settings = new BrowserViewSettings(store, "Assets.Images");
        }
        catch (Exception failure) { GallerySettingsFailed(this, failure); }
        // Before the first wait, so a click made while the view mode and the sort are restored is queued and kept.
        var recursionRevision = _recursionRevision;
        if (store is { } target)
        {
            _recursionWrites = new LatestValueWriter<bool>(value => WriteRecursionAsync(target, value),
                RecursionWriteFailed);
            _extractionDestination.Connect(target);
        }

        try { await AssetGalleryFilter.InitializeAsync(AssetGalleryView, localization, settings); }
        catch (Exception failure) { GallerySettingsFailed(this, failure); }
        if (store is null || _galleryTable is not { } table)
        {
            return;
        }

        try { await table.RestoreSortAsync(store); }
        catch (Exception failure) { GallerySettingsFailed(this, failure); }
        try
        {
            await RestoreRecursionAsync(store, recursionRevision);
        }
        catch (Exception failure)
        {
            GallerySettingsFailed(this, failure);
        }

        try
        {
            await _extractionDestination.RestoreAsync(store);
        }
        catch (Exception failure)
        {
            GallerySettingsFailed(this, failure);
        }
    }

    /// <summary>
    ///     Creates one source projection while retaining the native search text, the type filter, the Include
    ///     subfolders choice and the shared check owner, shows the Details columns this source can fill, and hands the
    ///     source to the header census, which starts at once for a source with a Format column (a NIF model or a DDX
    ///     texture) and ends in the source's default console checks.
    /// </summary>
    private void AttachGallerySource()
    {
        var selection = _selection!;
        RefreshKindOptions(selection);
        _treeVisibility = _kindFilter.IsActive ? AssetTreeVisibility.Compute(selection.Session.Root, _kindFilter, actors: null) : null;
        _galleryProjection = new AssetGalleryProjection(selection, AssetGalleryFilter.Query, _kindFilter,
            _galleryRecursive, deferLargeSearch: true, treeVisibility: _treeVisibility,
            includeFolders: AssetTypeFilters.IncludeFolders);
        _sourceColumns = selection.SourceColumns;
        ShowGalleryColumns();
        _consoleFormats?.Attach(selection);
    }

    /// <summary>
    ///     Brings the gallery's order to a published census: the order index ranks the Format texts it read when it was
    ///     built, so it is released, and a Format sort is made again with the new values.
    /// </summary>
    /// <param name="sender">The census presenter.</param>
    /// <param name="census">The published census.</param>
    private void ConsoleFormatsPublished(object? sender, AssetConsoleFormatCensus census)
    {
        if (_disposed)
        {
            return;
        }

        ReleaseGalleryOrderIndex();
        if (_galleryTable?.Sort.Column == AssetGalleryColumn.Format)
        {
            _galleryPublishedState = null;
            SynchronizeGallery();
        }
    }

    /// <summary>
    ///     Shows the Details columns of the source's set, with the Folder column while subfolders are included and the
    ///     scope has a subfolder. The table remounts only when the set changes (AssetGalleryTable.ShowColumns), so
    ///     moving between two folders that both have subfolders, or both have none, keeps the columns and their widths.
    /// </summary>
    private void ShowGalleryColumns()
    {
        _galleryTable?.ShowColumns(AssetGalleryColumns.ForScope(_sourceColumns, _galleryProjection?.Folder,
            _galleryRecursive));
    }

    /// <summary>
    ///     Shows Include subfolders only where it changes what is listed: a folder scope with a folder child
    ///     (AssetGalleryRecursion.AppliesTo). Its value is kept while it is hidden. A box that had keyboard focus when
    ///     it collapses hands it to the gallery's item view, so focus stays on something visible.
    /// </summary>
    private void UpdateRecursiveBox()
    {
        if (_galleryProjection is { } projection && AssetGalleryRecursion.AppliesTo(projection.Folder))
        {
            GalleryRecursiveCheck.Visibility = Visibility.Visible;
            return;
        }

        if (GalleryRecursiveCheck.Visibility == Visibility.Collapsed)
        {
            return;
        }

        var focused = GalleryRecursiveCheck.FocusState != FocusState.Unfocused;
        GalleryRecursiveCheck.Visibility = Visibility.Collapsed;
        if (focused && !_disposed)
        {
            _ = AssetGalleryView.ItemsView.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    ///     Shows an original source folder and, when requested, its subfolders. A file shows its containing folder.
    ///     A scope change drops the previous tiles and refreshes the type counts; the item view creates new tiles on demand.
    /// </summary>
    /// <param name="node">The exact selected source node.</param>
    private void ShowGallery(AssetNode node)
    {
        if (CurrentAssetSelection is null || _galleryProjection is not { } projection)
        {
            return;
        }

        var timer = Stopwatch.StartNew();
        var changed = projection.TryShowScope(node, actors: null);
        if (changed)
        {
            ReleaseGalleryTiles();
            RefreshKindCounts();
            ShowGalleryColumns();
            UpdateRecursiveBox();
            // Up one level goes from the folder the gallery shows (ExploreLevels.Offer), so it follows every new scope.
            UpdateUpOneLevel();
        }

        SynchronizeGallery();
        UpdateGalleryStatus();
        if (changed)
        {
            LogGalleryListing(node.Name, timer.Elapsed);
        }
    }

    /// <summary>
    ///     A reveal's gallery half, after <see cref="ShowGallery" /> listed the node's folder: a file the listing shows
    ///     becomes the gallery's focus, and its tile is selected and brought into view (now when the published order
    ///     lists it, else when <see cref="PublishGallery" /> publishes the order a request makes off the UI thread). A
    ///     folder, or a file the search or the type filter hides, leaves the gallery as it is.
    /// </summary>
    /// <param name="node">The revealed node of the current opening.</param>
    private void RevealGalleryTile(AssetNode node)
    {
        _galleryReveal = _galleryProjection?.TryFocus(node) == true ? node : null;
        BringGalleryRevealIntoView();
    }

    /// <summary>
    ///     Selects the revealed file's tile, without previewing it again, and scrolls the gallery to it, deferred past
    ///     layout as the Actors gallery's scroll is (a scroll right after a new order measures every row before the
    ///     tile). Nothing happens while the published order does not list the tile yet, and the reveal is dropped once
    ///     the gallery's focus moved on (a tile clicked, another folder, a search that hides the file).
    /// </summary>
    private void BringGalleryRevealIntoView()
    {
        if (_galleryReveal is not { } node)
        {
            return;
        }

        if (_disposed || _galleryRetired || _galleryProjection is not { } projection ||
            !ReferenceEquals(projection.VisibleFocus, node))
        {
            _galleryReveal = null;
            return;
        }

        var tile = GalleryTile(node);
        if (_gallery.IndexOf(tile) < 0)
        {
            return;
        }

        _galleryReveal = null;
        _updatingGallery = true;
        try
        {
            AssetGalleryView.ItemsView.SelectedItem = tile;
        }
        finally
        {
            _updatingGallery = false;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (!_disposed && !_galleryRetired && IsCurrentGalleryTile(tile) &&
                ReferenceEquals(AssetGalleryView.ItemsView.SelectedItem, tile))
            {
                AssetGalleryView.ItemsView.ScrollIntoView(tile);
            }
        });
    }

    /// <summary>
    ///     Brings the gallery to the search text in the box and the Details sort, and publishes the visible nodes in
    ///     the sort's order without discarding hidden tiles, checks or retained gallery focus; the item view makes the
    ///     tiles it shows. A listing of at most <see cref="AssetGalleryRequest.SynchronousRows" /> rows, or a request
    ///     with nothing to search or order, is done here, as before. A larger one is searched and ordered off the UI
    ///     thread (<see cref="RunGalleryRequestAsync" />): this returns at once, the gallery keeps showing what it
    ///     showed until the new order is published, and the newest request wins (an older one's result is dropped).
    ///     When the published order already answers the same listing, type filter, text and sort, nothing is started
    ///     (AssetGalleryRequest.Route). The header's sort glyph and its accessible state change before this runs
    ///     (AssetGalleryTable.Header_Click).
    /// </summary>
    private void SynchronizeGallery()
    {
        if (_galleryProjection is not { } projection)
        {
            return;
        }

        var timer = Stopwatch.StartNew();
        var query = AssetGalleryFilter.Query;
        var searches = !string.Equals(query, projection.Query, StringComparison.Ordinal);
        var sort = _galleryTable?.Sort ?? AssetGallerySort.None;
        var kind = searches ? "search" : "sort";
        DropStaleGalleryOrderIndex(projection);
        var language = _disposed ? null : _galleryLanguage;
        var wanted = new AssetGalleryOrderState(projection.Items, projection.Kinds, query, sort);
        var route = language is null
            ? AssetGalleryRoute.Here
            : AssetGalleryRequest.Route(wanted, projection.Query, _galleryPublishedState);
        if (route == AssetGalleryRoute.Unchanged)
        {
            // The published order already answers this state (a tree selection in the same folder): no work, and a
            // request still running for another state is dropped.
            _galleryRequests.Cancel();
            return;
        }

        if (route == AssetGalleryRoute.Request && language is not null)
        {
            // The index is built by the first request that sorts this listing, never for a listing merely shown.
            var index = sort.Column is null ? null : WaitForIndex(GalleryOrderIndex(projection, language));
            var request = projection.CreateRequest(query, sort, index, LoadedGalleryValues(sort));
            _ = RunGalleryRequestAsync(projection, request, kind, timer.Elapsed);
            return;
        }

        // Done here: a request of a small listing, or one with nothing to order. An older request still running is
        // dropped, so it can never publish after this one.
        _galleryRequests.Cancel();
        if (searches && !projection.TrySetQuery(query))
        {
            return;
        }

        PublishGallery(projection, OrderGallery(projection), sort);
        if (searches || sort.Column is not null)
        {
            LogGalleryRequest(kind, _gallery.Count, TimeSpan.Zero, TimeSpan.Zero, timer.Elapsed, TimeSpan.Zero,
                TimeSpan.Zero);
        }
    }

    /// <summary>
    ///     Publishes an order and the retained focus as the selected tile, remembers the state the order answers,
    ///     brings a revealed tile that waited for this order into view, then logs the made tiles: at once, and after
    ///     the item view has laid the order out.
    /// </summary>
    /// <param name="projection">The gallery's projection; the order holds exactly its visible nodes.</param>
    /// <param name="order">The visible nodes in display order.</param>
    /// <param name="sort">The sort the order follows.</param>
    private void PublishGallery(AssetGalleryProjection projection, AssetNode[] order, AssetGallerySort sort)
    {
        bool published;
        _updatingGallery = true;
        try
        {
            published = _gallery.Publish(order);
            AssetGalleryView.ItemsView.SelectedItem = projection.VisibleFocus is { } node ? GalleryTile(node) : null;
        }
        finally
        {
            _updatingGallery = false;
        }

        _galleryPublishedState = new AssetGalleryOrderState(projection.Items, projection.Kinds, projection.Query, sort);
        // A reveal waiting for this order (RevealGalleryTile) shows its tile now.
        BringGalleryRevealIntoView();
        if (published)
        {
            LogMadeTiles("published");
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LogMadeTiles("after layout"));
        }
    }

    /// <summary>
    ///     Runs one request off the UI thread through the newest-wins job and publishes its result on the UI thread
    ///     unless a newer request, a scope change or the tab's closing has superseded it. A failure of the current
    ///     request is logged and the gallery keeps what it showed; the job drops a superseded request's failure. A
    ///     failure releases the listing's order index, so a failed build is not kept: the next sort builds it again.
    /// </summary>
    /// <param name="projection">The projection the request was made from.</param>
    /// <param name="request">The request.</param>
    /// <param name="kind">"search" or "sort", for the log line.</param>
    /// <param name="started">The UI thread's time to make the request.</param>
    /// <returns>Completion; it never faults.</returns>
    private async Task RunGalleryRequestAsync(AssetGalleryProjection projection, AssetGalleryRequest request,
        string kind, TimeSpan started)
    {
        try
        {
            await _galleryRequests.RunAsync(token => request.Run(token),
                result => ApplyGalleryRequest(projection, result, kind, started));
        }
        catch (Exception failure)
        {
            Logger.Instance.Error("[AssetBrowser] Gallery {0} request failed: {1}", kind, failure);
            if (ReferenceEquals(_galleryOrderListing, request.Listing))
            {
                ReleaseGalleryOrderIndex();
            }
        }
    }

    /// <summary>
    ///     Commits a finished request on the UI thread: its search into the projection, its order into the gallery,
    ///     the count line, and the request's log line. A result the projection finds stale is dropped.
    /// </summary>
    /// <param name="projection">The projection the request was made from.</param>
    /// <param name="result">The request's result.</param>
    /// <param name="kind">"search" or "sort".</param>
    /// <param name="started">The UI thread's time to make the request.</param>
    private void ApplyGalleryRequest(AssetGalleryProjection projection, AssetGalleryRequestResult result,
        string kind, TimeSpan started)
    {
        if (_disposed || _galleryRetired || CurrentAssetSelection is null ||
            !ReferenceEquals(projection, _galleryProjection))
        {
            return;
        }

        var timer = Stopwatch.StartNew();
        if (!projection.TryApply(result))
        {
            return;
        }

        PublishGallery(projection, result.Order, result.Request.Sort);
        UpdateGalleryStatus();
        LogGalleryRequest(kind, result.Order.Length, started, result.Elapsed, timer.Elapsed, result.IndexElapsed,
            result.OrderElapsed);
    }

    /// <summary>
    ///     The build of the order index of the projection's listing: started by the first request that sorts the
    ///     listing, then shared by every later one, once per listing and display language.
    /// </summary>
    /// <param name="projection">The gallery's projection.</param>
    /// <param name="language">The display language whose Type captions the index ranks.</param>
    /// <returns>The build.</returns>
    private Task<AssetGalleryOrderIndex> GalleryOrderIndex(AssetGalleryProjection projection,
        DisplayLanguage language)
    {
        var listing = projection.Items;
        if (_galleryOrderIndex is { } current && ReferenceEquals(_galleryOrderListing, listing))
        {
            return current;
        }

        ReleaseGalleryOrderIndex();
        var catalog = language.Catalog;
        var typeTexts = new Dictionary<AssetNodeKind, string>();
        foreach (var kind in Enum.GetValues<AssetNodeKind>())
        {
            typeTexts[kind] = catalog.GetString(AssetKindLabels.CaptionKey(kind));
        }

        // The Format texts of the census published so far (none: every Format cell is empty); a later publication
        // releases this index (ConsoleFormatsPublished).
        var formatTexts = _consoleFormats?.FormatTexts(catalog);

        // A thread of its own, not the pool's: a request blocks a pool thread while it waits for the build, and the
        // thumbnail decoders keep the pool busy, so a build queued on the pool could wait for a thread behind them.
        // No token: the build is short (about half a second for half a million rows), so a build whose listing was
        // replaced runs to its end on its own thread and its result is dropped; a request still gives up at once
        // through its own token (WaitForIndex).
        var build = Task.Factory.StartNew(
            () => AssetGalleryOrderIndex.ForNodes(listing, typeTexts, CancellationToken.None, formatTexts),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        // A failed build that no request waits for (its listing was left) is observed and logged here, so it never
        // reaches the unobserved-task handler; a waiting request still receives the failure through WaitAsync.
        _ = build.ContinueWith(static failed => Logger.Instance.Warn("[AssetBrowser] Gallery order index failed: {0}",
                failed.Exception?.GetBaseException().Message ?? string.Empty), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        _galleryOrderIndex = build;
        _galleryOrderListing = listing;
        return build;
    }

    /// <summary>
    ///     How a request waits for the index: on its own thread, giving up when the request's own token is cancelled
    ///     (a superseded request frees its thread at once), with the build's own failure when the build failed.
    /// </summary>
    /// <param name="build">The listing's index build.</param>
    /// <returns>The wait a request calls with its token.</returns>
    private static Func<CancellationToken, AssetGalleryOrderIndex> WaitForIndex(Task<AssetGalleryOrderIndex> build) =>
        token => build.WaitAsync(token).GetAwaiter().GetResult();

    /// <summary>Releases the order index of a listing the projection no longer holds.</summary>
    /// <param name="projection">The gallery's projection.</param>
    private void DropStaleGalleryOrderIndex(AssetGalleryProjection projection)
    {
        if (_galleryOrderListing is not null && !ReferenceEquals(_galleryOrderListing, projection.Items))
        {
            ReleaseGalleryOrderIndex();
        }
    }

    /// <summary>
    ///     Forgets the current listing's order index and its listing, before any new one replaces them
    ///     (GalleryOrderIndex calls this first). Nothing is cancelled: a build still running ends by itself on its own
    ///     thread and is collected with its result; a request that still waits on it gives up through its own token,
    ///     and a request that receives it is stale and is refused (TryApply), or superseded and dropped by the job.
    /// </summary>
    private void ReleaseGalleryOrderIndex()
    {
        _galleryOrderIndex = null;
        _galleryOrderListing = null;
    }

    /// <summary>
    ///     The made tiles' published picture sizes and durations, read on the UI thread for a sort that reads them;
    ///     every row without a made tile has neither.
    /// </summary>
    /// <param name="sort">The sort in effect.</param>
    /// <returns>The values by node, or null for a sort that reads none.</returns>
    private Dictionary<AssetNode, AssetGalleryLoadedValues>? LoadedGalleryValues(AssetGallerySort sort)
    {
        if (!AssetGalleryRequest.ReadsLoadedValues(sort))
        {
            return null;
        }

        var loaded = new Dictionary<AssetNode, AssetGalleryLoadedValues>(_galleryTiles.Count,
            ReferenceEqualityComparer.Instance);
        foreach (var (node, tile) in _galleryTiles)
        {
            var values = tile.RowValues;
            loaded.Add(node, new AssetGalleryLoadedValues(values.Image, values.Duration));
        }

        return loaded;
    }

    /// <summary>
    ///     The look's timing of one finished search or sort: the rows published, the UI thread's time to make the
    ///     request, the time off it, and the UI thread's time to commit and publish. A request served on the UI thread
    ///     reads 0.0 for the first two, and its whole time is the last. A second sentence splits the time off the UI
    ///     thread: the order index (waiting for it or building it: keys and ranks) and the ordering of this request's
    ///     rows; both read 0.0 for a request served on the UI thread and for one without a sort.
    /// </summary>
    /// <param name="kind">"search" when the request searched again, else "sort".</param>
    /// <param name="rows">The rows published.</param>
    /// <param name="started">The UI thread's time to make the request.</param>
    /// <param name="off">The time the work took off the UI thread.</param>
    /// <param name="publish">The UI thread's time to commit and publish.</param>
    /// <param name="index">Of the time off the UI thread, the order index's.</param>
    /// <param name="order">Of the time off the UI thread, the ordering's.</param>
    private static void LogGalleryRequest(string kind, int rows, TimeSpan started, TimeSpan off, TimeSpan publish,
        TimeSpan index, TimeSpan order)
    {
        Logger.Instance.Debug(
            "[AssetBrowser] Gallery order made ({0}): {1:N0} row(s); {2:F1} ms to start, "
            + "{3:F1} ms off the UI thread, {4:F1} ms to publish. Off the UI thread: {5:F1} ms index, {6:F1} ms order.",
            kind, rows, started.TotalMilliseconds, off.TotalMilliseconds, publish.TotalMilliseconds,
            index.TotalMilliseconds, order.TotalMilliseconds);
    }

    /// <summary>The visible nodes in the Details sort's order, from made tiles' values or a new tile's.</summary>
    /// <param name="projection">The gallery's projection; its visible nodes are in listing order.</param>
    /// <returns>A new array in display order.</returns>
    private AssetNode[] OrderGallery(AssetGalleryProjection projection)
    {
        var visible = projection.VisibleItems;
        if (_galleryTable is not { } table || _galleryLanguage is not { } language)
        {
            return visible.ToArray();
        }

        var catalog = language.Catalog;
        var unloaded = new AssetGalleryUnloadedValues(kind => catalog.GetString(AssetKindLabels.CaptionKey(kind)),
            _consoleFormats?.FormatTexts(catalog));
        return table.Order(visible, node => MadeGalleryTile(node) is { } tile ? tile.RowValues : unloaded.For(node));
    }

    /// <summary>
    ///     The node's tile, made and cached on first use: the item view's read of its row, or the retained focus. Once
    ///     the gallery has retired (<see cref="DisposeGalleryAsync" /> published an empty order and is dropping the
    ///     language owner) the item view has no row to ask for, so a call then is a defect and is refused.
    /// </summary>
    /// <param name="node">A listed node.</param>
    /// <returns>Its tile.</returns>
    /// <exception cref="ObjectDisposedException">The gallery has retired.</exception>
    private AssetGalleryItem GalleryTile(AssetNode node)
    {
        ObjectDisposedException.ThrowIf(_galleryRetired, this);
        if (!_galleryTiles.TryGetValue(node, out var tile))
        {
            tile = CreateGalleryTile(node);
            _galleryTiles.Add(node, tile);
            if (_galleryTiles.Count >= 256 && BitOperations.IsPow2(_galleryTiles.Count))
            {
                LogMadeTiles("made");
            }
        }

        return tile;
    }

    /// <summary>The node's tile when one was made, else null; never makes one.</summary>
    /// <param name="node">A listed node.</param>
    /// <returns>Its tile, or null.</returns>
    private AssetGalleryItem? MadeGalleryTile(AssetNode node) =>
        _galleryTiles.TryGetValue(node, out var tile) ? tile : null;

    /// <summary>The look's reading of lazy against eager: how many tiles exist for how many listed rows.</summary>
    /// <param name="moment">When the count was read.</param>
    private void LogMadeTiles(string moment)
    {
        if (!_disposed)
        {
            Logger.Instance.Debug(
                "[AssetBrowser] Gallery tiles made ({0}): {1:N0} of {2:N0} listed; {3:N0} enumerated.", moment,
                _galleryTiles.Count, _gallery.Count, _gallery.Enumerations);
        }
    }

    /// <summary>The look's timing of one listing: what was listed, how many rows, how long it took.</summary>
    /// <param name="scope">The selected node's name.</param>
    /// <param name="elapsed">The listing's UI-thread time, from the scope change to the published status.</param>
    private void LogGalleryListing(string scope, TimeSpan elapsed)
    {
        Logger.Instance.Debug("[AssetBrowser] Gallery listed {0:N0} item(s) for {1} in {2:F1} ms.",
            _galleryProjection?.Items.Count ?? 0, scope, elapsed.TotalMilliseconds);
    }

    /// <summary>Admits search changes without changing actual tree-owned previews or export selection.</summary>
    /// <param name="sender">The retained shared toolbar.</param>
    /// <param name="args">The native query change.</param>
    private void GallerySearchChanged(object? sender, EventArgs args)
    {
        if (CurrentAssetSelection is null || _galleryProjection is null)
        {
            return;
        }

        // SynchronizeGallery searches for the box's text: here for a small listing, else off the UI thread.
        SynchronizeGallery();
        UpdateGalleryStatus();
    }

    /// <summary>Applies the user's Include subfolders choice and remembers it; focus stays on the box.</summary>
    /// <param name="sender">The Include subfolders check box.</param>
    /// <param name="args">The native activation.</param>
    private void GalleryRecursive_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || sender is not CheckBox box)
        {
            return;
        }

        _recursionRevision++;
        SetGalleryRecursive(box.IsChecked == true);
        _recursionWrites?.Queue(_galleryRecursive);
    }

    /// <summary>
    ///     Lists the current folder scope again with or without its subfolders and shows or hides the Folder column.
    ///     The tree selection and preview stay in place. Focus follows the same file while it remains listed.
    /// </summary>
    /// <param name="recursive">Whether a folder lists its subfolders' files after its own.</param>
    private void SetGalleryRecursive(bool recursive)
    {
        GalleryRecursiveCheck.IsChecked = recursive;
        if (_galleryRecursive == recursive)
        {
            return;
        }

        _galleryRecursive = recursive;
        if (CurrentAssetSelection is null || _galleryProjection is not { } projection)
        {
            return;
        }

        RefreshGalleryListing(projection, recursive);
    }

    private void OnFolderVisibilityChanged(object? sender, EventArgs args)
    {
        if (!_disposed && CurrentAssetSelection is not null && _galleryProjection is { } projection)
        {
            RefreshGalleryListing(projection, null);
        }
    }

    private void RefreshGalleryListing(AssetGalleryProjection projection, bool? recursive)
    {
        var timer = Stopwatch.StartNew();
        ShowGalleryColumns();
        var changed = recursive is { } recurse
            ? projection.TrySetRecursive(recurse)
            : projection.TrySetIncludeFolders(AssetTypeFilters.IncludeFolders);
        if (changed)
        {
            ReleaseGalleryTiles();
            RefreshKindCounts();
        }

        SynchronizeGallery();
        UpdateGalleryStatus();
        if (changed && projection.Folder is { } folder)
        {
            LogGalleryListing(folder.Name, timer.Elapsed);
        }
    }

    /// <summary>
    ///     Restores the stored Include subfolders choice off the UI thread. A click made since the settings
    ///     initialization began (<paramref name="revision" />) wins: its write is already queued and the stored value
    ///     is not applied. A read failure propagates to the caller, which reports it as a view-setting failure.
    /// </summary>
    /// <param name="store">The workflow store the gallery's view mode is persisted in.</param>
    /// <param name="revision">The click count when the settings initialization began.</param>
    /// <returns>Completion of the read and of applying it.</returns>
    private async Task RestoreRecursionAsync(WorkflowSettingsStore store, long revision)
    {
        var saved = await Task.Run(() => AssetGalleryRecursion.Parse(store.Load()));
        _recursionWrites?.SetStored(saved);
        if (_disposed || revision != _recursionRevision)
        {
            return;
        }

        SetGalleryRecursive(saved);
    }

    /// <summary>Writes one Include subfolders choice off the UI thread; LatestValueWriter orders and reports.</summary>
    /// <param name="store">The workflow store.</param>
    /// <param name="recursive">The choice captured when the write was queued.</param>
    /// <returns>Completion of the write: the store's Set result, which LatestValueWriter does not read.</returns>
    private static Task<bool> WriteRecursionAsync(WorkflowSettingsStore store, bool recursive)
    {
        var setting = AssetGalleryRecursion.ToSetting(recursive);
        return Task.Run(() => store.Set(setting.Key, setting.Value));
    }

    /// <summary>Reports a failed write of the choice: in the status line, or to the log after disposal.</summary>
    /// <param name="failure">The write's failure.</param>
    private void RecursionWriteFailed(Exception failure)
    {
        if (_disposed)
        {
            Logger.Instance.Warn("[AssetBrowser] Gallery subfolder setting failed: {0}", failure.Message);
            return;
        }

        GallerySettingsFailed(this, failure);
    }

    /// <summary>
    ///     Focuses a clicked or keyboard-selected tile, previews it, and mirrors the selection into the
    ///     tree silently. Filter-induced selection resets are ignored, so gallery focus stays independent
    ///     of the tree while the tree stays in step with what the user chose.
    /// </summary>
    /// <param name="sender">The existing Shared native ItemsView.</param>
    /// <param name="args">The native selection change.</param>
    private void GallerySelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_updatingGallery || CurrentAssetSelection is null || AssetGalleryView.ItemsView.SelectedItem is not AssetGalleryItem item ||
            _galleryProjection?.TryFocus(item.Node) != true) return;
        // Mirror selection without entering the folder. Even a filtered-out tree row must
        // retire the previous file's Open command and preview.
        SelectTreeNodeSilently(FindTreePath(item.Node));
        UpdateArchiveOpenCommand();

        if (ReferenceEquals(item.Node, _previewNode)) return;
        ShowLevel2D(item.Node);
        ShowPreview(item.Node);
    }

    /// <summary>Forwards checks through exact current-source and current-tile gates before touching the source-wide owner.</summary>
    /// <param name="node">The original occurrence whose shared check control was activated.</param>
    /// <param name="isChecked">The native boolean command.</param>
    private void SetGalleryChecked(AssetNode node, bool isChecked)
    {
        if (IsCurrentAssetNode(node) && _galleryTiles.ContainsKey(node)) _galleryProjection?.TrySetChecked(node, isChecked);
    }

    /// <summary>Queues exact current-source file tiles after Shared has realized their containers.</summary>
    /// <param name="item">A realized tile in the current viewport.</param>
    private void GalleryThumbnailRequested(AssetGalleryItem item)
    {
        if (_disposed || _sourceClosing || !IsCurrentGalleryTile(item))
        {
            return;
        }
        if (_galleryLoaderRetirement.IsCompletedSuccessfully &&
            (_thumbnailScaleRefresh.IsCompleted || !ReferenceEquals(_sourceSnapshot, _thumbnailScaleSnapshot)))
        {
            _loader?.Request(item);
        }
    }

    /// <summary>Refreshes file artwork for the gallery's visible scale.</summary>
    private void GalleryThumbnailScaleChanged(object? sender, EventArgs args)
    {
        if (_disposed || _sourceClosing || _sourceSnapshot is not { } snapshot || _session is not { } session)
        {
            return;
        }
        if (!_thumbnailScaleRefresh.IsCompleted || (_loader is not null && _thumbnailScale == AssetGalleryView.ThumbnailScale))
        {
            return;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _thumbnailScaleSnapshot = snapshot;
        _thumbnailScaleRefresh = completion.Task;
        _ = RefreshGalleryScaleAsync(snapshot, session, _sourceGeneration, completion);
    }

    /// <summary>Requeues current realized files after their immutable old worker has released the borrowed source.</summary>
    private async Task RefreshGalleryScaleAsync(BrowserSnapshot snapshot, AssetBrowseSession session, int generation,
        TaskCompletionSource completion)
    {
        try
        {
            await RetireGalleryLoaderAsync();
            if (!_disposed && !_sourceClosing && generation == _sourceGeneration &&
                ReferenceEquals(snapshot, _sourceSnapshot) && !snapshot.CancellationToken.IsCancellationRequested)
            {
                CreateGalleryLoader(session, snapshot);
                var loader = _loader!;
                var rows = _galleryTiles.Values.ToArray();
                foreach (var tile in rows)
                {
                    if (_disposed || _sourceClosing || generation != _sourceGeneration || !ReferenceEquals(loader, _loader))
                    {
                        break;
                    }
                    if (!IsCurrentGalleryTile(tile))
                    {
                        continue;
                    }
                    tile.Reset();
                    if (_disposed || _sourceClosing || generation != _sourceGeneration || !ReferenceEquals(loader, _loader))
                    {
                        break;
                    }
                    if (tile.IsRealized && tile.CanRequestThumbnail && IsCurrentGalleryTile(tile))
                    {
                        _thumbnailViewport?.Request(tile);
                    }
                }
            }
            completion.TrySetResult();
            if (!_disposed && !_sourceClosing && _loader is not null && _thumbnailScale != AssetGalleryView.ThumbnailScale)
            {
                GalleryThumbnailScaleChanged(AssetGalleryView, EventArgs.Empty);
            }
        }
        catch (Exception error)
        {
            completion.TrySetResult();
            try { Logger.Instance.Error("[AssetBrowser] thumbnail scale refresh failed: {0}", error); }
            catch (Exception reportingFailure) { System.Diagnostics.Debug.WriteLine(reportingFailure); }
        }
    }

    /// <summary>Creates artwork at the current physical extent while retaining the existing source lease.</summary>
    private void CreateGalleryLoader(AssetBrowseSession session, BrowserSnapshot snapshot)
    {
        var scale = AssetGalleryView.ThumbnailScale;
        var loader = new AssetThumbnailLoader(DispatcherQueue, ActorThumbnailLoader.CellPixelsForScale(scale),
            scale, _thumbnailObservation);
        _loader = loader;
        _thumbnailScale = scale;
        try { loader.BeginSession(session, snapshot.CancellationToken); }
        catch
        {
            _ = RetireGalleryLoaderAsync();
            throw;
        }
    }

    /// <summary>Whether a tile is the exact current-source tile for its node, so a recycled or stale tile is ignored.</summary>
    /// <param name="item">A tile supplied by a native gallery event.</param>
    /// <returns>True only for the tile this source's current folder created for that node.</returns>
    private bool IsCurrentGalleryTile(AssetGalleryItem item) =>
        IsCurrentAssetNode(item.Node) && _galleryTiles.TryGetValue(item.Node, out var current) &&
        ReferenceEquals(item, current);

    /// <summary>Refreshes row metadata in place after a live language change without recreating artwork or selection.</summary>
    /// <param name="sender">The borrowed display language.</param>
    /// <param name="args">The published catalog change.</param>
    private void GalleryLanguageChanged(object? sender, EventArgs args)
    {
        if (_disposed || _galleryLanguage is null) return;
        foreach (var tile in _galleryTiles.Values) tile.Refresh(_galleryLanguage.Catalog);
        // The Type column sorts by its caption, which the language just changed; the order index holds the captions.
        // Releasing it cancels its build, which a running request may wait on, so a new request always follows: it
        // supersedes the dropped one and keeps the box's search and the sort applied.
        ReleaseGalleryOrderIndex();
        _galleryPublishedState = null;
        SynchronizeGallery();
        UpdateGalleryStatus();
    }

    /// <summary>Reorders the current folder's tiles after a header activation or a restored sort.</summary>
    /// <param name="sender">The Details table.</param>
    /// <param name="args">Unused.</param>
    private void GallerySortChanged(object? sender, EventArgs args)
    {
        if (_disposed || CurrentAssetSelection is null)
        {
            return;
        }

        SynchronizeGallery();
    }

    private void GallerySortMenu_Opening(object sender, object args)
    {
        if (sender is MenuFlyout menu && _galleryTable is { } table)
        {
            table.PopulateSortMenu(menu);
        }
    }

    /// <summary>
    ///     Gives a Details row the current columns when its template root enters the item view, before it is first shown.
    ///     The table's phase-zero placement misses a container the gallery has just created or re-templated: that
    ///     notification can come before the container's template root is this row.
    /// </summary>
    /// <param name="sender">The row: the List template's root grid.</param>
    /// <param name="args">The native loaded notification.</param>
    private void DetailsRow_Loaded(object sender, RoutedEventArgs args)
    {
        if (!_disposed && sender is Grid row)
        {
            _galleryTable?.PlaceRow(row);
        }
    }

    /// <summary>Initializes a realized Details row's export check from the tile, as Shared's own templates do.</summary>
    /// <param name="sender">The row's check box.</param>
    /// <param name="args">The native loaded notification.</param>
    private void DetailsCheck_Loaded(object sender, RoutedEventArgs args)
    {
        if (!_disposed && sender is CheckBox checkBox)
        {
            AssetGalleryView.InitializeExportCheck(checkBox);
        }
    }

    /// <summary>Applies a Details row's export check through the gallery's current-tile and recycled-container gates.</summary>
    /// <param name="sender">The row's check box.</param>
    /// <param name="args">The native activation.</param>
    private void DetailsCheck_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed && sender is CheckBox checkBox)
        {
            AssetGalleryView.ApplyExportCheck(checkBox);
        }
    }

    /// <summary>Reports a recoverable view-setting failure without disabling search or changing the current mode.</summary>
    /// <param name="sender">The shared toolbar or its initialization observer.</param>
    /// <param name="failure">The original persistence failure.</param>
    private void GallerySettingsFailed(object? sender, Exception failure)
    {
        Logger.Instance.Warn("[AssetBrowser] Gallery view setting failed: {0}", failure.Message);
        if (_disposed) return;
        _gallerySettingsFailed = true;
        UpdateGalleryStatus();
    }

    /// <summary>
    ///     Displays the page's one status line (<see cref="AssetResultsStatus" />): the listing's count (the folder's
    ///     files, with its subfolders' while they are included), what is checked, and the console census in short; the
    ///     tooltip says it whole. Preview messages live in the preview pane, work in progress on the window's status
    ///     line. The shown count is what the LIST shows (the published order), so the count and the list never disagree
    ///     while a request runs off the UI thread: during the empty wait after a scope change it reads 0 of the listing.
    ///     The text is a polite live region (the markup's LiveSetting): a change is announced once, when the text
    ///     changes, which for a large listing is when a request's order is published, never per keystroke.
    /// </summary>
    private void UpdateGalleryStatus()
    {
        if (_galleryLanguage is not { } language) return;
        var count = _galleryProjection is { } projection
            ? AssetResultsStatus.Count(language, _gallery.Count, projection.Items.Count)
            : null;
        var checkedPart = AssetResultsStatus.Checked(language, _extraction.CheckedCount, _extraction.CheckedBytes);
        var settings = _gallerySettingsFailed ? language.GetString("AssetGallery_SettingsFailed") : null;
        var text = AssetResultsStatus.Line([count, checkedPart, _consoleChecks?.ShortStatus(language), settings]);
        var tip = AssetResultsStatus.ToolTip([count, checkedPart, _consoleChecks?.WholeStatus(language), settings]);
        ToolTipService.SetToolTip(AssetGalleryStatusText, tip.Length == 0 ? null : tip);
        if (string.Equals(AssetGalleryStatusText.Text, text, StringComparison.Ordinal))
        {
            return;
        }

        AssetGalleryStatusText.Text = text;
        // A TextBlock's text change raises no live region event by itself.
        var peer = FrameworkElementAutomationPeer.FromElement(AssetGalleryStatusText) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(AssetGalleryStatusText);
        peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>Puts the checked count and size on the status line once the extraction page has counted the change.</summary>
    /// <param name="sender">The current source's selection owner.</param>
    /// <param name="args">The changed checks.</param>
    private void SelectionChecksCounted(object? sender, AssetChecksChangedEventArgs<AssetNode> args)
    {
        if (!_disposed && ReferenceEquals(sender, _selection)) UpdateGalleryStatus();
    }

    /// <summary>Detaches every made tile, including filtered rows, without modifying source check values.</summary>
    private void ReleaseGalleryTiles()
    {
        _updatingGallery = true;
        try
        {
            _gallery.Publish([]);
            _galleryPublishedState = null;
            foreach (var tile in _galleryTiles.Values) tile.Dispose();
            _galleryTiles.Clear();
        }
        finally { _updatingGallery = false; }
    }

    /// <summary>Cancels and drains the exact loader before source release, retaining a failed drain for every later observer.</summary>
    /// <returns>Completion of the existing source's worker; native preview retirement is an independent prerequisite.</returns>
    private Task RetireGalleryLoaderAsync()
    {
        var loader = _loader;
        if (loader is null || !_galleryLoaderRetirement.IsCompleted)
        {
            return _galleryLoaderRetirement;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _galleryLoaderRetirement = completion.Task;
        _ = RetireGalleryLoaderObservedAsync(loader, completion);
        return completion.Task;
    }

    /// <summary>Shares the current cleanup attempt and keeps its exact loader reachable after failure.</summary>
    private async Task RetireGalleryLoaderObservedAsync(AssetThumbnailLoader loader, TaskCompletionSource completion)
    {
        try
        {
            await loader.DisposeAsync();
            if (ReferenceEquals(_loader, loader))
            {
                _loader = null;
            }
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }

    /// <summary>Clears source references only after the existing source's thumbnail decoder has drained.</summary>
    private void ClearGallerySource()
    {
        _thumbnailViewport?.Clear();
        // The source's header census stops reading and publishes nothing.
        _consoleFormats?.Clear();
        // Texture sources chosen in Model details last while the source is open; the next source starts automatic.
        _modelDetails.ClearOverride();
        // A request still running for this source never publishes, and its listing's index is dropped.
        _galleryRequests.Cancel();
        ReleaseGalleryOrderIndex();
        ReleaseGalleryTiles();
        _galleryReveal = null;
        _galleryProjection?.Dispose();
        _galleryProjection = null;
        UpdateRecursiveBox();
    }

    /// <summary>Drains preference initialization and writes before releasing native presentation subscriptions.</summary>
    /// <returns>Complete toolbar shutdown; gallery cleanup runs even if a settings write failed.</returns>
    private async Task DisposeGalleryAsync()
    {
        if (_galleryLanguage is not null) _galleryLanguage.Changed -= GalleryLanguageChanged;
        _galleryContextMenu?.Dispose();
        _galleryContextMenu = null;
        var table = _galleryTable;
        if (table is not null)
        {
            table.SortChanged -= GallerySortChanged;
            table.SettingsFailed -= GallerySettingsFailed;
        }

        _thumbnailViewport?.Dispose();
        AssetGalleryView.ThumbnailScaleChanged -= GalleryThumbnailScaleChanged;
        AssetGalleryView.ItemsView.SelectionChanged -= GallerySelectionChanged;
        AssetGalleryView.ItemsView.KeyDown -= GalleryFolderKeyDown;
        AssetGalleryView.ItemsView.RemoveHandler(UIElement.DoubleTappedEvent, _galleryArchiveDoubleTap);
        AssetGalleryFilter.SearchChanged -= GallerySearchChanged;
        AssetGalleryFilter.SettingsFailed -= GallerySettingsFailed;
        // Closing the tab stops a header census still reading; it publishes nothing.
        if (_consoleFormats is { } consoleFormats)
        {
            consoleFormats.Published -= ConsoleFormatsPublished;
            consoleFormats.Dispose();
        }

        // Closing the tab cancels a search or sort still running; its result is never published.
        _galleryRequests.Dispose();
        ReleaseGalleryOrderIndex();
        try
        {
            await _galleryInitialization;
            // After the initialization, which can queue the write of a click made while it read. It never faults.
            if (_recursionWrites is { } writes)
            {
                await writes.Tail;
            }

            // The kept destination folder's last write; it never faults.
            await _extractionDestination.Tail;

            await AssetGalleryFilter.DisposeAsync();
        }
        finally
        {
            // The table unmounts before the gallery so Shared's table releases its Copy factory first; the
            // sort preference's last write is drained here. It reports its own failures and never faults.
            if (table is not null)
            {
                await table.DisposeAsync();
                _galleryTable = null;
            }

            // Shared's view is retired only after its loaders have actually drained. Failure retains
            // the source and visual owners; detaching events alone is not a retirement proof.
            if (_loader is null)
            {
                try
                {
                    ClearGallerySource();
                    AssetGalleryView.Dispose();
                }
                finally { _thumbnailObservation.CompleteBrowserRetirement(); }
            }

            // The view may stay bound while a loader drains (above); an empty order means it can no longer ask for a
            // tile after the language owner is gone, and GalleryTile refuses one asked for after this point.
            _gallery.Publish([]);
            _galleryRetired = true;
            _galleryLanguage = null;
        }
    }
    /// <summary>Creates one tile from an original source node when the item view first reads the row.</summary>
    private AssetGalleryItem CreateGalleryTile(AssetNode node)
    {
        var tile = new AssetGalleryItem(node, _galleryLanguage!.Catalog, SetGalleryChecked)
        {
            SourceRoot = _session?.SourcePath
        };
        tile.SetFormat(_consoleFormats?.FormatOf(node) ?? AssetConsoleFormat.None);
        return tile;
    }
}

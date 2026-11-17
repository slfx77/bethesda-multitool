using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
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
///     made only when the item view reads its row.
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly Dictionary<AssetNode, AssetGalleryItem> _galleryTiles = new(ReferenceEqualityComparer.Instance);
    private bool _galleryRetired;
    private AssetGalleryContextMenu? _galleryContextMenu;
    private AssetGalleryTable? _galleryTable;
    private AssetGalleryProjection? _galleryProjection;
    private DisplayLanguage? _galleryLanguage;
    private Task _galleryInitialization = Task.CompletedTask;
    private bool _updatingGallery;
    private bool _gallerySettingsFailed;
    private double _thumbnailScale;
    private BrowserSnapshot? _thumbnailScaleSnapshot;
    private Task _thumbnailScaleRefresh = Task.CompletedTask;
    private Task _galleryLoaderRetirement = Task.CompletedTask;

    /// <summary>Preserves source and window prerequisites until both scene and thumbnail owners have drained.</summary>
    /// <remarks>A failed loader retains its source, gallery and observation. Native scene proof alone cannot release them.
    /// The native movie preview's flag is false until its own DisposeAsync succeeds (unlike the Shadowkey flag, which
    /// defaults to true), so this must only ever be read after the tab's DisposeAsync. The Maps world viewer's flag is
    /// false from its host's creation until the host and its 3D presenter have retired. The actor tile loader (plan slice
    /// A9) publishes bitmaps to this gallery's tiles as the file loader does, so it must have drained too.
    /// The independent export action must also have drained and retired its output-before-source prerequisites.</remarks>
    internal bool WindowResourcesRetired => NativeResourcesRetired && _loader is null && _actorTiles is null &&
                                            _retiringActorTiles.Count == 0 && _thumbnailScaleRefresh.IsCompletedSuccessfully &&
                                            _actorTileRefresh.IsCompletedSuccessfully &&
                                            _actorTilesRetirement.IsCompletedSuccessfully &&
                                            _levelPreviewWork.IsCompletedSuccessfully && Level2dMap.SourcesRetired &&
                                            _flic.NativeResourcesRetired && _worldMaps.NativeResourcesRetired &&
                                            _assetExportRetirement.IsCompletedSuccessfully;

    /// <summary>Connects retained native controls once using the window's existing localization owner.</summary>
    /// <param name="localization">The borrowed window controller, retained through gallery shutdown.</param>
    private void InitializeGallery(LocalizationController localization)
    {
        _galleryLanguage = localization.Language;
        _galleryLanguage.Changed += GalleryLanguageChanged;
        AssetGalleryView.ItemsView.ItemsSource = _gallery;
        // Shared's fit reads the source only for a header with a SortProperty (none here); the opt-out keeps it from
        // enumerating the lazy source if one is ever added.
        AssetGalleryView.MeasuresUnrealizedRows = false;
        AssetGalleryView.ItemsView.SelectionChanged += GallerySelectionChanged;
        AssetGalleryView.ThumbnailRequested += GalleryThumbnailRequested;
        AssetGalleryView.ThumbnailScaleChanged += GalleryThumbnailScaleChanged;
        AssetGalleryFilter.SearchChanged += GallerySearchChanged;
        AssetGalleryFilter.SettingsFailed += GallerySettingsFailed;
        _galleryTable = new AssetGalleryTable(AssetGalleryHost, AssetDetailsHeader, AssetGalleryView);
        _galleryTable.SortChanged += GallerySortChanged;
        _galleryTable.SettingsFailed += GallerySettingsFailed;
        // The menu offers Open in Map Viewer for a tile whose file has a map, without selecting or previewing the tile.
        _galleryContextMenu = new AssetGalleryContextMenu(AssetGalleryView, IsCurrentGalleryTile,
            () => _galleryLanguage?.Catalog, _mapCommand.Resolve, OpenTileInMaps);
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
    ///     sort from the same workflow store.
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
        try { await AssetGalleryFilter.InitializeAsync(AssetGalleryView, localization, settings); }
        catch (Exception failure) { GallerySettingsFailed(this, failure); }
        if (store is null || _galleryTable is not { } table)
        {
            return;
        }

        try { await table.RestoreSortAsync(store); }
        catch (Exception failure) { GallerySettingsFailed(this, failure); }
    }

    /// <summary>
    ///     Creates one source projection while retaining the native search text, the type filter and the shared check
    ///     owner, and shows the Details columns this source can fill.
    /// </summary>
    private void AttachGallerySource()
    {
        _galleryProjection = new AssetGalleryProjection(_selection!, AssetGalleryFilter.Query, _kindFilter);
        if (_session is { } session)
        {
            _galleryTable?.ShowColumns(AssetGalleryColumns.ForSource(session.Root));
        }
    }

    /// <summary>
    ///     Changes scope only to original current-source folders, or to the actors a plugin lists (plan slice A9): a
    ///     folder shows its files, any other leaf the folder it is in, and a plugin whose actors are listed, or one of
    ///     those actors, the actors. A new scope drops the previous scope's tiles (the new ones are made as the item
    ///     view reads them), re-counts the type filter and stops the actor tiles the gallery stopped showing.
    /// </summary>
    /// <param name="node">The exact selected source node.</param>
    private void ShowGallery(AssetNode node)
    {
        if (CurrentAssetSelection is null || _galleryProjection is not { } projection)
        {
            return;
        }

        var timer = Stopwatch.StartNew();
        var changed = projection.TryShowScope(node, _actorBranch);
        if (changed)
        {
            ReleaseGalleryTiles();
            if (projection.Actors is null)
            {
                _actorTiles?.AbandonAll();
            }

            RefreshKindCounts();
        }

        SynchronizeGallery();
        UpdateGalleryStatus();
        if (changed)
        {
            LogGalleryListing(node.Name, timer.Elapsed);
        }
    }

    /// <summary>
    ///     Publishes the visible nodes in the Details sort's order without discarding hidden tiles, checks or retained
    ///     gallery focus; the item view makes the tiles it shows.
    /// </summary>
    private void SynchronizeGallery()
    {
        if (_galleryProjection is not { } projection)
        {
            return;
        }

        var order = OrderGallery(projection);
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

        if (published)
        {
            LogMadeTiles("published");
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => LogMadeTiles("after layout"));
        }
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
        var unloaded = new AssetGalleryUnloadedValues(kind => catalog.GetString(AssetKindLabels.CaptionKey(kind)));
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
        if (CurrentAssetSelection is null || _galleryProjection?.TrySetQuery(AssetGalleryFilter.Query) != true) return;
        SynchronizeGallery();
        UpdateGalleryStatus();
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
        if (_treeNodes.TryGetValue(item.Node, out var treeNode))
        {
            _mirroringTreeSelection = true;
            try { AssetTreeView.SelectedNode = treeNode; }
            finally { _mirroringTreeSelection = false; }
            UpdateArchiveOpenCommand();
        }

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

    /// <summary>
    ///     Queues only exact current-source tile instances after Shared has marked their containers realized: a plugin's
    ///     actor to the actor tile loader, which draws through the Actors tab's tile route (plan slice A9), and every other
    ///     tile to the file decoders.
    /// </summary>
    /// <param name="sender">The retained Shared gallery.</param>
    /// <param name="tile">The realized adapter supplied by Shared.</param>
    private void GalleryThumbnailRequested(object? sender, ThumbnailTile tile)
    {
        if (_disposed || _sourceClosing || tile is not AssetGalleryItem item || !IsCurrentGalleryTile(item))
        {
            return;
        }
        if (item.Node.Kind == AssetNodeKind.Actor)
        {
            _actorTiles?.Request(item);
        }
        else if (_galleryLoaderRetirement.IsCompletedSuccessfully &&
                 (_thumbnailScaleRefresh.IsCompleted || !ReferenceEquals(_sourceSnapshot, _thumbnailScaleSnapshot)))
        {
            _loader?.Request(item);
        }
    }

    /// <summary>Requests the visible scale from the shared actor producer and refreshes file artwork independently.</summary>
    private void GalleryThumbnailScaleChanged(object? sender, EventArgs args)
    {
        if (_disposed || _sourceClosing || _sourceSnapshot is not { } snapshot || _session is not { } session)
        {
            return;
        }
        if (_assetsPresentationActive)
        {
            _actorSource?.RequestThumbnailScale(AssetGalleryView.ThumbnailScale);
            if (_actorTiles is null && _actorSource?.Tiles is not null)
            {
                RebindActorTiles();
            }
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
                    if (tile.Node.Kind == AssetNodeKind.Actor || !IsCurrentGalleryTile(tile))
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
                        loader.Request(tile);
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
        // The Type column sorts by its caption, which the language just changed.
        if (_galleryTable?.Sort.Column == AssetGalleryColumn.Type)
        {
            SynchronizeGallery();
        }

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
    ///     Displays the shown, total and type-filtered direct-child counts, or a plugin's actor counts; preview messages
    ///     live in the preview pane.
    /// </summary>
    private void UpdateGalleryStatus()
    {
        if (_galleryLanguage is null) return;
        var status = string.Empty;
        if (_galleryProjection is { } projection)
        {
            var format = projection.Actors is null ? "AssetGallery_Counts" : "AssetGallery_ActorCounts";
            status = _galleryLanguage.Format(format, projection.VisibleItems.Count, projection.Items.Count,
                projection.OtherCount);
        }

        if (_gallerySettingsFailed) status += " " + _galleryLanguage.GetString("AssetGallery_SettingsFailed");
        AssetGalleryStatusText.Text = status.Trim();
    }

    /// <summary>Detaches every made tile, including filtered rows, without modifying source check values.</summary>
    private void ReleaseGalleryTiles()
    {
        _updatingGallery = true;
        try
        {
            _gallery.Publish([]);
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
        ReleaseGalleryTiles();
        _galleryProjection?.Dispose();
        _galleryProjection = null;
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

        AssetGalleryView.ThumbnailRequested -= GalleryThumbnailRequested;
        AssetGalleryView.ThumbnailScaleChanged -= GalleryThumbnailScaleChanged;
        AssetGalleryView.ItemsView.SelectionChanged -= GallerySelectionChanged;
        AssetGalleryFilter.SearchChanged -= GallerySearchChanged;
        AssetGalleryFilter.SettingsFailed -= GallerySettingsFailed;
        try
        {
            await _galleryInitialization;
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
            if (_loader is null && _actorTiles is null && _actorTilesRetirement.IsCompletedSuccessfully)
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
}

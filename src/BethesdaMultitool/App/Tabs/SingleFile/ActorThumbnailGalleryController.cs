using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Collections;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Browsing;
using Slfx77.Multitool.WinUI.Images;

namespace BethesdaMultitool;

/// <summary>
///     The Actors tab's thumbnail view (plan slice A3; owner decisions OD-1 and OD-2 as recommended): the rows NpcListView
///     shows, in its order and under its filters, as tiles drawn on the CPU: NPC heads, and since plan slice A7 whole
///     creatures. A collaborator of SingleFileTab rather than another partial of it.
///     <list type="bullet">
///         <item>
///             NpcListView stays the selection owner: a tile selection selects the list row, which loads the 3D view
///             through the existing path, and a list selection selects and reveals the tile. Tile checks are the rows'
///             batch selection.
///         </item>
///         <item>
///             One <see cref="ActorThumbnailLoader" /> exists per actor service. <see cref="Detach" /> cancels and drains
///             it, and its task is what the tab waits for before disposing that service.
///         </item>
///         <item>
///             The tab's 3D load, exports and batches take <see cref="HoldForForeground" />; a hidden gallery (List view,
///             another sub-tab) pauses tiles; a tile that waits or composes after it was filtered away is abandoned at
///             once, and one that scrolled away is abandoned once the view has settled. The rules live in
///             <see cref="ActorTileScheduler{TRequest}" />.
///         </item>
///     </list>
/// </summary>
internal sealed class ActorThumbnailGalleryController : IAsyncDisposable
{
    /// <summary>The live name of the gallery's focusable item view.</summary>
    private const string ViewNameKey = "ActorGallery_ViewName";

    /// <summary>
    ///     When a tile that is no longer realized is abandoned: 300 ms after a list change, and at most every 300 ms while
    ///     tiles are being realized (scrolling). A collection reset (any filter change) unrealizes every tile at once and
    ///     the view realizes the visible ones again over the next layout passes, so checking at once would abandon tiles
    ///     that are still on screen.
    /// </summary>
    private static readonly TimeSpan AbandonSettleDelay = TimeSpan.FromMilliseconds(300);

    private readonly DispatcherQueueTimer _abandonCheck;
    private readonly Action _checksChanged;
    private readonly ThumbnailGallery _gallery;
    private readonly BulkObservableCollection<ActorGalleryItem> _items = [];
    private readonly DisplayLanguage _language;
    private readonly UIElement _list;
    private readonly ActorRaceNames _raceNames;
    private readonly ActorTileScheduler<ActorThumbnailRequest> _scheduler = new();
    private readonly Action<NpcListItem> _selectActor;
    private readonly Dictionary<NpcListItem, ActorGalleryItem> _tiles = new(ReferenceEqualityComparer.Instance);
    private readonly ToggleButton _toggle;
    private Task? _disposal;
    [SuppressMessage("Usage", "CA2213", Justification =
        "Detach transfers this loader to _retiringLoaders; RetirePendingAsync awaits its disposal and retains failed drains for retry.")]
    private ActorThumbnailLoader? _loader;
    private IDisposable? _pause;
    private bool _presentationActive;
    private IReadOnlyList<NpcListItem> _published = [];
    private NpcListItem? _publishedSelection;
    private ActorThumbnailRecipe _recipe;
    private Task _retirement = Task.CompletedTask;
    private readonly HashSet<ActorThumbnailLoader> _retiringLoaders = [];
    private ActorThumbnailSourceIdentity? _source;
    [SuppressMessage("Usage", "CA2213", Justification =
        "Borrowed from SingleFileTab, which defers service disposal until Detach's successful loader and refresh drains complete.")]
    private NpcBrowserService? _service;
    private ActorRecordSources? _records;
    private double _requestedScale = 1;
    private long _sourceRevision;
    private Task _scaleRefresh = Task.CompletedTask;
    private bool _synchronizing;
    private bool _tilesShowEditorId;
    private bool _wantsThumbnails;

    /// <summary>Connects the retained gallery once; it stays hidden and empty until an actor service is attached.</summary>
    /// <param name="gallery">The Actors tab's Shared gallery.</param>
    /// <param name="list">NpcListView, which the gallery replaces in place while it is shown.</param>
    /// <param name="toggle">The thumbnail view toggle; this controller keeps its checked state.</param>
    /// <param name="language">The window's live display language.</param>
    /// <param name="raceNames">Race names for the captions.</param>
    /// <param name="presentationActive">Whether the Actors sub-tab is the selected one now.</param>
    /// <param name="selectActor">Selects a row in NpcListView.</param>
    /// <param name="checksChanged">Refreshes the tab's batch count after a tile check.</param>
    internal ActorThumbnailGalleryController(ThumbnailGallery gallery, UIElement list, ToggleButton toggle,
        DisplayLanguage language, ActorRaceNames raceNames, bool presentationActive, Action<NpcListItem> selectActor,
        Action checksChanged)
    {
        ArgumentNullException.ThrowIfNull(gallery);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(toggle);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(raceNames);
        ArgumentNullException.ThrowIfNull(selectActor);
        ArgumentNullException.ThrowIfNull(checksChanged);
        _gallery = gallery;
        _list = list;
        _toggle = toggle;
        _language = language;
        _raceNames = raceNames;
        _presentationActive = presentationActive;
        _selectActor = selectActor;
        _checksChanged = checksChanged;
        _gallery.ItemsView.ItemsSource = _items;
        _gallery.ThumbnailRequested += OnThumbnailRequested;
        _gallery.ThumbnailScaleChanged += OnThumbnailScaleChanged;
        _gallery.ItemsView.SelectionChanged += OnGallerySelectionChanged;
        _language.Changed += OnLanguageChanged;
        _abandonCheck = _gallery.DispatcherQueue.CreateTimer();
        _abandonCheck.Interval = AbandonSettleDelay;
        _abandonCheck.IsRepeating = false;
        _abandonCheck.Tick += OnAbandonCheck;

        // The control is named through ActorGallery_View in XAML; its focusable item view gets the same live name.
        RuntimeLocalization.Set(_gallery.ItemsView, AutomationProperties.NameProperty, ViewNameKey);
        UpdatePresentation();
    }

    /// <summary>Whether thumbnails can be shown: an actor service with stated sources is attached.</summary>
    internal bool CanShow => _source is not null && _service is not null && _disposal is null;

    /// <summary>
    ///     The attached actor service's tile route (plan slice A9), which the Assets pane's actor nodes draw through, so
    ///     both panes share one tile cache and producer; null when no tiles are drawn for the service.
    /// </summary>
    internal ActorTileRoute? TileRoute => _disposal is null ? _loader?.Route : null;

    /// <summary>Withdraws or replaces artwork only; the lent actor catalog and preview source stay the same.</summary>
    internal event EventHandler? TileRouteChanged;

    /// <summary>Holds every tile back for one foreground composition and interrupts the tile in flight.</summary>
    /// <returns>The hold; dispose it as soon as the composition has finished.</returns>
    internal IDisposable HoldForForeground()
    {
        return _scheduler.HoldForForeground();
    }

    /// <summary>Starts drawing tiles for a newly created actor service.</summary>
    /// <param name="service">The service the tab now owns; it must outlive the task <see cref="Detach" /> returns.</param>
    /// <param name="source">The stated sources of that service, or null when they cannot be stated (no thumbnails).</param>
    /// <param name="records">
    ///     The same record files, stated for the disk cache (plan slice A4), which hashes them in full in the background.
    /// </param>
    internal void Attach(NpcBrowserService service, ActorThumbnailSourceIdentity? source, ActorRecordSources records)
    {
        ArgumentNullException.ThrowIfNull(service);
        ArgumentNullException.ThrowIfNull(records);
        if (_disposal is not null)
        {
            return;
        }

        if (_loader is not null || _service is not null)
        {
            // The tab replaced its service without a reset. The earlier loader drains on its own; that path never
            // disposed the earlier service before this view existed, and it still does not.
            _ = Detach();
        }

        if (source is null)
        {
            Logger.Instance.Warn(
                "[ActorGallery] thumbnails unavailable: an actor source file could not be stated (missing or not fully qualified).");
            UpdatePresentation();
            return;
        }

        var scale = _gallery.ThumbnailScale;
        var recipe = ActorThumbnailRecipe.ActorsTabFullNative(ActorThumbnailLoader.CellPixelsForScale(scale), scale);
        var loader = new ActorThumbnailLoader(_gallery.DispatcherQueue, scale, _scheduler);
        try
        {
            loader.BeginSession(service, source, recipe, records);
        }
        catch
        {
            _retiringLoaders.Add(loader);
            _retirement = RetirePendingAsync(_retirement);
            throw;
        }

        _loader = loader;
        _source = source;
        _service = service;
        _records = records;
        _requestedScale = scale;
        _sourceRevision++;
        _recipe = recipe;
        RebuildTiles();
        UpdatePresentation();
        Logger.Instance.Info("[ActorGallery] attached source={0} identity={1} cell={2} scale={3}.",
            source.Kind, source.Digest[..12], recipe.CellPixels, recipe.DeviceScale);
    }

    /// <summary>Stops drawing for the current actor service and releases every tile.</summary>
    /// <returns>
    ///     Completes only after the loader has successfully drained. Failed attempts retain their loader and leave this
    ///     stable gate pending, so the existing deferred service disposal can complete after a later successful retry.
    /// </returns>
    internal Task Detach()
    {
        _sourceRevision++;
        var loader = _loader;
        _loader = null;
        _source = null;
        _service = null;
        _records = null;

        // The published rows belong to the detached service; the next service publishes its own after attaching.
        _published = [];
        _publishedSelection = null;
        _abandonCheck.Stop();
        ReleaseTiles();
        UpdatePresentation();
        if (loader is not null)
        {
            _retiringLoaders.Add(loader);
        }
        NotifyTileRouteChanged();
        if (loader is not null || (_retirement.IsCompleted && _retiringLoaders.Count > 0))
        {
            _retirement = RetirePendingAsync(_retirement);
        }

        return Task.WhenAll(_retiringLoaders.Select(static pending => pending.RetirementCompleted).Append(_scaleRefresh));
    }

    /// <summary>Accepts the visible gallery's scale, including Assets while the Actors gallery is unmounted.</summary>
    internal void RequestThumbnailScale(double scale)
    {
        if (_disposal is not null || _service is null || _source is null || _records is null ||
            !double.IsFinite(scale) || scale <= 0)
        {
            return;
        }
        _requestedScale = scale;
        if (!_scaleRefresh.IsCompleted || (_loader is not null && _recipe.DeviceScale == scale))
        {
            return;
        }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _scaleRefresh = completion.Task;
        _ = RefreshThumbnailScaleAsync(_sourceRevision, _service, _source, _records, completion);
    }

    /// <summary>Replaces the immutable recipe after both galleries stop using the old producer.</summary>
    private async Task RefreshThumbnailScaleAsync(long revision, NpcBrowserService service,
        ActorThumbnailSourceIdentity source, ActorRecordSources records, TaskCompletionSource completion)
    {
        try
        {
            var previous = _loader;
            _loader = null;
            if (previous is not null)
            {
                _retiringLoaders.Add(previous);
            }
            // Borrowers detach their workers before the producer waits for its route's users.
            NotifyTileRouteChanged();
            _retirement = RetirePendingAsync(_retirement);
            foreach (var tile in _tiles.Values.ToArray())
            {
                if (_disposal is not null || revision != _sourceRevision)
                {
                    break;
                }
                tile.Reset();
            }
            await _retirement;
            if (_disposal is null && revision == _sourceRevision && ReferenceEquals(service, _service))
            {
                var scale = _requestedScale;
                var recipe = ActorThumbnailRecipe.ActorsTabFullNative(ActorThumbnailLoader.CellPixelsForScale(scale), scale);
                // Every completed construction transfers to the live field or the retained cleanup set.
                var loader = new ActorThumbnailLoader(_gallery.DispatcherQueue, scale, _scheduler);
                try { loader.BeginSession(service, source, recipe, records); }
                catch
                {
                    _retiringLoaders.Add(loader);
                    _retirement = RetirePendingAsync(_retirement);
                    throw;
                }
                _loader = loader;
                _recipe = recipe;
                NotifyTileRouteChanged();
                foreach (var tile in _tiles.Values.ToArray())
                {
                    if (_disposal is not null || revision != _sourceRevision || !ReferenceEquals(loader, _loader))
                    {
                        break;
                    }
                    if (tile.IsRealized && _presentationActive && _wantsThumbnails)
                    {
                        loader.Request(tile);
                    }
                }
            }
            completion.TrySetResult();
            if (_disposal is null && _loader is not null && _recipe.DeviceScale != _requestedScale)
            {
                RequestThumbnailScale(_requestedScale);
            }
        }
        catch (Exception error)
        {
            completion.TrySetResult();
            try { Logger.Instance.Error("[ActorGallery] thumbnail scale refresh failed: {0}", error); }
            catch (Exception reportingFailure) { System.Diagnostics.Debug.WriteLine(reportingFailure); }
        }
    }

    /// <summary>Observes the Shared gallery's actual rasterization changes.</summary>
    private void OnThumbnailScaleChanged(object? sender, EventArgs args) => RequestThumbnailScale(_gallery.ThumbnailScale);

    /// <summary>Publishes route authority without letting a presentation observer lose retained cleanup.</summary>
    private void NotifyTileRouteChanged()
    {
        try { TileRouteChanged?.Invoke(this, EventArgs.Empty); }
        catch (Exception error)
        {
            try { Logger.Instance.Error("[ActorGallery] tile route observer failed: {0}", error); }
            catch (Exception reportingFailure) { System.Diagnostics.Debug.WriteLine(reportingFailure); }
        }
    }

    /// <summary>Shows the rows the list now shows, reusing every tile already made for a row.</summary>
    /// <param name="visible">The filtered rows, in the list's order.</param>
    /// <param name="selected">The row the list restored as its selection, or null.</param>
    internal void Publish(IReadOnlyList<NpcListItem> visible, NpcListItem? selected)
    {
        ArgumentNullException.ThrowIfNull(visible);
        if (_disposal is not null)
        {
            return;
        }

        _published = visible;
        _publishedSelection = selected;
        if (_source is null)
        {
            // No tile is made without a stated source; the gallery is hidden and empty until one is attached.
            return;
        }

        if (_tiles.Count > 0 && _tilesShowEditorId != NpcListItem.ShowEditorId)
        {
            // A tile's name is fixed when it is made; new tiles keep their artwork through Shared's session cache.
            ReleaseTiles();
        }

        _tilesShowEditorId = NpcListItem.ShowEditorId;
        var tiles = new ActorGalleryItem[visible.Count];
        for (var index = 0; index < tiles.Length; index++)
        {
            tiles[index] = TileFor(visible[index]);
        }

        _synchronizing = true;
        try
        {
            if (!_items.SequenceEqual(tiles))
            {
                _items.ReplaceAll(tiles);
            }

            _gallery.ItemsView.SelectedItem = SelectedTile(selected);
        }
        finally
        {
            _synchronizing = false;
        }

        // A filter that hides the tile being drawn stops it now; tiles it keeps are realized again by the next layout
        // passes, which the settle check waits for.
        var shown = new HashSet<NpcListItem>(visible, ReferenceEqualityComparer.Instance);
        Abandon(request => !shown.Contains(request.Actor));
        ScheduleAbandonCheck(restart: true);
    }

    /// <summary>Selects the tile of the list's selected row, and reveals it when the gallery is shown.</summary>
    /// <param name="actor">The row NpcListView selected, or null.</param>
    /// <param name="scrollIntoView">Whether a shown gallery scrolls to the tile.</param>
    internal void ShowSelection(NpcListItem? actor, bool scrollIntoView)
    {
        if (_disposal is not null)
        {
            return;
        }

        var tile = SelectedTile(actor);
        if (!ReferenceEquals(_gallery.ItemsView.SelectedItem, tile))
        {
            _synchronizing = true;
            try
            {
                _gallery.ItemsView.SelectedItem = tile;
            }
            finally
            {
                _synchronizing = false;
            }
        }

        if (scrollIntoView && tile is not null && _gallery.Visibility == Visibility.Visible)
        {
            // Deferred past layout, as the list's own ScrollIntoView is (a synchronous scroll right after a source change
            // measures every intervening item).
            _gallery.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            {
                if (_disposal is null && IsCurrent(tile))
                {
                    _gallery.ItemsView.ScrollIntoView(tile);
                }
            });
        }
    }

    /// <summary>Applies the toggle: the gallery replaces the list in place when an actor service is attached.</summary>
    /// <param name="wants">Whether the user asked for thumbnails.</param>
    /// <param name="selected">The list's selected row, revealed in the gallery.</param>
    internal void SetWantsThumbnails(bool wants, NpcListItem? selected)
    {
        if (_disposal is not null)
        {
            return;
        }

        _wantsThumbnails = wants;
        UpdatePresentation();
        if (_gallery.Visibility == Visibility.Visible)
        {
            RequestThumbnailScale(_gallery.ThumbnailScale);
            ShowSelection(selected, true);
        }
    }

    /// <summary>Pauses tiles while the Actors sub-tab is not the selected one.</summary>
    /// <param name="active">Whether the Actors sub-tab is selected.</param>
    internal void SetPresentationActive(bool active)
    {
        _presentationActive = active;
        if (_disposal is null)
        {
            UpdatePresentation();
            if (active && _wantsThumbnails)
            {
                RequestThumbnailScale(_gallery.ThumbnailScale);
            }
        }
    }

    /// <summary>Detaches, waits for the loader to drain, then retires Shared's view, as the asset browser does.</summary>
    /// <returns>The active attempt; a settled failed drain may be retried without discarding its retained loader.</returns>
    public ValueTask DisposeAsync()
    {
        if (_disposal is null || _disposal.IsFaulted || _disposal.IsCanceled)
        {
            _disposal = DisposeCoreAsync();
        }
        return new ValueTask(_disposal);
    }

    /// <summary>Releases events and tiles at once and the native view only after the loader has drained.</summary>
    /// <returns>Completion of the disposal.</returns>
    private async Task DisposeCoreAsync()
    {
        _language.Changed -= OnLanguageChanged;
        _gallery.ThumbnailRequested -= OnThumbnailRequested;
        _gallery.ThumbnailScaleChanged -= OnThumbnailScaleChanged;
        _gallery.ItemsView.SelectionChanged -= OnGallerySelectionChanged;
        _abandonCheck.Stop();
        _abandonCheck.Tick -= OnAbandonCheck;
        var retirement = Detach();
        _pause?.Dispose();
        _pause = null;
        // Report a failed attempt instead of waiting forever on the success gate that retains the source.
        await _retirement;
        await retirement;
        _gallery.Dispose();
    }

    /// <summary>Retries retained loaders after the previous attempt settles, preserving every reference until success.</summary>
    private async Task RetirePendingAsync(Task previous)
    {
        try
        {
            await previous;
        }
        catch (Exception exception)
        {
            Logger.Instance.Warn("[ActorGallery] retrying retained tile cleanup after: {0}", exception.Message);
        }

        foreach (var loader in _retiringLoaders.ToArray())
        {
            await RetireAsync(loader);
            _retiringLoaders.Remove(loader);
        }
    }

    /// <summary>Cancels and drains one loader, reporting a failed drain and keeping it observable as a fault.</summary>
    /// <param name="loader">The detached loader.</param>
    /// <returns>Completion of the drain.</returns>
    private async Task RetireAsync(ActorThumbnailLoader loader)
    {
        try
        {
            await loader.DisposeAsync();
        }
        catch (Exception exception)
        {
            Logger.Instance.Error(
                "[ActorGallery] the tile loader failed to drain; its actor service is retained: {0}", exception);
            throw;
        }

        Logger.Instance.Info("[ActorGallery] tile loader retired; preemptions={0} abandonments={1}.",
            _scheduler.Preemptions, _scheduler.Abandonments);
    }

    /// <summary>Makes, or reuses, the tile of one row under the current source.</summary>
    /// <param name="actor">The row.</param>
    /// <returns>The row's tile.</returns>
    private ActorGalleryItem TileFor(NpcListItem actor)
    {
        if (!_tiles.TryGetValue(actor, out var tile))
        {
            tile = new ActorGalleryItem(actor, _language, _raceNames.Resolve, _checksChanged);
            _tiles.Add(actor, tile);
        }

        return tile;
    }

    /// <summary>The current tile of a row, or null.</summary>
    /// <param name="actor">The row, or null.</param>
    /// <returns>The tile, or null.</returns>
    private ActorGalleryItem? SelectedTile(NpcListItem? actor)
    {
        return actor is not null && _tiles.TryGetValue(actor, out var tile) ? tile : null;
    }

    /// <summary>Whether a tile from a gallery event is the one this source made for its row.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>True only for the current tile of the row.</returns>
    private bool IsCurrent(ActorGalleryItem tile)
    {
        return _tiles.TryGetValue(tile.Actor, out var current) && ReferenceEquals(current, tile);
    }

    /// <summary>Re-makes every tile under the current source and recipe from the last published rows.</summary>
    private void RebuildTiles()
    {
        ReleaseTiles();
        Publish(_published, _publishedSelection);
    }

    /// <summary>Detaches every tile, filtered ones included, without touching the rows' batch selection.</summary>
    private void ReleaseTiles()
    {
        _synchronizing = true;
        try
        {
            _items.ReplaceAll(Array.Empty<ActorGalleryItem>());
            foreach (var tile in _tiles.Values)
            {
                tile.Dispose();
            }

            _tiles.Clear();
        }
        finally
        {
            _synchronizing = false;
        }
    }

    /// <summary>Shows the gallery or the list, mirrors the toggle, and pauses tiles whenever the gallery cannot be seen.</summary>
    private void UpdatePresentation()
    {
        var shown = _wantsThumbnails && CanShow;
        _gallery.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        _list.Visibility = shown ? Visibility.Collapsed : Visibility.Visible;
        _toggle.IsChecked = shown;
        if (shown && _presentationActive)
        {
            _pause?.Dispose();
            _pause = null;
        }
        else
        {
            _pause ??= _scheduler.Pause();
        }
    }

    /// <summary>
    ///     Stops the tiles waiting or composing whose requests the predicate rejects, and frees the request slots of those no
    ///     longer realized, so each is asked for again the moment it is realized again. The abandoned worker's later
    ///     EndRequest can at most clear a newer claim, which only permits one duplicate request.
    /// </summary>
    /// <param name="isUnwanted">Evaluated on the UI thread under the scheduler's lock; reads only this controller's tiles.</param>
    private void Abandon(Func<ActorThumbnailRequest, bool> isUnwanted)
    {
        if (_loader is not { } loader)
        {
            return;
        }

        foreach (var request in loader.AbandonWhere(isUnwanted))
        {
            if (_tiles.TryGetValue(request.Actor, out var tile) && !tile.IsRealized)
            {
                tile.Reset();
            }
        }
    }

    /// <summary>Whether a request's tile is gone or no longer realized; read on the UI thread, where realization changes.</summary>
    /// <param name="request">A waiting or running request.</param>
    /// <returns>True when nothing shows the tile now.</returns>
    private bool IsNotRealized(ActorThumbnailRequest request)
    {
        return !_tiles.TryGetValue(request.Actor, out var tile) || !tile.IsRealized;
    }

    /// <summary>Schedules the scrolled-away check <see cref="AbandonSettleDelay" /> from now or from an earlier request.</summary>
    /// <param name="restart">
    ///     True after a list change, which must wait for the relayout that follows its reset; false for a realization,
    ///     which joins a check already pending so continuous scrolling is still checked every interval.
    /// </param>
    private void ScheduleAbandonCheck(bool restart)
    {
        if (restart)
        {
            _abandonCheck.Stop();
        }

        if (!_abandonCheck.IsRunning)
        {
            _abandonCheck.Start();
        }
    }

    /// <summary>Abandons the waiting or running tiles that scrolled away, once the view has settled.</summary>
    /// <param name="sender">The settle timer.</param>
    /// <param name="args">Unused.</param>
    private void OnAbandonCheck(DispatcherQueueTimer sender, object args)
    {
        if (_disposal is null)
        {
            Abandon(IsNotRealized);
        }
    }

    /// <summary>Forwards a realized current tile to the loader and restarts the scrolled-away check.</summary>
    /// <param name="sender">The gallery.</param>
    /// <param name="tile">The realized tile.</param>
    private void OnThumbnailRequested(object? sender, ThumbnailTile tile)
    {
        if (_disposal is not null || _loader is not { } loader)
        {
            return;
        }

        if (tile is ActorGalleryItem item && IsCurrent(item))
        {
            loader.Request(item);
        }

        ScheduleAbandonCheck(restart: false);
    }

    /// <summary>Selects the row of a tile the user selected, which loads the 3D view through the list.</summary>
    /// <param name="sender">The gallery's item view.</param>
    /// <param name="args">The selection change.</param>
    private void OnGallerySelectionChanged(object sender, SelectionChangedEventArgs args)
    {
        if (_synchronizing || _disposal is not null ||
            _gallery.ItemsView.SelectedItem is not ActorGalleryItem tile || !IsCurrent(tile))
        {
            return;
        }

        _selectActor(tile.Actor);
    }

    /// <summary>Refreshes every tile's text in place after a live language change.</summary>
    /// <param name="sender">The display language.</param>
    /// <param name="args">Unused.</param>
    private void OnLanguageChanged(object? sender, EventArgs args)
    {
        RefreshText();
    }

    /// <summary>Refreshes existing captions when display language or the current source's race names become available.</summary>
    internal void RefreshText()
    {
        if (_disposal is not null)
        {
            return;
        }

        foreach (var tile in _tiles.Values)
        {
            tile.Refresh(_language);
        }
    }
}

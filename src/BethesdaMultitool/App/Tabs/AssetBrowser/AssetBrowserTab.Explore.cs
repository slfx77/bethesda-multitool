using System.Diagnostics;
using System.Runtime.ExceptionServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Worlds;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Worlds;

namespace BethesdaMultitool;

/// <summary>
///     Shares the workspace source while retaining the existing asset previews, and asks Explore to show the Map Viewer
///     for a file's map (Open in Map Viewer, <see cref="AssetMapCommand" />). It also opens a Daggerfall quest page's
///     place and movie links that Explore relays here, from either pane's page, and shows the way back (Back to quest,
///     <see cref="QuestReturnRequested" />); the page itself is <see cref="DaggerfallQuestPageHost" />.
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>
    ///     How many times a reveal looks for its tree row's container: as often as the record tree's reveal looks
    ///     (RecordTreeReveal.BringIntoViewAttempts).
    /// </summary>
    private const int RevealRowAttempts = 3;

    /// <summary>The wait between two looks for the revealed row's container, for the tree's layout pass.</summary>
    private const int RevealRowRetryMs = 100;

    private readonly AssetMapCommand _mapCommand;
    private BrowserSnapshot? _sourceSnapshot;
    private BrowserLease? _sourceLease;
    private AssetTreeSelection? _selection;
    private bool _mapsShown;
    private bool _assetsPresentationActive;
    private bool _assetsPresentationReady;
    private bool _preparingAssetsPresentation;
    private Exception? _assetsPresentationFailure;
    private CancellationTokenSource? _assetsPreparationCancellation;
    private Task<bool>? _assetsPreparationWork;
    private Task _assetsActivationWork = Task.CompletedTask;
    private DaggerfallQuestPageHost? _questPreview;

    /// <summary>
    ///     Asks the workspace to show the Map Viewer, which was already told what to open; Explore rechecks the request's
    ///     source before it navigates.
    /// </summary>
    internal event Action<AssetMapViewRequest>? MapViewRequested;

    /// <summary>
    ///     Asks Explore to return to the quest page a place or movie link left (the Back to quest button, or Alt+Left
    ///     while it shows); Explore takes the way back only for the current opening.
    /// </summary>
    internal event EventHandler? QuestReturnRequested;

    /// <summary>Reports a deferred Assets preparation failure through the workspace's existing status surface.</summary>
    internal event Action<Exception>? AssetsPresentationFailed;

    /// <summary>Shows one of the two retained surfaces without moving controls or acquiring a source owner.</summary>
    /// <param name="maps">True to show classic maps; false to show assets.</param>
    internal void ShowWorkspaceMaps(bool maps)
    {
        _mapsShown = maps;
        AssetColumns.Visibility = maps || _assetsPresentationFailure is not null
            ? Visibility.Collapsed : Visibility.Visible;
        UpdateMapSurfaces();
    }

    /// <summary>
    ///     Prepares the tree and gallery only for the effective Assets variant. Hidden Assets keeps its source and
    ///     deferred check owner; Maps activation never enters this path. A failed presentation stays hidden until reload.
    /// </summary>
    /// <param name="active">Whether the successfully presented Explore destination is Assets.</param>
    /// <returns>A deferred presentation failure for the workspace's existing error status, otherwise null.</returns>
    internal Exception? SetAssetsPresentationActive(bool active)
    {
        _assetsPresentationActive = active;
        if (!active)
        {
            // Leaving the Assets pane (another Explore page, Maps, or Explore's own teardown) stops a playing sprite
            // and releases its canvas; the frame on screen stays.
            ReleaseSpritePlayback();
            return null;
        }
        try
        {
            if (_selection is { IsPrepared: false } && _sourceSnapshot is { } snapshot)
            {
                if (_assetsActivationWork.IsCompleted)
                {
                    _assetsActivationWork = ActivateAssetsPresentationAsync(snapshot, _sourceGeneration);
                }
                return null;
            }
            EnsureAssetsPresentation();
            GalleryThumbnailScaleChanged(AssetGalleryView, EventArgs.Empty);
            return null;
        }
        catch (OperationCanceledException) when (_disposed || _sourceClosing ||
            _sourceSnapshot?.CancellationToken.IsCancellationRequested == true)
        {
            return null;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            return failure;
        }
    }

    /// <summary>Observes a navigation-triggered preparation, including its eventual status callback.</summary>
    private async Task ActivateAssetsPresentationAsync(BrowserSnapshot snapshot, int generation)
    {
        // Publish the tracked activation before any native callback can begin source retirement.
        await Task.Yield();
        try
        {
            RequireAssetPresentationSource(snapshot, generation);
            if (await EnsureAssetsPresentationAsync())
            {
                GalleryThumbnailScaleChanged(AssetGalleryView, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException)
        {
            // Source close or replacement revokes this demand; it cannot report against the next opening.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed && !_sourceClosing && _assetsPresentationActive && generation == _sourceGeneration &&
                ReferenceEquals(snapshot, _sourceSnapshot) && !snapshot.CancellationToken.IsCancellationRequested)
            {
                AssetColumns.Visibility = Visibility.Collapsed;
                AssetsPresentationFailed?.Invoke(failure);
            }
        }
    }

    /// <summary>Awaits the source-owned tree off the UI thread before any native projection or export index reads it.</summary>
    private Task<bool> EnsureAssetsPresentationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_disposed || _sourceClosing || _session is not { } session || _sourceSnapshot is not { } snapshot)
        {
            return Task.FromResult(false);
        }
        if (_assetsPreparationWork is { IsCompleted: false } pending)
        {
            return pending.WaitAsync(cancellationToken);
        }
        _assetsPreparationCancellation?.Dispose();
        _assetsPreparationCancellation = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken,
            cancellationToken);
        _assetsPreparationWork = PrepareAssetsPresentationAsync(session, snapshot, _sourceGeneration,
            _assetsPreparationCancellation.Token);
        return _assetsPreparationWork;
    }

    /// <summary>Checks attachment identity after the wait; leaving Assets never projects hidden controls.</summary>
    private async Task<bool> PrepareAssetsPresentationAsync(AssetBrowseSession session, BrowserSnapshot snapshot,
        int generation, CancellationToken cancellationToken)
    {
        await Task.Yield();
        await session.EnsureTreeAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        RequireAssetPresentationSource(snapshot, generation);
        if (!_assetsPresentationActive || _selection is not { } selection) return false;
        if (!selection.IsPrepared)
        {
            await Task.Run(selection.PrepareIndex, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            RequireAssetPresentationSource(snapshot, generation);
        }
        return _assetsPresentationActive && EnsureAssetsPresentation();
    }

    /// <summary>
    ///     Projects an already built tree into native asset controls exactly once, on the UI thread. Direct classic
    ///     quest reveals can call this synchronously because their sources already own a tree.
    /// </summary>
    /// <returns>Whether this source has a complete presentation; false while absent, retiring, or already preparing.</returns>
    /// <exception cref="OperationCanceledException">The opening retired during a native projection callback.</exception>
    /// <exception cref="Exception">Projection failed; the same failure is retained until the opening is replaced.</exception>
    private bool EnsureAssetsPresentation()
    {
        if (_disposed || _sourceClosing || _selection is not { } selection ||
            _sourceSnapshot is not { } snapshot || _session is not { } session ||
            !ReferenceEquals(selection.Snapshot, snapshot) || !ReferenceEquals(selection.Session, session) ||
            !session.IsTreePrepared)
        {
            return false;
        }
        if (_assetsPresentationFailure is { } failure)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
        if (_assetsPresentationReady)
        {
            return true;
        }
        if (_preparingAssetsPresentation)
        {
            return false;
        }
        var generation = _sourceGeneration;
        var timer = Stopwatch.StartNew();
        _preparingAssetsPresentation = true;
        try
        {
            RequireAssetPresentationSource(snapshot, generation);
            selection.Prepare();
            RequireAssetPresentationSource(snapshot, generation);
            AttachGallerySource();
            RequireAssetPresentationSource(snapshot, generation);
            ShowTree(session);
            RequireAssetPresentationSource(snapshot, generation);
            var folder = session.InitialGalleryFolder;
            ShowGallery(folder);
            if (folder.Parent is not null)
                SelectVisibleTreeNode(folder);
            RequireAssetPresentationSource(snapshot, generation);
            _assetsPresentationReady = true;
            AssetColumns.Visibility = _mapsShown ? Visibility.Collapsed : Visibility.Visible;
            Logger.Instance.Info("[AssetBrowser] Assets presentation prepared: {0:N0} file(s), {1:F1} ms.",
                _selection!.FileCount, timer.Elapsed.TotalMilliseconds);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            if (generation == _sourceGeneration && ReferenceEquals(snapshot, _sourceSnapshot) &&
                !_sourceClosing && !snapshot.CancellationToken.IsCancellationRequested)
            {
                // A partial actor/gallery projection may own work. Retain it for normal CloseSourceAsync retirement;
                // rebuilding it here could duplicate owners. Only the Assets columns are hidden, never the Maps slots.
                _assetsPresentationFailure = exception;
                AssetColumns.Visibility = Visibility.Collapsed;
                Logger.Instance.Warn("[AssetBrowser] Assets presentation failed: {0}", exception.Message);
            }
            throw;
        }
        finally
        {
            _preparingAssetsPresentation = false;
        }
    }

    /// <summary>Rejects a source retired by a synchronous native-control callback before the next projection step.</summary>
    /// <param name="snapshot">The borrowed opening being projected.</param>
    /// <param name="generation">Its control attachment generation.</param>
    /// <exception cref="OperationCanceledException">The opening is no longer current.</exception>
    private void RequireAssetPresentationSource(BrowserSnapshot snapshot, int generation)
    {
        snapshot.CancellationToken.ThrowIfCancellationRequested();
        if (_disposed || _sourceClosing || generation != _sourceGeneration ||
            !ReferenceEquals(snapshot, _sourceSnapshot))
            throw new OperationCanceledException("The asset presentation was superseded.");
    }

    /// <summary>
    ///     Says whether Explore routes Maps to this pane (a classic or asset-only source, <c>ExploreViewPolicy.UsesClassicMaps</c>);
    ///     only then do files get an Open in Map Viewer target. A change re-resolves the previewed file.
    /// </summary>
    /// <param name="owned">Whether the Maps route shows this pane's Maps variant.</param>
    internal void SetMapsRouteOwned(bool owned)
    {
        if (_mapCommand.SetMapsRouteOwned(owned))
        {
            RefreshMapTarget();
        }
    }

    /// <summary>Raises the map view request for a file the command opened in the Map Viewer.</summary>
    /// <param name="request">The request.</param>
    private void RaiseMapViewRequested(AssetMapViewRequest request)
    {
        MapViewRequested?.Invoke(request);
    }

    /// <summary>Re-resolves the previewed file when the Maps viewer's catalog arrives (its own load or the background one).</summary>
    /// <param name="sender">The Maps world viewer.</param>
    /// <param name="args">Unused.</param>
    private void WorldMaps_CatalogChanged(object? sender, EventArgs args)
    {
        RefreshMapTarget();
    }

    /// <summary>Borrows the window's graphics for the Maps world viewer's 3D scenes (slice S5).</summary>
    /// <param name="graphics">Window-owned graphics, kept until <see cref="WindowResourcesRetired" /> is true.</param>
    internal void EnableWorldScenes(Direct3D12Graphics graphics)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _worldMaps.EnableScenes(graphics);
    }

    /// <summary>Runs the Maps world viewer only while Explore presents the Maps surface.</summary>
    /// <param name="active">Whether the Assets pane's Maps variant is the presented Explore surface.</param>
    internal void SetWorldPresentationActive(bool active)
    {
        _worldMaps.SetPresentationActive(active);
    }

    /// <summary>
    ///     Shows the Maps surface the attached source uses: the world viewer when its game has a registered world
    ///     adapter (slice S5; Arena today), else the classic 2D map pane, and neither while Assets is shown.
    /// </summary>
    private void UpdateMapSurfaces()
    {
        var world = _worldMaps.IsActive;
        WorkspaceMapPane.Visibility = _mapsShown && !world ? Visibility.Visible : Visibility.Collapsed;
        WorldViewerSlot.Visibility = _mapsShown && world ? Visibility.Visible : Visibility.Collapsed;
        _worldMaps.SetShown(_mapsShown && world);
    }

    /// <summary>Attaches the workspace's leased source without transferring filesystem ownership.</summary>
    /// <param name="snapshot">The exact Explore-owned source to retain.</param>
    /// <param name="cancellationToken">The opening demand; cancellation revokes its UI wait without abandoning tree ownership.</param>
    /// <returns>Completion after the prior audio input is retired and this source is attached.</returns>
    internal async Task AttachWorkspaceSourceAsync(BrowserSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot.Source is not BethesdaBrowseSource source)
            throw new ArgumentException("The workspace source is not a Bethesda filesystem.", nameof(snapshot));
        var lease = snapshot.AcquireLease();
        try
        {
            var closing = CloseSourceAsync();
            var generation = _sourceGeneration;
            await closing;
            cancellationToken.ThrowIfCancellationRequested();
            if (_disposed || generation != _sourceGeneration)
            {
                throw new OperationCanceledException("The source attachment was superseded.");
            }
            _sourceSnapshot = snapshot;
            _sourceLease = lease;
            _session = source.Session;
            // With a source open the idle Maps line asks for a map file; with none it asks for a source.
            RuntimeLocalization.SetText(MapViewerPlaceholder, MapViewerPromptKey);
            // Maps shows this source in the world viewer when its game has a world adapter (slice S5); the Assets
            // preview resolves its files' Open in Map Viewer targets against it (nothing is previewed yet).
            _worldMaps.Attach(_session);
            UpdateMapSurfaces();
            _selection = new AssetTreeSelection(snapshot, deferPreparation: true);
            _selection.SelectionChanged += _extraction.ExtractionChecksChanged;
            _selection.SelectionChanged += SelectionChecksCounted;
            CreateGalleryLoader(_session, snapshot);
            AssetColumns.Visibility = _mapsShown ? Visibility.Collapsed : Visibility.Visible;
            // Only visible Assets asks for the tree. Data/Maps retains its mounted source without enumeration,
            // export-check indices or native tree/gallery projection.
            if (_assetsPresentationActive)
            {
                await EnsureAssetsPresentationAsync(cancellationToken);
            }
        }
        catch
        {
            if (ReferenceEquals(_sourceLease, lease))
            {
                await CloseSourceAsync();
            }
            else
            {
                await lease.DisposeAsync();
            }
            throw;
        }
    }

    /// <summary>Keeps an obsolete source alive until a canceled decoder has actually returned.</summary>
    private async Task RunPreviewAsync<T>(LatestOnlyJob job, Func<CancellationToken, T> work,
        Action<T> apply, Action<T>? discard = null)
    {
        var snapshot = _sourceSnapshot;
        await using var lease = snapshot?.AcquireLease();
        try
        {
            await job.RunAsync(work, result =>
            {
                if (snapshot is null || ReferenceEquals(snapshot, _sourceSnapshot) &&
                    !snapshot.CancellationToken.IsCancellationRequested)
                    apply(result);
                else discard?.Invoke(result);
            }, discard);
        }
        catch (Exception exception)
        {
            if (!_disposed && (snapshot is null || ReferenceEquals(snapshot, _sourceSnapshot)))
                Logger.Instance.Warn("[AssetBrowser] Preview failed: {0}", exception.Message);
        }
    }

    /// <summary>
    ///     Whether a quest page's place links can open here now: Explore routes Maps to this pane and the Maps viewer
    ///     shows the source's world.
    /// </summary>
    internal bool CanOpenQuestMaps => _mapCommand.MapsRouteOwned && _worldMaps.Source is not null;

    internal bool OpenPspPlacement(BrowserSnapshot snapshot, OblivionPspMapPlacement placement) =>
        !_disposed && !_sourceClosing && ReferenceEquals(snapshot, _sourceSnapshot) &&
        !snapshot.CancellationToken.IsCancellationRequested && _mapCommand.MapsRouteOwned &&
        _worldMaps.Source?.Profile.Game == BethesdaGame.OblivionPsp &&
        _worldMaps.OpenEntry(placement.EntryId, WorldViewerMode.Map2D, placement.ElementId);

    /// <summary>
    ///     Gives the preview pane its Daggerfall quest page (a .QBN or .QRC leaf,
    ///     <see cref="AssetPreviewSurface.Quest" />), prepared through Explore's quest preview service and relaying its
    ///     place and movie links to Explore; once.
    /// </summary>
    /// <param name="previews">Explore's preview services.</param>
    /// <param name="relay">Explore's relay.</param>
    internal void ConfigureQuestPages(DaggerfallQuestPreviewOwner previews,
        Func<DaggerfallQuestRelayRequest, DaggerfallQuestRelayOutcome> relay)
    {
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(relay);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_questPreview is not null)
        {
            throw new InvalidOperationException("The Assets pane's quest page is already configured.");
        }

        _questPreview = new DaggerfallQuestPageHost(DaggerfallQuestPageHostKind.Assets, QuestPreviewSlot, previews,
            new DaggerfallQuestPageNavigation(() => _sourceSnapshot, relay, null));
    }

    /// <summary>
    ///     A quest page's place link: tells the Maps viewer to open the place's entry (an explicit request, applied
    ///     when Maps shows; a dungeon's scene falls back to its map), for a page of this pane's current opening only.
    /// </summary>
    /// <param name="request">The followed link and the page it came from.</param>
    /// <returns>Opened, Stale, or Unavailable with the reason.</returns>
    internal DaggerfallQuestRelayOutcome OpenQuestMap(DaggerfallQuestRelayRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsCurrentQuestRelay(request))
        {
            return DaggerfallQuestRelayOutcome.Stale;
        }

        var route = DaggerfallQuestLinkRouting.ResolveMap(request.Target, _mapCommand.MapsRouteOwned,
            _worldMaps.Source, _worldMaps.Catalog);
        if (route.EntryId is not { } entryId)
        {
            return DaggerfallQuestRelayOutcome.Unavailable(route.Message ?? DaggerfallQuestPageStatus.LinkNoWorld());
        }

        var mode = route.View == WorldCapabilities.Scene3D ? WorldViewerMode.Scene3D : WorldViewerMode.Map2D;
        return _worldMaps.OpenEntry(entryId, mode)
            ? DaggerfallQuestRelayOutcome.Opened
            : DaggerfallQuestRelayOutcome.Unavailable(DaggerfallQuestPageStatus.LinkNoWorld());
    }

    /// <summary>
    ///     A quest page's movie link: selects the exact file beside the quest in this opening's tree and previews it
    ///     here (the existing native movie preview), for a page of this pane's current opening only.
    /// </summary>
    /// <param name="request">The followed link and the page it came from.</param>
    /// <returns>Opened, Stale, or Unavailable with the reason.</returns>
    internal DaggerfallQuestRelayOutcome RevealQuestAsset(DaggerfallQuestRelayRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!IsCurrentQuestRelay(request) || _sourceSnapshot is not { } snapshot)
        {
            return DaggerfallQuestRelayOutcome.Stale;
        }

        try
        {
            if (!EnsureAssetsPresentation())
            {
                return !IsCurrentQuestRelay(request) ? DaggerfallQuestRelayOutcome.Stale
                    : DaggerfallQuestRelayOutcome.Unavailable(
                        DaggerfallQuestPageStatus.LinkAssetMissing(request.Target.FileName ?? string.Empty));
            }
        }
        catch (Exception preparationFailure) when (preparationFailure is not OutOfMemoryException)
        {
            return !IsCurrentQuestRelay(request) ? DaggerfallQuestRelayOutcome.Stale
                : DaggerfallQuestRelayOutcome.Unavailable(
                    Slfx77.Multitool.Core.Documents.DocumentText.Raw(ShownMessage(preparationFailure.Message)));
        }

        if (!IsCurrentQuestRelay(request) || CurrentAssetSelection is not { } selection)
        {
            return DaggerfallQuestRelayOutcome.Stale;
        }
        if (DaggerfallQuestLinkRouting.ResolveAsset(selection, snapshot, request.Return.SelectedPath,
                request.Target) is not { } node)
        {
            return DaggerfallQuestRelayOutcome.Unavailable(
                DaggerfallQuestPageStatus.LinkAssetMissing(request.Target.FileName ?? string.Empty));
        }

        if (RevealNode(node)) return DaggerfallQuestRelayOutcome.Opened;
        return !IsCurrentQuestRelay(request) ? DaggerfallQuestRelayOutcome.Stale
            : DaggerfallQuestRelayOutcome.Unavailable(_assetsPresentationFailure is { } failure
                ? Slfx77.Multitool.Core.Documents.DocumentText.Raw(ShownMessage(failure.Message))
                : DaggerfallQuestPageStatus.LinkAssetMissing(request.Target.FileName ?? string.Empty));
    }

    /// <summary>
    ///     Back to an Assets quest page: selects its leaf again and restores its scroll position, exactly when the page
    ///     was only hidden, best effort after a rebuild. Nothing happens for another opening's page.
    /// </summary>
    /// <param name="context">The way back Explore took.</param>
    internal void RestoreQuestPreview(DaggerfallQuestReturnContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_disposed || _sourceClosing || _questPreview is not { } host || _session is not { } session ||
            !context.IsValidFor(_sourceSnapshot) ||
            DaggerfallQuestAssetLocator.FindLeaf(session.Root, context.SelectedPath) is not { } leaf ||
            !IsCurrentAssetNode(leaf))
        {
            return;
        }

        host.RequestAnchor(leaf, context.State.Anchor);
        RevealNode(leaf);
    }

    /// <summary>Shows the Back to quest button, named for the quest a relayed link left.</summary>
    /// <param name="questName">The quest's name.</param>
    internal void ShowQuestReturn(string questName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questName);
        if (_disposed)
        {
            return;
        }

        RuntimeLocalization.Set(QuestReturnButton, ContentControl.ContentProperty, "Assets_QuestReturnNamed",
            questName);
        RuntimeLocalization.Set(QuestReturnButton, AutomationProperties.NameProperty, "Assets_QuestReturnNamedName",
            questName);
        QuestReturnButton.Visibility = Visibility.Visible;
    }

    /// <summary>Hides the Back to quest button (taken, replaced, or the source closed).</summary>
    internal void HideQuestReturn()
    {
        QuestReturnButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>Whether a relay belongs to this pane's current, live opening.</summary>
    /// <param name="request">The relay.</param>
    /// <returns>Whether it may act.</returns>
    private bool IsCurrentQuestRelay(DaggerfallQuestRelayRequest request) =>
        !_disposed && !_sourceClosing && request.Return.IsValidFor(_sourceSnapshot);

    /// <summary>
    ///     Selects and previews a current node as a click would: its folder in the gallery with a file's tile selected
    ///     and brought into view (<see cref="RevealGalleryTile" />), the node in the tree (its ancestors expanded) when
    ///     the type filter shows it, its row brought into view once the tree has laid it out
    ///     (<see cref="BringTreeRowIntoViewAsync" />), and its preview unless it is already previewed (then only its
    ///     quest page is shown again, <see cref="ShowQuestAgain" />). A followed speech link, a quest page's asset
    ///     link, Back to quest, Up one level and Back out of a container all come here.
    /// </summary>
    /// <param name="node">A node of the current opening's tree.</param>
    /// <returns>Whether the current file was revealed after its presentation became ready.</returns>
    private bool RevealNode(AssetNode node)
    {
        try
        {
            if (!EnsureAssetsPresentation() || !IsCurrentAssetNode(node))
            {
                return false;
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // The caller reports an unavailable quest link; no selection is queued against a partial/retired source.
            return false;
        }
        ShowGallery(node);
        RevealGalleryTile(node);
        SelectVisibleTreeNode(node);

        if (ReferenceEquals(node, _previewNode))
        {
            ShowQuestAgain(node);
            return true;
        }

        ShowLevel2D(node);
        ShowPreview(node);
        return true;
    }

    /// <summary>Looks up an exact record path or pack model address without changing the selection.</summary>
    internal async Task<AssetNode?> ResolveRecordAssetAsync(BrowserSnapshot snapshot, string path, CancellationToken token,
        bool isModelAddress = false)
    {
        if (_disposed || _sourceClosing || _selection is not { } selection ||
            !ReferenceEquals(snapshot, _sourceSnapshot) || snapshot.CancellationToken.IsCancellationRequested) return null;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, snapshot.CancellationToken);
        await using var lease = snapshot.AcquireLease();
        await selection.Session.EnsureTreeAsync(cancellation.Token);
        var node = await Task.Run(() => selection.ResolveRecordAsset(snapshot, path, isModelAddress), cancellation.Token);
        cancellation.Token.ThrowIfCancellationRequested();
        return !_sourceClosing && !_disposed && ReferenceEquals(snapshot, _sourceSnapshot) ? node : null;
    }

    /// <summary>Opens the matching asset in its current source and uses its ordinary preview, selection and gallery.</summary>
    internal async Task<bool> RevealRecordAssetAsync(BrowserSnapshot snapshot, string virtualPath, Action activate,
        CancellationToken cancellationToken = default, bool isModelAddress = false)
    {
        try
        {
            var node = await ResolveRecordAssetAsync(snapshot, virtualPath, cancellationToken, isModelAddress);
            if (node is null) return false;
            activate();
            if (!await EnsureAssetsPresentationAsync(cancellationToken) || !ReferenceEquals(snapshot, _sourceSnapshot)) return false;
            if (!_kindFilter.Admits(node)) _assetTypes.SetSelected(AssetKindLabels.FilterId(node.Kind), true);
            var query = AssetGalleryFilter.Query;
            if (!string.IsNullOrWhiteSpace(query) && !node.Name.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !node.VirtualPath.Contains(query, StringComparison.OrdinalIgnoreCase))
                AssetGalleryFilter.Query = string.Empty;
            _extraction.BrowsedAsset = node;
            if (_extraction.IsOpen || PreviewPanel.IsCollapsed) _extraction.SetExtractionPage(false, false);
            return RevealNode(node);
        }
        catch (OperationCanceledException) when (snapshot.CancellationToken.IsCancellationRequested || cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private void SelectVisibleTreeNode(AssetNode node)
    {
        if (FindTreePath(node) is { } treeNode)
        {
            for (var parent = node.Parent; parent is not null; parent = parent.Parent)
            {
                if (_treeNodes.TryGetValue(parent, out var ancestor))
                {
                    ancestor.IsExpanded = true;
                }
            }

            SelectTreeNodeSilently(treeNode);

            UpdateArchiveOpenCommand();
            // Its folders were just expanded, so its row has no container yet: it is brought into view after layout.
            _ = BringTreeRowIntoViewAsync(treeNode);
        }

    }

    /// <summary>
    ///     Brings a revealed tree row into view. Each of at most <see cref="RevealRowAttempts" /> looks takes the row's
    ///     container (<see cref="RealizedTreeRow" />) and starts its bring-into-view; a look that finds none waits
    ///     <see cref="RevealRowRetryMs" /> ms for the tree's layout, as the record tree's reveal does
    ///     (RecordTreeReveal). The first look runs after the reveal's own handler, so the expansions it made are laid
    ///     out first. Another selection in the tree, another opening or the tab's closing ends it.
    /// </summary>
    /// <param name="treeNode">The revealed row's node, selected in the tree.</param>
    /// <returns>Completion; it never faults.</returns>
    private async Task BringTreeRowIntoViewAsync(TreeViewNode treeNode)
    {
        var generation = _sourceGeneration;
        try
        {
            await Task.Yield();
            for (var attempt = 0; attempt < RevealRowAttempts; attempt++)
            {
                if (_disposed || _sourceClosing || generation != _sourceGeneration ||
                    !ReferenceEquals(AssetTreeView.SelectedNode, treeNode))
                {
                    return;
                }

                if (RealizedTreeRow(treeNode) is { } row)
                {
                    row.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
                    return;
                }

                await Task.Delay(RevealRowRetryMs);
            }

            Logger.Instance.Debug("[AssetBrowser] The revealed row was not laid out after {0} looks.",
                RevealRowAttempts);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[AssetBrowser] The revealed row was not brought into view: {0}", failure.Message);
        }
    }

    /// <summary>
    ///     The row's container, realized first when the tree has none for it: the tree's own row list scrolls to the
    ///     row's place and a forced layout pass realizes it, as SingleFileTab.ShowTreeRow does for the record tree.
    /// </summary>
    /// <param name="treeNode">A node of the tree.</param>
    /// <returns>The container, or null while the tree has not laid the row out.</returns>
    private UIElement? RealizedTreeRow(TreeViewNode treeNode)
    {
        if (AssetTreeView.ContainerFromNode(treeNode) is UIElement realized)
        {
            return realized;
        }

        if (AssetTreeRowList() is not { } list)
        {
            return null;
        }

        list.ScrollIntoView(treeNode);
        AssetTreeView.UpdateLayout();
        return AssetTreeView.ContainerFromNode(treeNode) as UIElement;
    }

    /// <summary>The tree's row list (the TreeViewList in its template), or null before it is applied.</summary>
    /// <returns>The list.</returns>
    private ListView? AssetTreeRowList()
    {
        var pending = new Stack<DependencyObject>();
        pending.Push(AssetTreeView);
        while (pending.TryPop(out var current))
        {
            if (current is ListView list)
            {
                return list;
            }

            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(current);
            for (var child = count - 1; child >= 0; child--)
            {
                pending.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(current, child));
            }
        }

        return null;
    }

    /// <summary>Hides the way back and drains the quest page before the source goes.</summary>
    /// <returns>The drain.</returns>
    private Task ClearQuestPreviewAsync()
    {
        HideQuestReturn();
        return _questPreview?.ClearAsync() ?? Task.CompletedTask;
    }

    /// <summary>The Back to quest button: asks Explore to return to the quest page.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="args">The click.</param>
    private void QuestReturn_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed)
        {
            QuestReturnRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    ///     Alt+Left while focus is inside the pane: returns to the quest page, handled only while the button shows.
    /// </summary>
    /// <param name="sender">The accelerator.</param>
    /// <param name="args">The invocation, marked handled when the pane returned.</param>
    private void QuestReturn_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_disposed || QuestReturnButton.Visibility != Visibility.Visible)
        {
            return;
        }

        args.Handled = true;
        QuestReturnRequested?.Invoke(this, EventArgs.Empty);
    }
}

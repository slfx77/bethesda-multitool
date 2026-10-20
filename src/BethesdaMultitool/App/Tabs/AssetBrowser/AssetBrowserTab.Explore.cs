using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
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
    private readonly AssetMapCommand _mapCommand;
    private BrowserSnapshot? _sourceSnapshot;
    private BrowserLease? _sourceLease;
    private AssetTreeSelection? _selection;
    private bool _mapsShown;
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

    /// <summary>Shows one of the two retained surfaces without moving controls or acquiring a source owner.</summary>
    /// <param name="maps">True to show classic maps; false to show assets.</param>
    internal void ShowWorkspaceMaps(bool maps)
    {
        _mapsShown = maps;
        AssetColumns.Visibility = maps ? Visibility.Collapsed : Visibility.Visible;
        UpdateMapSurfaces();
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
    /// <returns>Completion after the prior audio input is retired and this source is attached.</returns>
    internal async Task AttachWorkspaceSourceAsync(BrowserSnapshot snapshot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (snapshot.Source is not BethesdaBrowseSource source)
            throw new ArgumentException("The workspace source is not a Bethesda filesystem.", nameof(snapshot));
        var lease = snapshot.AcquireLease();
        try
        {
            var closing = CloseSourceAsync();
            var generation = _sourceGeneration;
            await closing;
            if (_disposed || generation != _sourceGeneration)
            {
                throw new OperationCanceledException("The source attachment was superseded.");
            }
            _sourceSnapshot = snapshot;
            _sourceLease = lease;
            _session = source.Session;
            // Maps shows this source in the world viewer when its game has a world adapter (slice S5); the Assets
            // preview resolves its files' Open in Map Viewer targets against it (nothing is previewed yet).
            _worldMaps.Attach(_session);
            UpdateMapSurfaces();
            _selection = new AssetTreeSelection(snapshot);
            _loader = new AssetThumbnailLoader(DispatcherQueue, ThumbnailCellPixels,
                XamlRoot?.RasterizationScale ?? 1.0, _thumbnailObservation);
            _loader.BeginSession(_session, snapshot.CancellationToken);
            AttachGallerySource();
            ShowTree(_session);
            ShowGallery(_session.Root);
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
        if (!IsCurrentQuestRelay(request) || CurrentAssetSelection is not { } selection ||
            _sourceSnapshot is not { } snapshot)
        {
            return DaggerfallQuestRelayOutcome.Stale;
        }

        if (DaggerfallQuestLinkRouting.ResolveAsset(selection, snapshot, request.Return.SelectedPath,
                request.Target) is not { } node)
        {
            return DaggerfallQuestRelayOutcome.Unavailable(
                DaggerfallQuestPageStatus.LinkAssetMissing(request.Target.FileName ?? string.Empty));
        }

        RevealNode(node);
        return DaggerfallQuestRelayOutcome.Opened;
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
    ///     Selects and previews a current node as a click would: its folder in the gallery, the node in the tree (its
    ///     ancestors expanded) when the type filter shows it, and its preview unless it is already previewed (then only
    ///     its quest page is shown again, <see cref="ShowQuestAgain" />).
    /// </summary>
    /// <param name="node">A node of the current opening's tree.</param>
    private void RevealNode(AssetNode node)
    {
        ShowGallery(node);
        if (_treeVisibility?.IsVisible(node) != false && _treeNodes.TryGetValue(node, out var treeNode))
        {
            for (var parent = node.Parent; parent is not null; parent = parent.Parent)
            {
                if (_treeNodes.TryGetValue(parent, out var ancestor))
                {
                    ancestor.IsExpanded = true;
                }
            }

            _mirroringTreeSelection = true;
            try
            {
                AssetTreeView.SelectedNode = treeNode;
            }
            finally
            {
                _mirroringTreeSelection = false;
            }

            UpdateArchiveOpenCommand();
        }

        if (ReferenceEquals(node, _previewNode))
        {
            ShowQuestAgain(node);
            return;
        }

        ShowLevel2D(node);
        ShowPreview(node);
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

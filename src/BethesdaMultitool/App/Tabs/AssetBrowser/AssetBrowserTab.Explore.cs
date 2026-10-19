using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Core.Diagnostics;
using Microsoft.UI.Xaml;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Shares the workspace source while retaining the existing asset previews, and asks Explore to show the Map Viewer
///     for a file's map (Open in Map Viewer, <see cref="AssetMapCommand" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly AssetMapCommand _mapCommand;
    private BrowserSnapshot? _sourceSnapshot;
    private BrowserLease? _sourceLease;
    private AssetTreeSelection? _selection;
    private bool _mapsShown;

    /// <summary>
    ///     Asks the workspace to show the Map Viewer, which was already told what to open; Explore rechecks the request's
    ///     source before it navigates.
    /// </summary>
    internal event Action<AssetMapViewRequest>? MapViewRequested;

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
}

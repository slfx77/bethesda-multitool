using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Lists the actors of the plugin the Data pane opened under that plugin's node (plan slice A9), from the Actors tab's
///     own record source, and shows them through that tab's tile route and viewer route.
///     <list type="bullet">
///         <item>
///             Explore lends this pane the Data pane's actor source (<see cref="SetActorSource" />): the plugin path as
///             soon as its records are loaded, the source once the Actors tab's list exists. The plugin node then shows an
///             expander; expanding it before the list exists asks Explore (<see cref="ActorsRequested" />) to build it the
///             way opening the Actors tab does, never a second way.
///         </item>
///         <item>
///             The actors are an overlay (<see cref="AssetActorBranch" />): their tree items hang under the plugin's item,
///             the type filter counts them, the gallery shows them when the plugin or one of them is selected, and the
///             fixed tree and its export checks stay as they were. They have no export check.
///         </item>
///         <item>
///             Tiles draw through the Actors tab's tile route in a lane of their own (<see cref="AssetActorThumbnailLoader" />);
///             a selected actor is composed by the Actors tab's viewer route, with that tab's display options, and shown in
///             this pane's 3D viewer.
///         </item>
///     </list>
///     A dump's actors come from runtime memory. Its Assets tree holds recovered files and Load Order assets.
/// </summary>
public sealed partial class AssetBrowserTab
{
    private AssetActorBranch? _actorBranch;
    private AssetNode? _actorPlugin;
    private string? _actorPluginPath;
    private AssetActorSource? _actorSource;
    private AssetActorThumbnailLoader? _actorTiles;
    private Task _actorTilesRetirement = Task.CompletedTask;
    private readonly HashSet<AssetActorThumbnailLoader> _retiringActorTiles = [];
    private Task _actorTileRefresh = Task.CompletedTask;
    private long _actorTileRevision;

    /// <summary>
    ///     Raised when the plugin node is expanded before its actors are listed; Explore asks the Data pane to build the
    ///     Actors tab's list, which arrives through <see cref="SetActorSource" />.
    /// </summary>
    internal event EventHandler? ActorsRequested;

    /// <summary>
    ///     Takes the Data pane's actor source: the plugin its records belong to (null when they are not one plugin's, as
    ///     for a dump) and, once the Actors tab's list exists, the source that lends it. A changed source replaces the
    ///     listed actors; a retired one removes them.
    /// </summary>
    /// <param name="pluginPath">The full path of the plugin whose records the Data pane opened, or null.</param>
    /// <param name="source">The Actors tab's lent record source, or null before its list exists.</param>
    internal void SetActorSource(string? pluginPath, AssetActorSource? source)
    {
        if (_disposed)
        {
            return;
        }

        _actorPluginPath = pluginPath;
        if (!ReferenceEquals(_actorSource, source))
        {
            if (_actorSource is { } previous)
            {
                previous.TilesChanged -= OnActorTilesChanged;
            }
            DetachActorBranch();
            _actorSource = source;
            if (source is not null)
            {
                source.TilesChanged += OnActorTilesChanged;
            }
        }

        ApplyActorSource();

        // Replaces "listing the actors" once the request has been answered, whatever it produced.
        UpdateTreeStatus();
    }

    /// <summary>
    ///     Finds the current tree's node for the lent plugin, gives it an expander, and lists its actors when the source
    ///     lends them; a node that no longer matches loses both.
    /// </summary>
    private void ApplyActorSource()
    {
        var source = _actorSource is { IsRetired: false } current ? current : null;
        var path = source?.PluginPath ?? _actorPluginPath;
        var plugin = _session is { } session && path is not null && CurrentAssetSelection is not null
            ? AssetActorBranch.FindPlugin(session.Root, path)
            : null;
        if (!ReferenceEquals(plugin, _actorPlugin))
        {
            DetachActorBranch();
            SetActorExpander(_actorPlugin, false);
            _actorPlugin = plugin;
        }

        if (plugin is null || _actorBranch is not null)
        {
            return;
        }

        if (source is not null)
        {
            AttachActorBranch(plugin, source);
        }
        else
        {
            SetActorExpander(plugin, true);
        }
    }

    /// <summary>Asks for the plugin's actors when its node is expanded before they are listed.</summary>
    /// <param name="sender">The asset tree.</param>
    /// <param name="args">The expansion.</param>
    private void AssetTreeView_Expanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (_disposed || args.Node.Content is not AssetNode node || !IsCurrentAssetNode(node)) return;
        if (node.Kind == AssetNodeKind.Folder || ReferenceEquals(node, _actorBranch?.Plugin))
        {
            PopulateTreeChildren(args.Node, node);
            return;
        }
        if (_actorBranch is not null || !ReferenceEquals(node, _actorPlugin))
        {
            return;
        }

        RuntimeLocalization.SetText(AssetTreeStatusText, "AssetActors_Listing", node.Name);
        ActorsRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lists a lent source's actors under the plugin's tree item, offers them to the type filter and draws their tiles.</summary>
    /// <param name="plugin">The current tree's plugin node.</param>
    /// <param name="source">The Actors tab's lent record source for that plugin.</param>
    private void AttachActorBranch(AssetNode plugin, AssetActorSource source)
    {
        var branch = AssetActorBranch.Create(plugin, source.Actors, source.RaceName);
        _actorBranch = branch;

        if (_assetsPresentationActive)
        {
            source.RequestThumbnailScale(AssetGalleryView.ThumbnailScale);
        }
        RebindActorTiles();

        RefreshActorKinds();

        UpdateTreeStatus();
        Logger.Instance.Info("[AssetBrowser] listed {0:N0} actor(s) ({1:N0} NPC, {2:N0} creature) under {3}; tiles={4}.",
            branch.Actors.Count, branch.NpcCount, branch.CreatureCount, plugin.VirtualPath, _actorTiles is not null);

        // A plugin selected before its actors arrived now shows them in the gallery.
        if (ReferenceEquals(AssetTreeView.SelectedNode?.Content, plugin))
        {
            ShowGallery(plugin);
        }
    }

    /// <summary>
    ///     Removes the listed actors from the tree, the type filter and the gallery, drops a preview of one, and retires
    ///     their tile loader; the fixed tree is untouched.
    /// </summary>
    private void DetachActorBranch()
    {
        _actorTileRevision++;
        var branch = _actorBranch;
        if (branch is null)
        {
            return;
        }

        _actorBranch = null;
        RetireActorTiles();
        if (_treeNodes.TryGetValue(branch.Plugin, out var pluginItem))
        {
            // A selected actor row is about to leave the tree and this tab's registry (SelectTreeNodeSilently).
            if (AssetTreeView.SelectedNode?.Content is AssetNode selectedActor && branch.Contains(selectedActor))
            {
                SelectTreeNodeSilently(null);
            }

            pluginItem.Children.Clear();
        }

        foreach (var actor in branch.Actors)
        {
            _treeNodes.Remove(actor);
        }

        if (_previewNode is { } previewed && branch.Contains(previewed))
        {
            HideMesh();
            ClearPreview();
        }

        if (ReferenceEquals(_galleryProjection?.Actors, branch))
        {
            ShowGallery(branch.Plugin);
        }

        RefreshActorKinds();
        UpdateTreeStatus();
    }

    /// <summary>Drops the listed actors with the source tree they belong to and waits for their tile loader to drain.</summary>
    /// <returns>Completion of the drain; a failed drain faults it.</returns>
    private Task ReleaseActorBranchAsync()
    {
        _actorTileRevision++;
        _actorBranch = null;
        _actorPlugin = null;
        RetireActorTiles();
        return Task.WhenAll(_actorTilesRetirement, _actorTileRefresh);
    }

    /// <summary>Withdraws borrowed artwork immediately while keeping the exact actor branch and selected preview.</summary>
    private void OnActorTilesChanged(object? sender, EventArgs args)
    {
        if (ReferenceEquals(sender, _actorSource))
        {
            if (_disposed || _sourceClosing)
            {
                RetireActorTiles();
                return;
            }
            RebindActorTiles();
            if (_assetsPresentationActive && _actorBranch is not null)
            {
                _actorSource?.RequestThumbnailScale(AssetGalleryView.ThumbnailScale);
            }
        }
    }

    /// <summary>Starts a route-only refresh; old workers stop before their shared producer awaits its users.</summary>
    private void RebindActorTiles()
    {
        if (_disposed || _sourceClosing || _actorSource is not { IsRetired: false } source || _actorBranch is not { } branch)
        {
            return;
        }
        var revision = ++_actorTileRevision;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _actorTileRefresh = _actorTileRefresh.IsCompletedSuccessfully ? completion.Task :
            Task.WhenAll(_actorTileRefresh, completion.Task);
        _ = RefreshActorTilesAsync(source, branch, revision, completion);
    }

    /// <summary>Resumes realized tiles only on the latest route of the same live actor branch.</summary>
    private async Task RefreshActorTilesAsync(AssetActorSource source, AssetActorBranch branch, long revision,
        TaskCompletionSource completion)
    {
        try
        {
            RetireActorTiles();
            var retirement = _actorTilesRetirement;
            foreach (var tile in _galleryTiles.Values.ToArray())
            {
                if (_disposed || _sourceClosing || revision != _actorTileRevision || !ReferenceEquals(source, _actorSource))
                {
                    break;
                }
                if (branch.Contains(tile.Node))
                {
                    tile.Reset();
                }
            }
            await retirement;
            if (!_disposed && !_sourceClosing && revision == _actorTileRevision && !source.IsRetired &&
                ReferenceEquals(source, _actorSource) && ReferenceEquals(branch, _actorBranch) &&
                source.Tiles is { IsRetired: false } route && route.Recipe.DeviceScale == AssetGalleryView.ThumbnailScale)
            {
                var tiles = new AssetActorThumbnailLoader(DispatcherQueue, AssetGalleryView.ThumbnailScale, route, branch);
                _actorTiles = tiles;
                foreach (var tile in _galleryTiles.Values.ToArray())
                {
                    if (_disposed || _sourceClosing || revision != _actorTileRevision || !ReferenceEquals(tiles, _actorTiles))
                    {
                        break;
                    }
                    if (tile.IsRealized && branch.Contains(tile.Node) && IsCurrentGalleryTile(tile))
                    {
                        _thumbnailViewport?.Request(tile);
                    }
                }
            }
        }
        catch (Exception error)
        {
            try { Logger.Instance.Error("[AssetBrowser] actor thumbnail refresh failed: {0}", error); }
            catch (Exception reportingFailure) { System.Diagnostics.Debug.WriteLine(reportingFailure); }
        }
        finally { completion.TrySetResult(); }
    }

    /// <summary>Gives the plugin's tree item an expander while its actors can be asked for and are not listed, or takes it away.</summary>
    /// <param name="plugin">The plugin node, or null.</param>
    /// <param name="expandable">Whether its actors can be asked for.</param>
    private void SetActorExpander(AssetNode? plugin, bool expandable)
    {
        if (plugin is not null && _treeNodes.TryGetValue(plugin, out var item))
        {
            item.HasUnrealizedChildren = expandable && item.Children.Count == 0;
        }
    }

    /// <summary>Re-lists the kinds with the actors counted in or out, and re-projects the tree and the gallery under the filter.</summary>
    private void RefreshActorKinds()
    {
        if (_selection is not { IsPrepared: true } selection)
        {
            return;
        }

        RefreshKindOptions(selection);
        ApplyKindFilter();
    }

    /// <summary>The gallery tile for a node of the current scope: an actor's draws through the Actors tab's tile route.</summary>
    /// <param name="node">A node of the gallery's scope.</param>
    /// <returns>The tile.</returns>
    /// <remarks>
    ///     Tiles are made when the item view first reads a row, so the branch is the listed one, or, once
    ///     ReleaseActorBranchAsync has dropped it during disposal while the actor scope is still published, the one
    ///     the gallery is showing. Outside disposal the two are the same branch whenever actors are shown.
    /// </remarks>
    private AssetGalleryItem CreateGalleryTile(AssetNode node)
    {
        var branch = _actorBranch ?? _galleryProjection?.Actors;
        if (branch is not null && branch.Contains(node))
        {
            var drawsActor = _actorSource?.CanPreview == true;
            return new AssetGalleryItem(node, _galleryLanguage!.Catalog, null, branch, drawsActor);
        }

        var tile = new AssetGalleryItem(node, _galleryLanguage!.Catalog, SetGalleryChecked)
        {
            SourceRoot = _session?.SourcePath
        };
        // A tile made after the source's header census was published shows its Format value at once.
        tile.SetFormat(_consoleFormats?.FormatOf(node) ?? AssetConsoleFormat.None);
        return tile;
    }

    /// <summary>
    ///     Composes the selected actor through the Actors tab's viewer route, with that tab's display options (Armor on
    ///     by default), and shows it in this pane's 3D viewer.
    /// </summary>
    /// <param name="node">The selected actor node.</param>
    private void ShowActor(AssetNode node)
    {
        if (_actorBranch is not { } branch || !branch.TryGetActor(node, out var actor) ||
            _actorSource?.PrepareScene(actor) is not { } compose)
        {
            HideMesh();
            ShowNoPreview(node);
            return;
        }

        var source = _actorSource;
        RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ActorComposing", node.Name);
        _ = RunPreviewAsync(_meshLoad, compose, scene =>
        {
            if (_disposed || !ReferenceEquals(_previewNode, node) || !ReferenceEquals(_actorSource, source))
            {
                return;
            }

            if (scene is null)
            {
                HideMesh();
                AssetPreviewPlaceholder.Visibility = Visibility.Visible;
                RuntimeLocalization.SetText(AssetPreviewPlaceholder, "AssetPreview_ActorNoGeometry", node.Name);
                SetPreviewStatus(string.Empty);
                return;
            }

            var viewer = RealizeMeshViewer();
            if (viewer is null)
            {
                RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ViewerUnavailable");
                return;
            }

            // The viewer observes no ancestor visibility; a collapsed preview pane keeps it paused.
            viewer.SetPresentationActive(!_previewCollapsed);
            AssetPreviewPlaceholder.Visibility = Visibility.Collapsed;
            viewer.Visibility = Visibility.Visible;
            viewer.SetScene(scene);
            // Save pictures for the composed actor too: Save view only, an actor being no NIF of its own.
            _viewCapture.Show(node);
            RuntimeLocalization.SetText(AssetPreviewStatusText, "AssetPreview_ActorParts", node.Name,
                scene.MeshParts.Count);
        });
    }

    /// <summary>Retires the actor tile loader; its drain joins every earlier one.</summary>
    private void RetireActorTiles()
    {
        var tiles = _actorTiles;
        _actorTiles = null;
        if (tiles is not null)
        {
            _retiringActorTiles.Add(tiles);
        }
        if (tiles is not null || (_actorTilesRetirement.IsCompleted && _retiringActorTiles.Count > 0))
        {
            _actorTilesRetirement = RetireActorTileOwnersAsync(_actorTilesRetirement);
        }
    }

    /// <summary>Retains failed borrowed workers and retries them before releasing their source or gallery.</summary>
    private async Task RetireActorTileOwnersAsync(Task previous)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        foreach (var tiles in _retiringActorTiles.ToArray())
        {
            await tiles.DisposeAsync();
            _retiringActorTiles.Remove(tiles);
        }
    }
}

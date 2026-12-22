using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace BethesdaMultitool;

/// <summary>
///     Opens physical archive leaves through the workspace's existing source replacement workflow: the Open archive
///     button, or a double-click on its tree row, Details row or thumbnail. Explore keeps the way back to the folder; Up one
///     level follows <see cref="ExploreLevels.Offer" /> (<see cref="ArchiveReturnRequested" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly DoubleTappedEventHandler _galleryArchiveDoubleTap;

    /// <summary>The way back out of the current container (Explore's trail), or null outside one.</summary>
    private ExploreArchiveTrail.Step? _levelHolding;

    /// <summary>Lets the workspace retain ownership of cancellation, record state and source retirement.</summary>
    internal event Action<AssetArchiveOpenRequest>? ArchiveOpenRequested;

    /// <summary>
    ///     Asks Explore to return to the folder the current container was opened from (Up one level at the tree's
    ///     root).
    /// </summary>
    internal event Action? ArchiveReturnRequested;

    /// <summary>What opening a node of the current source as a container would ask Explore for; nothing is opened.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The physical request, or null when the node is no archive this source can open now.</returns>
    private AssetArchiveOpenRequest? ArchiveOpenRequest(AssetNode node) =>
        ArchiveOpenRequested is not null && CurrentAssetSelection is { } selection && _sourceSnapshot is { } snapshot
            ? AssetArchiveOpenRequest.TryCreate(selection, snapshot, node)
            : null;

    /// <summary>Asks Explore to open a container, checked against the current source at this moment.</summary>
    /// <param name="node">The activated node.</param>
    /// <returns>Whether the request was made.</returns>
    private bool TryOpenArchive(AssetNode node)
    {
        if (!IsCurrentAssetNode(node) || ArchiveOpenRequest(node) is not { } request)
        {
            return false;
        }

        ArchiveOpenRequested?.Invoke(request);
        return true;
    }

    /// <summary>Plays an activated sound or movie in the preview.</summary>
    /// <param name="node">The activated node.</param>
    /// <returns>Whether the node is one the preview plays.</returns>
    private bool TryPlayActivated(AssetNode node)
    {
        if (!IsCurrentAssetNode(node) || _sourceSnapshot is not { } snapshot ||
            (!AssetAudioSource.CanPlay(node) && ClassicVideoRouting.Select(snapshot, node) != ClassicVideoRoute.Native))
        {
            return false;
        }

        _ = PlayAssetPreviewAsync(node);
        return true;
    }

    /// <summary>Activates the exact tapped node of either gallery layout; the tree pane reports its own rows.</summary>
    /// <param name="sender">The gallery item view.</param>
    /// <param name="args">The double tap, marked handled when the node opened or plays.</param>
    private void Gallery_DoubleTapped(object sender, DoubleTappedRoutedEventArgs args)
    {
        if (TappedAssetNode(args.OriginalSource) is not { } node || !IsCurrentAssetNode(node))
        {
            return;
        }

        args.Handled = node.Kind == AssetNodeKind.Folder
            ? RevealNode(node)
            : TryOpenArchive(node) || TryPlayActivated(node);
    }

    /// <summary>Opens the focused gallery folder without consuming Enter on its export check.</summary>
    private void GalleryFolderKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (!args.Handled && args.Key == Windows.System.VirtualKey.Enter && args.OriginalSource is GridViewItem container &&
            TappedAssetNode(container) is { Kind: AssetNodeKind.Folder } folder && IsCurrentAssetNode(folder))
        {
            args.Handled = RevealNode(folder);
        }
    }

    /// <summary>
    ///     Resolves a tap against the gallery's own item container. The gallery's export check and unoccupied space
    ///     have no archive command.
    /// </summary>
    /// <param name="originalSource">The element the tap landed on.</param>
    /// <returns>The original node, or null for an export check, stale tile or empty space.</returns>
    private AssetNode? TappedAssetNode(object? originalSource)
    {
        for (var element = originalSource as DependencyObject;
             element is not null && !ReferenceEquals(element, AssetGalleryView.ItemsView);
             element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is CheckBox) return null;
            if (element is GridViewItem container && AssetGalleryView.ItemsView.ItemFromContainer(container) is AssetGalleryItem tile)
            {
                return IsCurrentGalleryTile(tile) ? tile.Node : null;
            }
        }

        return null;
    }

    /// <summary>
    ///     Takes Explore's answer after each opening: the way back out of the current container (null outside one);
    ///     Up one level follows.
    /// </summary>
    /// <param name="holding">The trail's newest step, or null.</param>
    internal void SetLevelContext(ExploreArchiveTrail.Step? holding)
    {
        if (_disposed)
        {
            return;
        }

        _levelHolding = holding;
        UpdateUpOneLevel();
    }

    /// <summary>
    ///     What Up one level offers now. The level is the folder the gallery shows (with Include subfolders on, a tile
    ///     selected from a subfolder leaves it unchanged; a plugin that lists its actors is its own level), else,
    ///     before the gallery shows one, the tree selection's level. With no tree shown only the way back counts.
    /// </summary>
    /// <returns>The offer, or null to hide the button.</returns>
    private ExploreLevelOffer? CurrentLevelOffer()
    {
        if (CurrentAssetSelection is null || _session is not { } session)
        {
            return ExploreLevels.Offer(null, null, _levelHolding);
        }

        var selected = AssetTree.SelectedNode is AssetNode node && IsCurrentAssetNode(node)
            ? node
            : null;
        var level = _galleryProjection?.Folder ?? ExploreLevels.Level(session.Root, selected);
        return ExploreLevels.Offer(session.Root, level, _levelHolding);
    }

    /// <summary>
    ///     Refreshes both Up one level buttons: the tree pane's, which decides its own offer from the listed folder and
    ///     the way back out of the current container, and the location bar's.
    /// </summary>
    private void UpdateUpOneLevel()
    {
        if (_disposed)
        {
            return;
        }

        var offer = CurrentLevelOffer();
        UpdateGalleryLocation(offer?.UpEnabled == true, offer?.UpName);
        AssetTree.ContainerExitName = _levelHolding?.BackName;
        AssetTree.RefreshCommands();
    }

    private void UpdateGalleryLocation(bool canGoUp, string? upName)
    {
        var folder = CurrentAssetSelection is not null && _galleryProjection?.Actors is null
            ? _galleryProjection?.Folder
            : null;
        GalleryLocation.Location = folder?.VirtualPath is { Length: > 0 } path ? path : folder?.Name ?? "";
        GalleryLocation.CanGoUp = canGoUp;
        GalleryLocation.UpDestination = upName;
        // Select all, beside Select visible: everything in the folder shown, with what the search and the filter hide.
        _results.View.SelectFolder.IsEnabled = folder is not null;
    }

    /// <summary>
    ///     Selects and reveals the file at a virtual path of the current tree (Back's container): its folder in the
    ///     gallery, the leaf in the tree with its ancestors expanded, as a click would. The Assets presentation is
    ///     prepared after awaiting background tree construction, so its nodes exist before the selection is set.
    /// </summary>
    /// <param name="virtualPath">The leaf's virtual path, as the tree of the same source listed it.</param>
    /// <param name="savedChecks">Optional check state from before that source was left for an archive.</param>
    /// <returns>False when no current source lists a file there or its presentation is not available.</returns>
    internal async Task<bool> RevealNodeAsync(string virtualPath,
        IReadOnlyList<AssetTreeSelection.ArchiveReturnCheck>? savedChecks = null)
    {
        ArgumentNullException.ThrowIfNull(virtualPath);
        var snapshot = _sourceSnapshot;
        var generation = _sourceGeneration;
        if (!await EnsureAssetsPresentationAsync())
        {
            return false;
        }
        if (_disposed || _sourceClosing || generation != _sourceGeneration ||
            !ReferenceEquals(snapshot, _sourceSnapshot) || _session is not { } session)
        {
            return false;
        }

        if (savedChecks is { Count: > 0 } && CurrentAssetSelection is { } selection)
        {
            selection.RestoreArchiveReturnChecks(selection.Snapshot, savedChecks);
        }

        return DaggerfallQuestAssetLocator.FindLeaf(session.Root, virtualPath) is { } node && RevealNode(node);
    }

    internal AssetTreeSelection.ArchiveReturnCheck[] CaptureArchiveReturnChecks() =>
        CurrentAssetSelection is { IsPrepared: true } selection
            ? selection.CaptureArchiveReturnChecks(selection.Snapshot)
            : [];

    /// <summary>
    ///     Up one level, decided again at the moment it acts: selects the parent folder, or asks Explore to leave the
    ///     container for the folder it was opened from; at the root of what was opened it does nothing.
    /// </summary>
    /// <returns>Whether it acted.</returns>
    private bool GoUpOneLevel()
    {
        if (_disposed || CurrentLevelOffer() is not { } offer)
        {
            return false;
        }

        switch (offer.Up)
        {
            case ExploreUpAction.SelectParent when offer.UpNode is { } parent:
                return RevealNode(parent);
            case ExploreUpAction.LeaveContainer when ArchiveReturnRequested is { } leave:
                leave.Invoke();
                return true;
            default:
                return false;
        }
    }
}

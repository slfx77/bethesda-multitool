using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace BethesdaMultitool;

/// <summary>
///     Opens physical archive leaves through the workspace's existing source replacement workflow: the Open archive
///     button, or a double-click on its tree row, Details row or thumbnail. Explore keeps the way back to the folder; the pane's Up one
///     level button follows <see cref="ExploreLevels.Offer" /> (<see cref="ArchiveReturnRequested" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly DoubleTappedEventHandler _galleryArchiveDoubleTap;

    /// <summary>The way back out of the current container (Explore's trail), or null outside one.</summary>
    private ExploreArchiveTrail.Step? _levelHolding;
    private AssetNode? _chipFolder;

    /// <summary>Lets the workspace retain ownership of cancellation, record state and source retirement.</summary>
    internal event Action<AssetArchiveOpenRequest>? ArchiveOpenRequested;

    /// <summary>
    ///     Asks Explore to return to the folder the current container was opened from (Up one level at the tree's
    ///     root).
    /// </summary>
    internal event Action? ArchiveReturnRequested;

    /// <summary>Admits only the exact selected node from the currently attached source.</summary>
    /// <returns>The physical request, or null when no supported current archive is selected.</returns>
    private AssetArchiveOpenRequest? CurrentArchiveOpenRequest() =>
        CurrentAssetSelection is { } selection && _sourceSnapshot is { } snapshot &&
        AssetTreeView.SelectedNode?.Content is AssetNode node
            ? AssetArchiveOpenRequest.TryCreate(selection, snapshot, node)
            : null;

    /// <summary>
    ///     Refreshes the explicit command without opening or copying an archive payload, and Up one level, whose
    ///     fallback level (before the gallery shows a folder) is the selection's.
    /// </summary>
    private void UpdateArchiveOpenCommand()
    {
        OpenSelectedArchiveButton.IsEnabled =
            ArchiveOpenRequested is not null && CurrentArchiveOpenRequest() is not null;
        UpdateUpOneLevel();
    }

    /// <summary>Revalidates the source at invocation and delegates replacement to its existing owner.</summary>
    /// <param name="sender">The explicit archive-open button.</param>
    /// <param name="args">The native invocation.</param>
    private void OpenSelectedArchive_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentArchiveOpenRequest() is not { } request) return;
        ArchiveOpenRequested?.Invoke(request);
    }

    /// <summary>
    ///     Activates the exact tapped node in the tree or either gallery layout.
    /// </summary>
    /// <param name="sender">The asset tree or the gallery item view.</param>
    /// <param name="args">The double tap, marked handled when a container opens.</param>
    private void AssetTreeView_DoubleTapped(object sender, DoubleTappedRoutedEventArgs args)
    {
        if (CurrentAssetSelection is not { } selection || _sourceSnapshot is not { } snapshot ||
            TappedAssetNode(args.OriginalSource) is not { } node || !IsCurrentAssetNode(node))
        {
            return;
        }

        if (node.Kind == AssetNodeKind.Folder && ReferenceEquals(sender, AssetGalleryView.ItemsView))
        {
            args.Handled = RevealNode(node);
        }
        else if (ArchiveOpenRequested is not null && AssetArchiveOpenRequest.TryCreate(selection, snapshot, node) is { } request)
        {
            args.Handled = true;
            ArchiveOpenRequested.Invoke(request);
        }
        else if (AssetAudioSource.CanPlay(node) || ClassicVideoRouting.Select(snapshot, node) == ClassicVideoRoute.Native)
        {
            args.Handled = true;
            _ = PlayAssetPreviewAsync(node);
        }
    }

    /// <summary>
    ///     Resolves a tap against a realized tree row or the gallery's own item container. The gallery's export
    ///     check and unoccupied space in either view have no archive command.
    /// </summary>
    /// <param name="originalSource">The element the tap landed on.</param>
    /// <returns>The original node, or null for an export check, stale tile or empty space.</returns>
    private AssetNode? TappedAssetNode(object? originalSource)
    {
        for (var element = originalSource as DependencyObject;
             element is not null && !ReferenceEquals(element, AssetColumns);
             element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is CheckBox) return null;
            if (element is TreeViewItem row)
            {
                return AssetTreeView.NodeFromContainer(row)?.Content as AssetNode;
            }
            if (element is GridViewItem container && AssetGalleryView.ItemsView.ItemFromContainer(container) is AssetGalleryItem tile)
            {
                return IsCurrentGalleryTile(tile) ? tile.Node : null;
            }
            if (ReferenceEquals(element, AssetGalleryView.ItemsView)) break;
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

        var selected = AssetTreeView.SelectedNode?.Content is AssetNode node && IsCurrentAssetNode(node)
            ? node
            : null;
        var level = _galleryProjection?.Folder ?? ExploreLevels.Level(session.Root, selected);
        return ExploreLevels.Offer(session.Root, level, _levelHolding);
    }

    /// <summary>
    ///     Shows Up one level while a tree is shown or a way back exists, enabled when a level is above. The help text
    ///     names where it goes, or, disabled, why (a disabled WinUI button shows no tooltip: the reason reaches UI
    ///     Automation and screen readers only).
    /// </summary>
    private void UpdateUpOneLevel()
    {
        if (_disposed)
        {
            return;
        }

        var offer = CurrentLevelOffer();
        UpdateGalleryLocation(offer?.UpEnabled == true, offer?.UpName);
        UpOneLevelButton.Visibility = offer is null ? Visibility.Collapsed : Visibility.Visible;
        UpOneLevelButton.IsEnabled = offer is { UpEnabled: true };
        if (offer is { UpName: { } place })
        {
            RuntimeLocalization.Set(UpOneLevelButton, ToolTipService.ToolTipProperty, "Assets_UpOneLevelTip", place);
            RuntimeLocalization.Set(UpOneLevelButton, AutomationProperties.HelpTextProperty, "Assets_UpOneLevelTip",
                place);
            return;
        }

        RuntimeLocalization.SetRaw(UpOneLevelButton, ToolTipService.ToolTipProperty, null);
        if (offer is null)
        {
            RuntimeLocalization.SetRaw(UpOneLevelButton, AutomationProperties.HelpTextProperty, null);
            return;
        }

        RuntimeLocalization.Set(UpOneLevelButton, AutomationProperties.HelpTextProperty, "Assets_UpOneLevelAtTop");
    }

    private void UpdateGalleryLocation(bool canGoUp, string? upName)
    {
        var folder = CurrentAssetSelection is not null && _galleryProjection?.Actors is null
            ? _galleryProjection?.Folder
            : null;
        GalleryLocation.Location = folder?.VirtualPath is { Length: > 0 } path ? path : folder?.Name ?? "";
        GalleryLocation.CanGoUp = canGoUp;
        GalleryLocation.UpDestination = upName;
        GalleryLocation.SelectFolderContentsVisible = folder is not null;
        if (!ReferenceEquals(_chipFolder, folder))
        {
            _chipFolder = folder;
            var children = folder?.Children.Where(node => node.Kind is AssetNodeKind.Folder or AssetNodeKind.Archive)
                .ToArray() ?? [];
            GalleryLocation.ShowChildLocations(children, static node => node.Name, OpenGalleryLocation);
        }
    }

    private void OpenGalleryLocation(AssetNode node)
    {
        if (CurrentAssetSelection is not { } selection || !ReferenceEquals(node.Parent, _chipFolder) ||
            !selection.ContainsCurrentNode(selection.Snapshot, node)) return;
        if (node.Kind == AssetNodeKind.Folder)
        {
            _ = RevealNode(node);
        }
        else if (ArchiveOpenRequested is { } open &&
            AssetArchiveOpenRequest.TryCreate(selection, selection.Snapshot, node) is { } request)
        {
            open(request);
        }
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

    /// <summary>The Up one level button.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="args">The click.</param>
    private void UpOneLevel_Click(object sender, RoutedEventArgs args) => GoUpOneLevel();

    /// <summary>Alt+Up while focus is inside the asset columns: Up one level, handled only when it acted.</summary>
    /// <param name="sender">The accelerator.</param>
    /// <param name="args">The invocation.</param>
    private void UpOneLevel_Invoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        args.Handled = GoUpOneLevel();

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

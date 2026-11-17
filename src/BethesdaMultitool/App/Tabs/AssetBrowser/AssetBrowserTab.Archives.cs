using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace BethesdaMultitool;

/// <summary>
///     Opens physical archive leaves through the workspace's existing source replacement workflow: the Open archive
///     button, or a double-click on the leaf in the tree. Explore keeps the way back to the folder (Back,
///     <see cref="ArchiveReturnRequested" />).
/// </summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>Lets the workspace retain ownership of cancellation, record state and source retirement.</summary>
    internal event Action<AssetArchiveOpenRequest>? ArchiveOpenRequested;

    /// <summary>Asks Explore to return to the folder the current container was opened from (the Back button).</summary>
    internal event Action? ArchiveReturnRequested;

    /// <summary>Admits only the exact selected node from the currently attached source.</summary>
    /// <returns>The physical request, or null when no supported current archive is selected.</returns>
    private AssetArchiveOpenRequest? CurrentArchiveOpenRequest() =>
        CurrentAssetSelection is { } selection && _sourceSnapshot is { } snapshot &&
        AssetTreeView.SelectedNode?.Content is AssetNode node
            ? AssetArchiveOpenRequest.TryCreate(selection, snapshot, node)
            : null;

    /// <summary>Refreshes the explicit command without opening or copying an archive payload.</summary>
    private void UpdateArchiveOpenCommand() => OpenSelectedArchiveButton.IsEnabled = ArchiveOpenRequested is not null && CurrentArchiveOpenRequest() is not null;

    /// <summary>Revalidates the source at invocation and delegates replacement to its existing owner.</summary>
    /// <param name="sender">The explicit archive-open button.</param>
    /// <param name="args">The native invocation.</param>
    private void OpenSelectedArchive_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentArchiveOpenRequest() is not { } request) return;
        ArchiveOpenRequested?.Invoke(request);
    }

    /// <summary>
    ///     A double-click on a container's row opens THAT container, through the request the Open archive button builds
    ///     (<see cref="AssetArchiveOpenRequest.TryCreate" />, so the same checks). A double-click that lands on no row
    ///     (the space under the last item) or on a row that is no loose container is left to the tree, unhandled.
    /// </summary>
    /// <param name="sender">The asset tree.</param>
    /// <param name="args">The double tap, marked handled when a container opens.</param>
    private void AssetTreeView_DoubleTapped(object sender, DoubleTappedRoutedEventArgs args)
    {
        if (_disposed || ArchiveOpenRequested is null ||
            TappedArchiveOpenRequest(args.OriginalSource) is not { } request)
        {
            return;
        }

        args.Handled = true;
        ArchiveOpenRequested.Invoke(request);
    }

    /// <summary>
    ///     The request for the row a tap landed on. The row's item template is a CheckBox whose DataContext is the
    ///     row's <see cref="TreeViewNode" /> (its bindings read <c>Content.Name</c>, <c>Content.IsChecked</c>), and
    ///     the node's Content is the <see cref="AssetNode" />. The element tapped may be a part inside it (the text
    ///     of the name, whose own DataContext is the name), so the walk goes up the visual tree to the first element
    ///     with such a DataContext, stopping at the tree itself (the space under the last item has none).
    /// </summary>
    /// <param name="originalSource">The element the tap landed on.</param>
    /// <returns>The request, or null when the tap is on no row or on a row that is no loose container.</returns>
    private AssetArchiveOpenRequest? TappedArchiveOpenRequest(object? originalSource)
    {
        if (CurrentAssetSelection is not { } selection || _sourceSnapshot is not { } snapshot)
        {
            return null;
        }

        for (var element = originalSource as DependencyObject;
             element is not null && !ReferenceEquals(element, AssetTreeView);
             element = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is FrameworkElement { DataContext: TreeViewNode { Content: AssetNode node } })
            {
                return AssetArchiveOpenRequest.TryCreate(selection, snapshot, node);
            }
        }

        return null;
    }

    /// <summary>Shows Back, named for the folder the current container was opened from.</summary>
    /// <param name="folderName">The folder's name as the file system spells it.</param>
    internal void ShowArchiveReturn(string folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        if (_disposed)
        {
            return;
        }

        RuntimeLocalization.Set(ArchiveReturnButton, ContentControl.ContentProperty, "Assets_ArchiveReturnNamed",
            folderName);
        RuntimeLocalization.Set(ArchiveReturnButton, AutomationProperties.NameProperty,
            "Assets_ArchiveReturnNamedName", folderName);
        ArchiveReturnButton.Visibility = Visibility.Visible;
    }

    /// <summary>Hides Back (no container was opened from a folder's tree, or another source replaced it).</summary>
    internal void HideArchiveReturn()
    {
        ArchiveReturnButton.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Selects and reveals the file at a virtual path of the current tree (Back's container): its folder in the
    ///     gallery, the leaf in the tree with its ancestors expanded, as a click would. The Assets presentation is
    ///     prepared first, synchronously on this thread, when it is not ready yet, so the tree's nodes exist before the
    ///     selection is set.
    /// </summary>
    /// <param name="virtualPath">The leaf's virtual path, as the tree of the same source listed it.</param>
    /// <returns>False when no current source lists a file there or its presentation is not available.</returns>
    internal bool RevealNode(string virtualPath)
    {
        ArgumentNullException.ThrowIfNull(virtualPath);
        if (_disposed || _sourceClosing || _session is not { } session ||
            DaggerfallQuestAssetLocator.FindLeaf(session.Root, virtualPath) is not { } node)
        {
            return false;
        }

        return RevealNode(node);
    }

    /// <summary>The Back button: asks Explore to return to the folder.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="args">The click.</param>
    private void ArchiveReturn_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed)
        {
            ArchiveReturnRequested?.Invoke();
        }
    }
}

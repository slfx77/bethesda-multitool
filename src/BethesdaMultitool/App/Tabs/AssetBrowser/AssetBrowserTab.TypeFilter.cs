using System.Collections.ObjectModel;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Owns the asset-type filter: which leaf kinds the tree and gallery admit, the checkbox list that
///     edits it, and the tree re-projection that hides a folder with no visible leaf.
///     <para>
///         INTERIM (coordinator decision D8): the checkbox list in the toolbar's Filters slot is
///         BMT-owned until the shared category checkbox-list control replaces it. That control will
///         hand back a set of selected ordinal ids, which is exactly what
///         <see cref="ApplySelectedKinds" /> takes, so its Changed handler will be one line. The logic
///         behind the list lives in <see cref="AssetKindFilter" /> and <see cref="AssetTreeVisibility" />
///         and stays.
///     </para>
///     <para>
///         The filter is retained across sources like the search query: a kind that appears in a new
///         source is admitted unless the user excluded it earlier. Checks live in the source selection,
///         not in the tree, so hiding and re-showing a node never loses its export check.
///     </para>
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly ObservableCollection<AssetKindFilterOption> _kindOptions = [];
    private readonly Dictionary<AssetNode, TreeViewNode> _treeNodes = new(ReferenceEqualityComparer.Instance);
    private AssetKindFilter _kindFilter = AssetKindFilter.All;
    private AssetTreeVisibility? _treeVisibility;

    /// <summary>Connects the option list once; the filter itself outlives every source.</summary>
    private void InitializeTypeFilter() => AssetTypeOptions.ItemsSource = _kindOptions;

    /// <summary>Lists the kinds present in the opened source, checked according to the retained filter.</summary>
    /// <param name="root">The opened source's tree root.</param>
    private void RefreshKindOptions(AssetNode root)
    {
        _kindOptions.Clear();
        if (_galleryLanguage is not { } language) return;
        foreach (var count in AssetKindCensus.Present(root))
        {
            _kindOptions.Add(new AssetKindFilterOption(count.Kind, count.Count, _kindFilter.Admits(count.Kind),
                language.Catalog));
        }
    }

    /// <summary>Re-renders the option captions after a live language change without touching the filter.</summary>
    private void RefreshKindOptionLabels()
    {
        if (_galleryLanguage is not { } language) return;
        foreach (var option in _kindOptions) option.Refresh(language.Catalog);
    }

    /// <summary>Applies one checkbox as a command and restores its final value (one-way binding plus Click).</summary>
    /// <param name="sender">The option checkbox; its Tag is the row.</param>
    /// <param name="args">The native activation.</param>
    private void AssetTypeOption_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || sender is not CheckBox { Tag: AssetKindFilterOption option } checkBox) return;
        var include = checkBox.IsChecked == true;
        ApplySelectedKinds(_kindOptions
            .Where(candidate => ReferenceEquals(candidate, option) ? include : candidate.IsIncluded)
            .Select(candidate => candidate.Id));
        checkBox.IsChecked = option.IsIncluded;
    }

    /// <summary>Admits every kind the current source lists.</summary>
    /// <param name="sender">The All button.</param>
    /// <param name="args">The native activation.</param>
    private void AssetTypeAll_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed) ApplySelectedKinds(_kindOptions.Select(option => option.Id));
    }

    /// <summary>Excludes every kind the current source lists.</summary>
    /// <param name="sender">The None button.</param>
    /// <param name="args">The native activation.</param>
    private void AssetTypeNone_Click(object sender, RoutedEventArgs args)
    {
        if (!_disposed) ApplySelectedKinds([]);
    }

    /// <summary>
    ///     The seam the shared filter control will feed: the selected ordinal ids among the kinds the
    ///     current source lists. A listed kind outside the set is excluded; a kind the source does not
    ///     list keeps its earlier decision.
    /// </summary>
    /// <param name="selectedIds">The ordinal <see cref="AssetNodeKind" /> values the user wants shown.</param>
    private void ApplySelectedKinds(IEnumerable<int> selectedIds)
    {
        ArgumentNullException.ThrowIfNull(selectedIds);
        var present = _kindOptions.Select(option => option.Kind).ToArray();
        var included = selectedIds.Select(id => (AssetNodeKind)id).Where(kind => present.Contains(kind)).ToArray();
        SetKindFilter(_kindFilter.WithIncluded(present, included));
    }

    /// <summary>Replaces the retained filter, mirrors it into the options and re-projects tree and gallery.</summary>
    /// <param name="next">The replacement filter; an equal filter is a no-op.</param>
    private void SetKindFilter(AssetKindFilter next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (next.Equals(_kindFilter)) return;
        _kindFilter = next;
        foreach (var option in _kindOptions) option.IsIncluded = next.Admits(option.Kind);
        ApplyKindFilter();
    }

    /// <summary>Re-projects the tree, then the gallery, under the retained filter.</summary>
    private void ApplyKindFilter()
    {
        ApplyTreeFilter();
        if (_galleryProjection?.TrySetKinds(_kindFilter) == true)
        {
            SynchronizeGallery();
            UpdateGalleryStatus();
        }
    }

    /// <summary>
    ///     Rebuilds only the folders whose visible child sequence changed, reusing the retained
    ///     <see cref="TreeViewNode" /> instances so expansion survives a hide-and-show round trip, then
    ///     re-selects the previously selected node if it is still visible.
    /// </summary>
    private void ApplyTreeFilter()
    {
        if (_session is not { } session || _treeNodes.Count == 0)
        {
            _treeVisibility = null;
            UpdateTreeStatus();
            return;
        }

        var visibility = AssetTreeVisibility.Compute(session.Root, _kindFilter);
        _treeVisibility = visibility;
        var selected = AssetTreeView.SelectedNode?.Content as AssetNode;
        foreach (var (node, treeNode) in _treeNodes)
        {
            if (node.Kind != AssetNodeKind.Folder) continue;
            var visibleChildren = visibility.VisibleChildren(node);
            if (SameChildren(treeNode.Children, visibleChildren)) continue;
            // A node whose children are cleared collapses itself; put its expansion back once it has children again.
            var wasExpanded = treeNode.IsExpanded;
            treeNode.Children.Clear();
            foreach (var child in visibleChildren) treeNode.Children.Add(_treeNodes[child]);
            if (wasExpanded && treeNode.Children.Count > 0) treeNode.IsExpanded = true;
        }

        // Clearing a folder's children drops a selection inside it; restore it silently so the
        // preview, which is independent of the tree, is not re-run for the same node.
        if (selected is not null && visibility.IsVisible(selected) &&
            !ReferenceEquals(AssetTreeView.SelectedNode?.Content, selected) &&
            _treeNodes.TryGetValue(selected, out var selectedTreeNode))
        {
            _mirroringTreeSelection = true;
            try { AssetTreeView.SelectedNode = selectedTreeNode; }
            finally { _mirroringTreeSelection = false; }
        }

        UpdateTreeStatus();
    }

    /// <summary>Whether a folder's presented children already are exactly the visible ones, by reference.</summary>
    /// <param name="children">The tree node's current children.</param>
    /// <param name="visible">The computed visible children in builder order.</param>
    private static bool SameChildren(IList<TreeViewNode> children, IReadOnlyList<AssetNode> visible)
    {
        if (children.Count != visible.Count) return false;
        for (var i = 0; i < visible.Count; i++)
        {
            if (!ReferenceEquals(children[i].Content, visible[i])) return false;
        }

        return true;
    }

    /// <summary>Shows the source label with its file count, and the filtered count while the filter is active.</summary>
    private void UpdateTreeStatus()
    {
        if (_session is not { } session || _selection is not { } selection) return;
        // An exclusion retained for a kind this source does not contain hides nothing, so the plain count shows.
        if (_treeVisibility is { } visibility && visibility.VisibleFileCount != visibility.TotalFileCount)
        {
            RuntimeLocalization.SetText(AssetTreeStatusText, "AssetTypeFilter_TreeStatus", session.SourceLabel,
                visibility.VisibleFileCount, visibility.TotalFileCount);
            return;
        }

        RuntimeLocalization.SetRaw(AssetTreeStatusText, TextBlock.TextProperty,
            $"{session.SourceLabel} - {selection.FileCount:N0} file(s)");
    }

    /// <summary>Drops the per-source tree registry and options; the filter itself is retained.</summary>
    private void ClearTypeFilterSource()
    {
        _treeNodes.Clear();
        _treeVisibility = null;
        _kindOptions.Clear();
    }
}

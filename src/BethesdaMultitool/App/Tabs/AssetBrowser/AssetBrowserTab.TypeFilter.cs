using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Owns the asset-type filter: which leaf kinds the tree and gallery admit, and the tree re-projection
///     that hides a folder with no visible leaf.
///     <para>
///         The checkboxes are the Shared <see cref="Slfx77.Multitool.WinUI.Browsing.BrowserTypeFilterControl" />
///         over a borrowed <see cref="BrowserTypeFilterSelection" />; BMT supplies the kinds present with their
///         counts (<see cref="AssetKindCensus" />, <see cref="AssetKindLabels" />) and derives the predicate,
///         <see cref="AssetKindFilter" />, from the selection on every change. Following the Shared selection, a
///         kind the next source also contains keeps its decision and a kind new to it arrives checked.
///     </para>
///     <para>
///         The control sits in the gallery's toolbar, so its counts are the gallery's: the LIST of kinds is the
///         whole source's (a kind that left the list would come back checked, see
///         <see cref="AssetKindCensus.Scoped" />), but each count is the number of that kind among the files the
///         gallery lists for the open folder (with its subfolders while they are included), zero included. The tree
///         status line still reports the source-wide figure.
///     </para>
///     <para>
///         Checks live in the source selection, not in the tree, so hiding and re-showing a node never loses
///         its export check.
///     </para>
/// </summary>
public sealed partial class AssetBrowserTab
{
    private readonly BrowserTypeFilterSelection _assetTypes = new();
    private AssetNodeKind[] _presentKinds = [];
    private AssetKindFilter _kindFilter = AssetKindFilter.All;
    private AssetTreeVisibility? _treeVisibility;
    private bool _replacingKindOptions;

    /// <summary>Connects the Shared control to the retained selection once; the selection outlives every source.</summary>
    /// <param name="localization">The window's localization owner, which captions the control.</param>
    private void InitializeTypeFilter(LocalizationController localization)
    {
        ArgumentNullException.ThrowIfNull(localization);
        _assetTypes.Changed += AssetTypes_Changed;
        AssetTypeFilters.ShowFolderOption = true;
        AssetTypeFilters.FoldersChanged += OnFolderVisibilityChanged;
        AssetTypeFilters.Initialize(_assetTypes, localization, "Assets.Types");
    }

    /// <summary>Lists the kinds present in the opened source and derives the predicate without re-projecting yet.</summary>
    /// <param name="selection">The index prepared for this opening.</param>
    /// <remarks>The caller applies the result: the tree is not attached yet, so a re-projection here would be wasted.</remarks>
    private void RefreshKindOptions(AssetTreeSelection selection)
    {
        _presentKinds = selection.PresentKinds(includeActors: false);
        ReplaceKindOptions();
        _kindFilter = DeriveKindFilter();
    }

    /// <summary>
    ///     Re-counts the listed kinds after the gallery lists another folder, or the same folder with or without its
    ///     subfolders; the list and every decision stay.
    /// </summary>
    /// <remarks>Only the counts change, so the Shared selection keeps its checks and the derived filter is unchanged.</remarks>
    private void RefreshKindCounts()
    {
        if (_presentKinds.Length == 0) return;
        ReplaceKindOptions();
    }

    /// <summary>
    ///     Publishes the source's kinds, each counted over exactly the files the gallery filters: the files the gallery
    ///     lists for the open folder (with its subfolders while they are included), or none before a folder is open.
    /// </summary>
    private void ReplaceKindOptions()
    {
        IReadOnlyList<AssetNode> scope = _galleryProjection?.Items ?? Array.Empty<AssetNode>();
        var options = AssetKindLabels.CreateFilterOptions(AssetKindCensus.Scoped(_presentKinds, scope));
        _replacingKindOptions = true;
        try { _assetTypes.ReplaceOptions(options); }
        finally { _replacingKindOptions = false; }
    }

    /// <summary>Applies a user's checkbox change to the tree and gallery.</summary>
    /// <param name="sender">The retained selection.</param>
    /// <param name="args">The committed-state notification.</param>
    private void AssetTypes_Changed(object? sender, EventArgs args)
    {
        if (_disposed || _replacingKindOptions) return;
        SetKindFilter(DeriveKindFilter());
    }

    /// <summary>The predicate the current selection describes: a present kind that is not selected is excluded.</summary>
    /// <returns>A filter over the kinds the current source lists.</returns>
    private AssetKindFilter DeriveKindFilter() =>
        AssetKindFilter.All.WithIncluded(_presentKinds, AssetKindLabels.SelectedKinds(_assetTypes.SelectedIds));

    /// <summary>Detaches the selection and retires the Shared control's bindings.</summary>
    private void DisposeTypeFilter()
    {
        _assetTypes.Changed -= AssetTypes_Changed;
        AssetTypeFilters.FoldersChanged -= OnFolderVisibilityChanged;
        AssetTypeFilters.Dispose();
    }

    /// <summary>Replaces the retained filter and re-projects tree and gallery.</summary>
    /// <param name="next">The replacement filter; an equal filter is a no-op.</param>
    private void SetKindFilter(AssetKindFilter next)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (next.Equals(_kindFilter)) return;
        _kindFilter = next;
        ApplyKindFilter();
    }

    /// <summary>Re-projects the tree, then the gallery, under the retained filter.</summary>
    private void ApplyKindFilter()
    {
        ApplyTreeFilter();
        if (_galleryProjection?.TrySetKinds(_kindFilter, _treeVisibility) == true)
        {
            SynchronizeGallery();
            UpdateGalleryStatus();
        }
    }

    /// <summary>
    ///     Recomputes what the tree shows and re-lists it. The tree pane keeps each folder's expansion and the selected
    ///     row while the filter still shows it, silently, so the preview is not run again for the same file.
    /// </summary>
    private void ApplyTreeFilter()
    {
        _treeVisibility = _session is { } session && _assetsPresentationReady && _kindFilter.IsActive
            ? AssetTreeVisibility.Compute(session.Root, _kindFilter, actors: null)
            : null;
        AssetTree.Refresh();
    }

    /// <summary>
    ///     Forgets the source's kinds. The Shared selection keeps its options so the next source's refresh retains the
    ///     decisions for the kinds it shares with this one.
    /// </summary>
    private void ClearTypeFilterSource()
    {
        _treeVisibility = null;
        _presentKinds = [];
    }
}

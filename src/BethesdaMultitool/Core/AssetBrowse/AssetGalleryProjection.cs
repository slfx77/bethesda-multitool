using System.Collections.ObjectModel;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Projects the current folder's original image nodes without changing export checks or preview ownership.</summary>
/// <remarks>The presentation thread owns this adapter. Its caller retains the exact source snapshot and
/// stops admitting native events before source retirement. Filtering never opens files or acquires leases.</remarks>
internal sealed class AssetGalleryProjection : IDisposable
{
    private readonly AssetTreeSelection _selection;
    private readonly BrowserFilterController<AssetNode> _filter = new(static node => [node.Name, node.VirtualPath]);
    private readonly HashSet<AssetNode> _members = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    /// <summary>Retains the existing check owner and restores the browser's current query without changing checks.</summary>
    /// <param name="selection">The exact attached source's check owner.</param>
    /// <param name="query">The retained native search text, independent of the source generation.</param>
    internal AssetGalleryProjection(AssetTreeSelection selection, string query)
    {
        ArgumentNullException.ThrowIfNull(selection);
        _selection = selection;
        _filter.SetFilter(query);
    }

    /// <summary>The original direct children in builder order, before filtering.</summary>
    internal IReadOnlyList<AssetNode> Items { get; private set; } = Array.Empty<AssetNode>();
    /// <summary>The shared filter's retained collection of original nodes.</summary>
    internal ReadOnlyObservableCollection<AssetNode> VisibleItems => _filter.VisibleItems;
    /// <summary>The exact folder currently projected; null before navigation and after disposal.</summary>
    internal AssetNode? Folder { get; private set; }
    /// <summary>The retained gallery focus, including when search hides it; separate from the tree's preview.</summary>
    internal AssetNode? Focus { get; private set; }
    /// <summary>The focused row if visible; hidden focus remains available when the query is cleared.</summary>
    internal AssetNode? VisibleFocus => Focus is { } node && VisibleItems.Contains(node) ? node : null;
    /// <summary>The count of direct files outside the existing Texture/Sprite thumbnail scope.</summary>
    internal int OtherCount { get; private set; }
    /// <summary>Whether the borrowed source still admits commands.</summary>
    private bool IsCurrent => !_disposed && !_selection.Checks.Snapshot.CancellationToken.IsCancellationRequested;

    /// <summary>Changes only to an exact current folder; revisiting the same folder preserves tiles and focus.</summary>
    /// <param name="folder">An original folder in the attached immutable tree.</param>
    /// <returns>True only when the gallery scope changed; rejected and same-folder requests leave it untouched.</returns>
    internal bool TryShowFolder(AssetNode folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!IsCurrent || folder.Kind != AssetNodeKind.Folder || ReferenceEquals(Folder, folder) ||
            !_selection.ContainsCurrentNode(_selection.Checks.Snapshot, folder)) return false;
        var eligible = folder.Children.Where(node =>
            _selection.ContainsCurrentNode(_selection.Checks.Snapshot, node) && AssetThumbnailSource.CanRender(node)).ToArray();
        _filter.ReplaceItems(eligible);
        Items = Array.AsReadOnly(eligible);
        _members.Clear();
        _members.UnionWith(eligible);
        OtherCount = folder.Children.Count(node => node.Kind != AssetNodeKind.Folder && !AssetThumbnailSource.CanRender(node));
        Folder = folder;
        Focus = null;
        return true;
    }

    /// <summary>Filters names and original relative paths through the shared literal case-insensitive search.</summary>
    /// <param name="query">The exact entered text; no trimming, recursive enumeration or machine identity changes.</param>
    /// <returns>Whether the source still admitted the query.</returns>
    internal bool TrySetQuery(string query)
    {
        if (!IsCurrent) return false;
        _filter.SetFilter(query);
        return true;
    }

    /// <summary>Records only a visible original row without opening a preview or changing any export check.</summary>
    /// <param name="node">The row selected by the native gallery.</param>
    /// <returns>Whether the exact row belongs to the currently visible source projection.</returns>
    internal bool TryFocus(AssetNode node)
    {
        if (!IsCurrent || !_members.Contains(node) || !VisibleItems.Contains(node)) return false;
        Focus = node;
        return true;
    }

    /// <summary>Forwards an exact gallery occurrence to the existing source-wide check owner, even if hidden.</summary>
    /// <param name="node">An original image node in this folder.</param>
    /// <param name="isChecked">The native boolean check command.</param>
    /// <returns>Whether the source and occurrence admitted the command.</returns>
    internal bool TrySetChecked(AssetNode node, bool isChecked)
    {
        if (!IsCurrent || !_members.Contains(node)) return false;
        // Two-way native bindings echo committed checks while the tree is notifying.
        // Read the owner: another node's display mirror may not have been updated yet.
        if (_selection.Checks.GetState(node) == isChecked) return true;
        _selection.SetChecked(_selection.Checks.Snapshot, node, isChecked);
        return true;
    }

    /// <summary>Releases only presentation references; the caller continues to own source lifetime and export checks.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Folder = null;
        Focus = null;
        Items = Array.Empty<AssetNode>();
        _members.Clear();
        OtherCount = 0;
        _filter.Dispose();
    }
}

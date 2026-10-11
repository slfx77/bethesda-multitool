using System.Collections.ObjectModel;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Projects the current folder's original leaf nodes without changing export checks or preview ownership.</summary>
/// <remarks>The presentation thread owns this adapter. Its caller retains the exact source snapshot and
/// stops admitting native events before source retirement. Filtering never opens files or acquires leases.
/// Every non-folder child is an item; picture kinds get artwork, the rest a kind glyph. The name search and
/// the type filter combine as AND, and both hide rows without touching checks or the retained focus.
/// A plugin whose actors are listed (<see cref="AssetActorBranch" />, plan slice A9) is a scope of its own: its
/// actors are the items, searched by name, path and Editor ID as the Actors tab searches, and never checked.</remarks>
internal sealed class AssetGalleryProjection : IDisposable
{
    private readonly AssetTreeSelection _selection;
    private readonly BrowserFilterController<AssetNode> _filter;
    private readonly HashSet<AssetNode> _members = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    /// <summary>Retains the existing check owner and restores the browser's current query and type filter without changing checks.</summary>
    /// <param name="selection">The exact attached source's check owner.</param>
    /// <param name="query">The retained native search text, independent of the source generation.</param>
    /// <param name="kinds">The retained type filter, independent of the source generation.</param>
    internal AssetGalleryProjection(AssetTreeSelection selection, string query, AssetKindFilter kinds)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(kinds);
        _selection = selection;
        _filter = new BrowserFilterController<AssetNode>(SearchFields);
        Kinds = kinds;
        _filter.SetFilter(query, Admits);
    }

    /// <summary>The original direct leaf children in builder order, before filtering; a plugin's actors in branch order.</summary>
    internal IReadOnlyList<AssetNode> Items { get; private set; } = Array.Empty<AssetNode>();
    /// <summary>The shared filter's retained collection of original nodes.</summary>
    internal ReadOnlyObservableCollection<AssetNode> VisibleItems => _filter.VisibleItems;
    /// <summary>The exact folder currently projected, or the plugin whose actors are; null before navigation and after disposal.</summary>
    internal AssetNode? Folder { get; private set; }
    /// <summary>The actors projected when the scope is a plugin's actor list; null for a folder scope.</summary>
    internal AssetActorBranch? Actors { get; private set; }
    /// <summary>The retained gallery focus, including when a filter hides it; separate from the tree's preview.</summary>
    internal AssetNode? Focus { get; private set; }
    /// <summary>The focused row if visible; hidden focus remains available when the query or filter admits it again.</summary>
    internal AssetNode? VisibleFocus => Focus is { } node && VisibleItems.Contains(node) ? node : null;
    /// <summary>The type filter currently applied, retained across folders.</summary>
    internal AssetKindFilter Kinds { get; private set; }
    /// <summary>The count of direct files the type filter excludes; zero when no kind is excluded.</summary>
    internal int OtherCount => Items.Count(node => !Kinds.Admits(node.Kind));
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
            node.Kind != AssetNodeKind.Folder && _selection.ContainsCurrentNode(_selection.Checks.Snapshot, node)).ToArray();
        Replace(folder, null, eligible);
        return true;
    }

    /// <summary>
    ///     Changes to a plugin's actor list (plan slice A9): the branch's actors in its order. Revisiting the same branch
    ///     preserves tiles and focus.
    /// </summary>
    /// <param name="actors">The actors a current plugin node of the attached tree lists.</param>
    /// <returns>True only when the gallery scope changed.</returns>
    internal bool TryShowActors(AssetActorBranch actors)
    {
        ArgumentNullException.ThrowIfNull(actors);
        if (!IsCurrent || ReferenceEquals(Actors, actors) ||
            !_selection.ContainsCurrentNode(_selection.Checks.Snapshot, actors.Plugin)) return false;
        Replace(actors.Plugin, actors, actors.Actors.ToArray());
        return true;
    }

    /// <summary>
    ///     The scope a node the tree selected opens: a folder shows its own files; a plugin whose actors are listed, or one
    ///     of those actors, shows the actors; any other leaf shows the folder it is in.
    /// </summary>
    /// <param name="node">The selected node.</param>
    /// <param name="actors">The actors a plugin node of the attached tree lists, or null.</param>
    /// <returns>True only when the gallery scope changed.</returns>
    internal bool TryShowScope(AssetNode node, AssetActorBranch? actors)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (actors is not null && (ReferenceEquals(node, actors.Plugin) || actors.Contains(node)))
        {
            return TryShowActors(actors);
        }

        return TryShowFolder(node.Kind == AssetNodeKind.Folder ? node : node.Parent ?? node);
    }

    /// <summary>Filters names and original relative paths through the shared literal case-insensitive search.</summary>
    /// <param name="query">The exact entered text; no trimming, recursive enumeration or machine identity changes.</param>
    /// <returns>Whether the source still admitted the query.</returns>
    internal bool TrySetQuery(string query)
    {
        if (!IsCurrent) return false;
        _filter.SetFilter(query, Admits);
        return true;
    }

    /// <summary>Applies a type filter to this and every later folder, keeping the query, the checks and the focus.</summary>
    /// <param name="kinds">The kinds to admit; hidden rows stay members and keep their checks.</param>
    /// <returns>Whether the source still admitted the filter.</returns>
    internal bool TrySetKinds(AssetKindFilter kinds)
    {
        ArgumentNullException.ThrowIfNull(kinds);
        if (!IsCurrent) return false;
        Kinds = kinds;
        _filter.SetFilter(_filter.Query, Admits);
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
    /// <param name="node">An original leaf node in this folder; an actor has no check and is refused.</param>
    /// <param name="isChecked">The native boolean check command.</param>
    /// <returns>Whether the source and occurrence admitted the command.</returns>
    internal bool TrySetChecked(AssetNode node, bool isChecked)
    {
        if (!IsCurrent || !_members.Contains(node) || !_selection.Checks.ContainsNode(node)) return false;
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
        Actors = null;
        Focus = null;
        Items = Array.Empty<AssetNode>();
        _members.Clear();
        _filter.Dispose();
    }

    /// <summary>Replaces the scope's items, its members and its focus in one step.</summary>
    /// <param name="scope">The folder, or the plugin whose actors are listed.</param>
    /// <param name="actors">The branch for an actor scope, else null.</param>
    /// <param name="eligible">The items in display order.</param>
    private void Replace(AssetNode scope, AssetActorBranch? actors, AssetNode[] eligible)
    {
        // Set first: the search fields of the new items read the branch.
        Actors = actors;
        _filter.ReplaceItems(eligible);
        Items = Array.AsReadOnly(eligible);
        _members.Clear();
        _members.UnionWith(eligible);
        Folder = scope;
        Focus = null;
    }

    /// <summary>The shared filter's search fields: a node's name and path, and an actor's Editor ID.</summary>
    /// <param name="node">An item.</param>
    /// <returns>The texts the search matches.</returns>
    private IEnumerable<string?> SearchFields(AssetNode node)
    {
        return [node.Name, node.VirtualPath, Actors?.EditorIdOf(node)];
    }

    /// <summary>The shared filter's eligibility predicate: the retained type filter, read at evaluation time.</summary>
    private bool Admits(AssetNode node) => Kinds.Admits(node.Kind);
}

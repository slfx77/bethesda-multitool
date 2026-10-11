namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Which nodes of one tree the asset tree view shows under a type filter. A leaf is visible when
///     its kind passes <see cref="AssetKindFilter.Admits(AssetNodeKind)" />; a folder is visible when any
///     descendant leaf is; the root is always visible. Computed once per filter change over the whole
///     immutable tree and then queried per folder, so the view can compare each folder's visible child
///     sequence against what it currently shows and touch only the folders that changed.
///     <para>
///         The actors a plugin node lists (<see cref="AssetActorBranch" />, plan slice A9) count as that plugin's
///         children here: an actor is visible when <see cref="AssetNodeKind.Actor" /> passes, and its plugin is visible
///         when either its own kind or one of its actors is, as a folder is. Actors are records, not files, so the file
///         counts leave them out.
///     </para>
///     <para>
///         Export checks live in <see cref="AssetTreeSelection" />, not here: hiding a node never
///         changes whether it is checked.
///     </para>
/// </summary>
internal sealed class AssetTreeVisibility
{
    private readonly AssetActorBranch? _actors;
    private readonly HashSet<AssetNode> _visible;

    private AssetTreeVisibility(HashSet<AssetNode> visible, int visibleFileCount, int totalFileCount,
        AssetActorBranch? actors)
    {
        _visible = visible;
        _actors = actors;
        VisibleFileCount = visibleFileCount;
        TotalFileCount = totalFileCount;
    }

    /// <summary>The number of leaves the filter admits; actors are not files and are not counted.</summary>
    internal int VisibleFileCount { get; }

    /// <summary>The number of leaves in the tree, filtered or not; actors are not files and are not counted.</summary>
    internal int TotalFileCount { get; }

    /// <summary>Evaluates <paramref name="filter" /> over every node under <paramref name="root" /> in one iterative pass.</summary>
    /// <param name="root">The tree root, which is always visible.</param>
    /// <param name="filter">The kinds to admit.</param>
    internal static AssetTreeVisibility Compute(AssetNode root, AssetKindFilter filter)
    {
        return Compute(root, filter, null);
    }

    /// <summary>
    ///     Evaluates <paramref name="filter" /> over every node under <paramref name="root" />, and over the actors a plugin
    ///     node of it lists, in one iterative pass.
    /// </summary>
    /// <param name="root">The tree root, which is always visible.</param>
    /// <param name="filter">The kinds to admit.</param>
    /// <param name="actors">The actors one plugin node of this tree lists, or null.</param>
    internal static AssetTreeVisibility Compute(AssetNode root, AssetKindFilter filter, AssetActorBranch? actors)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(filter);

        // Pre-order collection, then a reverse sweep: every child precedes its parent in the reversed
        // list, which is the post-order a folder needs to know whether any descendant is visible.
        var preOrder = new List<AssetNode>();
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            preOrder.Add(node);
            foreach (var child in ChildrenOf(node, actors))
            {
                pending.Push(child);
            }
        }

        var visible = new HashSet<AssetNode>(ReferenceEqualityComparer.Instance);
        var visibleFiles = 0;
        var totalFiles = 0;
        for (var index = preOrder.Count - 1; index >= 0; index--)
        {
            var node = preOrder[index];
            var isVisible = false;
            if (node.Kind != AssetNodeKind.Folder)
            {
                isVisible = filter.Admits(node.Kind);
                if (node.Kind != AssetNodeKind.Actor)
                {
                    totalFiles++;
                    if (isVisible)
                    {
                        visibleFiles++;
                    }
                }
            }

            if (!isVisible)
            {
                foreach (var child in ChildrenOf(node, actors))
                {
                    if (visible.Contains(child))
                    {
                        isVisible = true;
                        break;
                    }
                }
            }

            if (isVisible || ReferenceEquals(node, root))
            {
                visible.Add(node);
            }
        }

        return new AssetTreeVisibility(visible, visibleFiles, totalFiles, actors);
    }

    /// <summary>Whether the view shows <paramref name="node" />; the root always, a folder only with a visible descendant.</summary>
    /// <param name="node">A node of the computed tree; any other node reads as hidden.</param>
    internal bool IsVisible(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _visible.Contains(node);
    }

    /// <summary>The visible direct children of <paramref name="folder" /> in builder order; a plugin's listed actors in branch order.</summary>
    /// <param name="folder">A node of the computed tree; a leaf has no children.</param>
    internal IReadOnlyList<AssetNode> VisibleChildren(AssetNode folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var children = new List<AssetNode>();
        foreach (var child in ChildrenOf(folder, _actors))
        {
            if (_visible.Contains(child))
            {
                children.Add(child);
            }
        }

        return children.AsReadOnly();
    }

    /// <summary>A node's children in the tree, followed by the actors it lists when it is the branch's plugin.</summary>
    /// <param name="node">Any node.</param>
    /// <param name="actors">The branch, or null.</param>
    /// <returns>The children to walk.</returns>
    private static IEnumerable<AssetNode> ChildrenOf(AssetNode node, AssetActorBranch? actors)
    {
        return actors is not null && ReferenceEquals(node, actors.Plugin)
            ? node.Children.Concat(actors.Actors)
            : node.Children;
    }
}

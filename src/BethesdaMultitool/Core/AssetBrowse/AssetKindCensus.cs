namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Counts the leaves of each kind under a tree root, so the type-filter flyout can list only the
///     kinds a source actually contains, and counts those kinds again over the leaves one view filters,
///     so each option's number matches what that view shows.
/// </summary>
internal static class AssetKindCensus
{
    /// <summary>One counter slot per defined kind value, indexed by the enum's integer value.</summary>
    private static readonly int KindSlots = Enum.GetValues<AssetNodeKind>().Max(static kind => (int)kind) + 1;

    /// <summary>
    ///     The kinds present under <paramref name="root" /> with their leaf counts, in
    ///     <see cref="AssetKindFilter.FilterableKinds" /> order; kinds with no leaves are omitted and
    ///     folders are never counted. The walk is iterative, so a pathologically deep tree cannot
    ///     overflow the stack.
    /// </summary>
    /// <param name="root">The tree to census; usually the session root.</param>
    internal static IReadOnlyList<AssetKindCount> Present(AssetNode root)
    {
        return Present(root, null);
    }

    /// <summary>
    ///     The kinds present under <paramref name="root" /> as <see cref="Present(AssetNode)" /> counts them, plus the actors
    ///     a plugin node of the tree lists (plan slice A9), so the type filter can offer Actors with their count.
    /// </summary>
    /// <param name="root">The tree to census; usually the session root.</param>
    /// <param name="actors">The actors a plugin node of this tree lists, or null.</param>
    internal static IReadOnlyList<AssetKindCount> Present(AssetNode root, AssetActorBranch? actors)
    {
        ArgumentNullException.ThrowIfNull(root);
        var counts = new int[KindSlots];
        var pending = new Stack<AssetNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind != AssetNodeKind.Folder)
            {
                counts[(int)node.Kind]++;
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        if (actors is not null)
        {
            counts[(int)AssetNodeKind.Actor] += actors.Actors.Count;
        }

        var present = new List<AssetKindCount>();
        foreach (var kind in AssetKindFilter.FilterableKinds)
        {
            var count = counts[(int)kind];
            if (count > 0)
            {
                present.Add(new AssetKindCount(kind, count));
            }
        }

        return present.AsReadOnly();
    }

    /// <summary>
    ///     Counts exactly the leaves one view filters, one row per listed kind in the listed order, zero included,
    ///     so the filter's numbers describe what its checkboxes hide in that view rather than in the whole source.
    ///     <para>
    ///         The LIST of kinds stays the source's (<see cref="Present(AssetNode)" />). The Shared selection forgets an option
    ///         that disappears and checks it again when it returns, so listing only the open folder's kinds would
    ///         silently show a kind again that the user had hidden. Only the counts follow the view.
    ///     </para>
    /// </summary>
    /// <param name="listed">The kinds the filter lists, usually those <see cref="Present(AssetNode)" /> found; each a distinct leaf kind.</param>
    /// <param name="scope">The leaves the view filters, such as the gallery folder's direct files; folders are not counted.</param>
    /// <returns>One count per listed kind, in the listed order. A scope leaf whose kind is not listed is not counted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A listed kind is a folder or not a defined kind.</exception>
    /// <exception cref="ArgumentException">A kind is listed twice, or the scope contains a null node.</exception>
    internal static IReadOnlyList<AssetKindCount> Scoped(IReadOnlyList<AssetNodeKind> listed, IEnumerable<AssetNode> scope)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(scope);
        var isListed = new bool[KindSlots];
        foreach (var kind in listed)
        {
            if (kind == AssetNodeKind.Folder || !Enum.IsDefined(kind))
            {
                throw new ArgumentOutOfRangeException(nameof(listed), kind, "Only leaf kinds can be listed.");
            }

            if (isListed[(int)kind])
            {
                throw new ArgumentException("A kind can be listed only once.", nameof(listed));
            }

            isListed[(int)kind] = true;
        }

        var counts = new int[KindSlots];
        foreach (var node in scope)
        {
            if (node is null)
            {
                throw new ArgumentException("The scope cannot contain a null node.", nameof(scope));
            }

            if (node.Kind != AssetNodeKind.Folder)
            {
                counts[(int)node.Kind]++;
            }
        }

        var scoped = new AssetKindCount[listed.Count];
        for (var index = 0; index < scoped.Length; index++)
        {
            scoped[index] = new AssetKindCount(listed[index], counts[(int)listed[index]]);
        }

        return Array.AsReadOnly(scoped);
    }
}

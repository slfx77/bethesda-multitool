namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the classic 2D Maps pane found for each file of a source with no world adapter (a source opened outside an
///     installed game): the name rule (<see cref="AssetLevel2DSource.CanOpen" />) and the outcome of the pane's last
///     finished load of the file. It decides whether the Assets pane shows the Map Viewer card or the file's own preview
///     (<see cref="AssetMapTarget.Resolve" />), by the owner's rule of 2026-10-27: "Keep the preview if the map viewer is
///     unable to open such a file. Show a card otherwise."
/// </summary>
/// <remarks>
///     <para>
///         The pane's load already runs for every selection of such a file (the Assets pane starts it just before it
///         chooses the preview), so the answer costs no read of its own and cannot drift from what the Maps pane shows: it
///         is what the Maps pane shows. Until a load of the file finishes, the file is
///         <see cref="AssetLevel2DOpenState.Unknown" />; a superseded load records nothing.
///     </para>
///     <para>
///         Keyed by node identity: <see cref="AssetNode" /> does not override equality, and a node with the same path in
///         another opening's tree is another file. Cleared when the source closes. Not thread-safe: use the UI thread.
///     </para>
/// </remarks>
internal sealed class AssetLevel2DOpenStates
{
    private readonly Dictionary<AssetNode, bool> _opened = new(ReferenceEqualityComparer.Instance);

    /// <summary>What the pane says about a node now.</summary>
    /// <param name="node">The node.</param>
    /// <returns>
    ///     <see cref="AssetLevel2DOpenState.NotAMap" /> for a folder, an actor or a file the pane does not draw by its
    ///     name; otherwise the last finished load's outcome, or <see cref="AssetLevel2DOpenState.Unknown" /> before one.
    /// </returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal AssetLevel2DOpenState StateOf(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind is AssetNodeKind.Folder or AssetNodeKind.Actor || !AssetLevel2DSource.CanOpen(node))
        {
            return AssetLevel2DOpenState.NotAMap;
        }

        if (!_opened.TryGetValue(node, out var opened))
        {
            return AssetLevel2DOpenState.Unknown;
        }

        return opened ? AssetLevel2DOpenState.Opens : AssetLevel2DOpenState.Refused;
    }

    /// <summary>Records a finished load of the pane; the last one wins.</summary>
    /// <param name="node">The loaded file.</param>
    /// <param name="opened">Whether the pane shows it.</param>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal void Record(AssetNode node, bool opened)
    {
        ArgumentNullException.ThrowIfNull(node);
        _opened[node] = opened;
    }

    /// <summary>Forgets every outcome, when the source closes.</summary>
    internal void Clear()
    {
        _opened.Clear();
    }
}

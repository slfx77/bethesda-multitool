using BethesdaMultitool.Core.AssetBrowse;

namespace BethesdaMultitool;

/// <summary>Admits only the current source's prepared selection and its own nodes.</summary>
public sealed partial class AssetBrowserTab
{
    /// <summary>The prepared, nonretired selection; observing a hidden source never starts its indexing.</summary>
    private AssetTreeSelection? CurrentAssetSelection =>
        !_disposed && !_sourceClosing && _selection is { IsPrepared: true } selection &&
        ReferenceEquals(selection.Snapshot, _sourceSnapshot) && ReferenceEquals(selection.Session, _session) &&
        !selection.Snapshot.CancellationToken.IsCancellationRequested
            ? selection : null;

    /// <summary>Rejects delayed preview and thumbnail events before they can use current-source bytes.</summary>
    /// <param name="node">The original object carried by the tree or gallery.</param>
    /// <returns>Whether this node belongs to the currently attached source and fixed topology.</returns>
    private bool IsCurrentAssetNode(AssetNode node) => CurrentAssetSelection is { } selection &&
        selection.ContainsCurrentNode(selection.Checks.Snapshot, node);
}

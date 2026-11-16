using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Adapts one complete Bethesda tree to shared export checks without owning focus or source lifetime.</summary>
/// <remarks>
/// The caller retains the existing browser snapshot. Paths preserve the builder's first-hit, case-insensitive
/// VFS identity; archive leaves remain opaque. Late discovery requires a new source tree and adapter.
/// Shared path normalization also removes dot/empty segments. Conflicting canonical identities are rejected
/// explicitly, rather than silently choosing between VFS-distinct spellings that would target the same export path.
/// </remarks>
internal sealed class AssetTreeSelection
{
    /// <summary>Builds the fixed check topology once, retaining a failed preparation for the same opening.</summary>
    private readonly Lazy<PreparedSelection> _prepared;

    /// <summary>Attaches the tree belonging to this exact retained Bethesda source opening, initially unchecked.</summary>
    /// <param name="snapshot">The existing window source snapshot, already retained by the caller.</param>
    /// <param name="deferPreparation">Wait for Assets presentation or a check/export operation before indexing nodes.</param>
    internal AssetTreeSelection(BrowserSnapshot snapshot, bool deferPreparation = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Source is not BethesdaBrowseSource source)
        {
            throw new ArgumentException("Selection requires a Bethesda source tree.", nameof(snapshot));
        }
        Snapshot = snapshot;
        Session = source.Session;
        _prepared = new Lazy<PreparedSelection>(() => BuildSelection(snapshot, source));
        if (!deferPreparation)
        {
            Prepare();
        }
    }

    /// <summary>Builds indices before publishing unchecked node state; a rejected topology changes no node.</summary>
    private static PreparedSelection BuildSelection(BrowserSnapshot snapshot, BethesdaBrowseSource source)
    {
        var exportNodes = new Dictionary<string, AssetNode>(source.PathComparer);
        var nodes = new List<AssetNode>();
        var checks = new AssetCheckSelection<AssetNode>(snapshot, [source.Session.Root], static node => node.Children,
            node =>
            {
                nodes.Add(node);
                if (!node.IsExtractable)
                {
                    return null;
                }
                var identity = new AssetReference(source.Id, node.VirtualPath);
                exportNodes.Add(identity.Path, node);
                return identity;
            });
        foreach (var node in nodes)
        {
            node.SetCheckState(false);
        }
        checks.Changed += OnChecksChanged;
        return new PreparedSelection(checks, exportNodes);
    }

    /// <summary>The borrowed opening; reading its identity never prepares checks or acquires a lease.</summary>
    internal BrowserSnapshot Snapshot { get; }

    /// <summary>The original session and fixed tree; the adapter never disposes its filesystem.</summary>
    internal AssetBrowseSession Session { get; }

    /// <summary>Whether this opening has successfully built its check and export indices.</summary>
    internal bool IsPrepared => _prepared.IsValueCreated;

    /// <summary>Prepares the opening once, without clearing checks on a later presentation.</summary>
    internal void Prepare() => _ = _prepared.Value;

    /// <summary>The actual shared controller, independent of current preview and visible gallery rows.</summary>
    internal AssetCheckSelection<AssetNode> Checks => _prepared.Value.Checks;

    /// <summary>The fixed number of extractable leaves, counted once while identities are attached.</summary>
    internal int FileCount => _prepared.Value.ExportNodes.Count;

    /// <summary>Admits only exact current tree objects, rejecting reused paths from a different source opening.</summary>
    /// <param name="currentSnapshot">The source currently published by the caller.</param>
    /// <param name="node">The object carried by a native tree or gallery event.</param>
    /// <returns>Whether the nonretired snapshot and node both belong to this adapter.</returns>
    internal bool ContainsCurrentNode(BrowserSnapshot currentSnapshot, AssetNode node) =>
        ReferenceEquals(currentSnapshot, Snapshot) && !currentSnapshot.CancellationToken.IsCancellationRequested &&
        Checks.ContainsNode(node);

    /// <summary>Maps the native tristate cycle's null command to the existing Bethesda clear behavior.</summary>
    /// <param name="currentSnapshot">The currently published source opening.</param>
    /// <param name="node">The exact attached node to change, together with its descendants.</param>
    /// <param name="isChecked">The native requested value; null clears rather than selecting a nullable leaf.</param>
    internal void SetChecked(BrowserSnapshot currentSnapshot, AssetNode node, bool? isChecked) =>
        RequireSelection(currentSnapshot).Checks.SetChecked(currentSnapshot, node, isChecked ?? false);

    /// <summary>Captures original nodes once in tree order for export through the caller's retained source.</summary>
    /// <param name="currentSnapshot">The exact source already retained by the export caller's lease.</param>
    /// <returns>An immutable selection unaffected by later check commands or source replacement.</returns>
    internal IReadOnlyList<AssetNode> CaptureSelected(BrowserSnapshot currentSnapshot)
    {
        var prepared = RequireSelection(currentSnapshot);
        return Array.AsReadOnly(prepared.Checks.CaptureSelected(currentSnapshot)
            .Select(identity => prepared.ExportNodes[identity.Path]).ToArray());
    }

    /// <summary>Rejects a foreign or retired request before it can prepare or reset this opening's nodes.</summary>
    private PreparedSelection RequireSelection(BrowserSnapshot currentSnapshot)
    {
        if (!ReferenceEquals(currentSnapshot, Snapshot) || Snapshot.CancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("The asset selection belongs to another or retired source opening.");
        }
        return _prepared.Value;
    }

    /// <summary>The successfully prepared topology and its original export paths.</summary>
    private sealed record PreparedSelection(AssetCheckSelection<AssetNode> Checks,
        Dictionary<string, AssetNode> ExportNodes);

    /// <summary>Mirrors only final changed states; recursive propagation and counts remain shared responsibilities.</summary>
    /// <param name="sender">The attached shared controller.</param>
    /// <param name="args">The coherent committed change batch, including ancestor states.</param>
    private static void OnChecksChanged(object? sender, AssetChecksChangedEventArgs<AssetNode> args)
    {
        foreach (var change in args.Changes) change.Node.SetCheckState(change.IsChecked);
    }
}

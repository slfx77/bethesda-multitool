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
    private readonly Lazy<PreparedSelection> _index;
    private readonly HashSet<AssetNode> _recursiveArchives = new(ReferenceEqualityComparer.Instance);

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
        _index = new Lazy<PreparedSelection>(() => BuildSelection(snapshot, source));
        _prepared = new Lazy<PreparedSelection>(() =>
        {
            var index = _index.Value;
            // Reset existing check mirrors on their presentation thread, after the topology validated.
            var pending = new Stack<AssetNode>();
            pending.Push(Session.Root);
            while (pending.TryPop(out var node))
            {
                node.SetCheckState(false);
                foreach (var child in node.Children) pending.Push(child);
            }
            index.Checks.Changed += OnChecksChanged;
            return index;
        });
        if (!deferPreparation)
        {
            Prepare();
        }
    }

    /// <summary>Builds indices before publishing unchecked node state; a rejected topology changes no node.</summary>
    private static PreparedSelection BuildSelection(BrowserSnapshot snapshot, BethesdaBrowseSource source)
    {
        var exportNodes = new Dictionary<string, AssetNode>(source.PathComparer);
        var modelAddresses = new Dictionary<string, AssetNode>(StringComparer.Ordinal);
        var kinds = new HashSet<AssetNodeKind>();
        var checks = new AssetCheckSelection<AssetNode>(snapshot, [source.Session.Root], static node => node.Children,
            node =>
            {
                snapshot.CancellationToken.ThrowIfCancellationRequested();
                if (node.Kind != AssetNodeKind.Folder) kinds.Add(node.Kind);
                if (!node.IsExtractable)
                {
                    return null;
                }
                var identity = new AssetReference(source.Id, node.VirtualPath);
                exportNodes.Add(identity.Path, node);
                if (node.ModelAddress is { } address) modelAddresses.TryAdd(address, node);
                return identity;
            });
        return new PreparedSelection(checks, exportNodes, modelAddresses, kinds, AssetGalleryColumns.ForSource(source.Session.Root));
    }

    /// <summary>The borrowed opening; reading its identity never prepares checks or acquires a lease.</summary>
    internal BrowserSnapshot Snapshot { get; }

    /// <summary>The original session and fixed tree; the adapter never disposes its filesystem.</summary>
    internal AssetBrowseSession Session { get; }

    /// <summary>Whether this opening has successfully built its check and export indices.</summary>
    internal bool IsPrepared => _prepared.IsValueCreated;

    /// <summary>Prepares the opening once, without clearing checks on a later presentation.</summary>
    internal void Prepare() => _ = _prepared.Value;

    /// <summary>Builds immutable source indices on a worker before publishing any check or native control.</summary>
    internal void PrepareIndex() => _ = _index.Value;

    /// <summary>Finds a record's asset path or pack model address without changing any checks.</summary>
    internal AssetNode? ResolveRecordAsset(BrowserSnapshot snapshot, string virtualPath, bool isModelAddress = false)
    {
        if (!ReferenceEquals(snapshot, Snapshot) || snapshot.CancellationToken.IsCancellationRequested ||
            string.IsNullOrWhiteSpace(virtualPath)) return null;
        if (isModelAddress) return _index.Value.ModelAddresses.GetValueOrDefault(virtualPath);

        string path;
        try
        {
            path = AssetPath.Normalize(virtualPath.Trim().TrimStart('/', '\\'));
        }
        catch (ArgumentException)
        {
            return null;
        }
        var nodes = _index.Value.ExportNodes;
        if (nodes.TryGetValue(path, out var exact)) return exact;
        if (path.StartsWith("Data/", StringComparison.OrdinalIgnoreCase)) path = path[5..];
        else if (path.StartsWith("Data Files/", StringComparison.OrdinalIgnoreCase)) path = path[11..];
        if (nodes.TryGetValue(path, out exact)) return exact;
        if (Session.FileSystem is DumpAssetFileSystem dump)
        {
            foreach (var mounted in dump.RecordAssetPaths(path))
                if (nodes.TryGetValue(mounted, out var node)) return node;
        }
        return null;
    }

    /// <summary>The actual shared controller, independent of current preview and visible gallery rows.</summary>
    internal AssetCheckSelection<AssetNode> Checks => _prepared.Value.Checks;

    /// <summary>The fixed number of extractable leaves, counted once while identities are attached.</summary>
    internal int FileCount => _prepared.Value.ExportNodes.Count;

    internal IReadOnlyList<AssetGalleryColumn> SourceColumns => _index.Value.Columns;

    internal AssetNodeKind[] PresentKinds(bool includeActors) => AssetKindFilter.FilterableKinds
        .Where(kind => _index.Value.Kinds.Contains(kind) || (includeActors && kind == AssetNodeKind.Actor)).ToArray();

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

    /// <summary>Adds the folder's original descendants and marks its archive leaves for recursive extraction.</summary>
    internal void SelectFolderContents(BrowserSnapshot currentSnapshot, AssetNode folder)
    {
        var checks = RequireSelection(currentSnapshot).Checks;
        if (folder.Kind != AssetNodeKind.Folder || !checks.ContainsNode(folder)) return;
        var pending = new Stack<AssetNode>();
        pending.Push(folder);
        while (pending.TryPop(out var node))
        {
            if (node.Kind == AssetNodeKind.Archive) _recursiveArchives.Add(node);
            foreach (var child in node.Children) pending.Push(child);
        }
        checks.SetChecked(currentSnapshot, folder, true);
    }

    /// <summary>Freezes the exact checked archives covered by a folder selection for the active export.</summary>
    internal IReadOnlySet<AssetNode>? CaptureRecursiveArchiveNodes(BrowserSnapshot currentSnapshot)
    {
        _ = RequireSelection(currentSnapshot);
        return _recursiveArchives.Count == 0 ? null : new HashSet<AssetNode>(_recursiveArchives, ReferenceEqualityComparer.Instance);
    }

    /// <summary>Captures original nodes once in tree order for export through the caller's retained source.</summary>
    /// <param name="currentSnapshot">The exact source already retained by the export caller's lease.</param>
    /// <returns>An immutable selection unaffected by later check commands or source replacement.</returns>
    internal IReadOnlyList<AssetNode> CaptureSelected(BrowserSnapshot currentSnapshot)
    {
        var prepared = RequireSelection(currentSnapshot);
        return Array.AsReadOnly(prepared.Checks.CaptureSelected(currentSnapshot)
            .Select(identity => prepared.ExportNodes[identity.Path]).ToArray());
    }

    // Archive navigation retires the source tree. Keep value identities, never nodes or a source lease.
    internal readonly record struct ArchiveReturnCheck(string VirtualPath, AssetNodeKind Kind, string Source,
        long Size, DateTime? LastWriteTimeUtc, bool Recursive);

    internal ArchiveReturnCheck[] CaptureArchiveReturnChecks(BrowserSnapshot currentSnapshot) =>
        CaptureSelected(currentSnapshot).Select(node => new ArchiveReturnCheck(
            node.VirtualPath, node.Kind, node.Source, node.Size, node.LastWriteTimeUtc,
            _recursiveArchives.Contains(node))).ToArray();

    internal void RestoreArchiveReturnChecks(BrowserSnapshot currentSnapshot,
        IReadOnlyList<ArchiveReturnCheck> savedChecks)
    {
        var prepared = RequireSelection(currentSnapshot);
        var changes = new List<AssetCheckChange<AssetNode>>(savedChecks.Count);
        foreach (var saved in savedChecks)
        {
            if (!prepared.ExportNodes.TryGetValue(AssetPath.Normalize(saved.VirtualPath), out var node) ||
                node.Kind != saved.Kind || node.Size != saved.Size || node.LastWriteTimeUtc != saved.LastWriteTimeUtc ||
                !ExploreSourcePlan.PathComparer.Equals(node.Source, saved.Source))
            {
                continue;
            }

            changes.Add(new AssetCheckChange<AssetNode>(node, true));
            if (saved.Recursive) _recursiveArchives.Add(node);
        }

        prepared.Checks.Apply(currentSnapshot, changes);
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
        Dictionary<string, AssetNode> ExportNodes, Dictionary<string, AssetNode> ModelAddresses,
        HashSet<AssetNodeKind> Kinds, IReadOnlyList<AssetGalleryColumn> Columns);

    /// <summary>Publishes the committed batch after all display mirrors have been updated.</summary>
    internal event EventHandler<AssetChecksChangedEventArgs<AssetNode>>? SelectionChanged;

    /// <summary>Mirrors only final changed states; recursive propagation and counts remain shared responsibilities.</summary>
    /// <param name="sender">The attached shared controller.</param>
    /// <param name="args">The coherent committed change batch, including ancestor states.</param>
    private void OnChecksChanged(object? sender, AssetChecksChangedEventArgs<AssetNode> args)
    {
        foreach (var change in args.Changes)
        {
            change.Node.SetCheckState(change.IsChecked);
            if (change.IsChecked != true && change.Node.Kind == AssetNodeKind.Archive)
                _recursiveArchives.Remove(change.Node);
        }
        SelectionChanged?.Invoke(this, args);
    }
}

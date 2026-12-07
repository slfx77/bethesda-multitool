using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Requests a new source opening for an original loose archive or a member of the current VFS.</summary>
/// <remarks>The workspace must recheck the exact snapshot before replacing its source. This request owns
/// no lease or copied payload, and never interprets an archive's virtual entry as a physical file.</remarks>
internal sealed record AssetArchiveOpenRequest
{
    private AssetArchiveOpenRequest(BrowserSnapshot snapshot, AssetNode node, string path, bool embedded)
    {
        Snapshot = snapshot;
        Node = node;
        Path = path;
        IsEmbedded = embedded;
    }

    /// <summary>The exact opening which supplied the selected occurrence.</summary>
    internal BrowserSnapshot Snapshot { get; }
    /// <summary>The original immutable tree node, not a recreated same-path selection.</summary>
    internal AssetNode Node { get; }
    /// <summary>The loose archive's absolute path or the display identity of an embedded member.</summary>
    internal string Path { get; }
    internal bool IsEmbedded { get; }

    /// <summary>Resolves only a current archive occurrence through known loose and ordered layered filesystem owners.</summary>
    /// <param name="selection">The existing fixed-tree selection owner.</param>
    /// <param name="snapshot">The snapshot currently published by the browser.</param>
    /// <param name="node">The original selected archive leaf.</param>
    /// <returns>A request for this occurrence, or null if it is missing, retired or foreign.</returns>
    internal static AssetArchiveOpenRequest? TryCreate(AssetTreeSelection selection, BrowserSnapshot snapshot, AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind != AssetNodeKind.Archive || !selection.ContainsCurrentNode(snapshot, node)) return null;
        var files = selection.Session.FileSystem;
        var entry = files.TryStat(node.VirtualPath);
        if (entry is null || !VfsPath.Comparer.Equals(entry.Path, node.VirtualPath) ||
            !string.Equals(entry.Source, node.Source, StringComparison.Ordinal)) return null;
        var path = ResolveLooseFile(files, node.VirtualPath);
        return new AssetArchiveOpenRequest(snapshot, node, path ?? NestedArchiveLabel.Format(node.Source, node.VirtualPath), path is null);
    }

    /// <summary>Stages only the invoked member, while its owning snapshot is leased, for path-based archive readers.</summary>
    internal async Task<StagedAssetArchive> StageAsync(string displayPath, CancellationToken token)
    {
        if (!IsEmbedded) throw new InvalidOperationException("Only an embedded archive needs staging.");
        await using var lease = Snapshot.AcquireLease();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, Snapshot.CancellationToken);
        var files = ((BethesdaBrowseSource)Snapshot.Source).Session.FileSystem;
        var directory = Directory.CreateTempSubdirectory("bmt-browse-archive-");
        try
        {
            var path = AssetExportService.ResolveDestination(directory.FullName, Node.Name);
            await using var output = File.Create(path);
            await AssetSelectionExtraction.CopySelectedAsync(files, Node, output, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            return new StagedAssetArchive(directory, path, displayPath);
        }
        catch
        {
            directory.Delete(true);
            throw;
        }
    }

    /// <summary>Preserves the first metadata winner; an opaque or archive-backed higher layer never falls through.</summary>
    /// <param name="filesystem">The actual source owner, not its diagnostic label.</param>
    /// <param name="virtualPath">The original current node's virtual path spelling.</param>
    /// <returns>The current physical loose path when its known owner supplies matching provenance.</returns>
    internal static string? ResolveLooseFile(IGameFileSystem filesystem, string virtualPath)
    {
        if (filesystem is DumpAssetFileSystem dump) return dump.ResolveDonorFile(virtualPath);
        if (filesystem is PrefixedFileSystem mount && mount.TryUnwrap(virtualPath, out var inner, out var path))
            return ResolveLooseFile(inner, path);
        if (filesystem is LayeredGameFileSystem layered)
        {
            foreach (var layer in layered.Layers)
            {
                if (layer.TryStat(virtualPath) is not null) return ResolveLooseFile(layer, virtualPath);
            }
            return null;
        }

        if (filesystem is not LooseFileSystem loose || loose.TryStat(virtualPath) is not { } entry ||
            !string.Equals(entry.Source, loose.Label, StringComparison.Ordinal) ||
            !VfsPath.Comparer.Equals(entry.Path, virtualPath)) return null;

        var relative = entry.Path.Replace('\\', System.IO.Path.DirectorySeparatorChar);
        if (System.IO.Path.IsPathRooted(relative) || relative.Split(System.IO.Path.DirectorySeparatorChar).Contains("..")) return null;
        var fullPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(loose.Label, relative));
        var scoped = System.IO.Path.GetRelativePath(loose.Label, fullPath);
        return System.IO.Path.IsPathRooted(scoped) || scoped.Split(System.IO.Path.DirectorySeparatorChar).Contains("..")
            ? null
            : fullPath;
    }
}

internal sealed class StagedAssetArchive(DirectoryInfo directory, string path, string displayPath) : IDisposable
{
    internal string Path { get; } = path;
    internal string DisplayPath { get; } = displayPath;
    public void Dispose()
    {
        try { directory.Delete(true); }
        catch (DirectoryNotFoundException) { } // An earlier cleanup already reclaimed this stage.
    }
}

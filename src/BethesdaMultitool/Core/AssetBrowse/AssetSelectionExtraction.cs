using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Converts the checked occurrences against their retained browse source, then publishes complete files.</summary>
internal static class AssetSelectionExtraction
{
    internal static Task RunAsync(AssetBrowseSession session, IReadOnlyList<AssetNode> nodes,
        AssetExtractionOptions options, string root, bool overwrite, IProgress<AssetExportResult> progress,
        Action<Exception> captureFailure, CancellationToken token) => Task.Run(async () =>
    {
        var job = new AssetExtractionJob(options, root, overwrite, progress, captureFailure, token);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            await job.ExtractAsync(session, node, string.Empty, 0);
        }
    }, token);

    internal static async Task CopySelectedAsync(IGameFileSystem filesystem, AssetNode node, Stream output,
        CancellationToken cancellationToken, string? physical = null)
    {
        using var input = physical is not null ? File.OpenRead(physical)
            : (filesystem as ArchiveFileSystem)?.TryOpenStreamingRead(node.VirtualPath);
        if (input is not null)
        {
            if (input.Length != node.Size) throw new IOException("The selected file size changed.");
            await input.CopyToAsync(output, cancellationToken);
        }
        else await output.WriteAsync(ReadSelected(filesystem, node), cancellationToken);
    }

    internal static byte[] ReadSelected(IGameFileSystem filesystem, AssetNode node)
    {
        var read = filesystem.TryReadAllBytesBounded(node.VirtualPath, AssetExportService.MaximumPayloadBytes)
            ?? throw new IOException("Asset unavailable or over the extraction size limit.");
        if (!string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal))
            throw new IOException("The selected source no longer supplies this file.");
        return read.Data;
    }
}

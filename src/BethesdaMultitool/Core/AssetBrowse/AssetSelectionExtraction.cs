using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Converts the checked occurrences against their retained browse source, then publishes complete files.</summary>
internal static class AssetSelectionExtraction
{
    /// <summary>
    ///     Extracts the checked nodes in order off the calling thread. With Convert textures on, each PS3 .ddx whose .dds
    ///     twin is checked too is written as stored (<see cref="AssetArchiveTwins" />), decided before anything is
    ///     written.
    /// </summary>
    /// <param name="session">The retained browse source.</param>
    /// <param name="nodes">The checked nodes.</param>
    /// <param name="options">The conversion options.</param>
    /// <param name="root">The destination folder.</param>
    /// <param name="overwrite">Whether an existing output may be replaced.</param>
    /// <param name="progress">Told each result, members of an expanded archive included.</param>
    /// <param name="captureFailure">Told each failure.</param>
    /// <param name="token">Stops the run.</param>
    /// <param name="started">Told a node's index before it is extracted, or null.</param>
    /// <returns>Completion after the last node.</returns>
    internal static Task RunAsync(AssetBrowseSession session, IReadOnlyList<AssetNode> nodes,
        AssetExtractionOptions options, string root, bool overwrite, IProgress<AssetExportResult> progress,
        Action<Exception> captureFailure, CancellationToken token, IProgress<int>? started = null) => Task.Run(async () =>
    {
        var job = new AssetExtractionJob(options, root, overwrite, progress, captureFailure, token);
        if (options.Texture is not null)
        {
            job.KeepArchiveTwins(AssetArchiveTwins.Find(nodes, AssetArchiveTwins.HeadReader(session.FileSystem)));
        }

        for (var index = 0; index < nodes.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            started?.Report(index);
            await job.ExtractAsync(session, nodes[index], string.Empty, 0);
        }
    }, token);

    internal static async Task CopySelectedAsync(IGameFileSystem filesystem, AssetNode node, Stream output,
        CancellationToken cancellationToken, string? physical = null)
    {
        using var input = physical is not null ? File.OpenRead(physical)
            : OblivionPspModelFileSystem.ArchiveOf(filesystem)?.TryOpenStreamingRead(node.VirtualPath);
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

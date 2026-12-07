using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Media.Models.Import;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Converts the checked occurrences against their retained browse source, then publishes complete files.</summary>
internal static partial class AssetSelectionExtraction
{
    internal static Task RunAsync(AssetBrowseSession session, IReadOnlyList<AssetNode> nodes,
        AssetExtractionOptions options, string root, bool overwrite, IProgress<AssetExportResult> progress,
        Action<Exception> captureFailure, CancellationToken token) => Task.Run(async () =>
    {
        var job = new ExtractionJob(options, root, overwrite, progress, captureFailure, token);
        foreach (var node in nodes)
        {
            token.ThrowIfCancellationRequested();
            await job.ExtractAsync(session, node, string.Empty, 0);
        }
    }, token);

    private sealed partial class ExtractionJob(AssetExtractionOptions options, string root, bool overwrite,
        IProgress<AssetExportResult> progress, Action<Exception> captureFailure, CancellationToken token)
    {
        private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);

        internal async Task ExtractAsync(AssetBrowseSession session, AssetNode node, string prefix, int depth)
        {
            token.ThrowIfCancellationRequested();
            var displayed = prefix.Length == 0 ? node.VirtualPath : prefix + "/" + node.VirtualPath.Replace('\\', '/');
            var outputs = new List<string>();
            try
            {
                var member = AssetPath.Normalize(node.VirtualPath);
                var relative = prefix.Length == 0 ? member : prefix + "/" + member;
                var filesystem = session.FileSystem;
                var entry = filesystem.TryStat(node.VirtualPath);
                if (entry is null || !string.Equals(entry.Source, node.Source, StringComparison.Ordinal))
                    throw new IOException("The selected source no longer supplies this file.");
                var physical = AssetArchiveOpenRequest.ResolveLooseFile(filesystem, node.VirtualPath);
                if (options.RecursiveArchives && node.Kind == AssetNodeKind.Archive)
                {
                    await ExpandArchiveAsync(session, node, relative, physical, depth);
                    return;
                }
                var folder = Path.GetDirectoryName(relative)?.Replace(Path.DirectorySeparatorChar, '/');
                string Destination(string name)
                {
                    var path = AssetExportService.ResolveDestination(root, string.IsNullOrEmpty(folder) ? name : folder + "/" + name);
                    AssetExportService.ThrowIfInputReplacement(entry, member, path);
                    if (string.Equals(path, physical, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("The destination is the selected input.");
                    if (_written.Contains(path)) throw new IOException("Another checked asset already wrote " + path);
                    if (Directory.Exists(path) || !overwrite && File.Exists(path))
                        throw new IOException("The destination already exists: " + path);
                    return path;
                }

                async Task Publish(string name, Func<Stream, CancellationToken, Task> copy)
                {
                    var path = Destination(name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    await StagedStreamExport.WriteGeneratedAsync(path, copy, StagedStreamPublicationPolicy.Move,
                        overwrite, validateBeforePublish: () => _ = Destination(name), cancellationToken: token);
                    _written.Add(path);
                    outputs.Add(path);
                }

                if (!options.Converts(node))
                {
                    if (depth > 0) ReserveArchiveOutput(entry.Size);
                    await Publish(Path.GetFileName(member), (stream, ct) => CopySelectedAsync(filesystem, node, stream, ct, physical));
                }
                else
                {
                    var temp = Directory.CreateTempSubdirectory("bmt-extract-");
                    try
                    {
                        var staged = temp.CreateSubdirectory("output").FullName;
                        var stem = Path.GetFileNameWithoutExtension(member);
                        _ = AssetExportService.ResolveDestination(staged, Path.GetFileName(member));
                        await ConvertAsync(session, node, physical, temp.FullName, staged, stem, depth > 0);
                        var files = Directory.GetFiles(staged);
                        if (files.Length == 0) throw new IOException("The converter produced no output.");
                        if (depth > 0) ReserveArchiveOutput(files.Sum(file => new FileInfo(file).Length));
                        foreach (var file in files) _ = Destination(Path.GetFileName(file));
                        foreach (var file in files)
                            await Publish(Path.GetFileName(file), async (stream, ct) =>
                            {
                                await using var input = File.OpenRead(file);
                                await input.CopyToAsync(stream, ct);
                            });
                    }
                    finally { temp.Delete(true); }
                }
                progress.Report(new(displayed, string.Join(Environment.NewLine, outputs), true, null));
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                captureFailure(error);
                var committed = outputs.Count == 0 ? null : string.Join(Environment.NewLine, outputs);
                progress.Report(new(displayed, committed, false, error.Message));
            }
        }

        private async Task ConvertAsync(AssetBrowseSession session, AssetNode node, string? physical,
            string temp, string output, string stem, bool inArchive)
        {
            var category = AssetExtractionOptions.Category(node);
            byte[] ReadInput() => ReadSelected(session.FileSystem, node);
            switch (category)
            {
                case ExtractionCategory.Bitmap:
                case ExtractionCategory.Texture:
                    await WriteImagesAsync(session, node, options, ReadInput(), temp, output, stem, _companionSources, token);
                    return;
                case ExtractionCategory.Audio:
                    await WriteAudioAsync(session, node, options, ReadInput(), temp, output, stem, token);
                    return;
                case ExtractionCategory.Video:
                    await WriteVideoAsync(session, node, options, physical, temp, output, stem, token);
                    return;
            }
            var extension = Path.GetExtension(node.Name);
            var packedPlatform = NifPackedPlatformSources.ForSource(inArchive ? _archiveSource : node.Source);
            if (options.Mesh is null)
            {
                var result = NifConverter.Convert(ReadInput(), packedPlatform);
                if (!result.Success || result.OutputData is null) throw new InvalidDataException(result.ErrorMessage);
                await File.WriteAllBytesAsync(Path.Combine(output, stem + ".nif"), result.OutputData, token);
                return;
            }
            var destination = Path.Combine(output, stem + "." + options.Mesh);
            var conversion = new ModelConvertOptions(options.Mesh);
            if (extension.Equals(".glb", StringComparison.OrdinalIgnoreCase))
            {
                if (options.Mesh == "glb")
                {
                    await using var file = File.Create(destination);
                    await CopySelectedAsync(session.FileSystem, node, file, token, physical);
                }
                else
                {
                    var writers = BethesdaModelWorkflow.CreateWriters();
                    var environment = await writers.PreflightAsync(conversion, token);
                    var document = SceneGlbImporter.Read(ReadInput(), node.Name, node.VirtualPath, cancellationToken: token);
                    var plan = writers.Plan(document, environment, conversion, token);
                    var result = await writers.WriteAsync(new ModelWriteRequest(plan, destination), token);
                    if (result.Outcome != ModelItemOutcome.Converted) throw new InvalidDataException(result.Reason);
                }
                return;
            }

            var dump = session.FileSystem as DumpAssetFileSystem;
            var source = physical;
            string? entry = null;
            if (source is null && File.Exists(node.Source) && BethesdaModelWorkflow.IsArchive(node.Source))
            {
                source = node.Source;
                entry = dump is null ? node.VirtualPath : DumpAssetFileSystem.ModelPath(node.VirtualPath);
            }
            if (source is null)
            {
                source = Path.Combine(temp, stem + extension);
                await using var file = File.Create(source);
                await CopySelectedAsync(session.FileSystem, node, file, token);
            }
            IReadOnlyList<string>? roots = dump?.ModelDataRoots ?? (inArchive ? _archiveModelRoots : null);
            if (roots is null && Directory.Exists(node.Source)) roots = [node.Source];
            var platform = packedPlatform == NifPackedPlatform.Ps3 ? "ps3" : null;
            // The planner preserves member paths for archives. Only publish the requested model from its job directory.
            var work = Directory.CreateDirectory(Path.Combine(temp, "model")).FullName;
            var product = await BethesdaModelWorkflow.ConvertAsync(source, entry, work, conversion, null, platform,
                dataRoots: roots, cancellationToken: token);
            token.ThrowIfCancellationRequested();
            var item = product.Items.SingleOrDefault();
            if (item?.Outcome != ModelItemOutcome.Converted || item.Item.OutputPath is not { } modelPath)
                throw new InvalidDataException(product.Plan.Errors.FirstOrDefault()?.Message ?? item?.Reason ??
                    "Mesh conversion produced no file.");
            File.Move(modelPath, destination);
        }
    }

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

    private static byte[] ReadSelected(IGameFileSystem filesystem, AssetNode node)
    {
        var read = filesystem.TryReadAllBytesBounded(node.VirtualPath, AssetExportService.MaximumPayloadBytes)
            ?? throw new IOException("Asset unavailable or over the extraction size limit.");
        if (!string.Equals(read.Entry.Source, node.Source, StringComparison.Ordinal))
            throw new IOException("The selected source no longer supplies this file.");
        return read.Data;
    }
}

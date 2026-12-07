using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Media.Models.Import;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One extraction run: the destinations it has written and the budget of the archive selection it is expanding.</summary>
internal sealed class AssetExtractionJob(AssetExtractionOptions options, string root, bool overwrite,
    IProgress<AssetExportResult> progress, Action<Exception> captureFailure, CancellationToken token)
{
    private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);

    // An upper bound for one selected archive and all of its descendants. Independent selections get fresh budgets.
    private const int MaximumArchiveDepth = 16;
    private const int MaximumArchiveMembers = 1_000_000;
    private const long MaximumExpandedBytes = 128L * 1024 * 1024 * 1024;
    private int _archiveMembers;
    private long _archiveBytes;
    private long _archiveOutputBytes;
    private IReadOnlyList<string>? _archiveModelRoots;
    private string? _archiveSource;
    private readonly Stack<IGameFileSystem> _companionSources = new();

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
                await Publish(Path.GetFileName(member), (stream, ct) => AssetSelectionExtraction.CopySelectedAsync(filesystem, node, stream, ct, physical));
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
        byte[] ReadInput() => AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
        switch (category)
        {
            case ExtractionCategory.Bitmap:
            case ExtractionCategory.Texture:
                await AssetExtractionImages.WriteImagesAsync(session, node, options, ReadInput(), temp, output, stem, _companionSources, token);
                return;
            case ExtractionCategory.Audio:
                await AssetExtractionMedia.WriteAudioAsync(session, node, options, ReadInput(), temp, output, stem, token);
                return;
            case ExtractionCategory.Video:
                await AssetExtractionMedia.WriteVideoAsync(session, node, options, physical, temp, output, stem, token);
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
                await AssetSelectionExtraction.CopySelectedAsync(session.FileSystem, node, file, token, physical);
            }
            else
            {
                var writers = BethesdaModelWorkflow.CreateWriters();
                var environment = await writers.PreflightAsync(conversion, token);
                // A recovered runtime mesh has its document built from the captured mesh, and its listed file is
                // not read. Only a .glb that is itself a source file is read.
                var document = !node.IsRecoveredRuntimeMesh
                    ? SceneGlbImporter.Read(ReadInput(), node.Name, node.VirtualPath, cancellationToken: token)
                    : session.FileSystem is DumpAssetFileSystem dumpFiles &&
                      dumpFiles.TryGetMesh(node.Name, out var mesh) && mesh is not null
                        ? RuntimeMeshModelDocument.Build(mesh, stem, node.VirtualPath)
                        : throw new IOException("The capture no longer supplies this mesh.");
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
            await AssetSelectionExtraction.CopySelectedAsync(session.FileSystem, node, file, token);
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

    private async Task ExpandArchiveAsync(AssetBrowseSession source, AssetNode node, string relative, string? physical, int depth)
    {
        var filesystem = source.FileSystem;
        if (depth == 0)
        {
            _archiveMembers = 0;
            _archiveBytes = 0;
            _archiveOutputBytes = 0;
            _archiveSource = node.Source;
            _archiveModelRoots = (filesystem as DumpAssetFileSystem)?.ModelDataRoots ??
                (Directory.Exists(node.Source) ? [node.Source] : null);
        }
        if (depth >= MaximumArchiveDepth) throw new InvalidDataException($"Archive nesting exceeds {MaximumArchiveDepth} levels.");
        var directory = AssetExportService.ResolveDestination(root, relative);
        if (File.Exists(directory)) throw new IOException("A file already occupies the archive's output directory: " + directory);
        DirectoryInfo? temp = null;
        _companionSources.Push(filesystem);
        try
        {
            if (physical is null)
            {
                temp = Directory.CreateTempSubdirectory("bmt-archive-");
                physical = AssetExportService.ResolveDestination(temp.FullName, node.Name);
                await using var staged = File.Create(physical);
                await AssetSelectionExtraction.CopySelectedAsync(filesystem, node, staged, token);
            }
            token.ThrowIfCancellationRequested();
            // Loose retail archives can span gigabytes. Open the original file so the backend can map it
            // and find sibling volumes; only a container embedded in another asset needs a temporary file.
            using var reader = ArchiveReader.Open(physical);
            if (reader.TotalFiles > MaximumArchiveMembers - _archiveMembers)
                throw new InvalidDataException($"Expanded archive exceeds {MaximumArchiveMembers:N0} members.");
            var entries = reader.ListFiles();
            if (entries.Count > MaximumArchiveMembers - _archiveMembers)
                throw new InvalidDataException($"Expanded archive exceeds {MaximumArchiveMembers:N0} members.");
            _archiveMembers += entries.Count;
            var unique = new Dictionary<string, GameFileEntry?>(StringComparer.OrdinalIgnoreCase);
            var invalidAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                token.ThrowIfCancellationRequested();
                if (entry.Size < 0 || entry.Size > MaximumExpandedBytes - _archiveBytes)
                    throw new InvalidDataException($"Expanded archive exceeds the {MaximumExpandedBytes >> 30} GiB unpacked-size limit.");
                _archiveBytes += entry.Size;
                string member;
                try
                {
                    // ZIP navigation strips leading separators. Validate its original stored path before using its VFS alias.
                    member = AssetPath.Normalize(entry.Record is PkZipEntry zip ? zip.Name : entry.FullPath);
                    if (member.Length == 0) throw new InvalidDataException("Archive member has an empty name.");
                    AssetExportService.ValidateRelativePath(member);
                }
                catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException)
                {
                    invalidAliases.Add(VfsPath.Normalize(entry.FullPath).Replace('\\', '/'));
                    ArchiveError(relative + "/" + entry.FullPath, error.Message);
                    continue;
                }
                if (!unique.TryAdd(member, new GameFileEntry(VfsPath.Normalize(member), entry.Size, physical)))
                    unique[member] = null; // Name-only VFS access cannot select an occurrence from this collision.
            }

            var starfield = source.Profile?.Game == BethesdaGame.Starfield ||
                source.Profile is null && StarfieldMeshPreviewSource.RecognizesSource(source.SourcePath);
            using var members = new AssetBrowseSession(ArchiveFileSystem.Borrow(reader, physical), node.Name,
                source.SourcePath, sniffContent: false, starfieldGeometry: starfield, profile: source.Profile);
            var head = AssetTreeBuilder.HeadReader(members.FileSystem);
            if (entries.Count == 0)
            {
                Directory.CreateDirectory(AssetExportService.ResolveDestination(root, relative));
                progress.Report(new(relative, directory, true, null));
            }
            foreach (var (member, occurrence) in unique)
            {
                token.ThrowIfCancellationRequested();
                if (occurrence is null || invalidAliases.Contains(member))
                {
                    ArchiveError(relative + "/" + member, "Multiple archive entries resolve to this output path.");
                    continue;
                }
                var asset = AssetTreeBuilder.CreateLeaf(occurrence, occurrence.Path, head, token, starfieldGeometry: starfield);
                await ExtractAsync(members, asset, relative, depth + 1);
            }
        }
        finally
        {
            _companionSources.Pop();
            temp?.Delete(true);
        }
    }

    private void ReserveArchiveOutput(long size)
    {
        if (size < 0 || size > MaximumExpandedBytes - _archiveOutputBytes)
            throw new InvalidDataException($"Expanded archive exceeds the {MaximumExpandedBytes >> 30} GiB output limit.");
        _archiveOutputBytes += size;
    }

    private void ArchiveError(string path, string message) => progress.Report(new(path, null, false, message));
}

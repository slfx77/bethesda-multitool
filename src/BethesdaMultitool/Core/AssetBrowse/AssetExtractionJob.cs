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
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One extraction run: the destinations it has written and the budget of the archive selection it is expanding.</summary>
internal sealed class AssetExtractionJob(AssetExtractionOptions options, string root, bool overwrite,
    IProgress<AssetExportResult> progress, Action<Exception> captureFailure, CancellationToken token)
{
    private readonly HashSet<string> _written = new(StringComparer.OrdinalIgnoreCase);

    // Each PS3 .ddx written as stored because its .dds twin is extracted too (AssetArchiveTwins), with the twin's
    // path as the result names it.
    private readonly Dictionary<AssetNode, string> _keptTwins = new(ReferenceEqualityComparer.Instance);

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

    /// <summary>
    ///     Writes each selected PS3 .ddx whose .dds twin is selected too as stored, with a note naming both
    ///     (<see cref="AssetArchiveTwins.Find" />); without it the two would write the same .dds.
    /// </summary>
    /// <param name="twins">Each .ddx to keep and its .dds twin.</param>
    internal void KeepArchiveTwins(IReadOnlyDictionary<AssetNode, AssetNode> twins)
    {
        foreach (var (ddx, dds) in twins)
        {
            _keptTwins[ddx] = dds.VirtualPath;
        }
    }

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
            if (node.Kind == AssetNodeKind.Archive &&
                (depth > 0 || options.RecursiveArchives || options.RecursiveArchiveNodes?.Contains(node) == true))
            {
                await ExpandArchiveAsync(session, node, relative, physical, depth);
                return;
            }
            var folder = Path.GetDirectoryName(relative)?.Replace(Path.DirectorySeparatorChar, '/');
            string Destination(string name)
            {
                // One folder: every file goes to the root, so a second file of the same name fails below.
                var path = AssetExportService.ResolveDestination(root,
                    string.IsNullOrEmpty(folder) || options.OneFolder ? name : folder + "/" + name);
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

            var converts = options.Converts(node);
            var keptTwin = converts && _keptTwins.TryGetValue(node, out var twin) ? twin : null;
            DocumentText? note = null;
            if (!converts || keptTwin is not null)
            {
                if (depth > 0) ReserveArchiveOutput(entry.Size);
                await Publish(Path.GetFileName(member), (stream, ct) => AssetSelectionExtraction.CopySelectedAsync(filesystem, node, stream, ct, physical));
                if (keptTwin is not null) note = DocumentText.Resource(AssetArchiveTwins.NoteKey, displayed, keptTwin);
            }
            else
            {
                var temp = Directory.CreateTempSubdirectory("bmt-extract-");
                try
                {
                    var staged = temp.CreateSubdirectory("output").FullName;
                    var stem = AssetExportService.OutputStem(Path.GetFileName(member));
                    _ = AssetExportService.ResolveDestination(staged, Path.GetFileName(member));
                    note = await ConvertAsync(session, node, physical, temp.FullName, staged, stem, depth > 0);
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
            progress.Report(new(displayed, string.Join(Environment.NewLine, outputs), true, null, note));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            captureFailure(error);
            var committed = outputs.Count == 0 ? null : string.Join(Environment.NewLine, outputs);
            progress.Report(new(displayed, committed, false, error.Message));
        }
    }

    /// <summary>Writes the node's conversion into <paramref name="output" />.</summary>
    /// <returns>What the person should know about the written file (a NIF converted in part), or null.</returns>
    private async Task<DocumentText?> ConvertAsync(AssetBrowseSession session, AssetNode node, string? physical,
        string temp, string output, string stem, bool inArchive)
    {
        var category = AssetExtractionOptions.Category(node);
        byte[] ReadInput() => AssetSelectionExtraction.ReadSelected(session.FileSystem, node);
        switch (category)
        {
            case ExtractionCategory.Bitmap:
            case ExtractionCategory.Texture:
                await AssetExtractionImages.WriteImagesAsync(session, node, options, ReadInput(), temp, output, stem, _companionSources, token);
                return null;
            case ExtractionCategory.Audio:
                await AssetExtractionMedia.WriteAudioAsync(session, node, options, ReadInput(), temp, output, stem, token);
                return null;
            case ExtractionCategory.Video:
                await AssetExtractionMedia.WriteVideoAsync(session, node, options, physical, temp, output, stem, token);
                return null;
        }
        var extension = Path.GetExtension(node.Name);
        var packedPlatform = NifPackedPlatformSources.ForSource(inArchive ? _archiveSource : node.Source);
        if (options.Mesh is null)
        {
            var result = NifConverter.Convert(ReadInput(), packedPlatform);
            if (!result.Success || result.OutputData is null) throw new InvalidDataException(result.ErrorMessage);
            await File.WriteAllBytesAsync(Path.Combine(output, stem + ".nif"), result.OutputData, token);
            // What the conversion left out (Model Tools' batch showed "Converted (partial). <notes>").
            return result.IsPartial && !string.IsNullOrWhiteSpace(result.Notes) ? DocumentText.Raw(result.Notes) : null;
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
            return null;
        }

        var dump = session.FileSystem as DumpAssetFileSystem;
        var source = physical;
        string? entry = null;
        if (node.ModelAddress is { } address)
        {
            source = node.Source;
            entry = address;
        }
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
        return null;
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
        // One folder: the members go to the root, and no folder is named after the archive.
        var directory = options.OneFolder ? null : AssetExportService.ResolveDestination(root, relative);
        if (directory is not null && File.Exists(directory))
            throw new IOException("A file already occupies the archive's output directory: " + directory);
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
                if (directory is not null) Directory.CreateDirectory(directory);
                progress.Report(new(relative, directory, true, null));
            }
            // The members' PS3 archive twins, by the selection's rule; only a .ddx with a .dds twin has its head read.
            var memberTwins = options.Texture is null
                ? new Dictionary<string, string>()
                : AssetArchiveTwins.FindMembers(
                    unique.Where(pair => pair.Value is not null && !invalidAliases.Contains(pair.Key)).Select(pair => pair.Key),
                    MemberHeadReader(unique, members.FileSystem));
            foreach (var (member, occurrence) in unique)
            {
                token.ThrowIfCancellationRequested();
                if (occurrence is null || invalidAliases.Contains(member))
                {
                    ArchiveError(relative + "/" + member, "Multiple archive entries resolve to this output path.");
                    continue;
                }
                var asset = AssetTreeBuilder.CreateLeaf(occurrence, occurrence.Path, head, token, starfieldGeometry: starfield);
                if (memberTwins.TryGetValue(member, out var memberTwin)) _keptTwins[asset] = relative + "/" + memberTwin;
                try
                {
                    await ExtractAsync(members, asset, relative, depth + 1);
                }
                finally
                {
                    _keptTwins.Remove(asset);
                }
            }
        }
        finally
        {
            _companionSources.Pop();
            temp?.Delete(true);
        }
    }

    /// <summary>Reads a member's 4-byte head by its listed occurrence (<see cref="AssetArchiveTwins.PathHeadReader" />).</summary>
    private static Func<string, bool> MemberHeadReader(Dictionary<string, GameFileEntry?> unique, IGameFileSystem members)
    {
        var read = AssetArchiveTwins.PathHeadReader(members);
        return member => unique.TryGetValue(member, out var occurrence) && occurrence is not null && read(occurrence.Path);
    }

    private void ReserveArchiveOutput(long size)
    {
        if (size < 0 || size > MaximumExpandedBytes - _archiveOutputBytes)
            throw new InvalidDataException($"Expanded archive exceeds the {MaximumExpandedBytes >> 30} GiB output limit.");
        _archiveOutputBytes += size;
    }

    private void ArchiveError(string path, string message) => progress.Report(new(path, null, false, message));
}

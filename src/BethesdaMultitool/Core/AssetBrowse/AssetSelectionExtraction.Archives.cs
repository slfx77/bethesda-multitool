using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Zip;

namespace BethesdaMultitool.Core.AssetBrowse;

internal static partial class AssetSelectionExtraction
{
    private sealed partial class ExtractionJob
    {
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
                    await CopySelectedAsync(filesystem, node, staged, token);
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
}

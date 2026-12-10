using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>A capture and the loose files and archives supplied by its supplementary plugins.</summary>
internal sealed class DumpAssetFileSystem : IGameFileSystem
{
    internal const string RecoveredFolder = "Recovered";
    private readonly object _gate = new();
    private readonly string[] _donors;
    private AnalysisResult? _analysis;
    private DirectoryInfo? _workspace;
    private LayeredGameFileSystem? _files;
    private Dictionary<string, ExtractedMesh> _meshes = [];
    private Dictionary<string, long> _offsets = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string?> _recordPaths = new(StringComparer.OrdinalIgnoreCase);
    private string[] _donorMounts = [];
    private string[] _texturePaths = [];
    private bool _retired;

    internal DumpAssetFileSystem(string path, IReadOnlyList<string> loadOrder, AnalysisResult? analysis)
    {
        Label = Path.GetFullPath(path);
        // Later plugins override earlier ones. Several plugins often share one Data directory.
        _donors = DonorDirectories(loadOrder);
        SupplyAnalysis(analysis);
    }

    public string Label { get; }

    private static string[] DonorDirectories(IReadOnlyList<string> plugins) =>
        plugins.Reverse().Where(p => Path.GetExtension(p).ToLowerInvariant() is ".esm" or ".esp" or ".esl")
            .Where(File.Exists).Select(p => Path.GetDirectoryName(Path.GetFullPath(p))!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    internal bool HasSelection(string primary, IReadOnlyList<string> plugins) =>
        string.Equals(Label, Path.GetFullPath(primary), StringComparison.OrdinalIgnoreCase) &&
        _donors.SequenceEqual(DonorDirectories(plugins), StringComparer.OrdinalIgnoreCase);

    internal void SupplyAnalysis(AnalysisResult? analysis)
    {
        if (analysis is not null && string.Equals(Label, Path.GetFullPath(analysis.FilePath), StringComparison.OrdinalIgnoreCase))
            Volatile.Write(ref _analysis, analysis);
    }

    internal void Prepare(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _retired), this);
        if (Volatile.Read(ref _files) is not null) return;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retired, this);
            if (_files is not null) return;
            token.ThrowIfCancellationRequested();
            var analysis = Volatile.Read(ref _analysis) ?? new MinidumpAnalyzer()
                .AnalyzeAsync(Label, cancellationToken: token).GetAwaiter().GetResult();
            _workspace = Directory.CreateTempSubdirectory("bmt-dump-assets-");
            var layers = new List<IGameFileSystem>();
            try
            {
                var recovered = _workspace.CreateSubdirectory(RecoveredFolder).FullName;
                var companions = _workspace.CreateSubdirectory("Materials").FullName;
                var offsets = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                var recordPaths = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                _meshes = DumpAssetRecovery.Write(analysis, recovered, companions, offsets, token, recordPaths);
                _recordPaths = recordPaths;
                _offsets = offsets;
                layers.Add(new PrefixedFileSystem(new LooseFileSystem(recovered), RecoveredFolder));
                var textures = new List<string> { companions };
                var donorMounts = new List<string>(_donors.Length);
                for (var i = 0; i < _donors.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    var dir = _donors[i];
                    var name = new DirectoryInfo(dir);
                    var title = name.Name.Equals("Data", StringComparison.OrdinalIgnoreCase) ? name.Parent?.Name : name.Name;
                    var mount = $"Load Order/{_donors.Length - i:D2} - {title}";
                    layers.Add(new PrefixedFileSystem(GameFileSystem.OpenDataFolder(dir, ba2Registry: ArchiveHandleRegistry.Shared), mount));
                    donorMounts.Add(mount);
                    textures.Add(dir);
                    textures.AddRange(BsaDiscovery.DiscoverInDirectory(dir).TexturesBsaPaths);
                }
                _texturePaths = textures.ToArray();
                _donorMounts = donorMounts.ToArray();
                Volatile.Write(ref _files, new LayeredGameFileSystem(layers));
            }
            catch
            {
                new LayeredGameFileSystem(layers).Dispose();
                _workspace.Delete(true);
                _workspace = null;
                throw;
            }
        }
    }

    internal string? ResolveDonorFile(string path) =>
        VfsPath.Normalize(path).StartsWith(@"Load Order\", StringComparison.OrdinalIgnoreCase)
            ? AssetArchiveOpenRequest.ResolveLooseFile(Files, path) : null;

    /// <summary>Uses recovered path evidence first, then donor mounts in the same precedence as the source.</summary>
    internal IEnumerable<string> RecordAssetPaths(string path)
    {
        if (_recordPaths.TryGetValue(path, out var recovered))
        {
            if (recovered is not null) yield return recovered;
            yield break;
        }
        foreach (var mount in _donorMounts) yield return mount + "/" + path;
    }

    /// <summary>Model export resolves recovered materials before the retained load-order data directories.</summary>
    internal IReadOnlyList<string> ModelDataRoots => [_texturePaths[0], .. _donors];

    /// <summary>
    ///     The reader of a model the dump's own layer serves, its textures read from the recovered files and the load
    ///     order's data folders; texture sources of the person's choosing (the Assets preview's Model details) come first.
    /// </summary>
    internal NifBrowserService OpenRecoveredModel(IReadOnlyList<string>? texturePaths = null) =>
        NifBrowserService.CreateFromDirectory(_texturePaths[0],
            texturePaths is { Count: > 0 } ? [.. texturePaths, .. _texturePaths] : _texturePaths);

    internal static bool IsRuntimeMesh(string path) =>
        path.StartsWith(@"Recovered\Runtime meshes\", StringComparison.OrdinalIgnoreCase) &&
        path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase);

    internal long? SourceOffset(string virtualPath) =>
        _offsets.TryGetValue(VfsPath.Normalize(virtualPath), out var offset) ? offset : null;

    internal bool TryGetMesh(string name, out ExtractedMesh? mesh) => _meshes.TryGetValue(name, out mesh);

    internal static string ModelPath(string path) =>
        path.StartsWith(@"Load Order\", StringComparison.OrdinalIgnoreCase) ? path.Split('\\', 3)[^1] : path;

    private LayeredGameFileSystem Files
    {
        get { Prepare(default); return _files!; }
    }

    private static bool IsMountedPath(string path) =>
        VfsPath.Normalize(path).StartsWith(@"Recovered\", StringComparison.OrdinalIgnoreCase) ||
        VfsPath.Normalize(path).StartsWith(@"Load Order\", StringComparison.OrdinalIgnoreCase);

    private GameFileEntry Describe(GameFileEntry entry) =>
        entry.Path.StartsWith(@"Recovered\", StringComparison.OrdinalIgnoreCase)
            ? entry with { Source = Label, LastWriteTimeUtc = null } : entry;

    private GameFileReadResult? Describe(GameFileReadResult? result) =>
        result is null ? null : result with { Entry = Describe(result.Entry) };

    public bool Exists(string path) => IsMountedPath(path) && Files.Exists(path);
    public GameFileEntry? TryStat(string path) =>
        IsMountedPath(path) && Files.TryStat(path) is { } entry ? Describe(entry) : null;
    public byte[]? TryReadAllBytes(string path) => IsMountedPath(path) ? Files.TryReadAllBytes(path) : null;
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes) =>
        IsMountedPath(path) ? Describe(Files.TryReadAllBytesBounded(path, maximumBytes)) : null;
    public GameFileReadResult? TryReadPrefix(string path, int count) =>
        IsMountedPath(path) ? Describe(Files.TryReadPrefix(path, count)) : null;
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => Files.EnumerateFiles(prefix).Select(Describe);
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
        EnumerateFilesBounded(prefix, maximumEntries, default);
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries, CancellationToken token)
    {
        Prepare(token);
        var page = Files.EnumerateFilesBounded(prefix, maximumEntries, token);
        return page with { Entries = page.Entries.Select(Describe).ToArray() };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Volatile.Write(ref _retired, true);
            _files?.Dispose();
            _files = null;
            _workspace?.Delete(true);
            _workspace = null;
            _meshes.Clear();
            _analysis = null;
        }
    }
}

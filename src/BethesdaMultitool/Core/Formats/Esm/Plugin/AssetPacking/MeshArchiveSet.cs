using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Ordered mesh-asset lookup across one primary meshes archive and optional fallback archives.
///     The first archive containing a requested virtual path wins. Each archive may be a BSA
///     (Morrowind→Skyrim/FNV) or a BA2 (Fallout 4 / Fallout 76) — dispatched by magic — so mesh
///     resolution is format-agnostic for the consumers (3D-viewer reference pipeline, NPC pipelines,
///     FaceGen verification tools).
///     A thin facade over the same <see cref="DataFolderIndex" /> + <see cref="DataFolderResolver" />
///     the DMP→ESM conversion uses, so there is a single asset-resolution implementation. It owns the
///     consumer-specific pieces that don't belong in the generic resolver: construction from an
///     explicit ordered archive-path list, the decoded-mesh disk-cache identity/metadata
///     (<see cref="ArchiveSetIdentity" /> / <see cref="GetLookupMetadata" />), and the
///     empty-baseline-as-sole-secondary wiring (the baseline-exact strategy yields a null
///     <c>Source</c>, so routing through the secondary guarantees every hit carries readable bytes).
///     By default resolution is EXACT-only (no fuzzy, no loose files) — matching the historical
///     behavior every consumer relies on. The 3D viewer opts into the fuzzy renamed-asset fallback
///     (and loose-file overrides) when browsing a memory dump, where prototype mesh paths were
///     renamed before the shipped archives (e.g.
///     <c>architecture\McCarran\NV_McCarran-Wallreg02.nif</c> →
///     <c>architecture\mccarran\mcmarranwallsdes\wallreg.nif</c>).
/// </summary>
internal sealed class MeshArchiveSet : IDisposable
{
    // Full archive path → (length, last-write-utc-ticks), for the decoded-mesh disk-cache key.
    private readonly Dictionary<string, (long Length, long Ticks)> _archiveStats;
    private readonly DataFolderIndex _emptyBaseline;
    private readonly bool _enableFuzzy;

    // Persisted DMP rename map (MeshRenameMapService sidecar): normalized request → resolved donor
    // path. Consulted ahead of the live fuzzy fallback so a resolution pass the user ran once (the
    // same pass DMP→ESM conversion applies) wins over per-load heuristics.
    private readonly IReadOnlyDictionary<string, string>? _pathRenames;

    // Per-path resolution memo. DataFolderResolver.Resolve is read-only over the immutable index
    // (lock-free), so concurrent decode tasks can resolve in parallel; the memo just avoids
    // recomputing the (occasionally fuzzy) lookup for paths requested more than once.
    private readonly ConcurrentDictionary<string, DataFolderResolution> _resolveCache =
        new(StringComparer.OrdinalIgnoreCase);

    // The flow-local observation scope, open only while a caller states what a composition looked up (actor tiles,
    // plan slice A4); recording never changes a lookup's result.
    private readonly AsyncLocal<MeshArchiveObservationScope?> _observations = new();

    // Built by the first lookup that the plan's selection cannot answer alone: a rename, a similar name, another
    // extension or a bounded read. It lists every archive's files again, 50 MB of names for Fallout 4.
    private readonly Lazy<DataFolderResolver> _resolver;
    private readonly AssetSelectionSession _selection;

    // The selection reads through the same shared readers. Holding them from the start keeps the work of opening
    // every archive in the load, instead of in the first model a view asks for.
    private readonly ArchiveLease[] _openArchives;

    // Every open archive is Morrowind's (version 0x100): XFileOf applies.
    private readonly bool _isMorrowind;
    private MeshAdmissionKeys? _meshAdmissionKeys;

    // BMT's guard 2 for Fallout 4 precombined art (FO4-HIDE-ABSENT rule row 10), not an engine rule: a names-only
    // index over the mesh archives BsaDiscovery finds in the mounts' directories that this set does not mount. Built
    // at most once, on the first ExistsOutsideMounts or UnmountedDiscoveredArchiveCount; null when there are none.
    private readonly Lazy<DataFolderIndex?> _unmountedIndex;

    // The mounts' directories that no loose-directory mount covers, where a loose file is outside the mounts. Pure
    // string work over the plan, so it is computed in the constructor; the files themselves are checked live.
    private readonly IReadOnlyList<string> _unmountedLooseRoots;

    // How many discovered mesh archives the lazy index covers; written once by its factory.
    private int _unmountedArchiveCount;

    // A tolerant discovery/index miss is not proof of absence when any sibling source could not be checked.
    private bool _unmountedDiscoveryIncomplete;

    // Review S7: the lazy factory publishes the index it built here under the gate, or disposes it itself when the set
    // was disposed first, so an index built during or after Dispose keeps no shared-registry lease.
    private readonly Lock _unmountedGate = new();
    private DataFolderIndex? _builtUnmountedIndex;
    private DataFolderIndex? _builtIndex;
    private bool _disposed;

    private MeshArchiveSet(
        IReadOnlyList<string> archivePaths, bool enableFuzzy, bool includeLooseFiles,
        IReadOnlyDictionary<string, string>? pathRenames = null, AssetSourcePlan? plan = null,
        TimeProvider? clock = null)
    {
        RequiresActualReadReceipt = plan is not null;
        _pathRenames = pathRenames is { Count: > 0 } ? pathRenames : null;
        ArchivePaths = archivePaths;
        plan ??= new AssetSourcePlan(
            (includeLooseFiles ? archivePaths.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(p => new AssetMount(p, AssetMountKind.LooseDirectory, "explicit-loose")) : [])
            .Concat(archivePaths.Select(p => new AssetMount(p, AssetMountKind.Archive, "explicit"))));
        _selection = new AssetSelectionSession(plan, clock ?? TimeProvider.System);
        _unmountedLooseRoots = UnmountedLooseRoots(plan);
        _unmountedIndex = new Lazy<DataFolderIndex?>(BuildUnmountedIndex, LazyThreadSafetyMode.ExecutionAndPublication);
        _emptyBaseline = DataFolderIndex.FromArchivePaths([]);
        _enableFuzzy = enableFuzzy;
        _resolver = new Lazy<DataFolderResolver>(() => BuildResolver(includeLooseFiles),
            LazyThreadSafetyMode.ExecutionAndPublication);

        _archiveStats = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
        var idParts = new List<string>(archivePaths.Count);
        foreach (var path in archivePaths)
        {
            var fileInfo = new FileInfo(path);
            var length = fileInfo.Exists ? fileInfo.Length : 0L;
            var ticks = fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0L;
            _archiveStats[Path.GetFullPath(path)] = (length, ticks);
            idParts.Add($"{path}:{length}:{ticks}");
        }

        ArchiveSetIdentity = string.Join("|", idParts);
        _openArchives = OpenArchives(archivePaths);
        _isMorrowind = _openArchives.Length > 0 && Array.TrueForAll(_openArchives,
            static lease => lease.Reader.Bsa is { Header.IsMorrowind: true });
    }

    public string PrimaryPath => ArchivePaths.FirstOrDefault() ?? _selection.Plan.Mounts.FirstOrDefault()?.Path ?? string.Empty;

    public IReadOnlyList<string> ArchivePaths { get; }

    /// <summary>Whether a lookup has needed the conversion resolver, and its index with it.</summary>
    internal bool HasResolver => _resolver.IsValueCreated;

    internal string ArchiveSetIdentity { get; }
    internal AssetSelectionSession Selection => _selection;
    internal bool RequiresActualReadReceipt { get; }

    /// <summary>Opens the set over a declared source plan.</summary>
    /// <param name="plan">The declared mounts in priority order.</param>
    /// <param name="enableFuzzy">Turns on the renamed-asset fuzzy fallback.</param>
    /// <param name="pathRenames">A persisted rename map consulted ahead of the fuzzy fallback.</param>
    /// <param name="clock">
    ///     Times the selection's revalidation epoch (<see cref="ContainsRecent" />, <see cref="GetCacheIdentity" />);
    ///     null is the system clock. Tests pass a manual clock.
    /// </param>
    /// <returns>The set; the caller disposes it.</returns>
    internal static MeshArchiveSet Open(AssetSourcePlan plan, bool enableFuzzy = false,
        IReadOnlyDictionary<string, string>? pathRenames = null, TimeProvider? clock = null) => new(
        plan.Mounts.Where(m => m.Kind == AssetMountKind.Archive).Select(m => m.Path).ToArray(),
        enableFuzzy, plan.Mounts.Any(m => m.Kind == AssetMountKind.LooseDirectory), pathRenames, plan, clock);

    /// <summary>
    ///     Records, on the calling flow until the scope is disposed, the two lookups this set answers without a read
    ///     receipt: <see cref="TryResolvePath" /> (an answer, no bytes) and <see cref="TryExtractFileBounded" /> (bytes
    ///     read through the conversion resolver, recorded with their SHA-256). Every other read goes through the source
    ///     plan's <see cref="Selection" /> and leaves a receipt there, so a caller that captures both can state everything
    ///     a composition looked up.
    /// </summary>
    /// <returns>The scope; dispose it on the flow that opened it.</returns>
    internal MeshArchiveObservationScope CaptureObservations() => new(_observations);

    public void Dispose()
    {
        _selection.Dispose();
        _emptyBaseline.Dispose();
        foreach (var archive in _openArchives)
        {
            archive.Dispose();
        }

        DataFolderIndex? built;
        DataFolderIndex? index;
        lock (_unmountedGate)
        {
            _disposed = true;
            built = _builtUnmountedIndex;
            _builtUnmountedIndex = null;
            index = _builtIndex;
            _builtIndex = null;
        }

        built?.Dispose();
        index?.Dispose();
    }

    /// <summary>Exact-only resolution (no fuzzy, no loose files) — the historical default.</summary>
    public static MeshArchiveSet Open(string primaryMeshesBsaPath, string[]? extraMeshesBsaPaths)
    {
        return Open(primaryMeshesBsaPath, extraMeshesBsaPaths, false);
    }

    /// <summary>
    ///     Opens the archive set with explicit resolution options. <paramref name="enableFuzzy" />
    ///     turns on the renamed-asset fuzzy fallback (for browsing memory dumps);
    ///     <paramref name="includeLooseFiles" /> additionally indexes loose files in each archive's
    ///     directory (loose overrides archive entries, mirroring the game's load order).
    /// </summary>
    public static MeshArchiveSet Open(
        string primaryMeshesBsaPath,
        string[]? extraMeshesBsaPaths,
        bool enableFuzzy,
        bool includeLooseFiles = false,
        IReadOnlyDictionary<string, string>? pathRenames = null)
    {
        var paths = new List<string> { Path.GetFullPath(primaryMeshesBsaPath) };
        if (extraMeshesBsaPaths is { Length: > 0 })
        {
            foreach (var extraPath in extraMeshesBsaPaths)
            {
                var fullPath = Path.GetFullPath(extraPath);
                if (!paths.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
                {
                    paths.Add(fullPath);
                }
            }
        }

        return new MeshArchiveSet(paths, enableFuzzy, includeLooseFiles, pathRenames);
    }

    /// <summary>Uses the existing source-resolution order while bounding stored and decoded reads for optional proof inputs.</summary>
    /// <param name="virtualPath">The requested virtual path, including any configured fallback policy.</param>
    /// <param name="maximumBytes">Maximum encoded and decoded bytes accepted before allocation.</param>
    /// <param name="data">Owned decoded source bytes on success.</param>
    /// <param name="archivePath">The actual backing archive or loose-file path.</param>
    /// <param name="resolvedPath">The actual resolved virtual path.</param>
    /// <returns>False when the existing resolver finds no source.</returns>
    /// <remarks>
    ///     These reads leave no receipt in the source plan, so an open <see cref="CaptureObservations" /> scope records
    ///     each one: the miss, the SHA-256 of the bytes returned, or the type of the exception thrown, which still
    ///     propagates unchanged.
    /// </remarks>
    internal bool TryExtractFileBounded(string virtualPath, int maximumBytes, out byte[] data,
        out string archivePath, out string resolvedPath)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        var normalized = Normalize(virtualPath);
        var observations = _observations.Value;
        var resolution = Resolve(normalized);
        if (resolution.Source is null)
        {
            observations?.Add(new MeshArchiveObservation(MeshArchiveObservationKind.BoundedRead, normalized,
                maximumBytes, MeshArchiveObservationOutcome.Missing));
            data = [];
            archivePath = string.Empty;
            resolvedPath = string.Empty;
            return false;
        }

        try
        {
            data = ReadSourceBounded(resolution.Source, maximumBytes);
        }
        catch (Exception failure) when (observations is not null)
        {
            observations.Add(new MeshArchiveObservation(MeshArchiveObservationKind.BoundedRead, normalized,
                maximumBytes, MeshArchiveObservationOutcome.Failed, Failure: failure.GetType().Name));
            throw;
        }

        archivePath = ArchivePathOf(resolution.Source);
        resolvedPath = resolution.ResolvedPath ?? normalized;
        observations?.Add(new MeshArchiveObservation(MeshArchiveObservationKind.BoundedRead, normalized, maximumBytes,
            MeshArchiveObservationOutcome.Read, Convert.ToHexStringLower(SHA256.HashData(data))));
        return true;
    }

    /// <summary>Reuses bounded BSA extraction and checks BA2 or loose-file lengths before their data allocations.</summary>
    private static byte[] ReadSourceBounded(AssetSource source, int maximumBytes)
    {
        byte[] data;
        switch (source)
        {
            case BsaAssetSource bsa:
                data = bsa.Extractor.ExtractFileBounded(bsa.Record, maximumBytes);
                break;
            case Ba2AssetSource ba2 when ba2.Record.Kind == Ba2HeaderType.General &&
                                        ba2.Record.RealSize <= maximumBytes &&
                                        ba2.Record.PackedSize <= maximumBytes:
                data = ba2.Extractor.ExtractFile(ba2.Record);
                break;
            case LooseFileAssetSource loose:
                using (var stream = new FileStream(loose.AbsolutePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length > maximumBytes)
                    {
                        throw new InvalidDataException("Loose head proof source exceeds its byte limit.");
                    }
                    data = new byte[checked((int)stream.Length)];
                    stream.ReadExactly(data);
                    if (stream.ReadByte() != -1)
                    {
                        throw new IOException("Loose head proof source changed length during its read.");
                    }
                }
                break;
            default:
                throw new NotSupportedException("Head proof source lacks a bounded general-file read.");
        }
        if (data.Length > maximumBytes)
        {
            throw new InvalidDataException("Head proof source exceeds its decoded byte limit.");
        }
        return data;
    }

    public bool TryExtractFile(string virtualPath, out byte[] data, out string archivePath)
    {
        return TryExtractFile(virtualPath, out data, out archivePath, out _);
    }

    /// <summary>
    ///     Extracts a mesh by virtual path. <paramref name="resolvedPath" /> reports the path the
    ///     bytes actually came from — equal to the request for an exact hit, or the substituted path
    ///     when a fuzzy fallback matched a renamed asset (used to surface "Fallback Mesh" in the UI) or a
    ///     Morrowind model is stored as its X files alone (<see cref="XFileOf" />).
    /// </summary>
    public bool TryExtractFile(string virtualPath, out byte[] data, out string archivePath, out string resolvedPath)
    {
        var normalized = Normalize(virtualPath);
        var path = ResolveSelectedPath(normalized);
        var read = _selection.Read(path);
        if (read.Value is null || read.Receipt.Selected is not { } selected)
        {
            data = [];
            archivePath = string.Empty;
            resolvedPath = string.Empty;
            return false;
        }

        data = read.Value;
        archivePath = selected.SourcePath;
        resolvedPath = path;
        return true;
    }

    /// <summary>
    ///     Resolves a virtual path WITHOUT reading bytes. Returns the backing archive path and the
    ///     resolved (possibly fuzzy-substituted) virtual path. Used by the inspect panel to show the
    ///     fallback mesh a renamed prototype ref actually rendered from. A probe reads no bytes and so leaves no receipt;
    ///     an open <see cref="CaptureObservations" /> scope records its answer.
    /// </summary>
    public bool TryResolvePath(string virtualPath, out string archivePath, out string resolvedPath)
    {
        var normalized = Normalize(virtualPath);
        var path = ResolveSelectedPath(normalized);
        var found = _selection.Probe(path).Selected;
        _observations.Value?.Add(new MeshArchiveObservation(MeshArchiveObservationKind.PathProbe, normalized, 0,
            found is null ? MeshArchiveObservationOutcome.Missing : MeshArchiveObservationOutcome.Present));
        if (found is not { } selected)
        {
            archivePath = string.Empty;
            resolvedPath = string.Empty;
            return false;
        }

        archivePath = selected.SourcePath;
        resolvedPath = path;
        return true;
    }

    /// <summary>
    ///     Whether <paramref name="virtualPath" /> resolves to exactly one entry of the declared mounts, by the
    ///     selection's <see cref="AssetProbeFreshness.Recent" /> probe: the freshness <see cref="GetCacheIdentity" />
    ///     uses, so each mount is checked at most once per revalidation epoch and a repeated path in the same epoch
    ///     costs no stat. Reads no bytes and records no observation. An ambiguous, unavailable or missing path answers
    ///     false. Fallout 4 precombined art asks it once per mesh key of a cell bake (FO4-PRECOMBINE rule R6b).
    /// </summary>
    /// <param name="virtualPath">The data-relative path, either separator, any case.</param>
    /// <returns>True when the recent probe selects one entry.</returns>
    internal bool ContainsRecent(string virtualPath)
    {
        return RecentSelectionStatus(virtualPath) == AssetSelectionStatus.Selected;
    }

    /// <summary>
    ///     Whether the same recent probe as <see cref="ContainsRecent" /> answers
    ///     <see cref="AssetSelectionStatus.Ambiguous" /> (two entries of the path in one mount) or
    ///     <see cref="AssetSelectionStatus.Unavailable" /> (a mount whose check or read failed, so whether it holds the
    ///     path is not known): the path is not known to be absent from the declared mounts although no entry is selected.
    ///     Reads no bytes and records no observation. Fallout 4 precombined art asks it only for a key
    ///     <see cref="ContainsRecent" /> answered false (FO4-HIDE-ABSENT review B1, BMT's guard 2): the game's index
    ///     lookup may find such an entry and draw it, BMT cannot select one, so its references keep drawing one by one.
    /// </summary>
    /// <param name="virtualPath">The data-relative path, either separator, any case.</param>
    /// <returns>True when the recent probe is ambiguous or unavailable.</returns>
    internal bool IsUnselectableRecent(string virtualPath)
    {
        return RecentSelectionStatus(virtualPath) is AssetSelectionStatus.Ambiguous or AssetSelectionStatus.Unavailable;
    }

    private AssetSelectionStatus RecentSelectionStatus(string path)
    {
        var resolved = ResolveSelectedPath(Normalize(path), AssetProbeFreshness.Recent, out var probe);
        return (probe ?? _selection.Probe(resolved, AssetProbeFreshness.Recent)).Status;
    }

    /// <summary>
    ///     Whether a path exists beside the mounts, or cannot safely be proved absent there. The one-time archive
    ///     snapshot checks unmounted sibling archives strictly before using the tolerant resolver index; an unreadable
    ///     directory, archive or name table keeps per-reference drawing. Readable nonmesh archives do not block absence.
    ///     Loose-file metadata is checked live, distinguishing missing files from access or I/O failures. No model bytes
    ///     are read. After disposal this method throws and builds nothing.
    /// </summary>
    /// <param name="virtualPath">The data-relative path, either separator, any case.</param>
    /// <returns>True when an unmounted source contains the path or its absence cannot be established.</returns>
    internal bool ExistsOutsideMounts(string virtualPath)
    {
        ArgumentNullException.ThrowIfNull(virtualPath);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        var normalized = Normalize(virtualPath);
        var index = _unmountedIndex.Value;
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        if (Volatile.Read(ref _unmountedDiscoveryIncomplete) ||
            (index is not null && index.TryResolveExact(normalized, out _)))
        {
            return true;
        }

        if (_unmountedLooseRoots.Count == 0 || normalized.Length == 0 ||
            normalized.Split('\\').Contains(".."))
        {
            return false;
        }

        var relative = normalized.Replace('\\', Path.DirectorySeparatorChar);
        foreach (var root in _unmountedLooseRoots)
        {
            try
            {
                if (LooseFileExistsStrict(root, relative))
                {
                    return true;
                }
            }
            catch (Exception missing) when (missing is FileNotFoundException or DirectoryNotFoundException)
            {
                // An ordinary missing loose path is evidence of absence.
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or
                                           System.Security.SecurityException or ArgumentException or NotSupportedException)
            {
                return true; // Access failures and invalid paths cannot prove the model absent.
            }
        }

        return false;
    }

    /// <summary>Resolves engine casing without swallowing access failures as HostPath's tolerant helpers do.</summary>
    private static bool LooseFileExistsStrict(string root, string relative)
    {
        var path = Path.Join(root, relative);
        if (!OperatingSystem.IsWindows())
        {
            path = root;
            foreach (var segment in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                var matches = Directory.EnumerateFileSystemEntries(path)
                    .Where(candidate => Path.GetFileName(candidate).Equals(segment, StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if (matches.Length == 0)
                {
                    return false;
                }
                if (matches.Length > 1)
                {
                    return true; // Case-ambiguous source paths cannot establish absence.
                }
                path = matches[0];
            }
        }
        return (File.GetAttributes(path) & FileAttributes.Directory) == 0;
    }

    /// <summary>
    ///     How many mesh archives discovery found in the mounts' directories that this set does not mount (see
    ///     <see cref="ExistsOutsideMounts" />). Forces the one-time discovery; for tests and the log.
    /// </summary>
    internal int UnmountedDiscoveredArchiveCount
    {
        get
        {
            _ = _unmountedIndex.Value;
            return Volatile.Read(ref _unmountedArchiveCount);
        }
    }

    /// <summary>
    ///     The directories of a plan's mounts, in mount order: the directory of each archive mount and each
    ///     loose-directory mount itself (a loose mount is the Data folder), each once, ordinal-ignore-case, without a
    ///     trailing separator. The <c>.csg</c> files are looked for here (<c>CombinedArtSource.GeometryDirectories</c>)
    ///     and so are the unmounted sources of <see cref="ExistsOutsideMounts" />.
    /// </summary>
    /// <param name="plan">The mesh sources' plan.</param>
    /// <returns>The directories.</returns>
    internal static IReadOnlyList<string> MountDirectories(AssetSourcePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new List<string>();
        foreach (var mount in plan.Mounts)
        {
            var directory = mount.Kind == AssetMountKind.LooseDirectory ? mount.Path : Path.GetDirectoryName(mount.Path);
            if (string.IsNullOrEmpty(directory))
            {
                continue;
            }

            directory = Path.TrimEndingDirectorySeparator(directory);
            if (seen.Add(directory))
            {
                directories.Add(directory);
            }
        }

        return directories;
    }

    /// <summary>The mount directories that are not themselves a loose-directory mount of the plan.</summary>
    private static IReadOnlyList<string> UnmountedLooseRoots(AssetSourcePlan plan)
    {
        var looseMounts = new HashSet<string>(
            plan.Mounts.Where(static m => m.Kind == AssetMountKind.LooseDirectory)
                .Select(static m => Path.TrimEndingDirectorySeparator(m.Path)),
            StringComparer.OrdinalIgnoreCase);
        return [.. MountDirectories(plan).Where(directory => !looseMounts.Contains(directory))];
    }

    /// <summary>
    ///     Takes a names-only snapshot of unmounted mesh sources. Strict enumeration and archive checks retain unknown
    ///     sources that discovery or DataFolderIndex intentionally skip. BSA validation leases remain held until the
    ///     index acquires its own leases; BA2 names are streamed before checking every expected mesh in the final index.
    /// </summary>
    private DataFolderIndex? BuildUnmountedIndex()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed), this);
        var mounted = new HashSet<string>(ArchivePaths.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var incomplete = false;
        foreach (var directory in MountDirectories(_selection.Plan))
        {
            try
            {
                // Discovery may omit a corrupt header or an unreadable name table; enumerate independently too.
                foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    var extension = Path.GetExtension(path);
                    if (extension.Equals(".ba2", StringComparison.OrdinalIgnoreCase) ||
                        extension.Equals(".bsa", StringComparison.OrdinalIgnoreCase))
                    {
                        candidates.Add(Path.GetFullPath(path));
                    }
                }
                foreach (var path in BsaDiscovery.DiscoverInDirectory(directory).MeshesBsaPaths)
                {
                    candidates.Add(Path.GetFullPath(path));
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or
                                           System.Security.SecurityException)
            {
                incomplete = true;
            }
        }

        candidates.ExceptWith(mounted);
        var unmounted = new List<string>();
        var expectedMeshPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var leases = new List<IDisposable>();
        DataFolderIndex? index = null;
        try
        {
            foreach (var archive in candidates)
            {
                try
                {
                    if (ReadBa2MeshNames(archive, expectedMeshPaths) is { } hasBa2Meshes)
                    {
                        if (hasBa2Meshes)
                        {
                            unmounted.Add(archive);
                        }
                        continue;
                    }

                    var lease = ArchiveHandleRegistry.Shared.Acquire(archive);
                    leases.Add(lease);
                    var reader = lease.Reader;
                    if (reader.Bsa is { } bsa && bsa.AllFiles.Any(static file =>
                            file.Name is null || file.Folder is null || file.Folder.Name is null))
                    {
                        incomplete = true;
                    }

                    var hasMeshes = false;
                    foreach (var name in reader.EnumerateFilePaths())
                    {
                        var normalized = Normalize(name);
                        if (normalized.StartsWith("meshes\\", StringComparison.OrdinalIgnoreCase))
                        {
                            hasMeshes = true;
                            if (AssetPathRules.IsIndexableAsset(Path.GetExtension(normalized)))
                            {
                                expectedMeshPaths.Add(normalized);
                            }
                        }
                    }
                    if (hasMeshes)
                    {
                        unmounted.Add(archive);
                    }
                }
                catch (Exception failure) when (failure is IOException or InvalidDataException or
                                               UnauthorizedAccessException or NotSupportedException or
                                               OverflowException or ArgumentException or System.Security.SecurityException)
                {
                    incomplete = true;
                }
            }

            if (unmounted.Count > 0)
            {
                var built = DataFolderIndex.FromArchivePaths(unmounted, false, ArchiveHandleRegistry.Shared);
                index = built;
                // Tolerant indexing can refuse an archive or a truncated entry even after its names were readable.
                incomplete |= expectedMeshPaths.Any(path => !built.TryResolveExact(path, out _));
            }
            Volatile.Write(ref _unmountedArchiveCount, unmounted.Count);
            Volatile.Write(ref _unmountedDiscoveryIncomplete, incomplete);
            lock (_unmountedGate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                _builtUnmountedIndex = index;
                var result = index;
                index = null;
                return result;
            }
        }
        finally
        {
            index?.Dispose();
            foreach (var lease in leases)
            {
                lease.Dispose();
            }
        }
    }

    /// <summary>
    ///     Streams BA2 names strictly without materializing sound/voice record graphs. Texture archives cannot contain
    ///     merged models. Returns null for non-BA2 paths, which are checked through the existing shared archive reader.
    /// </summary>
    private static bool? ReadBa2MeshNames(string archive, HashSet<string> expectedMeshPaths)
    {
        if (!Path.GetExtension(archive).Equals(".ba2", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        using var stream = File.OpenRead(archive);
        using var reader = new BinaryReader(stream);
        var header = Ba2Header.Read(reader);
        if (header.Type is Ba2HeaderType.Texture or Ba2HeaderType.Gnmf || header.FileCount == 0)
        {
            return false;
        }
        if (!header.HasNameTable || header.NameTableOffset > (ulong)stream.Length ||
            checked((ulong)stream.Position + header.FileCount * 36UL) > header.NameTableOffset)
        {
            throw new InvalidDataException("An unmounted general archive has no complete named record table.");
        }

        stream.Position = checked((long)header.NameTableOffset);
        var buffer = ArrayPool<byte>.Shared.Rent(ushort.MaxValue);
        var hasMeshes = false;
        try
        {
            for (uint i = 0; i < header.FileCount; i++)
            {
                var length = reader.ReadUInt16();
                if (length == 0)
                {
                    throw new InvalidDataException("An unmounted archive contains an unnamed entry.");
                }
                var bytes = buffer.AsSpan(0, length);
                stream.ReadExactly(bytes);
                var path = Normalize(Encoding.UTF8.GetString(bytes));
                if (path.StartsWith("meshes\\", StringComparison.OrdinalIgnoreCase))
                {
                    hasMeshes = true;
                    if (AssetPathRules.IsIndexableAsset(Path.GetExtension(path)))
                    {
                        expectedMeshPaths.Add(path);
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        return hasMeshes;
    }

    internal MeshArchiveLookupMetadata GetLookupMetadata(string virtualPath)
    {
        var normalized = Normalize(virtualPath);
        var selectedPath = ResolveSelectedPath(normalized);
        var lastRead = _selection.LastReceipt(selectedPath);
        var selected = lastRead is not null && _selection.IsCurrent(lastRead)
            ? lastRead.Selected : lastRead is not null ? null : _selection.Probe(selectedPath).Selected;
        if (selected is not null)
        {
            return new(selectedPath, true, ArchiveSetIdentity + "|" + _selection.Plan.Identity,
                selected.SourcePath, selected.SourceLength, selected.SourceWriteTicks, selected.NameHash, selected.RawSize,
                selected.Size <= uint.MaxValue ? (uint)selected.Size : null,
                selected.Offset is >= 0 and <= uint.MaxValue ? (uint)selected.Offset.Value : null);
        }
        return new MeshArchiveLookupMetadata(normalized, false, ArchiveSetIdentity,
            null, null, null, null, null, null, null);
    }

    /// <summary>
    ///     The admission key ReferenceMeshCache12 rebuilds on the render thread for every distinct mesh of every
    ///     reference sweep. An exact selection supplies its recent observation directly to the mesh key.
    /// </summary>
    internal string GetCacheIdentity(string path)
    {
        var keys = LazyInitializer.EnsureInitialized(ref _meshAdmissionKeys, static () => new MeshAdmissionKeys());
        var prior = keys.Find(path);
        var normalized = prior?.LookupPath ?? Normalize(path);
        var resolved = ResolveSelectedPath(normalized, AssetProbeFreshness.Recent, out var probe);
        return keys.Get(_selection, path, resolved, probe, normalized, prior);
    }

    private string ResolveSelectedPath(string path) =>
        ResolveSelectedPath(path, AssetProbeFreshness.Current, out _);

    private string ResolveSelectedPath(string path, AssetProbeFreshness freshness, out AssetSelectionReceipt? probe)
    {
        // Explicit rename-map and fuzzy policies remain in the conversion resolver. Physical
        // candidate selection and reads are always adjudicated by the shared source plan.
        if (_pathRenames is not null && _pathRenames.ContainsKey(path))
        {
            probe = null;
            return Resolve(path).ResolvedPath ?? path;
        }
        probe = _selection.Probe(path, freshness);
        if (probe.Status != AssetSelectionStatus.Missing) return path;
        if (XFileOf(path, freshness) is { } xFile)
        {
            probe = xFile;
            return xFile.RequestedPath;
        }

        // An exact search answers a missing path with the path itself, unless the file may have another extension.
        if (!_enableFuzzy && !AssetPathRules.ExtensionSwaps.ContainsKey(Path.GetExtension(path))) return path;
        var resolved = Resolve(path).ResolvedPath ?? path;
        if (resolved != path) probe = null;
        return resolved;
    }

    /// <summary>
    ///     The X file Morrowind.exe loads for a model the archives do not hold under its own name:
    ///     X&lt;stem&gt;.nif in the same folder, when X&lt;stem&gt;.kf is there too. The Xbox discs store most
    ///     animated models that way alone: the silt striders, the banners, the creatures.
    /// </summary>
    /// <remarks>
    ///     Read in PC Morrowind.exe on December 15, 2026: the load at 0x4F0400 asks the test at 0x4F0790 for the KF,
    ///     and activators, containers, doors, creatures, NPCs and lights (through 0x4D2440) load that way; a static
    ///     (0x4F1380) loads its plain file alone. A path does not say which record asks for it, so this answers for
    ///     every model, and only once the plain file is missing: no static placed on either Xbox disc names such a
    ///     model. The program prefers the X file even where the plain one is stored. The plain one carries its own
    ///     motion and draws the same model at rest (compared on the PC's silt strider), so it stays the first choice.
    /// </remarks>
    /// <param name="path">A normalized path whose own probe answered missing.</param>
    /// <param name="freshness">The freshness of that probe, so a cache key and the read it stands for agree.</param>
    /// <returns>The X file's probe, or null when the rule does not apply.</returns>
    private AssetSelectionReceipt? XFileOf(string path, AssetProbeFreshness freshness)
    {
        if (!_isMorrowind || !path.StartsWith(@"meshes\", StringComparison.Ordinal) ||
            !path.EndsWith(".nif", StringComparison.Ordinal))
        {
            return null;
        }

        var cut = path.LastIndexOf('\\') + 1;
        var model = string.Concat(path.AsSpan(0, cut), "x", path.AsSpan(cut));
        var probe = _selection.Probe(model, freshness);
        return probe.Status == AssetSelectionStatus.Selected &&
               _selection.Probe(string.Concat(model.AsSpan(0, model.Length - 4), ".kf"), freshness).Status ==
               AssetSelectionStatus.Selected
            ? probe
            : null;
    }

    private DataFolderResolution Resolve(string normalizedPath)
    {
        return _resolveCache.GetOrAdd(normalizedPath, static (path, set) =>
        {
            // The persisted rename map is a deliberate, user-triggered resolution (conversion
            // parity), so it outranks the live fuzzy cascade — but a mapped path that no longer
            // resolves (donor set changed since the sidecar was built) falls through to the
            // normal lookup rather than failing.
            if (set._pathRenames is not null && set._pathRenames.TryGetValue(path, out var mapped))
            {
                var mappedNormalized = Normalize(mapped);
                var viaMap = set._resolver.Value.Resolve(mappedNormalized);
                if (viaMap.Kind != AssetResolutionKind.Missing)
                {
                    // An exact hit on the MAPPED path reports no ResolvedPath ("you got what you
                    // asked for") — but relative to the ORIGINAL request this is a substitution,
                    // and consumers surface ResolvedPath as the "Fallback Mesh" label.
                    return viaMap.ResolvedPath is null ? viaMap with { ResolvedPath = mappedNormalized } : viaMap;
                }
            }

            return set._resolver.Value.Resolve(path);
        }, this);
    }

    /// <summary>Opens every archive that can be read; a lookup reports the others as unavailable.</summary>
    private static ArchiveLease[] OpenArchives(IReadOnlyList<string> archivePaths)
    {
        var opened = new List<ArchiveLease>(archivePaths.Count);
        foreach (var path in archivePaths)
        {
            try
            {
                opened.Add(ArchiveHandleRegistry.Shared.Acquire(path));
            }
            catch (Exception ex)
            {
                Logger.Instance.Debug($"[Meshes] {Path.GetFileName(path)} was not opened: {ex.Message}");
            }
        }

        return [.. opened];
    }

    private DataFolderResolver BuildResolver(bool includeLooseFiles)
    {
        // Shared handles: the 3D viewer, NPC browser, and headless profiler open overlapping
        // archive sets in one process — the registry dedups the parse + memory map per archive.
        // ArchiveSetIdentity/GetLookupMetadata keep their own FileInfo stats (cache keys unchanged).
        var index = DataFolderIndex.FromArchivePaths(ArchivePaths, includeLooseFiles, ArchiveHandleRegistry.Shared);
        lock (_unmountedGate)
        {
            if (!_disposed)
            {
                _builtIndex = index;
                // Empty baseline + the real index as the SOLE secondary: the baseline-exact strategy returns
                // AlreadyInBaseline with a null Source (unusable for extraction), so routing everything through
                // the secondary guarantees every hit carries a readable Source (and a ResolvedPath when fuzzy).
                return new DataFolderResolver(_emptyBaseline, [index], false, _enableFuzzy);
            }
        }

        index.Dispose();
        throw new ObjectDisposedException(nameof(MeshArchiveSet));
    }

    private static string Normalize(string virtualPath)
    {
        // Lowercase, matching how AssetPathRules.NormalizeDataRelativePath builds the index keys.
        // The conversion pipeline lowercases every request (TryNormalizeRequestPath) before it hits
        // DataFolderResolver, but render-side requests arrived mixed-case — and the index's
        // by-last-directory buckets are Ordinal over lowercased keys, so "SCOL"/"Furniture" lookups
        // returned empty and the substring-suffix + directory-containment fuzzy passes were dead
        // code at render time. That is why prototype renames (SCOLParkingLotChunk03 →
        // scolparkinglotchunk03b) resolved during DMP→ESM conversion but not in the viewer.
        return virtualPath.Replace('/', '\\').ToLowerInvariant();
    }

    private static string ArchivePathOf(AssetSource source)
    {
        return source switch
        {
            BsaAssetSource bsa => bsa.ArchivePath,
            Ba2AssetSource ba2 => ba2.ArchivePath,
            LooseFileAssetSource loose => loose.AbsolutePath,
            _ => string.Empty
        };
    }

    private (string ArchivePath, long? ArchiveLength, long? ArchiveTicks) ArchiveStatsOf(AssetSource source)
    {
        var archivePath = ArchivePathOf(source);
        if (source is LooseFileAssetSource loose)
        {
            // Loose meshes have no archive; their metadata carries the file's own size + mtime.
            var fileInfo = new FileInfo(loose.AbsolutePath);
            return fileInfo.Exists
                ? (archivePath, fileInfo.Length, fileInfo.LastWriteTimeUtc.Ticks)
                : (archivePath, null, null);
        }

        return _archiveStats.TryGetValue(archivePath, out var stat)
            ? (archivePath, stat.Length, stat.Ticks)
            : (archivePath, null, null);
    }

    /// <summary>
    ///     File-identity fields used (with the archive identity) as the decoded-mesh disk-cache key.
    ///     BSA records map directly; a BA2 DX10 (texture) entry keys off its first chunk; a loose
    ///     file has no record-level metadata (null — the archive-stat fields key it instead).
    /// </summary>
    private static (ulong NameHash, uint RawSize, uint Size, uint Offset)? GetSourceMetadata(AssetSource source)
    {
        return source switch
        {
            BsaAssetSource bsa => (bsa.Record.NameHash, bsa.Record.RawSize, bsa.Record.Size, bsa.Record.Offset),
            Ba2AssetSource ba2 => ba2.Record is { Kind: Ba2HeaderType.Texture, Texture: { Chunks.Count: > 0 } texture }
                ? (ba2.Record.NameHash, texture.Chunks[0].PackedSize, texture.Chunks[0].FullSize,
                    (uint)texture.Chunks[0].Offset)
                : ((ulong)ba2.Record.NameHash, ba2.Record.PackedSize, ba2.Record.RealSize, (uint)ba2.Record.Offset),
            _ => null
        };
    }
}

internal sealed record MeshArchiveLookupMetadata(
    string NormalizedPath,
    bool Found,
    string ArchiveSetIdentity,
    string? ArchivePath,
    long? ArchiveLength,
    long? ArchiveLastWriteUtcTicks,
    ulong? FileNameHash,
    uint? FileRawSize,
    uint? FileSize,
    uint? FileOffset);

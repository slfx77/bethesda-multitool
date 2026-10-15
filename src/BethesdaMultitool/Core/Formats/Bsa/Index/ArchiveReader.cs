using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;

namespace BethesdaMultitool.Core.Formats.Bsa.Index;

/// <summary>
///     Unified read-only accessor over a Bethesda game archive, chosen by content probe
///     (<see cref="ArchiveProbe" />) — a classic BSA or a Bethesda Archive 2 today, with the classic
///     families (Arena/XnGine BSA, Fallout DAT, Tactics BOS) joining behind the same seam. Lets
///     callers (the CLI <c>archive</c> command group, the GUI extractor tab + NIF browser, the audio
///     transcriber, the VFS) accept any container without caring which it is. The texture side
///     already dispatches via <c>NifTextureArchiveSourceFactory</c>; this is the mesh/general-side
///     parallel. Backends are memory-mapped and thread-safe, so <see cref="Extract" /> may be called
///     concurrently.
/// </summary>
public sealed class ArchiveReader : IDisposable
{
    private readonly Lazy<IReadOnlyDictionary<string, Ba2FileRecord>> _ba2FileIndex;
    private readonly Lazy<IReadOnlyDictionary<string, BsaFileRecord>> _bsaFileIndex;

    // Lazy<T> (ExecutionAndPublication) so racing first lookups build the index exactly once —
    // the old `_byPath ??= BuildIndex()` let concurrent first calls each build a full private
    // index (wasted work; last assignment won).
    private readonly Lazy<Dictionary<string, ArchiveEntry>> _byPath;
    private readonly Lazy<PhysicalEntryIndex> _physicalEntries;

    private ArchiveReader(IArchiveBackend backend)
    {
        Backend = backend;
        _byPath = new Lazy<Dictionary<string, ArchiveEntry>>(BuildIndex);
        _physicalEntries = new Lazy<PhysicalEntryIndex>(BuildPhysicalIndex);
        // Texture resolvers use the format records directly so extraction stays allocation-free.
        // Keep those immutable path maps on the shared reader: CPU decode, native D3D12 upload,
        // and any other resolver leasing this handle then pay the O(entry-count) build only once.
        _bsaFileIndex = new Lazy<IReadOnlyDictionary<string, BsaFileRecord>>(
            BuildBsaFileIndex,
            LazyThreadSafetyMode.ExecutionAndPublication);
        _ba2FileIndex = new Lazy<IReadOnlyDictionary<string, Ba2FileRecord>>(
            BuildBa2FileIndex,
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The format backend — the seam <c>ArchiveHandleRegistry</c> shares handles through.</summary>
    internal IArchiveBackend Backend { get; }

    /// <summary>True when the underlying container is a BA2 (vs a classic BSA).</summary>
    public bool IsBa2 => Backend is IBa2ExtractorSource;

    /// <summary>Short format label for display: <c>"BSA"</c> or <c>"BA2"</c> (more as families land).</summary>
    public string FormatName => Backend.FormatName;

    /// <summary>Platform label: a BSA may be Xbox 360 or PC; a BA2 is always PC.</summary>
    public string PlatformLabel => Backend.PlatformLabel;

    /// <summary>Total entry count across the container.</summary>
    public int TotalFiles => Backend.TotalFiles;

    /// <summary>
    ///     Bytes the container occupies, for the families spread over several files (the Arena
    ///     floppy installer's volumes). Null means the opened file's own length is the answer.
    /// </summary>
    public long? ContainerSizeBytes => Backend.ContainerSizeBytes;

    /// <summary>The parsed BSA archive, or null when this is not a BSA (for format-specific display).</summary>
    public BsaArchive? Bsa => AsBsaExtractor?.Archive;

    /// <summary>The parsed BA2 archive, or null when this is not a BA2 (for format-specific display).</summary>
    public Ba2Archive? Ba2 => AsBa2Extractor?.Archive;

    /// <summary>
    ///     The underlying BSA extractor, non-null only for a BSA. This is the hook for the inherently
    ///     BSA/Xbox-360 conversion path (DDX→DDS, XMA→WAV, NIF endian swap), which has no analogue in
    ///     any other family because they are already PC formats.
    /// </summary>
    public BsaExtractor? AsBsaExtractor => (Backend as IBsaExtractorSource)?.Extractor;

    /// <summary>
    ///     The underlying BA2 extractor, non-null only for a BA2. Counterpart of
    ///     <see cref="AsBsaExtractor" /> for callers that need record-typed extraction
    ///     (e.g. texture sources built over a shared <see cref="ArchiveReader" /> handle).
    /// </summary>
    public Ba2Extractor? AsBa2Extractor => (Backend as IBa2ExtractorSource)?.Extractor;

    public void Dispose()
    {
        Backend.Dispose();
    }

    /// <summary>Opens <paramref name="path" /> with the format chosen by <see cref="ArchiveProbe" />.</summary>
    public static ArchiveReader Open(string path)
    {
        return new ArchiveReader(ArchiveProbe.Open(path));
    }

    /// <summary>
    ///     Opens a container held in memory (an archive read out of a disc image) when its family parses from memory
    ///     (<see cref="ArchiveProbe.TryOpenInMemory" />: the Arena BSA today). The reader keeps the bytes; nothing is
    ///     mapped, so disposing it releases nothing but them.
    /// </summary>
    /// <param name="bytes">The whole container.</param>
    /// <param name="name">What the container is called in messages.</param>
    /// <returns>The reader, or null when no family that parses from memory claims the bytes.</returns>
    internal static ArchiveReader? TryOpenInMemory(byte[] bytes, string name)
    {
        return ArchiveProbe.TryOpenInMemory(bytes, name) is { } backend ? new ArchiveReader(backend) : null;
    }

    /// <summary>All entries in the archive (folder trees flattened; flat containers are already lists).</summary>
    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        return Backend.ListFiles();
    }

    /// <summary>
    ///     Streams virtual paths in archive order. BA2 and classic BSA backends serve these from
    ///     their parsed records directly, so browse-only scans do not first allocate an
    ///     <see cref="ArchiveEntry" /> wrapper for every non-NIF asset.
    /// </summary>
    public IEnumerable<string> EnumerateFilePaths()
    {
        return Backend.EnumerateFilePaths();
    }

    /// <summary>Extracts an entry returned by <see cref="ListFiles" /> to bytes. Thread-safe.</summary>
    public byte[] Extract(ArchiveEntry entry)
    {
        return Backend.Extract(entry);
    }

    /// <summary>
    ///     Extracts an entry only when its stored and decompressed forms fit the caller's strict
    ///     allocation bound. Classic BSA checks its embedded decompressed-size prefix before
    ///     allocating; BA2 metadata already carries the real size.
    /// </summary>
    internal byte[] ExtractBounded(ArchiveEntry entry, long maximumBytes)
    {
        if (maximumBytes < 0 || maximumBytes > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumBytes));
        }

        if (entry.Size < 0 || entry.Size > maximumBytes)
        {
            throw new InvalidDataException(
                $"Archive entry '{entry.FullPath}' is {entry.Size} bytes, exceeding the " +
                $"{maximumBytes}-byte caller limit.");
        }

        byte[] data;
        if (Backend is XnGineBsaBackend xngine)
        {
            data = xngine.ExtractBounded(entry, (int)maximumBytes);
        }
        else if (Backend is IBsaExtractorSource bsa && entry.Record is BsaFileRecord bsaRecord)
        {
            data = bsa.Extractor.ExtractFileBounded(bsaRecord, maximumBytes);
        }
        else
        {
            if (entry.Record is Ba2FileRecord ba2Record &&
                ba2Record.PackedSize > maximumBytes)
            {
                throw new InvalidDataException(
                    $"BA2 entry '{entry.FullPath}' stores {ba2Record.PackedSize} packed bytes, " +
                    $"exceeding the {maximumBytes}-byte caller limit.");
            }

            data = Backend.Extract(entry);
        }

        if (data.LongLength > maximumBytes)
        {
            throw new InvalidDataException(
                $"Archive entry '{entry.FullPath}' expanded to {data.LongLength} bytes, exceeding " +
                $"the {maximumBytes}-byte caller limit.");
        }

        return data;
    }

    /// <summary>
    ///     Extracts an entry to <paramref name="outputDir" /> under its virtual path. Returns whether
    ///     the file was written (or already present when <paramref name="overwrite" /> is false).
    /// </summary>
    public Task<bool> ExtractToDiskAsync(ArchiveEntry entry, string outputDir, bool overwrite = false)
    {
        return Backend.ExtractToDiskAsync(entry, outputDir, overwrite);
    }

    /// <summary>File-extension histogram, delegated to the backing extractor.</summary>
    public Dictionary<string, int> GetExtensionStats()
    {
        return Backend.GetExtensionStats();
    }

    /// <summary>
    ///     Files-per-folder histogram. Folder-tree formats report their real tree; flat containers
    ///     derive it from entry paths so every format presents the same grouping.
    /// </summary>
    public Dictionary<string, int> GetFolderStats()
    {
        return Backend.GetFolderStats();
    }

    /// <summary>
    ///     Reads a file by its full virtual path (case-insensitive, accepts <c>/</c> or <c>\</c>), or
    ///     null when absent. Builds a path index on first use for O(1) lookups. Thread-safe.
    /// </summary>
    public byte[]? ReadFile(string fullPath)
    {
        var normalized = Normalize(fullPath);
        if (Backend is IBsaExtractorSource bsa)
        {
            return GetBsaFileIndex().TryGetValue(normalized, out var record)
                ? bsa.Extractor.ExtractFile(record)
                : null;
        }

        if (Backend is IBa2ExtractorSource ba2)
        {
            return GetBa2FileIndex().TryGetValue(normalized, out var record)
                ? ba2.Extractor.ExtractFile(record)
                : null;
        }

        return FindEntry(normalized) is { } entry ? Extract(entry) : null;
    }

    /// <summary>
    ///     Looks up an entry by full virtual path without extracting it (case-insensitive, accepts
    ///     <c>/</c> or <c>\</c>), or null when absent. Thread-safe.
    /// </summary>
    public ArchiveEntry? FindEntry(string fullPath)
    {
        return _byPath.Value.TryGetValue(Normalize(fullPath), out var entry) ? entry : null;
    }

    /// <summary>All physical same-path entries; no first/last-record priority is inferred.</summary>
    internal IReadOnlyList<PhysicalArchiveEntry> FindPhysicalEntries(string path)
    {
        var key = Normalize(path);
        var index = _physicalEntries.Value;
        if (index.Duplicates.TryGetValue(key, out var multiple)) return multiple;
        return index.First.TryGetValue(key, out var first) ? [first] : [];
    }

    private PhysicalEntryIndex BuildPhysicalIndex()
    {
        var first = new Dictionary<string, PhysicalArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new Dictionary<string, List<PhysicalArchiveEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ListFiles())
        {
            var key = Normalize(entry.FullPath);
            if (!first.TryGetValue(key, out var original)) first.Add(key, new(entry, 0));
            else
            {
                if (!duplicates.TryGetValue(key, out var group)) duplicates.Add(key, group = [original]);
                group.Add(new(entry, group.Count));
            }
        }
        return new(first, duplicates);
    }

    internal sealed record PhysicalArchiveEntry(ArchiveEntry Entry, int Occurrence);
    private sealed record PhysicalEntryIndex(Dictionary<string, PhysicalArchiveEntry> First,
        Dictionary<string, List<PhysicalArchiveEntry>> Duplicates);

    /// <summary>
    ///     Shared, immutable path index over the parsed BSA records. The dictionary is built at
    ///     most once per reader even when CPU and GPU texture resolvers arrive concurrently.
    /// </summary>
    internal IReadOnlyDictionary<string, BsaFileRecord> GetBsaFileIndex()
    {
        if (AsBsaExtractor is null)
        {
            throw new InvalidOperationException("The archive is not a BSA.");
        }

        return _bsaFileIndex.Value;
    }

    /// <summary>
    ///     Shared, immutable path index over the parsed BA2 records. The dictionary is built at
    ///     most once per reader even when CPU and GPU texture resolvers arrive concurrently.
    /// </summary>
    internal IReadOnlyDictionary<string, Ba2FileRecord> GetBa2FileIndex()
    {
        if (AsBa2Extractor is null)
        {
            throw new InvalidOperationException("The archive is not a BA2.");
        }

        return _ba2FileIndex.Value;
    }

    private Dictionary<string, ArchiveEntry> BuildIndex()
    {
        var map = new Dictionary<string, ArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in ListFiles())
        {
            map[Normalize(entry.FullPath)] = entry;
        }

        return map;
    }

    private Dictionary<string, BsaFileRecord> BuildBsaFileIndex()
    {
        var extractor = AsBsaExtractor
                        ?? throw new InvalidOperationException("The archive is not a BSA.");
        var map = new Dictionary<string, BsaFileRecord>(
            extractor.Archive.TotalFiles,
            StringComparer.OrdinalIgnoreCase);
        foreach (var file in extractor.Archive.AllFiles)
        {
            if (!string.IsNullOrEmpty(file.FullPath))
            {
                map[Normalize(file.FullPath)] = file;
            }
        }

        return map;
    }

    private Dictionary<string, Ba2FileRecord> BuildBa2FileIndex()
    {
        var extractor = AsBa2Extractor
                        ?? throw new InvalidOperationException("The archive is not a BA2.");
        var map = new Dictionary<string, Ba2FileRecord>(
            extractor.Archive.TotalFiles,
            StringComparer.OrdinalIgnoreCase);
        foreach (var file in extractor.Archive.AllFiles)
        {
            if (!string.IsNullOrEmpty(file.FullPath))
            {
                map[Normalize(file.FullPath)] = file;
            }
        }

        return map;
    }

    private static string Normalize(string path)
    {
        return path.Replace('/', '\\');
    }
}

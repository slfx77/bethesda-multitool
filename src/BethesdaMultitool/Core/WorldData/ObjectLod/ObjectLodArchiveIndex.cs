using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     One world's object LOD files across its mesh archives (rules R1 and R2): the <c>lodsettings\&lt;world&gt;.lod</c>
///     grid and every <c>.bto</c> block the world's objects folder holds, in the archive list's order, the first
///     occurrence of a name winning (Assumed precedence, as <see cref="ObjectLodResourceIndex" />). A block name that
///     does not parse, is misaligned to the grid origin or lies outside the grid is listed as refused with its reason,
///     never dropped; a block whose parent one level up is absent is listed as an orphan, not refused (claim A2: retail
///     refuses none and has the two orphans L4 (-98, -89) and L16 (18, 131)). Entries are read one at a time through
///     <see cref="Ba2Extractor" /> (thread-safe, memory-mapped), each bounded at <see cref="MaximumEntryBytes" />. The
///     index owns its archive handles.
/// </summary>
internal sealed class ObjectLodArchiveIndex : IDisposable
{
    /// <summary>The largest entry read (the largest retail L32 block is under 1 MiB: 9,830 transforms of 64 bytes).</summary>
    public const long MaximumEntryBytes = 64L * 1024 * 1024;

    private readonly Dictionary<ObjectLodBlockKey, ObjectLodBlockEntry> _blocks;
    private readonly Dictionary<string, Ba2Extractor> _extractors;
    private bool _disposed;

    private ObjectLodArchiveIndex(string worldEditorId, ObjectLodSettings settings, string settingsPath,
        string settingsArchivePath, Dictionary<ObjectLodBlockKey, ObjectLodBlockEntry> blocks,
        IReadOnlyList<ObjectLodRefusedName> refused, IReadOnlyList<ObjectLodBlockKey> orphans, int shadowedNames,
        IReadOnlyList<string> skippedArchives, Dictionary<string, Ba2Extractor> extractors)
    {
        WorldEditorId = worldEditorId;
        Settings = settings;
        SettingsPath = settingsPath;
        SettingsArchivePath = settingsArchivePath;
        _blocks = blocks;
        PresentKeys = blocks.Keys.ToHashSet();
        Refused = refused;
        Orphans = orphans;
        ShadowedNames = shadowedNames;
        SkippedArchives = skippedArchives;
        _extractors = extractors;
    }

    /// <summary>The world's EditorID as the caller named it.</summary>
    public string WorldEditorId { get; }

    /// <summary>The world's grid.</summary>
    public ObjectLodSettings Settings { get; }

    /// <summary>The settings entry as the archive names it.</summary>
    public string SettingsPath { get; }

    /// <summary>The archive the settings came from.</summary>
    public string SettingsArchivePath { get; }

    /// <summary>The aligned blocks, keyed by block key.</summary>
    public IReadOnlyDictionary<ObjectLodBlockKey, ObjectLodBlockEntry> Blocks => _blocks;

    /// <summary>Block names the index refused, each with its reason (retail: none).</summary>
    public IReadOnlyList<ObjectLodRefusedName> Refused { get; }

    /// <summary>Aligned blocks whose parent block one level up is absent, in key order.</summary>
    public IReadOnlyList<ObjectLodBlockKey> Orphans { get; }

    /// <summary>Block names a later archive repeated (the first occurrence is kept).</summary>
    public int ShadowedNames { get; }

    /// <summary>Archives not scanned, each with the reason.</summary>
    public IReadOnlyList<string> SkippedArchives { get; }

    /// <summary>The set of aligned block keys, for <see cref="ObjectLodSelection" />.</summary>
    public IReadOnlySet<ObjectLodBlockKey> PresentKeys { get; }

    /// <summary>
    ///     Opens a world's object LOD index over its mesh archives (GNRL BA2s; a BSA or a DX10 archive is skipped with its
    ///     reason). Returns null with the absence reason when no archive holds the world's <c>.lod</c>, when it does not
    ///     read, or when no aligned block exists.
    /// </summary>
    /// <param name="meshArchivePaths">The world's mesh archives in list order (BsaDiscovery's MeshesBsaPaths).</param>
    /// <param name="worldEditorId">The world's EditorID, matched ignoring ASCII case.</param>
    /// <param name="absence">Why there is no index.</param>
    /// <param name="cancellationToken">Cancels between archives.</param>
    /// <returns>The index, or null.</returns>
    public static ObjectLodArchiveIndex? Open(IReadOnlyList<string> meshArchivePaths, string worldEditorId,
        out string? absence, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meshArchivePaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(worldEditorId);
        var settingsPath = ObjectLodSettings.EntryPath(worldEditorId);
        var skipped = new List<string>();
        var extractors = new Dictionary<string, Ba2Extractor>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<(string Path, string ArchivePath, Ba2FileRecord Record)>();
        ObjectLodSettings? settings = null;
        string? settingsName = null;
        string? settingsArchive = null;
        string? settingsRefusal = null;
        var success = false;
        try
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in meshArchivePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!seen.Add(Path.GetFullPath(path)))
                {
                    skipped.Add(path + ": listed twice");
                    continue;
                }

                if (!TryOpenArchive(path, skipped, out var archive))
                {
                    continue;
                }

                Ba2FileRecord? lodRecord = null;
                var blockRecords = new List<Ba2FileRecord>();
                foreach (var record in archive.Files)
                {
                    if (record.Name is not { } name)
                    {
                        continue;
                    }

                    if (settings is null && settingsRefusal is null && lodRecord is null &&
                        name.Length == settingsPath.Length && AsciiEquals(name, settingsPath))
                    {
                        lodRecord = record;
                    }
                    else if (ObjectLodBlockKey.IsInWorldObjectsFolder(worldEditorId, name))
                    {
                        blockRecords.Add(record);
                    }
                }

                if (lodRecord is null && blockRecords.Count == 0)
                {
                    continue;
                }

                var extractor = OpenExtractor(archive, path);
                if (lodRecord is not null)
                {
                    settingsName = lodRecord.Name;
                    settingsArchive = path;
                    if (!TryRead(extractor, lodRecord, out var bytes, out var failure))
                    {
                        settingsRefusal = failure;
                    }
                    else if (ObjectLodSettings.TryParse(bytes, out var parsed, out var refusal))
                    {
                        settings = parsed;
                    }
                    else
                    {
                        settingsRefusal = refusal;
                    }
                }

                if (blockRecords.Count == 0)
                {
                    extractor.Dispose();
                    continue;
                }

                extractors[path] = extractor;
                foreach (var record in blockRecords)
                {
                    candidates.Add((record.Name!, path, record));
                }
            }

            if (settings is not { } grid)
            {
                absence = settingsRefusal is null
                    ? "no mesh archive holds " + settingsPath
                    : settingsPath + " does not read: " + settingsRefusal;
                return null;
            }

            var blocks = new Dictionary<ObjectLodBlockKey, ObjectLodBlockEntry>();
            var refused = new List<ObjectLodRefusedName>();
            var shadowed = 0;
            foreach (var (name, archivePath, record) in candidates)
            {
                if (!ObjectLodBlockKey.TryParseEntryName(worldEditorId, name, out var key))
                {
                    refused.Add(new ObjectLodRefusedName(name, archivePath, "the name is not <world>.<L>.<x>.<y>.bto"));
                    continue;
                }

                if (!key.IsAligned(grid, out var reason))
                {
                    refused.Add(new ObjectLodRefusedName(name, archivePath, reason));
                    continue;
                }

                if (!blocks.TryAdd(key, new ObjectLodBlockEntry(key, name, archivePath, record)))
                {
                    shadowed++;
                }
            }

            if (blocks.Count == 0)
            {
                absence = string.Create(CultureInfo.InvariantCulture,
                    $"{settingsPath} reads, but no aligned block exists ({refused.Count} names refused)");
                return null;
            }

            var orphans = blocks.Keys
                .Where(key => key.ParentKey(grid) is { } parent && !blocks.ContainsKey(parent))
                .OrderBy(key => key.Level).ThenBy(key => key.X).ThenBy(key => key.Y)
                .ToList();
            var used = blocks.Values.Select(entry => entry.ArchivePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, extractor) in extractors.Where(pair => !used.Contains(pair.Key)).ToList())
            {
                extractor.Dispose();
                extractors.Remove(path);
            }

            absence = null;
            success = true;
            return new ObjectLodArchiveIndex(worldEditorId, grid, settingsName!, settingsArchive!, blocks, refused,
                orphans, shadowed, skipped, extractors);
        }
        finally
        {
            if (!success)
            {
                foreach (var extractor in extractors.Values)
                {
                    extractor.Dispose();
                }
            }
        }
    }

    /// <summary>Reads one block's bytes.</summary>
    /// <param name="key">An aligned block key.</param>
    /// <param name="bytes">The entry's bytes.</param>
    /// <param name="failure">Why it was not read.</param>
    /// <returns>True when read.</returns>
    public bool TryReadEntry(ObjectLodBlockKey key, [NotNullWhen(true)] out byte[]? bytes,
        [NotNullWhen(false)] out string? failure)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_blocks.TryGetValue(key, out var entry))
        {
            bytes = null;
            failure = "no block " + key;
            return false;
        }

        return TryRead(_extractors[entry.ArchivePath], entry.Record, out bytes, out failure);
    }

    /// <summary>Reads and decodes one block (<see cref="ObjectLodInstancedBlock.TryRead" />).</summary>
    /// <param name="key">An aligned block key.</param>
    /// <param name="cellSize">The world's cell size.</param>
    /// <param name="block">The decoded block.</param>
    /// <param name="refusal">Why it was not read.</param>
    /// <returns>True when read.</returns>
    public bool TryReadBlock(ObjectLodBlockKey key, float cellSize, [NotNullWhen(true)] out ObjectLodInstancedBlock? block,
        [NotNullWhen(false)] out string? refusal)
    {
        if (!TryReadEntry(key, out var bytes, out var failure))
        {
            block = null;
            refusal = failure;
            return false;
        }

        return ObjectLodInstancedBlock.TryRead(bytes, key, Settings, cellSize, out block, out refusal);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var extractor in _extractors.Values)
        {
            extractor.Dispose();
        }

        _extractors.Clear();
    }

    private static bool TryOpenArchive(string path, List<string> skipped, [NotNullWhen(true)] out Ba2Archive? archive)
    {
        archive = null;
        if (!string.Equals(Path.GetExtension(path), ".ba2", StringComparison.OrdinalIgnoreCase))
        {
            skipped.Add(path + ": not a BA2");
            return false;
        }

        var header = Ba2Parser.TryReadHeader(path);
        if (header is null || header.Type != Ba2HeaderType.General)
        {
            skipped.Add(path + (header is null ? ": the header does not read" : ": not a GNRL archive"));
            return false;
        }

        try
        {
            archive = Ba2Parser.Parse(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or NotSupportedException or
                                              UnauthorizedAccessException or EndOfStreamException)
        {
            skipped.Add(path + ": " + exception.Message);
            return false;
        }
    }

    private static Ba2Extractor OpenExtractor(Ba2Archive archive, string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            return new Ba2Extractor(archive, stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static bool TryRead(Ba2Extractor extractor, Ba2FileRecord record, [NotNullWhen(true)] out byte[]? bytes,
        [NotNullWhen(false)] out string? failure)
    {
        bytes = null;
        if (record.RealSize > MaximumEntryBytes || record.PackedSize > MaximumEntryBytes)
        {
            failure = string.Create(CultureInfo.InvariantCulture,
                $"{record.FullPath} holds {record.RealSize} bytes, above the {MaximumEntryBytes}-byte bound");
            return false;
        }

        try
        {
            bytes = extractor.ExtractFile(record);
            failure = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or
                                              UnauthorizedAccessException or EndOfStreamException or
                                              ArgumentException)
        {
            failure = record.FullPath + ": " + exception.Message;
            return false;
        }
    }

    private static bool AsciiEquals(string name, string expected)
    {
        for (var i = 0; i < name.Length; i++)
        {
            var a = name[i] == '/' ? '\\' : name[i];
            var b = expected[i];
            if (a is >= 'A' and <= 'Z')
            {
                a = (char)(a + ('a' - 'A'));
            }

            if (b is >= 'A' and <= 'Z')
            {
                b = (char)(b + ('a' - 'A'));
            }

            if (a != b)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>One indexed block entry.</summary>
/// <param name="Key">The block key.</param>
/// <param name="Path">The entry name as the archive stores it.</param>
/// <param name="ArchivePath">The archive that holds it.</param>
/// <param name="Record">The archive record.</param>
internal sealed record ObjectLodBlockEntry(ObjectLodBlockKey Key, string Path, string ArchivePath, Ba2FileRecord Record);

/// <summary>A block name the index refused.</summary>
/// <param name="Path">The entry name.</param>
/// <param name="ArchivePath">The archive that holds it.</param>
/// <param name="Reason">Why it was refused.</param>
internal sealed record ObjectLodRefusedName(string Path, string ArchivePath, string Reason);

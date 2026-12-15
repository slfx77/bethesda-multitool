using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     Where a precombined object's geometry record comes from: the object's (file hash, logical offset) pair, as its
///     BSPackedCombinedSharedGeomDataExtra stores it. Tests supply an in-memory source.
/// </summary>
internal interface ICombinedGeometryRecordSource
{
    /// <summary>Resolves one object's record.</summary>
    /// <param name="fileHash">The object's file hash: the BSCRC32 of the lowercased <c>&lt;name&gt; - geometry</c>.</param>
    /// <param name="logicalOffset">The record's logical offset in that file's inflated stream.</param>
    /// <param name="buffer">May take the record's bytes, which are then valid until its next use.</param>
    /// <param name="record">The record, when found.</param>
    /// <returns>False when no file has that hash or the file holds no record at that offset.</returns>
    bool TryGetRecord(uint fileHash, uint logicalOffset, CombinedRecordBuffer buffer, out CombinedGeometryRecord record);
}

/// <summary>
///     The <c>* - Geometry.csg</c> files of the mounted mesh sources, keyed by the hash of each file stem
///     (FO4-PRECOMBINE rule R3; F4, D7, D12): <see cref="Ba2PathHash.Compute" />, CRC-32 with initial 0 and no final
///     complement over the lowercased stem (<c>Fallout4 - Geometry</c> gives 0xDDF19A67).
/// </summary>
/// <remarks>
///     <para>
///         The directories are enumerated in the order given (the mounts' order, see
///         <see cref="CombinedArtSource.GeometryDirectories" />), each at its top level only, its files in ordinal
///         case-insensitive name order. The first directory holding a stem wins: the same stem in a later directory is
///         shadowed and counted in <see cref="ShadowedFiles" />, as the first mount wins a mesh path (BMT's order,
///         not the engine's). Two DIFFERENT stems with one hash are both refused and reported: an object naming that
///         hash cannot say which file it means.
///     </para>
///     <para>
///         Files open on first use. A file that fails to open is refused once, counted in <see cref="RefusedFiles" />
///         and logged with its reason. A lookup whose hash names no usable file is counted in
///         <see cref="MissingFiles" /> (logged once per hash), one whose file holds no record at the offset in
///         <see cref="MissingRecords" />: never another file's record.
///     </para>
/// </remarks>
internal sealed class CombinedSharedGeometrySet : ICombinedGeometryRecordSource, IDisposable
{
    /// <summary>The file-name suffix every geometry file carries.</summary>
    internal const string FileSuffix = " - Geometry.csg";

    private static readonly EnumerationOptions TopLevelOnly = new()
    {
        RecurseSubdirectories = false,
        MatchType = MatchType.Simple,
        MatchCasing = MatchCasing.CaseInsensitive,
        IgnoreInaccessible = true
    };

    private readonly Dictionary<uint, Entry> _byHash;
    private readonly HashSet<uint> _ambiguousHashes;
    private readonly HashSet<uint> _missingLogged = [];
    private readonly Lock _gate = new();
    private long _missingFiles;
    private long _missingRecords;
    private long _refusedFiles;
    private bool _disposed;

    private CombinedSharedGeometrySet(Dictionary<uint, Entry> byHash, HashSet<uint> ambiguousHashes,
        IReadOnlyList<string> files, long shadowedFiles, long refusedFiles)
    {
        _byHash = byHash;
        _ambiguousHashes = ambiguousHashes;
        Files = files;
        ShadowedFiles = shadowedFiles;
        _refusedFiles = refusedFiles;
    }

    /// <summary>Every <c>* - Geometry.csg</c> found, in discovery order, shadowed and refused ones included.</summary>
    internal IReadOnlyList<string> Files { get; }

    /// <summary>Lookups whose hash names no usable file (absent, ambiguous or refused).</summary>
    internal long MissingFiles => Interlocked.Read(ref _missingFiles);

    /// <summary>Lookups whose file holds no record at the requested offset.</summary>
    internal long MissingRecords => Interlocked.Read(ref _missingRecords);

    /// <summary>Files refused: two stems sharing one hash (each counted), or a file that failed to open.</summary>
    internal long RefusedFiles => Interlocked.Read(ref _refusedFiles);

    /// <summary>Files of a stem an earlier directory already holds.</summary>
    internal long ShadowedFiles { get; }

    /// <summary>The hash a geometry file's objects carry: <see cref="Ba2PathHash.Compute" /> of the file's stem.</summary>
    /// <param name="fileName">The file name or path, e.g. <c>Fallout4 - Geometry.csg</c>.</param>
    /// <returns>The stem hash.</returns>
    internal static uint StemHash(string fileName) => Ba2PathHash.Compute(Path.GetFileNameWithoutExtension(fileName));

    /// <summary>
    ///     Finds the geometry files of <paramref name="directories" /> (R3). Nothing is opened.
    /// </summary>
    /// <param name="directories">The directories in mount order; a missing or unreadable one is skipped.</param>
    /// <returns>Null when no <c>* - Geometry.csg</c> exists in any directory.</returns>
    internal static CombinedSharedGeometrySet? ForDirectories(IReadOnlyList<string> directories)
    {
        ArgumentNullException.ThrowIfNull(directories);
        var files = new List<string>();
        var stems = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var byHash = new Dictionary<uint, Entry>();
        var ambiguous = new HashSet<uint>();
        long shadowed = 0;
        long refused = 0;
        foreach (var directory in directories)
        {
            foreach (var path in EnumerateGeometryFiles(directory))
            {
                files.Add(path);
                var stem = Path.GetFileNameWithoutExtension(path);
                if (stems.ContainsKey(stem))
                {
                    shadowed++;
                    continue;
                }

                var hash = Ba2PathHash.Compute(stem);
                var entry = new Entry(path);
                stems[stem] = entry;
                if (ambiguous.Contains(hash))
                {
                    refused++;
                    LogAmbiguous(hash, path);
                    continue;
                }

                if (byHash.Remove(hash, out var other))
                {
                    ambiguous.Add(hash);
                    refused += 2;
                    LogAmbiguous(hash, other.Path);
                    LogAmbiguous(hash, path);
                    continue;
                }

                byHash[hash] = entry;
            }
        }

        return files.Count == 0 ? null : new CombinedSharedGeometrySet(byHash, ambiguous, files, shadowed, refused);
    }

    /// <inheritdoc />
    public bool TryGetRecord(uint fileHash, uint logicalOffset, CombinedRecordBuffer buffer,
        out CombinedGeometryRecord record)
    {
        record = default;
        if (!_byHash.TryGetValue(fileHash, out var entry) || GetFile(entry) is not { } file)
        {
            Interlocked.Increment(ref _missingFiles);
            LogMissingOnce(fileHash);
            return false;
        }

        if (!file.TryReadRecord(logicalOffset, buffer, out record))
        {
            Interlocked.Increment(ref _missingRecords);
            return false;
        }

        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var entry in _byHash.Values)
            {
                entry.File?.Dispose();
                entry.File = null;
            }
        }
    }

    private static IEnumerable<string> EnumerateGeometryFiles(string directory)
    {
        string[] found;
        try
        {
            if (!Directory.Exists(directory))
            {
                return [];
            }

            found = Directory.GetFiles(directory, "*" + FileSuffix, TopLevelOnly);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logger.Instance.Warn(string.Create(CultureInfo.InvariantCulture,
                $"[Precombined] Cannot list geometry files in {directory}: {failure.Message}"));
            return [];
        }

        return found
            .Where(path => Path.GetFileName(path).EndsWith(FileSuffix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    private CombinedSharedGeometryFile? GetFile(Entry entry)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (entry.File is not null || entry.Refused)
            {
                return entry.File;
            }

            // Opening reads the page table, the index and the last page: a few hundred kilobytes, once per file. It
            // runs under the lock so a file is opened once whatever the number of decode tasks asking for it.
            try
            {
                entry.File = CombinedSharedGeometryFile.Open(entry.Path);
            }
            catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                entry.Refused = true;
                Interlocked.Increment(ref _refusedFiles);
                Logger.Instance.Warn(string.Create(CultureInfo.InvariantCulture,
                    $"[Precombined] Geometry file refused: {failure.Message} Its objects draw nothing."));
            }

            return entry.File;
        }
    }

    private void LogMissingOnce(uint fileHash)
    {
        bool first;
        lock (_gate)
        {
            first = _missingLogged.Add(fileHash);
        }

        if (!first)
        {
            return;
        }

        string cause;
        if (_ambiguousHashes.Contains(fileHash))
        {
            cause = "two geometry files share that hash";
        }
        else if (_byHash.ContainsKey(fileHash))
        {
            cause = "its file was refused";
        }
        else
        {
            cause = "no mounted geometry file has that hash";
        }

        Logger.Instance.Warn(string.Create(CultureInfo.InvariantCulture,
            $"[Precombined] No geometry for file hash 0x{fileHash:X8} ({cause}); objects naming it draw nothing. Later misses of this hash are counted, not logged."));
    }

    private static void LogAmbiguous(uint hash, string path) =>
        Logger.Instance.Warn(string.Create(CultureInfo.InvariantCulture,
            $"[Precombined] Geometry file refused: {path} shares the stem hash 0x{hash:X8} with another stem."));

    /// <summary>One geometry file and its open state, guarded by the set's lock.</summary>
    private sealed class Entry(string path)
    {
        internal string Path { get; } = path;

        internal CombinedSharedGeometryFile? File { get; set; }

        internal bool Refused { get; set; }
    }
}

using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.InstallShield;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     Mounts the Morrowind or Oblivion installer Data tree. Loose files take precedence over the Data folder's
///     BSA archives, which are searched in alphabetical order. Selecting a plugin preserves media errors.
/// </summary>
internal sealed class MorrowindInstallerFileSystem : IGameFileSystem
{
    private readonly IDisposable? _owner;
    private readonly InstallShieldSetBackend? _backend;
    private readonly Dictionary<string, (string Path, ArchiveEntry Entry)> _loose = new(VfsPath.Comparer);
    private readonly Lazy<MorrowindInstallerArchive?>[] _archives;
    private readonly InstallerPluginSource? _source;
    private volatile bool _retired;

    private MorrowindInstallerFileSystem(IDisposable? owner, InstallShieldSetBackend backend, string label,
        string dataRoot, InstallerPluginSource? source)
    {
        Label = label;
        _owner = owner;
        _backend = source is null ? backend : null;
        _source = source;
        var prefix = dataRoot + "/";
        foreach (var entry in backend.WinningEntries)
        {
            if (entry.FullPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var path = VfsPath.Normalize(entry.FullPath[prefix.Length..]);
                _loose[path] = (path, entry);
            }
        }
        _archives = _loose.Values.Select(loose => loose.Entry)
            .Where(entry => entry.FolderPath.Equals(dataRoot, StringComparison.OrdinalIgnoreCase)
                && entry.Extension == ".bsa")
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new Lazy<MorrowindInstallerArchive?>(() => OpenArchive(entry, dataRoot == "Data Files"),
                source is null ? LazyThreadSafetyMode.ExecutionAndPublication : LazyThreadSafetyMode.PublicationOnly))
            .ToArray();
    }

    /// <summary>Mounts a selected plugin's Data tree and reopens its source media for each payload read.</summary>
    internal static MorrowindInstallerFileSystem OpenSelected(InstallShieldSetBackend backend, InstallerPluginSource source, string root) =>
        new(null, backend, source.HeaderPath, root, source);

    /// <summary>The raw browser keeps its prior tolerant fallback when the master cannot be identified.</summary>
    internal static MorrowindInstallerFileSystem? TryOpen(ArchiveFileSystem installer)
    {
        if (installer.Reader.Backend is not InstallShieldSetBackend backend ||
            InstallerPluginSource.FindDataRoot(backend) is not { } root)
        {
            return null;
        }
        var tes3 = root == "Data Files";
        if (tes3 && installer.Reader.FindEntry("Data Files/Morrowind.bsa") is null)
        {
            return null;
        }
        var master = installer.Reader.FindEntry(tes3 ? "Data Files/Morrowind.esm" : "Data/Oblivion.esm")!;
        try
        {
            using var stream = backend.OpenRead(master);
            Span<byte> signature = stackalloc byte[4];
            if (stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false) != signature.Length ||
                !signature.SequenceEqual(tes3 ? "TES3"u8 : "TES4"u8))
            {
                return null;
            }
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            Logger.Instance.Info("Vfs: installer master could not be identified: {0} ({1})", installer.Label, exception.Message);
            return null;
        }
        return new MorrowindInstallerFileSystem(installer, backend, installer.Label, root, source: null);
    }

    public string Label { get; }

    // A BSA stat supplies the stored size. The prefix needed for the expanded size is read only on extraction.
    internal bool HasUnknownDecodedLength(GameFileEntry entry) =>
        _archives.Any(archive => archive.IsValueCreated && archive.Value?.HasUnknownDecodedLength(entry) == true);

    public bool Exists(string path) => TryStat(path) is not null;

    public GameFileEntry? TryStat(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        if (_loose.TryGetValue(normalized, out var loose))
        {
            return DescribeLoose(loose);
        }
        foreach (var archive in _archives)
        {
            if (archive.Value?.TryStat(normalized) is { } entry)
            {
                return entry;
            }
        }
        return null;
    }

    public byte[]? TryReadAllBytes(string path) => TryReadAllBytesBounded(path, Array.MaxLength)?.Data;

    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);
        var normalized = VfsPath.Normalize(path);
        if (_loose.TryGetValue(normalized, out var loose))
        {
            var file = (InstallShieldSetFile)loose.Entry.Record;
            if (file.ExpandedSize > maximumBytes || file.StoredSize > maximumBytes)
            {
                return null;
            }
            try
            {
                var limit = checked((int)maximumBytes);
                var bytes = _source?.ReadLoose(loose.Entry, limit) ?? _backend!.ExtractBounded(loose.Entry, limit);
                return new GameFileReadResult(DescribeLoose(loose), bytes);
            }
            catch (Exception exception) when (_source is null && IsReadFailure(exception))
            {
                Logger.Instance.Info("Vfs: installer asset could not be read: {0}!{1} ({2})", Label, path, exception.Message);
            }
        }
        foreach (var archive in _archives)
        {
            try
            {
                var mounted = archive.Value;
                if (_source is not null && mounted?.TryStat(normalized) is not null)
                {
                    return mounted.Read(normalized, maximumBytes);
                }
                if (_source is null && mounted?.Read(normalized, maximumBytes) is { } read)
                {
                    return read;
                }
            }
            catch (Exception exception) when (_source is null && IsReadFailure(exception))
            {
                Logger.Instance.Info("Vfs: installer asset could not be read: {0}!{1} ({2})", Label, path, exception.Message);
            }
        }
        return null;
    }

    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var seen = new HashSet<string>(VfsPath.Comparer);
        var normalized = prefix is null ? null : VfsPath.Normalize(prefix);
        foreach (var loose in _loose.Values)
        {
            if (VfsPath.MatchesPrefix(loose.Path, normalized) && seen.Add(loose.Path))
            {
                yield return DescribeLoose(loose);
            }
        }
        foreach (var archive in _archives)
        {
            if (archive.Value is not { } mounted)
            {
                continue;
            }
            foreach (var entry in mounted.Enumerate(normalized))
            {
                if (seen.Add(entry.Path))
                {
                    yield return entry;
                }
            }
        }
    }

    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumEntries);
        var entries = new List<GameFileEntry>();
        foreach (var entry in EnumerateFiles(prefix))
        {
            if (entries.Count == maximumEntries)
            {
                return new GameFileEnumerationPage(entries, true);
            }
            entries.Add(entry);
        }
        return new GameFileEnumerationPage(entries, false);
    }

    /// <summary>Closes admission first; retains the exact outer owner if its release requires a retry.</summary>
    public void Dispose()
    {
        _retired = true;
        _owner?.Dispose();
    }

    private MorrowindInstallerArchive? OpenArchive(ArchiveEntry entry, bool tes3)
    {
        try
        {
            var label = Label + "!" + entry.FullPath;
            if (_source is not null)
            {
                using var directory = _source.OpenArchiveDirectory(entry);
                return new MorrowindInstallerArchive(directory, _source.CreateArchiveOpener(entry), label, tes3);
            }
            var member = _backend!.OpenRandomAccessFile(entry);
            using var metadata = tes3 ? member.OpenRead() : member.OpenDirectoryRead();
            return new MorrowindInstallerArchive(metadata, member.OpenRead, label, tes3);
        }
        catch (Exception exception) when (_source is not null && exception is not InstallerVolumeException && IsReadFailure(exception))
        {
            throw new InvalidDataException($"Installer archive '{Label}!{entry.FullPath}' is unreadable.", exception);
        }
        catch (Exception exception) when (_source is null && IsReadFailure(exception))
        {
            Logger.Instance.Info("Vfs: nested installer archive treated as absent: {0}!{1} ({2})", Label, entry.FullPath, exception.Message);
            return null;
        }
    }

    private static bool IsReadFailure(Exception exception) => exception is IOException or InvalidDataException
        or NotSupportedException or ArgumentException or OverflowException;

    private GameFileEntry DescribeLoose((string Path, ArchiveEntry Entry) loose) =>
        new(loose.Path, loose.Entry.Size, Label);
}

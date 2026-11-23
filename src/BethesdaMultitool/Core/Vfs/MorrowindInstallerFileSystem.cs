using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Archives;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
/// Asset-only view of a verified Morrowind installer: its Data Files directory, then its named PC BSAs.
/// Loose installer entries win; archives follow the ordinary Data-folder alphabetical order. No extraction,
/// installed plugin selection, or Records/Maps source is implied. The raw archive reader remains unchanged.
/// </summary>
internal sealed class MorrowindInstallerFileSystem : IGameFileSystem
{
    private const string DataPrefix = "Data Files\\";
    private readonly ArchiveFileSystem _installer;
    private readonly Lazy<MorrowindInstallerArchive?>[] _archives;
    private volatile bool _retired;

    private MorrowindInstallerFileSystem(ArchiveFileSystem installer, InstallShieldSetBackend backend)
    {
        _installer = installer;
        _archives = installer.Reader.ListFiles()
            .Where(entry => string.Equals(VfsPath.Normalize(entry.FolderPath), "Data Files", StringComparison.OrdinalIgnoreCase)
                            && entry.Extension.Equals(".bsa", StringComparison.OrdinalIgnoreCase))
            .GroupBy(entry => entry.FullPath, StringComparer.OrdinalIgnoreCase).Select(group => group.Last())
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => new Lazy<MorrowindInstallerArchive?>(() => OpenArchive(backend, entry)))
            .ToArray();
    }

    /// <summary>Takes ownership only on success; setup names alone never identify a game installation.</summary>
    internal static MorrowindInstallerFileSystem? TryOpen(ArchiveFileSystem installer)
    {
        if (installer.Reader.Backend is not InstallShieldSetBackend backend ||
            installer.Reader.FindEntry(DataPrefix + "Morrowind.esm") is not { } master ||
            installer.Reader.FindEntry(DataPrefix + "Morrowind.bsa") is null)
        {
            return null;
        }
        try
        {
            using var stream = backend.OpenRead(master);
            Span<byte> signature = stackalloc byte[4];
            if (stream.ReadAtLeast(signature, signature.Length, throwOnEndOfStream: false) != signature.Length ||
                !signature.SequenceEqual("TES3"u8))
            {
                return null;
            }
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            Logger.Instance.Info("Vfs: installer master could not be identified: {0} ({1})", installer.Label, exception.Message);
            return null;
        }
        return new MorrowindInstallerFileSystem(installer, backend);
    }

    public string Label => _installer.Label;

    public bool Exists(string path) => TryStat(path) is not null;

    public GameFileEntry? TryStat(string path)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        var normalized = VfsPath.Normalize(path);
        if (_installer.TryStat(DataPrefix + normalized) is { } loose)
        {
            return Unwrap(loose);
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
        if (_installer.TryReadAllBytesBounded(DataPrefix + normalized, maximumBytes) is { } loose)
        {
            return loose with { Entry = Unwrap(loose.Entry) };
        }
        foreach (var archive in _archives)
        {
            try
            {
                if (archive.Value?.Read(normalized, maximumBytes) is { } read)
                {
                    return read;
                }
            }
            catch (Exception exception) when (IsReadFailure(exception))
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
        foreach (var entry in _installer.EnumerateFiles(DataPrefix + normalized))
        {
            var unwrapped = Unwrap(entry);
            if (seen.Add(unwrapped.Path))
            {
                yield return unwrapped;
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
        _installer.Dispose();
    }

    private MorrowindInstallerArchive? OpenArchive(InstallShieldSetBackend backend, ArchiveEntry entry)
    {
        try
        {
            return new MorrowindInstallerArchive(backend, entry, Label + "!" + entry.FullPath);
        }
        catch (Exception exception) when (IsReadFailure(exception))
        {
            Logger.Instance.Info("Vfs: nested installer archive treated as absent: {0}!{1} ({2})", Label, entry.FullPath, exception.Message);
            return null;
        }
    }

    private static bool IsReadFailure(Exception exception) => exception is IOException or InvalidDataException
        or NotSupportedException or ArgumentException or OverflowException;

    private static GameFileEntry Unwrap(GameFileEntry entry) =>
        entry with { Path = VfsPath.Normalize(entry.Path)[DataPrefix.Length..] };
}
